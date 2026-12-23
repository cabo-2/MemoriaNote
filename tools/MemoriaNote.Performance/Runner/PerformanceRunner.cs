using System.Security.Cryptography;
using System.Text;
using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.Execution;
using MemoriaNote.Performance.IO;
using MemoriaNote.Performance.Statistics;
using MemoriaNote.Performance.Validation;

namespace MemoriaNote.Performance.Runner;

internal sealed class PerformanceRunner
{
    readonly ProcessExecutor _processExecutor;

    internal PerformanceRunner(ProcessExecutor? processExecutor = null)
    {
        _processExecutor = processExecutor ?? new ProcessExecutor();
    }

    internal async Task<PerformanceResultDocument> RunAsync(
        RunOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var manifest = await ContractLoader.ReadScenarioManifestAsync(
            options.ScenarioManifestPath,
            cancellationToken);
        var scenarios = SelectScenarios(manifest, options.ScenarioIds);
        ValidateOptions(options, scenarios);

        var executablePath = Path.GetFullPath(options.ExecutablePath);
        if (!File.Exists(executablePath))
            throw new FileNotFoundException("The published executable was not found.", executablePath);
        var runId = Guid.NewGuid().ToString("N");
        var parent = options.TemporaryRoot == null
            ? Path.GetTempPath()
            : Path.GetFullPath(options.TemporaryRoot);
        Directory.CreateDirectory(parent);
        var runRoot = Path.Combine(parent, $"mnp-{runId}");
        Directory.CreateDirectory(runRoot);

        try
        {
            var result = await CreateResultAsync(
                options,
                executablePath,
                runId,
                runRoot,
                cancellationToken);
            DatasetManifestDocument? datasetManifest = null;
            TaggedFixtureDescriptor? fixtureDescriptor = null;
            string? datasetDirectory = null;
            string? datasetIssue = null;
            if (options.DatasetManifestPath != null)
            {
                datasetManifest = await ContractLoader.ReadDatasetManifestAsync(
                    options.DatasetManifestPath,
                    cancellationToken);
                datasetDirectory = ResolveDatasetDirectory(options, datasetManifest);
                var actualHash = await ContentHasher.HashDirectoryAsync(
                    datasetDirectory,
                    cancellationToken);
                if (!string.Equals(
                    actualHash,
                    datasetManifest.Prepared.Sha256,
                    StringComparison.Ordinal))
                {
                    datasetIssue =
                        $"Prepared dataset checksum mismatch: expected " +
                        $"{datasetManifest.Prepared.Sha256}, actual {actualHash}.";
                }
                var actualBytes = Directory.EnumerateFiles(
                        datasetDirectory,
                        "*",
                        SearchOption.AllDirectories)
                    .Sum(path => new FileInfo(path).Length);
                if (actualBytes != datasetManifest.Prepared.TotalBytes)
                {
                    datasetIssue = AppendIssue(
                        datasetIssue,
                        $"Prepared dataset byte count mismatch: expected " +
                        $"{datasetManifest.Prepared.TotalBytes}, actual {actualBytes}.");
                }
                var manifestDirectory = Path.GetDirectoryName(
                    Path.GetFullPath(options.DatasetManifestPath))!;
                foreach (var license in datasetManifest.Licenses)
                {
                    var licensePath = Path.GetFullPath(
                        Path.Combine(manifestDirectory, license.LicenseFile));
                    if (!File.Exists(licensePath))
                    {
                        datasetIssue = AppendIssue(
                            datasetIssue,
                            $"Dataset license file '{license.LicenseFile}' was not found.");
                    }
                }
                result.Dataset = new DatasetIdentity
                {
                    DatasetId = datasetManifest.DatasetId,
                    DatasetVersion = datasetManifest.DatasetVersion,
                    SourceRevision = datasetManifest.Source.Revision,
                    PreparedSha256 = datasetManifest.Prepared.Sha256
                };
            }
            if (options.FixtureDescriptorPath != null)
            {
                fixtureDescriptor = await ContractLoader.ReadTaggedFixtureDescriptorAsync(
                    options.FixtureDescriptorPath,
                    cancellationToken);
                ValidateFixtureIdentity(options, datasetManifest, fixtureDescriptor);
                var archiveHash = await ContentHasher.HashFileAsync(
                    options.DatasetArchivePath!,
                    cancellationToken);
                if (!string.Equals(
                    archiveHash,
                    fixtureDescriptor.Archive.Sha256,
                    StringComparison.Ordinal))
                {
                    throw new ContractException(
                        $"Tagged fixture archive checksum mismatch: expected " +
                        $"{fixtureDescriptor.Archive.Sha256}, actual {archiveHash}.");
                }
                result.SchemaVersion = PerformanceResultDocument.CurrentSchemaVersion;
                result.Dataset!.Fixture = new TaggedFixtureIdentity
                {
                    Kind = TaggedFixtureDescriptor.FixtureKind,
                    Version = fixtureDescriptor.FixtureVersion,
                    LogicalId = fixtureDescriptor.LogicalId,
                    ScaleId = fixtureDescriptor.ScaleId,
                    ArchiveSha256 = fixtureDescriptor.Archive.Sha256,
                    PageCount = fixtureDescriptor.PageCount,
                    TaggedPageCount = fixtureDescriptor.TaggedPageCount,
                    UntaggedPageCount = fixtureDescriptor.UntaggedPageCount,
                    DistinctTagCount = fixtureDescriptor.DistinctTagCount
                };
            }

            foreach (var scenario in scenarios)
            {
                ScenarioExecution execution;
                if (!scenario.Availability.Contains(
                    options.ScenarioSupportLevel,
                    StringComparer.Ordinal))
                {
                    execution = ScenarioExecution.Skipped(
                        scenario,
                        $"Artifact scenario support level " +
                        $"'{options.ScenarioSupportLevel}' is not available; " +
                        $"scenario requires one of: " +
                        $"{string.Join(", ", scenario.Availability)}.");
                }
                else
                {
                    var prerequisiteIssue = ValidateScenarioPrerequisites(
                        scenario,
                        datasetManifest,
                        fixtureDescriptor,
                        datasetIssue);
                    if (prerequisiteIssue == null)
                    {
                        execution = await ExecuteScenarioAsync(
                            scenario,
                            executablePath,
                            runRoot,
                            datasetDirectory,
                            options.DatasetArchivePath,
                            options,
                            options.KeepTemporary,
                            cancellationToken);
                    }
                    else
                    {
                        execution = ScenarioExecution.Invalid(
                            scenario,
                            "prerequisite",
                            prerequisiteIssue);
                    }
                }

                result.ScenarioResults.Add(execution.Result);
                result.Failures.AddRange(execution.Failures);
            }

            result.Run.Status = result.ScenarioResults.Any(
                scenario => scenario.Status == "invalid") ? "invalid" : "valid";
            var validationIssues = ResultValidator.Validate(result);
            if (validationIssues.Count > 0)
            {
                throw new ContractException(
                    "The runner generated an invalid result:" + Environment.NewLine +
                    string.Join(
                        Environment.NewLine,
                        validationIssues.Select(issue => $"- {issue}")));
            }
            await ContractJson.WriteAsync(options.OutputPath, result, cancellationToken);
            return result;
        }
        finally
        {
            if (!options.KeepTemporary && Directory.Exists(runRoot))
                Directory.Delete(runRoot, recursive: true);
        }
    }

    async Task<PerformanceResultDocument> CreateResultAsync(
        RunOptions options,
        string executablePath,
        string runId,
        string runRoot,
        CancellationToken cancellationToken)
    {
        var runner = RunnerIdentity.Read();
        return new PerformanceResultDocument
        {
            Run = new RunIdentity
            {
                RunId = runId,
                StartedAtUtc = DateTimeOffset.UtcNow,
                RunnerVersion = runner.Version,
                RunnerCommit = runner.Commit,
                Status = "invalid"
            },
            Target = new TargetIdentity
            {
                ArtifactId = options.ArtifactId,
                ProductVersion = options.ProductVersion,
                SourceCommit = options.SourceCommit,
                Rid = options.Rid,
                Configuration = options.Configuration,
                DeploymentKind = options.DeploymentKind,
                ArtifactInputKind = options.ArtifactInputKind,
                ScenarioSupportLevel = options.ScenarioSupportLevel,
                ExecutableSha256 = await ContentHasher.HashFileAsync(
                    executablePath,
                    cancellationToken),
                ExecutableSizeBytes = new FileInfo(executablePath).Length,
                ArchiveSha256 = options.ArchivePath == null
                    ? null
                    : await ContentHasher.HashFileAsync(options.ArchivePath, cancellationToken),
                CompletionProtocolVersion = options.CompletionProtocolVersion,
                CompletionScriptSha256 = options.CompletionScriptPath == null
                    ? null
                    : await ContentHasher.HashFileAsync(
                        options.CompletionScriptPath,
                        cancellationToken),
                ZshVersion = options.ZshVersion,
                ZshExecutableSha256 = options.ZshExecutablePath == null
                    ? null
                    : await ContentHasher.HashFileAsync(
                        options.ZshExecutablePath,
                        cancellationToken)
            },
            Environment = EnvironmentProbe.Capture(
                options.EnvironmentLabel,
                runRoot,
                options.PowerModeNote)
        };
    }

    async Task<ScenarioExecution> ExecuteScenarioAsync(
        ScenarioDefinition scenario,
        string executablePath,
        string runRoot,
        string? datasetDirectory,
        string? datasetArchivePath,
        RunOptions options,
        bool keepTemporary,
        CancellationToken cancellationToken)
    {
        var result = CreateScenarioResult(scenario);
        var failures = new List<RunFailure>();
        TrialContext? reusedContext = null;
        try
        {
            if (scenario.ResetPolicy == "reuse-state")
            {
                reusedContext = new TrialContext(
                    runRoot,
                    CreateTrialName(scenario.ScenarioId, "shared"),
                    datasetDirectory,
                    datasetArchivePath,
                    executablePath,
                    options.ZshExecutablePath,
                    options.CompletionScriptPath,
                    options.ZshDriverPath,
                    keepTemporary);
                var arrangeIssue = await ArrangeAsync(
                    scenario,
                    reusedContext,
                    cancellationToken);
                if (arrangeIssue != null)
                {
                    return ScenarioExecution.Invalid(
                        scenario,
                        "arrange-failure",
                        arrangeIssue);
                }
            }

            for (var warmup = 0; warmup < scenario.WarmupCount; warmup++)
            {
                using var trial = scenario.ResetPolicy == "per-trial"
                    ? new TrialContext(
                        runRoot,
                        CreateTrialName(scenario.ScenarioId, $"warmup-{warmup}"),
                        datasetDirectory,
                        datasetArchivePath,
                        executablePath,
                        options.ZshExecutablePath,
                        options.CompletionScriptPath,
                        options.ZshDriverPath,
                        keepTemporary)
                    : null;
                var context = trial ?? reusedContext!;
                if (trial != null)
                {
                    var arrangeIssue = await ArrangeAsync(
                        scenario,
                        context,
                        cancellationToken);
                    if (arrangeIssue != null)
                    {
                        return ScenarioExecution.Invalid(
                            scenario,
                            "warmup-arrange-failure",
                            arrangeIssue);
                    }
                }
                var warmupResult = await ExecuteCommandAsync(
                    scenario.Command,
                    scenario.Expected,
                    context,
                    scenario.TimeoutMilliseconds,
                    cancellationToken);
                if (warmupResult.Validation.Count > 0)
                {
                    return ScenarioExecution.Invalid(
                        scenario,
                        "warmup-failure",
                        string.Join(" ", warmupResult.Validation));
                }
            }

            for (var sequence = 0; sequence < scenario.MeasurementCount; sequence++)
            {
                using var trial = scenario.ResetPolicy == "per-trial"
                    ? new TrialContext(
                        runRoot,
                        CreateTrialName(scenario.ScenarioId, $"sample-{sequence}"),
                        datasetDirectory,
                        datasetArchivePath,
                        executablePath,
                        options.ZshExecutablePath,
                        options.CompletionScriptPath,
                        options.ZshDriverPath,
                        keepTemporary)
                    : null;
                var context = trial ?? reusedContext!;
                if (trial != null)
                {
                    var arrangeIssue = await ArrangeAsync(
                        scenario,
                        context,
                        cancellationToken);
                    if (arrangeIssue != null)
                    {
                        failures.Add(CreateFailure(
                            scenario,
                            "arrange-failure",
                            arrangeIssue));
                        break;
                    }
                }

                var execution = await ExecuteCommandAsync(
                    scenario.Command,
                    scenario.Expected,
                    context,
                    scenario.TimeoutMilliseconds,
                    cancellationToken);
                var sample = CreateSample(sequence, execution);
                result.Samples.Add(sample);
                if (sample.Status != "valid")
                {
                    failures.Add(CreateFailure(
                        scenario,
                        sample.Status,
                        string.Join(" ", sample.Validation.Issues)));
                    break;
                }
            }

            if (failures.Count == 0 && result.Samples.Count == scenario.MeasurementCount)
            {
                result.Status = "valid";
                result.Validation = new ValidationOutcome { IsValid = true };
                result.Summary = PercentileCalculator.Calculate(
                    result.Samples.Select(sample => sample.ElapsedNanoseconds!.Value));
            }
            else
            {
                var issue = failures.Count == 0
                    ? "The scenario did not produce the declared measurement count."
                    : failures[0].Message;
                result.Status = "invalid";
                result.Validation = new ValidationOutcome
                {
                    IsValid = false,
                    Issues = [issue]
                };
                if (failures.Count == 0)
                    failures.Add(CreateFailure(scenario, "sample-count", issue));
            }

            return new ScenarioExecution(result, failures);
        }
        finally
        {
            reusedContext?.Dispose();
        }
    }

    async Task<string?> ArrangeAsync(
        ScenarioDefinition scenario,
        TrialContext context,
        CancellationToken cancellationToken)
    {
        foreach (var step in scenario.Arrange)
        {
            var execution = await ExecuteCommandAsync(
                step.Command,
                step.Expected,
                context,
                scenario.TimeoutMilliseconds,
                cancellationToken);
            if (execution.Validation.Count > 0)
                return string.Join(" ", execution.Validation);
        }
        return null;
    }

    async Task<ValidatedExecution> ExecuteCommandAsync(
        ProcessCommandDefinition command,
        ExpectedProcessResult expected,
        TrialContext context,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        var request = context.CreateRequest(
            command,
            TimeSpan.FromMilliseconds(timeoutMilliseconds));
        var execution = await _processExecutor.ExecuteAsync(request, cancellationToken);
        var validation = ValidateExecution(execution, expected, context);
        var completion = expected.Completion == null ||
            execution.Status != ProcessExecutionStatus.Valid
            ? null
            : CompletionOutputValidator.Validate(
                execution.StandardOutput,
                expected.Completion);
        if (completion != null)
            validation.AddRange(completion.Issues);
        return new ValidatedExecution(execution, validation, completion);
    }

    static List<string> ValidateExecution(
        ProcessExecutionResult execution,
        ExpectedProcessResult expected,
        TrialContext context)
    {
        var issues = new List<string>();
        if (execution.Status != ProcessExecutionStatus.Valid)
        {
            issues.Add(execution.Status == ProcessExecutionStatus.StartFailure
                ? $"Process start failed: {execution.StartFailureMessage}"
                : $"Process ended with status {execution.Status}.");
            return issues;
        }
        if (execution.ExitCode != expected.ExitCode)
        {
            issues.Add(
                $"Expected exit code {expected.ExitCode}, actual {execution.ExitCode}.");
        }
        foreach (var text in expected.StandardOutputContains)
        {
            if (!execution.StandardOutputText.Contains(text, StringComparison.Ordinal))
                issues.Add($"stdout did not contain '{text}'.");
        }
        foreach (var text in expected.StandardErrorContains)
        {
            if (!execution.StandardErrorText.Contains(text, StringComparison.Ordinal))
                issues.Add($"stderr did not contain '{text}'.");
        }
        if (expected.StandardOutputEmpty && execution.StandardOutput.Length != 0)
            issues.Add("stdout was not empty.");
        if (expected.StandardErrorEmpty && execution.StandardError.Length != 0)
            issues.Add("stderr was not empty.");
        if (expected.StandardOutputLineCount != null)
        {
            var actualLineCount = CountLines(execution.StandardOutputText);
            if (actualLineCount != expected.StandardOutputLineCount)
            {
                issues.Add(
                    $"Expected {expected.StandardOutputLineCount} stdout lines, " +
                    $"actual {actualLineCount}.");
            }
        }
        foreach (var entry in expected.FileSystemEntries)
        {
            var actualPath = context.Expand(entry.Path);
            var exists = entry.Kind == "file"
                ? File.Exists(actualPath)
                : Directory.Exists(actualPath);
            if (exists != entry.Exists)
            {
                issues.Add(
                    $"Expected {entry.Kind} '{entry.Path}' to " +
                    $"{(entry.Exists ? "exist" : "be absent")}.");
                continue;
            }
            if (!exists || entry.Kind != "file")
                continue;
            if (entry.SizeBytes != null && new FileInfo(actualPath).Length != entry.SizeBytes)
                issues.Add($"File '{entry.Path}' did not have the expected size.");
            if (entry.Sha256 != null &&
                !string.Equals(
                    ContentHasher.HashFile(actualPath),
                    entry.Sha256,
                    StringComparison.Ordinal))
            {
                issues.Add($"File '{entry.Path}' did not have the expected SHA-256.");
            }
        }
        if (expected.ApiJson != null)
        {
            issues.AddRange(ApiJsonOutputValidator.Validate(
                execution.StandardOutput,
                expected.ApiJson));
        }
        return issues;
    }

    static int CountLines(string value)
    {
        if (value.Length == 0)
            return 0;
        var count = value.Count(character => character == '\n');
        return value[^1] == '\n' ? count : count + 1;
    }

    static PerformanceSample CreateSample(int sequence, ValidatedExecution execution)
    {
        var issues = execution.Validation.ToList();
        var status = execution.Execution.Status switch
        {
            ProcessExecutionStatus.Valid when issues.Count == 0 => "valid",
            ProcessExecutionStatus.Valid => "invalid",
            ProcessExecutionStatus.Timeout => "timeout",
            ProcessExecutionStatus.Cancelled => "cancelled",
            ProcessExecutionStatus.StartFailure => "start-failure",
            _ => "invalid"
        };
        return new PerformanceSample
        {
            Sequence = sequence,
            ElapsedNanoseconds = execution.Execution.ElapsedNanoseconds,
            ExitCode = execution.Execution.ExitCode,
            Status = status,
            StandardOutputBytes = execution.Execution.StandardOutput.LongLength,
            StandardErrorBytes = execution.Execution.StandardError.LongLength,
            PeakWorkingSetBytes = execution.Execution.PeakWorkingSetBytes,
            TotalProcessorTimeNanoseconds = execution.Execution.TotalProcessorTimeNanoseconds,
            CandidateCount = execution.Completion?.CandidateCount,
            EncodedResponseBytes = execution.Completion?.EncodedResponseBytes,
            SecondaryMetricUnavailableReason =
                execution.Execution.SecondaryMetricUnavailableReason,
            Validation = new ValidationOutcome
            {
                IsValid = issues.Count == 0,
                Issues = issues
            }
        };
    }

    static ScenarioResult CreateScenarioResult(ScenarioDefinition scenario)
    {
        return new ScenarioResult
        {
            ScenarioId = scenario.ScenarioId,
            ScenarioVersion = scenario.ScenarioVersion,
            CacheMode = scenario.CacheMode,
            Comparison = scenario.Comparison == null
                ? null
                : new ScenarioComparisonIdentity
                {
                    ConditionId = scenario.Comparison.ConditionId,
                    Variant = scenario.Comparison.Variant,
                    ExpectedLogicalItemCount =
                        scenario.Comparison.ExpectedLogicalItemCount
                },
            Completion = scenario.Expected.Completion == null
                ? null
                : new CompletionIdentity
                {
                    Variant = scenario.Expected.Completion.Variant,
                    ProtocolVersion = scenario.Expected.Completion.ProtocolVersion,
                    SemanticInput = scenario.Expected.Completion.SemanticInput,
                    PrefixClass = scenario.Expected.Completion.PrefixClass,
                    CandidateKind = scenario.Expected.Completion.CandidateKind,
                    ExpectedCandidateCount = scenario.Expected.Completion.CandidateCount
                },
            WarmupCount = scenario.WarmupCount,
            MeasurementCount = scenario.MeasurementCount,
            TimeoutMilliseconds = scenario.TimeoutMilliseconds,
            Status = "invalid",
            Validation = new ValidationOutcome
            {
                IsValid = false,
                Issues = ["The scenario has not completed."]
            }
        };
    }

    static string CreateTrialName(string scenarioId, string suffix)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(scenarioId));
        var key = Convert.ToHexString(hash.AsSpan(0, 6)).ToLowerInvariant();
        return $"s-{key}-{suffix}";
    }

    static IReadOnlyList<ScenarioDefinition> SelectScenarios(
        ScenarioManifestDocument manifest,
        IReadOnlyList<string> requestedIds)
    {
        if (requestedIds.Count == 0)
            return manifest.Scenarios;

        var requested = requestedIds.ToHashSet(StringComparer.Ordinal);
        var missing = requested.Except(
            manifest.Scenarios.Select(scenario => scenario.ScenarioId),
            StringComparer.Ordinal).ToArray();
        if (missing.Length != 0)
        {
            throw new ContractException(
                $"Unknown scenario IDs: {string.Join(", ", missing)}.");
        }
        return manifest.Scenarios
            .Where(scenario => requested.Contains(scenario.ScenarioId))
            .ToArray();
    }

    static void ValidateOptions(
        RunOptions options,
        IReadOnlyList<ScenarioDefinition> scenarios)
    {
        if (options.DeploymentKind is not ("self-contained" or "native-aot"))
            throw new ContractException("deployment-kind must be self-contained or native-aot.");
        if (options.ArtifactInputKind is not ("publish-directory" or "extracted-archive"))
        {
            throw new ContractException(
                "artifact-input-kind must be publish-directory or extracted-archive.");
        }
        if (string.IsNullOrWhiteSpace(options.ScenarioSupportLevel))
            throw new ContractException("scenario-support-level is required.");
        if (scenarios.Any(
            scenario => scenario.ArtifactInputKind != options.ArtifactInputKind))
        {
            throw new ContractException(
                "Every selected scenario must match the requested artifact-input-kind.");
        }
        if (options.ArtifactInputKind == "extracted-archive" && options.ArchivePath == null)
            throw new ContractException("extracted-archive measurements require --archive.");
        if (options.ArchivePath != null && !File.Exists(options.ArchivePath))
            throw new FileNotFoundException("The source archive was not found.", options.ArchivePath);
        if ((options.DatasetArchivePath == null) != (options.FixtureDescriptorPath == null))
        {
            throw new ContractException(
                "--dataset-archive and --fixture-descriptor must be specified together.");
        }
        if (options.DatasetArchivePath != null && !File.Exists(options.DatasetArchivePath))
        {
            throw new FileNotFoundException(
                "The tagged fixture archive was not found.",
                options.DatasetArchivePath);
        }
        if (options.FixtureDescriptorPath != null &&
            !File.Exists(options.FixtureDescriptorPath))
        {
            throw new FileNotFoundException(
                "The tagged fixture descriptor was not found.",
                options.FixtureDescriptorPath);
        }
        if (options.FixtureDescriptorPath != null && options.DatasetManifestPath == null)
            throw new ContractException("Tagged fixture measurements require --dataset-manifest.");
        var requiresZsh = scenarios.Any(scenario =>
            scenario.Command.Executable == "zsh" ||
            scenario.Arrange.Any(step => step.Command.Executable == "zsh"));
        if (requiresZsh)
        {
            if (options.ZshExecutablePath == null ||
                !File.Exists(options.ZshExecutablePath))
            {
                throw new ContractException(
                    "zsh scenarios require --zsh-executable <path>.");
            }
            if (options.CompletionScriptPath == null ||
                !File.Exists(options.CompletionScriptPath))
            {
                throw new ContractException(
                    "zsh scenarios require --completion-script <path>.");
            }
            if (options.ZshDriverPath == null || !File.Exists(options.ZshDriverPath))
                throw new ContractException("zsh scenarios require --zsh-driver <path>.");
            if (string.IsNullOrWhiteSpace(options.ZshVersion))
                throw new ContractException("zsh scenarios require --zsh-version <text>.");
        }
        var completionExpectations = scenarios
            .Select(scenario => scenario.Expected.Completion)
            .Where(expectation => expectation != null)
            .Select(expectation => expectation!)
            .ToArray();
        if (completionExpectations.Length > 0 &&
            options.CompletionProtocolVersion == null)
        {
            throw new ContractException(
                "completion scenarios require --completion-protocol-version <value>.");
        }
        if (options.CompletionProtocolVersion != null && completionExpectations.Any(
            expectation => expectation.ProtocolVersion !=
                options.CompletionProtocolVersion.Value))
        {
            throw new ContractException(
                "The configured completion protocol version does not match every " +
                "selected scenario.");
        }
        if (File.Exists(options.OutputPath))
        {
            throw new ContractException(
                $"The output result '{options.OutputPath}' already exists.");
        }
    }

    static string ResolveDatasetDirectory(
        RunOptions options,
        DatasetManifestDocument manifest)
    {
        var directory = options.DatasetRoot ?? Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(options.DatasetManifestPath!))!,
            manifest.Prepared.RelativePath);
        return Path.GetFullPath(directory);
    }

    static string? ValidateScenarioPrerequisites(
        ScenarioDefinition scenario,
        DatasetManifestDocument? dataset,
        TaggedFixtureDescriptor? fixture,
        string? datasetIssue)
    {
        if (scenario.DatasetId == null)
            return null;
        if (dataset == null)
            return $"Scenario '{scenario.ScenarioId}' requires dataset '{scenario.DatasetId}'.";
        if (dataset.DatasetId != scenario.DatasetId)
            return $"Scenario dataset '{scenario.DatasetId}' does not match '{dataset.DatasetId}'.";
        if (!dataset.Selection.Scales.Any(scale => scale.ScaleId == scenario.ScaleId))
            return $"Dataset scale '{scenario.ScaleId}' was not found.";
        if (fixture != null && fixture.ScaleId != scenario.ScaleId)
            return $"Fixture scale '{fixture.ScaleId}' does not match '{scenario.ScaleId}'.";
        return datasetIssue;
    }

    static void ValidateFixtureIdentity(
        RunOptions options,
        DatasetManifestDocument? dataset,
        TaggedFixtureDescriptor fixture)
    {
        if (dataset == null)
            throw new ContractException("A tagged fixture requires a dataset manifest.");
        var mismatches = new List<string>();
        if (fixture.DatasetId != dataset.DatasetId)
            mismatches.Add("dataset ID");
        if (fixture.DatasetVersion != dataset.DatasetVersion)
            mismatches.Add("dataset version");
        if (fixture.PreparedSha256 != dataset.Prepared.Sha256)
            mismatches.Add("prepared checksum");
        var scale = dataset.Selection.Scales.SingleOrDefault(
            candidate => candidate.ScaleId == fixture.ScaleId);
        if (scale == null)
            mismatches.Add("scale ID");
        else if (fixture.PageCount != scale.PageCount)
            mismatches.Add("scale page count");
        if (fixture.LogicalId != CreateFixtureLogicalId(dataset, fixture.ScaleId))
            mismatches.Add("logical ID");
        if (Path.GetFileName(options.DatasetArchivePath) != fixture.Archive.FileName)
            mismatches.Add("archive file name");
        if (mismatches.Count > 0)
        {
            throw new ContractException(
                $"Tagged fixture identity does not match the dataset input: " +
                $"{string.Join(", ", mismatches)}.");
        }
    }

    static string CreateFixtureLogicalId(
        DatasetManifestDocument dataset,
        string scaleId)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var value in new[]
        {
            TaggedFixtureDescriptor.CurrentFixtureVersion,
            dataset.DatasetId,
            dataset.DatasetVersion,
            dataset.Prepared.Sha256,
            scaleId
        })
        {
            hash.AppendData(Encoding.UTF8.GetBytes(value));
            hash.AppendData([0]);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    static RunFailure CreateFailure(
        ScenarioDefinition scenario,
        string code,
        string message)
    {
        return new RunFailure
        {
            Code = code,
            ScenarioId = scenario.ScenarioId,
            Message = message
        };
    }

    static string AppendIssue(string? current, string issue)
    {
        return current == null ? issue : $"{current} {issue}";
    }

    sealed record ValidatedExecution(
        ProcessExecutionResult Execution,
        IReadOnlyList<string> Validation,
        CompletionValidation? Completion);

    sealed record ScenarioExecution(
        ScenarioResult Result,
        IReadOnlyList<RunFailure> Failures)
    {
        internal static ScenarioExecution Invalid(
            ScenarioDefinition scenario,
            string code,
            string message)
        {
            var result = CreateScenarioResult(scenario);
            result.Validation = new ValidationOutcome
            {
                IsValid = false,
                Issues = [message]
            };
            return new ScenarioExecution(
                result,
                [CreateFailure(scenario, code, message)]);
        }

        internal static ScenarioExecution Skipped(
            ScenarioDefinition scenario,
            string reason)
        {
            var result = CreateScenarioResult(scenario);
            result.Status = "skipped";
            result.SkipReason = reason;
            result.Validation = new ValidationOutcome { IsValid = true };
            return new ScenarioExecution(result, []);
        }
    }
}
