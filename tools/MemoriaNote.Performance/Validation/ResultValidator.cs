using System.Text.RegularExpressions;
using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.Statistics;

namespace MemoriaNote.Performance.Validation;

internal static partial class ResultValidator
{
    static readonly HashSet<string> CompletionCandidateKinds =
    [
        "notebook",
        "page-name",
        "page-name-pattern",
        "page-id",
        "tag-label",
        "tag-pattern"
    ];

    internal static IReadOnlyList<string> Validate(PerformanceResultDocument result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var issues = new List<string>();
        if (result.SchemaVersion is not (
            PerformanceResultDocument.LegacySchemaVersion or
            PerformanceResultDocument.CurrentSchemaVersion))
        {
            issues.Add("schemaVersion must be '1' or '2'.");
        }
        RequireText(result.Run.RunId, "run.runId", issues);
        RequireText(result.Run.RunnerVersion, "run.runnerVersion", issues);
        RequireText(result.Run.RunnerCommit, "run.runnerCommit", issues);
        RequireRunStatus(result.Run.Status, "run.status", issues);
        RequireText(result.Target.ArtifactId, "target.artifactId", issues);
        RequireText(result.Target.ProductVersion, "target.productVersion", issues);
        RequireText(result.Target.SourceCommit, "target.sourceCommit", issues);
        RequireText(result.Target.Rid, "target.rid", issues);
        RequireText(result.Target.Configuration, "target.configuration", issues);
        if (result.Target.DeploymentKind is not ("self-contained" or "native-aot"))
            issues.Add("target.deploymentKind is not supported.");
        if (result.Target.ArtifactInputKind is not ("publish-directory" or "extracted-archive"))
            issues.Add("target.artifactInputKind is not supported.");
        if (result.Target.ScenarioSupportLevel != null)
        {
            RequireText(
                result.Target.ScenarioSupportLevel,
                "target.scenarioSupportLevel",
                issues);
        }
        else if (result.ScenarioResults.Any(scenario => scenario.Status == "skipped"))
        {
            issues.Add(
                "target.scenarioSupportLevel is required when a scenario is skipped.");
        }
        ValidateSha256(result.Target.ExecutableSha256, "target.executableSha256", issues);
        if (result.Target.ExecutableSizeBytes <= 0)
            issues.Add("target.executableSizeBytes must be positive.");
        if (result.Target.ArchiveSha256 != null)
            ValidateSha256(result.Target.ArchiveSha256, "target.archiveSha256", issues);
        if (result.Target.CompletionProtocolVersion <= 0)
            issues.Add("target.completionProtocolVersion must be positive when present.");
        if (result.Target.CompletionScriptSha256 != null)
        {
            ValidateSha256(
                result.Target.CompletionScriptSha256,
                "target.completionScriptSha256",
                issues);
        }
        if (result.Target.ZshVersion != null)
            RequireText(result.Target.ZshVersion, "target.zshVersion", issues);
        if (result.Target.ZshExecutableSha256 != null)
        {
            ValidateSha256(
                result.Target.ZshExecutableSha256,
                "target.zshExecutableSha256",
                issues);
        }

        if (result.Dataset != null)
        {
            RequireText(result.Dataset.DatasetId, "dataset.datasetId", issues);
            RequireText(result.Dataset.DatasetVersion, "dataset.datasetVersion", issues);
            RequireText(result.Dataset.SourceRevision, "dataset.sourceRevision", issues);
            ValidateSha256(result.Dataset.PreparedSha256, "dataset.preparedSha256", issues);
            ValidateFixture(result.Dataset.Fixture, "dataset.fixture", issues);
        }
        if (result.SchemaVersion == PerformanceResultDocument.LegacySchemaVersion &&
            result.Dataset?.Fixture != null)
        {
            issues.Add("dataset.fixture must be absent from result version 1.");
        }
        if (result.SchemaVersion == PerformanceResultDocument.CurrentSchemaVersion &&
            result.Dataset?.Fixture == null)
        {
            issues.Add("dataset.fixture is required for result version 2.");
        }

        RequireText(result.Environment.EnvironmentLabel, "environment.environmentLabel", issues);
        RequireText(result.Environment.OsDescription, "environment.osDescription", issues);
        RequireText(result.Environment.OsArchitecture, "environment.osArchitecture", issues);
        RequireText(result.Environment.ProcessArchitecture, "environment.processArchitecture", issues);
        RequireText(result.Environment.CpuModel, "environment.cpuModel", issues);
        RequireText(result.Environment.FileSystem, "environment.fileSystem", issues);
        if (result.Environment.LogicalProcessorCount <= 0)
            issues.Add("environment.logicalProcessorCount must be positive.");

        if (result.ScenarioResults.Count == 0)
            issues.Add("scenarioResults must contain at least one result.");
        var scenarioIds = new HashSet<string>(StringComparer.Ordinal);
        var comparisons = new HashSet<string>(StringComparer.Ordinal);
        foreach (var scenario in result.ScenarioResults)
        {
            var prefix = $"scenarioResults['{scenario.ScenarioId}']";
            RequireText(scenario.ScenarioId, $"{prefix}.scenarioId", issues);
            RequireText(scenario.ScenarioVersion, $"{prefix}.scenarioVersion", issues);
            if (!scenarioIds.Add(scenario.ScenarioId))
                issues.Add($"{prefix}.scenarioId is duplicated.");
            RequireText(scenario.CacheMode, $"{prefix}.cacheMode", issues);
            if (scenario.Comparison != null)
            {
                RequireText(
                    scenario.Comparison.ConditionId,
                    $"{prefix}.comparison.conditionId",
                    issues);
                RequireText(
                    scenario.Comparison.Variant,
                    $"{prefix}.comparison.variant",
                    issues);
                if (scenario.Comparison.ExpectedLogicalItemCount < 0)
                {
                    issues.Add(
                        $"{prefix}.comparison.expectedLogicalItemCount " +
                        "cannot be negative.");
                }
                var comparisonKey =
                    $"{scenario.Comparison.ConditionId}\0{scenario.Comparison.Variant}";
                if (!comparisons.Add(comparisonKey))
                {
                    issues.Add(
                        $"{prefix}.comparison condition and variant are duplicated.");
                }
            }
            if (scenario.Completion != null)
            {
                if (scenario.Completion.Variant is not ("provider" or "zsh"))
                    issues.Add($"{prefix}.completion.variant is not supported.");
                if (scenario.Completion.ProtocolVersion <= 0)
                    issues.Add($"{prefix}.completion.protocolVersion must be positive.");
                RequireText(
                    scenario.Completion.SemanticInput,
                    $"{prefix}.completion.semanticInput",
                    issues);
                RequireText(
                    scenario.Completion.PrefixClass,
                    $"{prefix}.completion.prefixClass",
                    issues);
                if (scenario.Completion.ExpectedCandidateCount is < 0 or > 100)
                {
                    issues.Add(
                        $"{prefix}.completion.expectedCandidateCount must be " +
                        "between 0 and 100.");
                }
                if (scenario.Completion.ExpectedCandidateCount > 0)
                {
                    RequireText(
                        scenario.Completion.CandidateKind!,
                        $"{prefix}.completion.candidateKind",
                        issues);
                }
                if (scenario.Completion.CandidateKind != null &&
                    !CompletionCandidateKinds.Contains(scenario.Completion.CandidateKind))
                {
                    issues.Add($"{prefix}.completion.candidateKind is not supported.");
                }
            }
            RequireStatus(scenario.Status, $"{prefix}.status", issues);
            if (scenario.WarmupCount < 0)
                issues.Add($"{prefix}.warmupCount cannot be negative.");
            if (scenario.MeasurementCount < 20)
                issues.Add($"{prefix}.measurementCount must be at least 20 for p95.");
            if (scenario.TimeoutMilliseconds <= 0)
                issues.Add($"{prefix}.timeoutMilliseconds must be positive.");
            ValidateOutcome(scenario.Validation, $"{prefix}.validation", issues);
            ValidateSamples(scenario, prefix, issues);
        }

        var hasInvalidScenario = result.ScenarioResults.Any(
            scenario => scenario.Status == "invalid");
        var completionResults = result.ScenarioResults
            .Where(scenario => scenario.Completion != null)
            .ToArray();
        if (completionResults.Length > 0 &&
            result.Target.CompletionProtocolVersion == null)
        {
            issues.Add(
                "target.completionProtocolVersion is required for completion results.");
        }
        if (result.Target.CompletionProtocolVersion != null && completionResults.Any(
            scenario => scenario.Completion!.ProtocolVersion !=
                result.Target.CompletionProtocolVersion.Value))
        {
            issues.Add(
                "target.completionProtocolVersion does not match every completion result.");
        }
        if (completionResults.Any(scenario => scenario.Completion!.Variant == "zsh"))
        {
            if (result.Target.CompletionScriptSha256 == null ||
                result.Target.ZshVersion == null ||
                result.Target.ZshExecutableSha256 == null)
            {
                issues.Add(
                    "zsh completion results require script and zsh target identities.");
            }
        }
        if ((result.Run.Status == "invalid") != hasInvalidScenario)
        {
            issues.Add(
                "run.status must be invalid exactly when a scenario result is invalid.");
        }
        if (hasInvalidScenario && result.Failures.Count == 0)
            issues.Add("An invalid run must contain at least one failure.");
        if (!hasInvalidScenario && result.Failures.Count != 0)
            issues.Add("A valid run cannot contain failures.");
        foreach (var failure in result.Failures)
        {
            RequireText(failure.Code, "failures[].code", issues);
            RequireText(failure.Message, "failures[].message", issues);
        }

        return issues;
    }

    static void ValidateFixture(
        TaggedFixtureIdentity? fixture,
        string path,
        List<string> issues)
    {
        if (fixture == null)
            return;
        if (fixture.Kind != TaggedFixtureDescriptor.FixtureKind)
            issues.Add($"{path}.kind must be 'tagged-cm2'.");
        if (fixture.Version != TaggedFixtureDescriptor.CurrentFixtureVersion)
            issues.Add($"{path}.version must be 'tagged-cm2-v1'.");
        ValidateSha256(fixture.LogicalId, $"{path}.logicalId", issues);
        RequireText(fixture.ScaleId, $"{path}.scaleId", issues);
        ValidateSha256(fixture.ArchiveSha256, $"{path}.archiveSha256", issues);
        if (fixture.PageCount <= 0)
            issues.Add($"{path}.pageCount must be positive.");
        if (fixture.TaggedPageCount < 0 || fixture.UntaggedPageCount < 0)
            issues.Add($"{path} tagged and untagged page counts cannot be negative.");
        if (fixture.TaggedPageCount + fixture.UntaggedPageCount != fixture.PageCount)
            issues.Add($"{path} tagged and untagged page counts must equal pageCount.");
        if (fixture.DistinctTagCount < 0)
            issues.Add($"{path}.distinctTagCount cannot be negative.");
    }

    static void ValidateSamples(
        ScenarioResult scenario,
        string prefix,
        List<string> issues)
    {
        var sequences = new HashSet<int>();
        for (var index = 0; index < scenario.Samples.Count; index++)
        {
            var sample = scenario.Samples[index];
            var samplePath = $"{prefix}.samples[{index}]";
            if (!sequences.Add(sample.Sequence))
                issues.Add($"{samplePath}.sequence is duplicated.");
            if (sample.Sequence != index)
                issues.Add($"{samplePath}.sequence must equal its zero-based position.");
            if (sample.ElapsedNanoseconds < 0)
                issues.Add($"{samplePath}.elapsedNanoseconds cannot be negative.");
            if (sample.StandardOutputBytes < 0 || sample.StandardErrorBytes < 0)
                issues.Add($"{samplePath} stream byte counts cannot be negative.");
            if (sample.CandidateCount is < 0 or > 100)
                issues.Add($"{samplePath}.candidateCount must be between 0 and 100.");
            if (sample.EncodedResponseBytes is < 0 or > 262144)
            {
                issues.Add(
                    $"{samplePath}.encodedResponseBytes must be between 0 and 262144.");
            }
            if (sample.Status is not (
                "valid" or "timeout" or "cancelled" or "start-failure" or "invalid"))
            {
                issues.Add($"{samplePath}.status is not supported.");
            }
            ValidateOutcome(sample.Validation, $"{samplePath}.validation", issues);
            if ((sample.Status == "valid") != sample.Validation.IsValid)
            {
                issues.Add(
                    $"{samplePath}.status and validation.isValid must agree.");
            }
        }

        if (scenario.Status == "valid")
        {
            if (scenario.SkipReason != null)
                issues.Add($"{prefix}.skipReason must be absent for a valid scenario.");
            if (scenario.Samples.Count != scenario.MeasurementCount)
                issues.Add($"{prefix} does not contain the declared measurement count.");
            if (scenario.Samples.Any(sample => sample.Status != "valid"))
                issues.Add($"{prefix} contains an invalid sample but is marked valid.");
            if (scenario.Completion != null && scenario.Samples.Any(sample =>
                sample.CandidateCount != scenario.Completion.ExpectedCandidateCount))
            {
                issues.Add($"{prefix} contains a mismatched completion candidate count.");
            }
            if (scenario.Completion?.Variant == "provider" && scenario.Samples.Any(
                sample => sample.EncodedResponseBytes != sample.StandardOutputBytes))
            {
                issues.Add(
                    $"{prefix} provider encoded response bytes must match stdout bytes.");
            }
            if (scenario.Completion?.Variant == "zsh" && scenario.Samples.Any(
                sample => sample.EncodedResponseBytes != null))
            {
                issues.Add(
                    $"{prefix} zsh samples cannot report provider response bytes.");
            }
            if (scenario.Summary == null)
            {
                issues.Add($"{prefix}.summary is required for a valid scenario.");
            }
            else
            {
                ValidateSummary(scenario, prefix, issues);
            }
        }
        else if (scenario.Status == "skipped")
        {
            if (string.IsNullOrWhiteSpace(scenario.SkipReason))
                issues.Add($"{prefix}.skipReason is required for a skipped scenario.");
            if (scenario.Samples.Count != 0)
                issues.Add($"{prefix} cannot contain samples when skipped.");
            if (scenario.Summary != null)
                issues.Add($"{prefix}.summary must be absent for a skipped scenario.");
            if (!scenario.Validation.IsValid)
                issues.Add($"{prefix}.validation must be valid for a skipped scenario.");
        }
        else if (scenario.Summary != null)
        {
            issues.Add($"{prefix}.summary must be absent for an invalid scenario.");
        }
        if (scenario.Status == "invalid" && scenario.SkipReason != null)
            issues.Add($"{prefix}.skipReason must be absent for an invalid scenario.");
    }

    static void ValidateSummary(
        ScenarioResult scenario,
        string prefix,
        List<string> issues)
    {
        var durations = scenario.Samples
            .Select(sample => sample.ElapsedNanoseconds)
            .Where(duration => duration.HasValue)
            .Select(duration => duration!.Value)
            .ToArray();
        if (durations.Length != scenario.Samples.Count)
        {
            issues.Add($"{prefix} has a valid sample without elapsedNanoseconds.");
            return;
        }

        var expected = PercentileCalculator.Calculate(durations);
        var actual = scenario.Summary!;
        if (actual.SampleCount != expected.SampleCount ||
            actual.PercentileMethod != expected.PercentileMethod ||
            actual.P50Nanoseconds != expected.P50Nanoseconds ||
            actual.P95Nanoseconds != expected.P95Nanoseconds ||
            actual.MinNanoseconds != expected.MinNanoseconds ||
            actual.MaxNanoseconds != expected.MaxNanoseconds ||
            actual.ArithmeticMeanNanoseconds != expected.ArithmeticMeanNanoseconds)
        {
            issues.Add($"{prefix}.summary does not match its raw samples.");
        }
    }

    static void ValidateOutcome(
        ValidationOutcome outcome,
        string path,
        List<string> issues)
    {
        if (outcome.IsValid && outcome.Issues.Count != 0)
            issues.Add($"{path} cannot contain issues when it is valid.");
        if (!outcome.IsValid && outcome.Issues.Count == 0)
            issues.Add($"{path} must contain an issue when it is invalid.");
        if (outcome.Issues.Any(string.IsNullOrWhiteSpace))
            issues.Add($"{path}.issues cannot contain empty values.");
    }

    static void RequireStatus(string value, string path, List<string> issues)
    {
        if (value is not ("valid" or "invalid" or "skipped"))
            issues.Add($"{path} must be 'valid', 'invalid', or 'skipped'.");
    }

    static void RequireRunStatus(string value, string path, List<string> issues)
    {
        if (value is not ("valid" or "invalid"))
            issues.Add($"{path} must be 'valid' or 'invalid'.");
    }

    static void RequireText(string value, string path, List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(value))
            issues.Add($"{path} is required.");
    }

    static void ValidateSha256(string value, string path, List<string> issues)
    {
        if (!Sha256Pattern().IsMatch(value))
            issues.Add($"{path} must be a lowercase SHA-256 value.");
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();
}
