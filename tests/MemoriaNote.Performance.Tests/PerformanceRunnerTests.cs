using System.Security.Cryptography;
using System.Text;
using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.IO;
using MemoriaNote.Performance.Runner;
using MemoriaNote.Performance.Validation;

namespace MemoriaNote.Performance.Tests;

/// <summary>Verifies a complete bounded runner workflow against a helper executable.</summary>
[TestFixture]
public sealed class PerformanceRunnerTests
{
    /// <summary>Verifies a successful run retains raw samples and a valid result file.</summary>
    [Test]
    public async Task RunAsync_ValidScenario_WritesRevalidatableResult()
    {
        using var temporary = new TemporaryDirectory();
        var manifestPath = await WriteManifestAsync(temporary.Path, "ok");
        var outputPath = System.IO.Path.Combine(temporary.Path, "result.json");

        var result = await new PerformanceRunner().RunAsync(
            Options(temporary.Path, manifestPath, outputPath));
        var reloaded = await ContractLoader.ReadResultAsync(outputPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Run.Status, Is.EqualTo("valid"));
            Assert.That(result.ScenarioResults.Single().Samples, Has.Count.EqualTo(20));
            Assert.That(result.ScenarioResults.Single().Summary, Is.Not.Null);
            Assert.That(ResultValidator.Validate(reloaded), Is.Empty);
            Assert.That(Directory.Exists(
                System.IO.Path.Combine(temporary.Path, $"MemoriaNote.Performance-{result.Run.RunId}")),
                Is.False);
        }
    }

    /// <summary>Verifies output mismatch invalidates the run without discarding the sample.</summary>
    [Test]
    public async Task RunAsync_OutputMismatch_WritesInvalidResultWithoutSummary()
    {
        using var temporary = new TemporaryDirectory();
        var manifestPath = await WriteManifestAsync(temporary.Path, "missing text");
        var outputPath = System.IO.Path.Combine(temporary.Path, "invalid-result.json");

        var result = await new PerformanceRunner().RunAsync(
            Options(temporary.Path, manifestPath, outputPath));
        var scenario = result.ScenarioResults.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Run.Status, Is.EqualTo("invalid"));
            Assert.That(scenario.Samples, Has.Count.EqualTo(1));
            Assert.That(scenario.Summary, Is.Null);
            Assert.That(result.Failures, Has.Count.EqualTo(1));
            Assert.That(File.Exists(outputPath), Is.True);
        }
    }

    /// <summary>Verifies stdout line count is checked for every measured sample.</summary>
    [Test]
    public async Task RunAsync_OutputLineCountMismatch_WritesInvalidResult()
    {
        using var temporary = new TemporaryDirectory();
        var manifestPath = await WriteManifestAsync(temporary.Path, "ok");
        var manifest = await ContractLoader.ReadScenarioManifestAsync(manifestPath);
        manifest.Scenarios[0].Expected.StandardOutputLineCount = 2;
        File.Delete(manifestPath);
        await ContractJson.WriteAsync(manifestPath, manifest);
        var outputPath = System.IO.Path.Combine(temporary.Path, "line-count-result.json");

        var result = await new PerformanceRunner().RunAsync(
            Options(temporary.Path, manifestPath, outputPath));

        Assert.That(
            result.ScenarioResults.Single().Validation.Issues,
            Has.Some.Contains("Expected 2 stdout lines, actual 1"));
    }

    /// <summary>Verifies post-process file state is checked outside the measured child process.</summary>
    [Test]
    public async Task RunAsync_StatefulScenario_ValidatesExpectedFile()
    {
        using var temporary = new TemporaryDirectory();
        var manifestPath = System.IO.Path.Combine(temporary.Path, "stateful.json");
        var outputPath = System.IO.Path.Combine(temporary.Path, "stateful-result.json");
        var manifest = CreateManifest(string.Empty);
        manifest.Scenarios[0].Command.Arguments =
            ["write-file", "{workspace}/created.txt", "state"];
        manifest.Scenarios[0].Expected.StandardOutputContains = [];
        manifest.Scenarios[0].Expected.StandardOutputEmpty = true;
        manifest.Scenarios[0].Expected.FileSystemEntries =
        [
            new ExpectedFileSystemEntry
            {
                Path = "{workspace}/created.txt",
                Kind = "file",
                Exists = true,
                SizeBytes = 5
            }
        ];
        await ContractJson.WriteAsync(manifestPath, manifest);

        var result = await new PerformanceRunner().RunAsync(
            Options(temporary.Path, manifestPath, outputPath));

        Assert.That(result.Run.Status, Is.EqualTo("valid"));
    }

    /// <summary>Verifies a prepared dataset mismatch invalidates the result before measurement.</summary>
    [Test]
    public async Task RunAsync_DatasetChecksumMismatch_WritesPrerequisiteFailure()
    {
        using var temporary = new TemporaryDirectory();
        var preparedDirectory = System.IO.Path.Combine(temporary.Path, "prepared");
        Directory.CreateDirectory(preparedDirectory);
        await File.WriteAllTextAsync(
            System.IO.Path.Combine(preparedDirectory, "pages.ndjson"),
            "x");
        await File.WriteAllTextAsync(
            System.IO.Path.Combine(temporary.Path, "LICENSE.md"),
            "test license");
        var datasetPath = System.IO.Path.Combine(temporary.Path, "dataset.json");
        await ContractJson.WriteAsync(
            datasetPath,
            new DatasetManifestDocument
            {
                SchemaVersion = "1",
                DatasetId = "test-dataset",
                DatasetVersion = "1",
                Languages = ["en"],
                Source = new DatasetSource
                {
                    Name = "test",
                    Url = "https://example.invalid/dataset",
                    Revision = "1"
                },
                Licenses =
                [
                    new DatasetLicense
                    {
                        Expression = "MIT",
                        AppliesTo = "prepared/**/*",
                        LicenseFile = "LICENSE.md",
                        Attribution = "test"
                    }
                ],
                Selection = new DatasetSelection
                {
                    Description = "test scale",
                    Scales = [new DatasetScale { ScaleId = "tiny", PageCount = 1 }]
                },
                Transform = new DatasetTransform { Name = "test", Version = "1" },
                Prepared = new PreparedDataset
                {
                    RelativePath = "prepared",
                    Sha256 = new string('a', 64),
                    PageCount = 1,
                    TotalBytes = 1
                }
            });
        var scenarioPath = System.IO.Path.Combine(temporary.Path, "dataset-scenario.json");
        var manifest = CreateManifest("ok");
        manifest.Scenarios[0].DatasetId = "test-dataset";
        manifest.Scenarios[0].ScaleId = "tiny";
        await ContractJson.WriteAsync(scenarioPath, manifest);
        var outputPath = System.IO.Path.Combine(temporary.Path, "dataset-result.json");
        var options = Options(temporary.Path, scenarioPath, outputPath);
        options = options with { DatasetManifestPath = datasetPath };

        var result = await new PerformanceRunner().RunAsync(options);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Run.Status, Is.EqualTo("invalid"));
            Assert.That(result.ScenarioResults.Single().Samples, Is.Empty);
            Assert.That(result.Failures.Single().Code, Is.EqualTo("prerequisite"));
            Assert.That(result.Failures.Single().Message, Does.Contain("checksum mismatch"));
        }
    }

    /// <summary>Verifies an unavailable scenario is recorded without starting its command.</summary>
    [Test]
    public async Task RunAsync_UnavailableScenario_RecordsSkipBeforeProcessStart()
    {
        using var temporary = new TemporaryDirectory();
        var manifestPath = await WriteManifestAsync(temporary.Path, "ok");
        var manifest = await ContractLoader.ReadScenarioManifestAsync(manifestPath);
        manifest.Scenarios[0].Command.Arguments = ["unsupported-command"];
        File.Delete(manifestPath);
        await ContractJson.WriteAsync(manifestPath, manifest);
        var outputPath = System.IO.Path.Combine(temporary.Path, "skipped-result.json");
        var options = Options(temporary.Path, manifestPath, outputPath) with
        {
            ScenarioSupportLevel = "legacy"
        };

        var result = await new PerformanceRunner().RunAsync(options);
        var scenario = result.ScenarioResults.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Run.Status, Is.EqualTo("valid"));
            Assert.That(scenario.Status, Is.EqualTo("skipped"));
            Assert.That(scenario.SkipReason, Does.Contain("legacy"));
            Assert.That(scenario.Samples, Is.Empty);
            Assert.That(scenario.Summary, Is.Null);
            Assert.That(result.Failures, Is.Empty);
            Assert.That(ResultValidator.Validate(result), Is.Empty);
        }
    }

    /// <summary>Verifies a tagged archive is checked, expanded, and recorded as result v2.</summary>
    [Test]
    public async Task RunAsync_TaggedFixture_WritesVersionTwoIdentity()
    {
        using var temporary = new TemporaryDirectory();
        var inputs = await WriteTaggedFixtureInputsAsync(temporary.Path);
        var manifest = CreateManifest(inputs.ArchivePath);
        manifest.Scenarios[0].DatasetId = "test-dataset";
        manifest.Scenarios[0].ScaleId = "tiny";
        manifest.Scenarios[0].Comparison = new ScenarioComparisonDefinition
        {
            ConditionId = "helper-success",
            Variant = "human",
            ExpectedLogicalItemCount = 1
        };
        manifest.Scenarios[0].Command.Arguments = ["success", "{datasetArchive}"];
        var scenarioPath = System.IO.Path.Combine(temporary.Path, "tagged-scenario.json");
        await ContractJson.WriteAsync(scenarioPath, manifest);
        var outputPath = System.IO.Path.Combine(temporary.Path, "tagged-result.json");
        var options = Options(temporary.Path, scenarioPath, outputPath) with
        {
            DatasetManifestPath = inputs.DatasetManifestPath,
            DatasetRoot = inputs.PreparedDirectory,
            DatasetArchivePath = inputs.ArchivePath,
            FixtureDescriptorPath = inputs.DescriptorPath
        };

        var result = await new PerformanceRunner().RunAsync(options);
        var reloaded = await ContractLoader.ReadResultAsync(outputPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.SchemaVersion, Is.EqualTo("2"));
            Assert.That(result.Run.Status, Is.EqualTo("valid"));
            Assert.That(result.Dataset!.Fixture!.Kind, Is.EqualTo("tagged-cm2"));
            Assert.That(result.Dataset.Fixture.LogicalId, Is.EqualTo(inputs.LogicalId));
            Assert.That(ResultValidator.Validate(reloaded), Is.Empty);
        }
    }

    /// <summary>Verifies modified tagged archive bytes are rejected before measurement.</summary>
    [Test]
    public async Task RunAsync_TaggedFixtureChecksumMismatch_IsRejected()
    {
        using var temporary = new TemporaryDirectory();
        var inputs = await WriteTaggedFixtureInputsAsync(temporary.Path);
        await File.AppendAllTextAsync(inputs.ArchivePath, "modified");
        var manifestPath = await WriteManifestAsync(temporary.Path, "ok");
        var outputPath = System.IO.Path.Combine(temporary.Path, "result.json");
        var options = Options(temporary.Path, manifestPath, outputPath) with
        {
            DatasetManifestPath = inputs.DatasetManifestPath,
            DatasetRoot = inputs.PreparedDirectory,
            DatasetArchivePath = inputs.ArchivePath,
            FixtureDescriptorPath = inputs.DescriptorPath
        };

        var exception = await Assert.ThrowsAsync<ContractException>(
            async () => await new PerformanceRunner().RunAsync(options));

        Assert.That(exception!.Message, Does.Contain("archive checksum mismatch"));
    }

    /// <summary>Verifies descriptor dataset identity must match the prepared input.</summary>
    [Test]
    public async Task RunAsync_TaggedFixtureDatasetMismatch_IsRejected()
    {
        using var temporary = new TemporaryDirectory();
        var inputs = await WriteTaggedFixtureInputsAsync(temporary.Path);
        var descriptor = await ContractLoader.ReadTaggedFixtureDescriptorAsync(
            inputs.DescriptorPath);
        descriptor.DatasetId = "other-dataset";
        File.Delete(inputs.DescriptorPath);
        await ContractJson.WriteAsync(inputs.DescriptorPath, descriptor);
        var manifestPath = await WriteManifestAsync(temporary.Path, "ok");
        var outputPath = System.IO.Path.Combine(temporary.Path, "result.json");
        var options = Options(temporary.Path, manifestPath, outputPath) with
        {
            DatasetManifestPath = inputs.DatasetManifestPath,
            DatasetRoot = inputs.PreparedDirectory,
            DatasetArchivePath = inputs.ArchivePath,
            FixtureDescriptorPath = inputs.DescriptorPath
        };

        var exception = await Assert.ThrowsAsync<ContractException>(
            async () => await new PerformanceRunner().RunAsync(options));

        Assert.That(exception!.Message, Does.Contain("dataset ID"));
    }

    static RunOptions Options(
        string temporaryRoot,
        string manifestPath,
        string outputPath)
    {
        return new RunOptions
        {
            ScenarioManifestPath = manifestPath,
            ExecutablePath = TestPaths.TestTargetExecutable,
            ArtifactId = "test-target",
            ProductVersion = "1.0.0",
            SourceCommit = "test-commit",
            Rid = "test-x64",
            DeploymentKind = "self-contained",
            ArtifactInputKind = "publish-directory",
            ScenarioSupportLevel = "test",
            EnvironmentLabel = "test-environment",
            OutputPath = outputPath,
            TemporaryRoot = temporaryRoot
        };
    }

    static async Task<string> WriteManifestAsync(string directory, string expectedText)
    {
        var path = System.IO.Path.Combine(directory, "scenario.json");
        var manifest = CreateManifest(expectedText);
        await ContractJson.WriteAsync(path, manifest);
        return path;
    }

    static ScenarioManifestDocument CreateManifest(string expectedText)
    {
        return new ScenarioManifestDocument
        {
            SchemaVersion = "1",
            Scenarios =
            [
                new ScenarioDefinition
                {
                    ScenarioId = "helper-success",
                    ScenarioVersion = "1",
                    Description = "Runs the bounded helper process.",
                    Availability = ["test"],
                    ArtifactInputKind = "publish-directory",
                    CacheMode = "process-cold",
                    Command = new ProcessCommandDefinition
                    {
                        Arguments = ["success", "ok"]
                    },
                    Expected = new ExpectedProcessResult
                    {
                        ExitCode = 0,
                        StandardOutputContains = [expectedText],
                        StandardErrorEmpty = true
                    },
                    WarmupCount = 0,
                    MeasurementCount = 20,
                    TimeoutMilliseconds = 10000,
                    ResetPolicy = "per-trial"
                }
            ]
        };
    }

    static async Task<TaggedInputs> WriteTaggedFixtureInputsAsync(string directory)
    {
        var preparedDirectory = System.IO.Path.Combine(directory, "prepared");
        Directory.CreateDirectory(preparedDirectory);
        await File.WriteAllTextAsync(
            System.IO.Path.Combine(preparedDirectory, "page.txt"),
            "body");
        var preparedSha256 = await ContentHasher.HashDirectoryAsync(preparedDirectory);
        var licensePath = System.IO.Path.Combine(directory, "LICENSE.md");
        await File.WriteAllTextAsync(licensePath, "license");
        var datasetPath = System.IO.Path.Combine(directory, "dataset.json");
        await ContractJson.WriteAsync(
            datasetPath,
            new DatasetManifestDocument
            {
                SchemaVersion = "1",
                DatasetId = "test-dataset",
                DatasetVersion = "1",
                Languages = ["en"],
                Source = new DatasetSource
                {
                    Name = "test",
                    Url = "https://example.invalid/dataset",
                    Revision = "revision"
                },
                Licenses =
                [
                    new DatasetLicense
                    {
                        Expression = "MIT",
                        AppliesTo = "prepared/**/*",
                        LicenseFile = "LICENSE.md",
                        Attribution = "test"
                    }
                ],
                Selection = new DatasetSelection
                {
                    Description = "tiny",
                    Scales = [new DatasetScale { ScaleId = "tiny", PageCount = 1 }]
                },
                Transform = new DatasetTransform { Name = "test", Version = "1" },
                Prepared = new PreparedDataset
                {
                    RelativePath = "prepared",
                    Sha256 = preparedSha256,
                    PageCount = 1,
                    TotalBytes = 4
                }
            });
        var archivePath = System.IO.Path.Combine(directory, "fixture.cm2.zip");
        await File.WriteAllBytesAsync(archivePath, "archive"u8.ToArray());
        var descriptorPath = System.IO.Path.Combine(directory, "fixture.json");
        var logicalId = CreateFixtureLogicalId(preparedSha256);
        await ContractJson.WriteAsync(
            descriptorPath,
            new TaggedFixtureDescriptor
            {
                SchemaVersion = "1",
                FixtureVersion = "tagged-cm2-v1",
                LogicalId = logicalId,
                DatasetId = "test-dataset",
                DatasetVersion = "1",
                PreparedSha256 = preparedSha256,
                ScaleId = "tiny",
                PageCount = 1,
                TaggedPageCount = 1,
                UntaggedPageCount = 0,
                DistinctTagCount = 1,
                Archive = new TaggedFixtureArchive
                {
                    FileName = "fixture.cm2.zip",
                    Sha256 = await ContentHasher.HashFileAsync(archivePath)
                }
            });
        return new TaggedInputs(
            datasetPath,
            preparedDirectory,
            archivePath,
            descriptorPath,
            logicalId);
    }

    static string CreateFixtureLogicalId(string preparedSha256)
    {
        var framed = string.Join(
            '\0',
            "tagged-cm2-v1",
            "test-dataset",
            "1",
            preparedSha256,
            "tiny") + '\0';
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(framed)))
            .ToLowerInvariant();
    }

    sealed record TaggedInputs(
        string DatasetManifestPath,
        string PreparedDirectory,
        string ArchivePath,
        string DescriptorPath,
        string LogicalId);
}
