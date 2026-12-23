using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.Statistics;
using MemoriaNote.Performance.Validation;

namespace MemoriaNote.Performance.Tests;

/// <summary>Verifies performance result semantic validation.</summary>
[TestFixture]
public sealed class ResultValidatorTests
{
    /// <summary>Verifies a complete result with raw samples and matching summary is valid.</summary>
    [Test]
    public void Validate_CompleteResult_IsValid()
    {
        var result = CreateValidResult();

        var issues = ResultValidator.Validate(result);

        Assert.That(issues, Is.Empty);
    }

    /// <summary>Verifies summary tampering is detected from retained raw samples.</summary>
    [Test]
    public void Validate_ModifiedSummary_IsRejected()
    {
        var result = CreateValidResult();
        result.ScenarioResults[0].Summary!.P95Nanoseconds++;

        var issues = ResultValidator.Validate(result);

        Assert.That(issues, Has.Some.Contains("does not match its raw samples"));
    }

    /// <summary>Verifies an intentional skip is valid only with a reason and no samples.</summary>
    [Test]
    public void Validate_SkippedScenario_RequiresReasonAndNoSamples()
    {
        var result = CreateValidResult();
        var scenario = result.ScenarioResults[0];
        scenario.Status = "skipped";
        scenario.SkipReason = "The artifact does not support this scenario.";
        scenario.Samples = [];
        scenario.Summary = null;

        Assert.That(ResultValidator.Validate(result), Is.Empty);

        scenario.SkipReason = null;
        Assert.That(
            ResultValidator.Validate(result),
            Has.Some.Contains("skipReason is required"));
    }

    /// <summary>Verifies results written before support levels were added remain valid.</summary>
    [Test]
    public void Validate_LegacyResultWithoutSupportLevel_IsValid()
    {
        var result = CreateValidResult();
        result.Target.ScenarioSupportLevel = null;

        var issues = ResultValidator.Validate(result);

        Assert.That(issues, Is.Empty);
    }

    /// <summary>Verifies skipped scenarios identify the artifact support level.</summary>
    [Test]
    public void Validate_SkippedScenarioWithoutSupportLevel_IsRejected()
    {
        var result = CreateValidResult();
        result.Target.ScenarioSupportLevel = null;
        var scenario = result.ScenarioResults[0];
        scenario.Status = "skipped";
        scenario.SkipReason = "The artifact does not support this scenario.";
        scenario.Samples = [];
        scenario.Summary = null;

        var issues = ResultValidator.Validate(result);

        Assert.That(
            issues,
            Has.Some.Contains("scenarioSupportLevel is required"));
    }

    /// <summary>Verifies result version 2 requires and accepts complete fixture identity.</summary>
    [Test]
    public void Validate_VersionTwoFixture_IsValid()
    {
        var result = CreateValidResult();
        result.SchemaVersion = PerformanceResultDocument.CurrentSchemaVersion;
        result.Dataset = new DatasetIdentity
        {
            DatasetId = "test-dataset",
            DatasetVersion = "1",
            SourceRevision = "revision",
            PreparedSha256 = new string('a', 64),
            Fixture = new TaggedFixtureIdentity
            {
                Kind = "tagged-cm2",
                Version = "tagged-cm2-v1",
                LogicalId = new string('b', 64),
                ScaleId = "pages-2",
                ArchiveSha256 = new string('c', 64),
                PageCount = 2,
                TaggedPageCount = 1,
                UntaggedPageCount = 1,
                DistinctTagCount = 1
            }
        };

        Assert.That(ResultValidator.Validate(result), Is.Empty);
    }

    /// <summary>Verifies fixture identity cannot be written into a legacy result.</summary>
    [Test]
    public void Validate_VersionOneFixture_IsRejected()
    {
        var result = CreateValidResult();
        result.Dataset = new DatasetIdentity
        {
            DatasetId = "test-dataset",
            DatasetVersion = "1",
            SourceRevision = "revision",
            PreparedSha256 = new string('a', 64),
            Fixture = new TaggedFixtureIdentity()
        };

        Assert.That(
            ResultValidator.Validate(result),
            Has.Some.Contains("must be absent from result version 1"));
    }

    /// <summary>Verifies provider completion identity and per-sample metrics are consistent.</summary>
    [Test]
    public void Validate_ProviderCompletionMetrics_AreValid()
    {
        var result = CreateValidResult();
        result.Target.CompletionProtocolVersion = 1;
        var scenario = result.ScenarioResults[0];
        scenario.Completion = new CompletionIdentity
        {
            Variant = "provider",
            ProtocolVersion = 1,
            SemanticInput = "mn ls <empty>",
            PrefixClass = "empty",
            CandidateKind = "page-name",
            ExpectedCandidateCount = 100
        };
        foreach (var sample in scenario.Samples)
        {
            sample.CandidateCount = 100;
            sample.EncodedResponseBytes = sample.StandardOutputBytes;
        }

        Assert.That(ResultValidator.Validate(result), Is.Empty);

        result.Target.CompletionProtocolVersion = 2;
        Assert.That(
            ResultValidator.Validate(result),
            Has.Some.Contains("does not match every completion result"));
    }

    internal static PerformanceResultDocument CreateValidResult()
    {
        var samples = Enumerable.Range(1, 20)
            .Select((duration, sequence) => new PerformanceSample
            {
                Sequence = sequence,
                ElapsedNanoseconds = duration,
                ExitCode = 0,
                Status = "valid",
                StandardOutputBytes = 3,
                StandardErrorBytes = 0,
                Validation = new ValidationOutcome { IsValid = true }
            })
            .ToList();
        return new PerformanceResultDocument
        {
            Run = new RunIdentity
            {
                RunId = "test-run",
                StartedAtUtc = DateTimeOffset.UtcNow,
                RunnerVersion = "1.0.0",
                RunnerCommit = "abcdef0",
                Status = "valid"
            },
            Target = new TargetIdentity
            {
                ArtifactId = "test-artifact",
                ProductVersion = "1.0.0",
                SourceCommit = "abcdef0",
                Rid = "test-x64",
                Configuration = "Release",
                DeploymentKind = "self-contained",
                ArtifactInputKind = "publish-directory",
                ScenarioSupportLevel = "test",
                ExecutableSha256 = new string('a', 64),
                ExecutableSizeBytes = 1
            },
            Environment = new EnvironmentIdentity
            {
                EnvironmentLabel = "test",
                OsDescription = "test OS",
                OsArchitecture = "X64",
                ProcessArchitecture = "X64",
                CpuModel = "test CPU",
                LogicalProcessorCount = 1,
                FileSystem = "testfs"
            },
            ScenarioResults =
            [
                new ScenarioResult
                {
                    ScenarioId = "test",
                    ScenarioVersion = "1",
                    CacheMode = "process-cold",
                    WarmupCount = 0,
                    MeasurementCount = 20,
                    TimeoutMilliseconds = 1000,
                    Status = "valid",
                    Samples = samples,
                    Summary = PercentileCalculator.Calculate(
                        samples.Select(sample => sample.ElapsedNanoseconds!.Value)),
                    Validation = new ValidationOutcome { IsValid = true }
                }
            ]
        };
    }
}
