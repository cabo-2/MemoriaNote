using System.Text;
using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.IO;
using MemoriaNote.Performance.Validation;

namespace MemoriaNote.Performance.Tests;

/// <summary>Verifies versioned performance manifests and their prepared fixture.</summary>
[TestFixture]
public sealed class ContractValidationTests
{
    /// <summary>Verifies the checked-in scenario manifest satisfies both validation layers.</summary>
    [Test]
    public async Task ScenarioManifest_CheckedInContract_IsValid()
    {
        var directory = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "scenarios");

        var manifests = new List<ScenarioManifestDocument>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            manifests.Add(await ContractLoader.ReadScenarioManifestAsync(path));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifests, Has.Count.EqualTo(8));
            Assert.That(manifests, Has.All.Property("SchemaVersion").EqualTo("1"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Select(scenario => scenario.ScenarioId),
                Does.Contain("status-ready.publish-directory"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Select(scenario => scenario.ScenarioId),
                Does.Contain("ls-pages-10000.dotnet-docs-en.extracted-archive"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Select(scenario => scenario.ScenarioId),
                Does.Contain(
                    "ls-pages-10000.mdn-translated-content-ja.extracted-archive"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Select(scenario => scenario.ScenarioId),
                Does.Contain("ls-glob.synthetic-small.extracted-archive"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Select(scenario => scenario.ScenarioId),
                Does.Contain(
                    "find-body-no-match-pages-10000.dotnet-docs-en.extracted-archive"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios),
                Has.All.Property("MeasurementCount").GreaterThanOrEqualTo(20));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Count(scenario => scenario.ScenarioId.Contains(
                        ".tagged.", StringComparison.Ordinal)),
                Is.EqualTo(40));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Where(scenario => scenario.ScenarioId.Contains(
                        ".tagged.", StringComparison.Ordinal)),
                Has.All.Property("ResetPolicy").EqualTo("reuse-state"));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Count(scenario => scenario.Groups.Contains("api-single")),
                Is.EqualTo(25));
            Assert.That(
                manifests.SelectMany(manifest => manifest.Scenarios)
                    .Count(scenario => scenario.Groups.Contains("api-stream")),
                Is.EqualTo(22));
        }
    }

    /// <summary>Verifies the Phase 17 completion checkpoint matrix is fixed at 32 scenarios.</summary>
    [Test]
    public async Task ScenarioManifest_Phase17CompletionMatrix_IsComplete()
    {
        var directory = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "scenarios");
        var names = new[]
        {
            "completion-scenario-manifest-v1.extracted-archive.json",
            "completion-scenario-manifest-v1.dotnet-docs-en-pages-10000.extracted-archive.json",
            "completion-scenario-manifest-v1.mdn-translated-content-ja-pages-10000.extracted-archive.json"
        };
        var manifests = new List<ScenarioManifestDocument>();
        foreach (var name in names)
        {
            manifests.Add(await ContractLoader.ReadScenarioManifestAsync(
                System.IO.Path.Combine(directory, name)));
        }
        var scenarios = manifests.SelectMany(manifest => manifest.Scenarios).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifests[0].Scenarios, Has.Count.EqualTo(4));
            Assert.That(manifests[1].Scenarios, Has.Count.EqualTo(16));
            Assert.That(manifests[2].Scenarios, Has.Count.EqualTo(12));
            Assert.That(scenarios, Has.Length.EqualTo(32));
            Assert.That(
                scenarios,
                Has.All.Property("Expected").Property("Completion").Not.Null);
            Assert.That(
                scenarios.Count(scenario =>
                    scenario.Expected.Completion?.Variant == "zsh"),
                Is.EqualTo(3));
            Assert.That(
                scenarios.Count(scenario =>
                    scenario.Expected.Completion?.CandidateCount == 0),
                Is.GreaterThanOrEqualTo(3));
            Assert.That(
                scenarios.Count(scenario =>
                    scenario.Expected.Completion?.CandidateCount == 100),
                Is.GreaterThanOrEqualTo(8));
            Assert.That(
                scenarios.Single(scenario => scenario.ScenarioId ==
                    "completion-page-pattern-empty.mdn-translated-content-ja." +
                    "extracted-archive").Expected.Completion!.RequiredValues,
                Is.Empty);
            Assert.That(
                scenarios.Single(scenario => scenario.ScenarioId ==
                    "completion-page-pattern-one.mdn-translated-content-ja." +
                    "extracted-archive").Expected.Completion!.RequiredValues,
                Does.Contain("Glossary/Falsy"));
        }
    }

    /// <summary>Verifies the full Phase 16 representative matrix is fixed at 67 scenarios.</summary>
    [Test]
    public async Task ScenarioManifest_Phase16RepresentativeMatrix_IsComplete()
    {
        var directory = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "scenarios");
        var names = new[]
        {
            "scenario-manifest-v1.extracted-archive.json",
            "scenario-manifest-v1.dotnet-docs-en-pages-10000.extracted-archive.json",
            "scenario-manifest-v1.mdn-translated-content-ja-pages-10000.extracted-archive.json"
        };
        var manifests = new List<ScenarioManifestDocument>();
        foreach (var name in names)
        {
            manifests.Add(await ContractLoader.ReadScenarioManifestAsync(
                System.IO.Path.Combine(directory, name)));
        }
        var scenarios = manifests.SelectMany(manifest => manifest.Scenarios).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifests[0].Scenarios, Has.Count.EqualTo(3));
            Assert.That(manifests[1].Scenarios, Has.Count.EqualTo(32));
            Assert.That(manifests[2].Scenarios, Has.Count.EqualTo(32));
            Assert.That(scenarios, Has.Length.EqualTo(67));
            Assert.That(
                scenarios.Where(scenario => scenario.Groups.Contains("api-v1")),
                Has.All.Property("Expected").Property("ApiJson").Not.Null);
            Assert.That(
                scenarios.Where(scenario => scenario.Comparison != null),
                Has.All.Property("Comparison").Not.Null);
        }
    }

    /// <summary>Verifies the checked-in synthetic dataset is byte-identical to its manifest.</summary>
    [Test]
    public async Task DatasetManifest_CheckedInFixture_HasExpectedDigestAndSize()
    {
        var manifestPath = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "datasets",
            "synthetic-small",
            "dataset-manifest.json");
        var manifest = await ContractLoader.ReadDatasetManifestAsync(manifestPath);
        var preparedPath = System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(manifestPath)!,
            manifest.Prepared.RelativePath);

        var digest = await ContentHasher.HashDirectoryAsync(preparedPath);
        var totalBytes = Directory.EnumerateFiles(
                preparedPath,
                "*",
                SearchOption.AllDirectories)
            .Sum(path => new FileInfo(path).Length);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(digest, Is.EqualTo(manifest.Prepared.Sha256));
            Assert.That(totalBytes, Is.EqualTo(manifest.Prepared.TotalBytes));
            Assert.That(manifest.Prepared.PageCount, Is.EqualTo(2));
        }
    }

    /// <summary>Verifies the locked dotnet/docs manifest satisfies the version 2 contract.</summary>
    [Test]
    public async Task DatasetManifest_DotnetDocsLock_IsValidVersionTwo()
    {
        var manifestPath = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "datasets",
            "dotnet-docs-en",
            "dataset-manifest.json");

        var manifest = await ContractLoader.ReadDatasetManifestAsync(manifestPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifest.SchemaVersion, Is.EqualTo("2"));
            Assert.That(manifest.DatasetId, Is.EqualTo("dotnet-docs-en"));
            Assert.That(manifest.Source.Kind, Is.EqualTo("git"));
            Assert.That(manifest.Source.ContentSha256, Has.Length.EqualTo(64));
            Assert.That(manifest.Prepared.PageCount, Is.EqualTo(10000));
            Assert.That(manifest.Statistics, Is.Not.Null);
            Assert.That(manifest.Statistics!.EligiblePageCount, Is.GreaterThan(10000));
        }
    }

    /// <summary>Verifies the locked MDN Japanese manifest satisfies the version 2 contract.</summary>
    [Test]
    public async Task DatasetManifest_MdnJapaneseLock_IsValidVersionTwo()
    {
        var manifestPath = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "datasets",
            "mdn-translated-content-ja",
            "dataset-manifest.json");

        var manifest = await ContractLoader.ReadDatasetManifestAsync(manifestPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manifest.SchemaVersion, Is.EqualTo("2"));
            Assert.That(manifest.DatasetId, Is.EqualTo("mdn-translated-content-ja"));
            Assert.That(manifest.Languages, Is.EqualTo(new[] { "ja" }));
            Assert.That(manifest.Source.Kind, Is.EqualTo("git"));
            Assert.That(manifest.Source.ContentSha256, Has.Length.EqualTo(64));
            Assert.That(manifest.Transform.Name,
                Is.EqualTo("mdn-translated-content-markdown"));
            Assert.That(manifest.Prepared.PageCount, Is.EqualTo(10000));
            Assert.That(manifest.Statistics, Is.Not.Null);
            Assert.That(manifest.Statistics!.EligiblePageCount, Is.GreaterThan(10000));
        }
    }

    /// <summary>Verifies a 10,000-page scenario matches its locked dataset contract.</summary>
    [TestCase(
        "scenario-manifest-v1.dotnet-docs-en-pages-10000.extracted-archive.json",
        "dotnet-docs-en")]
    [TestCase(
        "scenario-manifest-v1.mdn-translated-content-ja-pages-10000.extracted-archive.json",
        "mdn-translated-content-ja")]
    public async Task ScenarioManifest_DatasetScale_MatchesLockedDataset(
        string scenarioFileName,
        string datasetId)
    {
        var scenarioPath = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "scenarios",
            scenarioFileName);
        var datasetPath = System.IO.Path.Combine(
            TestPaths.RepositoryRoot,
            "performance",
            "datasets",
            datasetId,
            "dataset-manifest.json");

        var scenarioManifest = await ContractLoader.ReadScenarioManifestAsync(scenarioPath);
        var datasetManifest = await ContractLoader.ReadDatasetManifestAsync(datasetPath);
        var scenario = scenarioManifest.Scenarios.Single(candidate =>
            candidate.ScenarioId.StartsWith("ls-pages-10000.", StringComparison.Ordinal));
        var scale = datasetManifest.Selection.Scales.Single(candidate =>
            candidate.ScaleId == scenario.ScaleId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scenario.DatasetId, Is.EqualTo(datasetManifest.DatasetId));
            Assert.That(scale.PageCount, Is.EqualTo(10000));
            Assert.That(scenario.ArtifactInputKind, Is.EqualTo("extracted-archive"));
            Assert.That(scenario.CacheMode, Is.EqualTo("warm-reopen"));
            Assert.That(scenario.ResetPolicy, Is.EqualTo("reuse-state"));
            Assert.That(scenario.WarmupCount, Is.EqualTo(3));
            Assert.That(scenario.MeasurementCount, Is.EqualTo(30));
            Assert.That(scenario.TimeoutMilliseconds, Is.EqualTo(600000));
            Assert.That(scenario.Arrange, Has.Count.EqualTo(2));
            Assert.That(
                scenario.Arrange[1].Command.Arguments,
                Does.Contain("{dataset}/scales/pages-10000"));
            Assert.That(
                scenario.Command.Arguments,
                Is.EqualTo(new[]
                {
                    "--workspace",
                    "{workspace}",
                    "ls",
                    "--notebook",
                    "benchmark",
                    "--limit",
                    "10000"
                }));
        }
    }

    /// <summary>Verifies JSON Schema rejects fields not included in the contract.</summary>
    [Test]
    public async Task ScenarioManifest_WithUnknownProperty_IsRejected()
    {
        using var temporary = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temporary.Path, "scenario.json");
        File.WriteAllText(
            path,
            """
            {
              "schemaVersion": "1",
              "unexpected": true,
              "scenarios": []
            }
            """,
            Encoding.UTF8);

        var exception = await Assert.ThrowsAsync<ContractException>(
            async () => await ContractLoader.ReadScenarioManifestAsync(path));

        Assert.That(exception!.Message, Does.Contain("additional property"));
    }

    /// <summary>Verifies duplicate JSON properties cannot override an earlier value.</summary>
    [Test]
    public async Task ScenarioManifest_WithDuplicateProperty_IsRejected()
    {
        using var temporary = new TemporaryDirectory();
        var path = System.IO.Path.Combine(temporary.Path, "scenario.json");
        File.WriteAllText(
            path,
            """
            {
              "schemaVersion": "1",
              "schemaVersion": "1",
              "scenarios": []
            }
            """,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var exception = await Assert.ThrowsAsync<ContractException>(
            async () => await ContractLoader.ReadScenarioManifestAsync(path));

        Assert.That(exception!.Message, Does.Contain("duplicate property"));
    }

    /// <summary>Verifies semantic validation catches duplicate scenario identities.</summary>
    [Test]
    public void ScenarioManifest_WithDuplicateIdentity_IsRejected()
    {
        var scenario = ValidScenario("duplicate");
        var manifest = new ScenarioManifestDocument
        {
            SchemaVersion = "1",
            Scenarios = [scenario, ValidScenario("duplicate")]
        };

        var issues = ManifestValidators.Validate(manifest);

        Assert.That(issues, Has.Some.Contains("duplicated"));
    }

    static ScenarioDefinition ValidScenario(string identifier)
    {
        return new ScenarioDefinition
        {
            ScenarioId = identifier,
            ScenarioVersion = "1",
            Description = "test scenario",
            Availability = ["test"],
            ArtifactInputKind = "publish-directory",
            CacheMode = "process-cold",
            Command = new ProcessCommandDefinition(),
            Expected = new ExpectedProcessResult(),
            MeasurementCount = 20,
            TimeoutMilliseconds = 1000,
            ResetPolicy = "per-trial"
        };
    }
}
