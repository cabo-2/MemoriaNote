using System.Text.Json;
using System.Text.RegularExpressions;
using Json.Schema;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies the published API v1 schema package and examples.</summary>
[TestFixture]
public sealed class ApiV1SchemaTests
{
    private const string Draft202012 = "https://json-schema.org/draft/2020-12/schema";
    private const string IdPrefix =
        "https://raw.githubusercontent.com/cabo-2/MemoriaNote/main/" +
        "reference/cli-api/v1/schema/";

    /// <summary>Verifies the published operation schema inventory is exact.</summary>
    [Test]
    public void OperationSchemas_MatchProductionCoverage()
    {
        var package = LoadPackage();
        var actual = package.OperationSchemas.Keys.Order().ToArray();

        Assert.That(actual, Is.EqualTo(ApiV1OperationCatalog.Coverage.Order()));
    }

    /// <summary>Verifies every schema declares Draft 2020-12 and a stable identifier.</summary>
    [Test]
    public void Schemas_DeclareDraftAndStableIds()
    {
        var paths = Directory.EnumerateFiles(
            SchemaDirectory(),
            "*.schema.json",
            SearchOption.AllDirectories);

        foreach (var path in paths)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(
                    root.GetProperty("$schema").GetString(),
                    Is.EqualTo(Draft202012),
                    path);
                Assert.That(
                    root.GetProperty("$id").GetString(),
                    Does.StartWith(IdPrefix),
                    path);
            }
        }
    }

    /// <summary>Verifies the schema error registry matches production exactly.</summary>
    [Test]
    public void ErrorCodeSchema_MatchesProductionRegistry()
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(SchemaDirectory(), "common.schema.json")));
        var schemaCodes = document.RootElement
            .GetProperty("$defs")
            .GetProperty("errorCode")
            .GetProperty("enum")
            .EnumerateArray()
            .Select(value => value.GetString())
            .ToArray();
        var productionCodes = ApiV1ErrorRegistry.Definitions.Keys.Order().ToArray();

        Assert.That(schemaCodes.Order(), Is.EqualTo(productionCodes));
    }

    /// <summary>Verifies the stable reference covers production registries and valid links.</summary>
    [Test]
    public void Reference_CoversOperationsErrorsAndLocalLinks()
    {
        var path = Path.Combine(ReferenceDirectory(), "README.md");
        var text = File.ReadAllText(path);

        using (Assert.EnterMultipleScope())
        {
            foreach (var operation in ApiV1OperationCatalog.Coverage)
                Assert.That(text, Does.Contain($"`{operation}`"), operation);
            foreach (var code in ApiV1ErrorRegistry.Definitions.Keys)
                Assert.That(text, Does.Contain($"`{code}`"), code);
            Assert.That(text, Does.Contain("stable beginning with MemoriaNote `v0.7.0`"));
        }

        var directory = Path.GetDirectoryName(path)!;
        foreach (Match match in Regex.Matches(text, @"\[[^\]]+\]\(([^)#]+)(?:#[^)]*)?\)"))
        {
            var target = Path.GetFullPath(match.Groups[1].Value, directory);
            Assert.That(File.Exists(target) || Directory.Exists(target), Is.True, target);
        }
    }

    /// <summary>Verifies every valid document example conforms to its operation schema.</summary>
    [Test]
    public void ValidDocumentExamples_ConformToOperationSchemas()
    {
        var package = LoadPackage();
        var examples = Directory.EnumerateFiles(
            Path.Combine(ExamplesDirectory(), "valid"),
            "*.json",
            SearchOption.TopDirectoryOnly).Order().ToArray();

        Assert.That(
            examples.Select(Path.GetFileNameWithoutExtension),
            Is.EqualTo(ApiV1OperationCatalog.Coverage.Order()));

        foreach (var path in examples)
        {
            var operation = Path.GetFileNameWithoutExtension(path);
            AssertValid(package.OperationSchemas[operation], path, expected: true);
        }
    }

    /// <summary>Verifies every operation has a rejected invalid document fixture.</summary>
    [Test]
    public void InvalidDocumentExamples_AreRejectedByOperationSchemas()
    {
        var package = LoadPackage();
        var examples = Directory.EnumerateFiles(
            Path.Combine(ExamplesDirectory(), "invalid"),
            "*.json",
            SearchOption.TopDirectoryOnly).Order().ToArray();

        Assert.That(
            examples.Select(Path.GetFileNameWithoutExtension),
            Is.EqualTo(ApiV1OperationCatalog.Coverage.Order()));

        foreach (var path in examples)
        {
            var operation = Path.GetFileNameWithoutExtension(path);
            AssertValid(package.OperationSchemas[operation], path, expected: false);
        }
    }

    /// <summary>Verifies valid NDJSON fixtures contain conforming item and terminal records.</summary>
    [Test]
    public void ValidStreamExamples_ConformToStreamSchemas()
    {
        var package = LoadPackage();
        foreach (var operation in new[] { "pages.list", "pages.find" })
        {
            var path = Path.Combine(ExamplesDirectory(), "valid", operation + ".ndjson");
            var records = ReadNdjson(path);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(records, Has.Count.EqualTo(2), path);
                Assert.That(
                    package.StreamSchemas[operation + ".item"].Evaluate(records[0]).IsValid,
                    Is.True,
                    path);
                Assert.That(
                    package.StreamSchemas[operation + ".result"].Evaluate(records[1]).IsValid,
                    Is.True,
                    path);
            }
        }
    }

    /// <summary>Verifies each invalid NDJSON fixture contains a rejected record.</summary>
    [Test]
    public void InvalidStreamExamples_ContainRejectedRecords()
    {
        var package = LoadPackage();
        foreach (var operation in new[] { "pages.list", "pages.find" })
        {
            var path = Path.Combine(ExamplesDirectory(), "invalid", operation + ".ndjson");
            var records = ReadNdjson(path);
            var results = new[]
            {
                package.StreamSchemas[operation + ".item"].Evaluate(records[0]).IsValid,
                package.StreamSchemas[operation + ".result"].Evaluate(records[1]).IsValid
            };

            Assert.That(results, Has.Some.False, path);
        }
    }

    private static SchemaPackage LoadPackage()
    {
        var registry = new SchemaRegistry();
        var options = new BuildOptions
        {
            Dialect = Dialect.Draft202012,
            SchemaRegistry = registry
        };
        BuildSchema(Path.Combine(SchemaDirectory(), "common.schema.json"), options);

        var operationSchemas = Directory.EnumerateFiles(
                Path.Combine(SchemaDirectory(), "operations"),
                "*.schema.json")
            .ToDictionary(
                path => Path.GetFileName(path)[..^".schema.json".Length],
                path => BuildSchema(path, options),
                StringComparer.Ordinal);
        var streamSchemas = Directory.EnumerateFiles(
                Path.Combine(SchemaDirectory(), "stream"),
                "*.schema.json")
            .ToDictionary(
                path => Path.GetFileName(path)[..^".schema.json".Length],
                path => BuildSchema(path, options),
                StringComparer.Ordinal);
        return new SchemaPackage(operationSchemas, streamSchemas);
    }

    private static JsonSchema BuildSchema(string path, BuildOptions options)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return JsonSchema.Build(document.RootElement.Clone(), options);
    }

    private static void AssertValid(JsonSchema schema, string path, bool expected)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var result = schema.Evaluate(
            document.RootElement,
            new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.That(result.IsValid, Is.EqualTo(expected), $"{path}{Environment.NewLine}{result}");
    }

    private static List<JsonElement> ReadNdjson(string path)
    {
        var records = new List<JsonElement>();
        foreach (var line in File.ReadLines(path))
        {
            using var document = JsonDocument.Parse(line);
            records.Add(document.RootElement.Clone());
        }

        return records;
    }

    private static string SchemaDirectory() =>
        Path.Combine(RepositoryRoot(), "reference", "cli-api", "v1", "schema");

    private static string ReferenceDirectory() =>
        Path.Combine(RepositoryRoot(), "reference", "cli-api", "v1");

    private static string ExamplesDirectory() =>
        Path.Combine(RepositoryRoot(), "reference", "cli-api", "v1", "examples");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MemoriaNote.sln")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Unable to locate the repository root.");
    }

    private sealed record SchemaPackage(
        IReadOnlyDictionary<string, JsonSchema> OperationSchemas,
        IReadOnlyDictionary<string, JsonSchema> StreamSchemas);
}
