using System.Text.Json;
using Json.Schema;
using MemoriaNote.Cli.Api.V1;

namespace MemoriaNote.Cli.Tests.Infrastructure;

internal static class ApiV1SchemaConformance
{
    private static readonly Lazy<SchemaPackage> Package = new(LoadPackage);

    internal static void Validate(
        IReadOnlyList<string> arguments,
        string standardOutput,
        int exitCode)
    {
        if (arguments.Count < 3 ||
            !string.Equals(arguments[0], "api", StringComparison.Ordinal) ||
            !string.Equals(arguments[1], "v1", StringComparison.Ordinal) ||
            !ApiV1OperationCatalog.IsCovered(arguments[2]) ||
            arguments.Contains("--help", StringComparer.Ordinal))
        {
            return;
        }

        if (string.IsNullOrEmpty(standardOutput))
        {
            throw new InvalidDataException(
                $"Recognized API v1 operation '{arguments[2]}' wrote no response.");
        }

        if (arguments.Contains("--stream", StringComparer.Ordinal))
        {
            ValidateStream(arguments[2], standardOutput, exitCode);
            return;
        }

        using var document = JsonDocument.Parse(standardOutput);
        var root = document.RootElement;
        var result = Package.Value.OperationSchemas[arguments[2]].Evaluate(
            root,
            new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (!result.IsValid)
        {
            throw new InvalidDataException(
                $"API v1 output for '{arguments[2]}' does not match its schema:" +
                $"{Environment.NewLine}{standardOutput}" +
                $"{Environment.NewLine}{result}");
        }

        if (root.GetProperty("exitStatus").GetInt32() != exitCode)
        {
            throw new InvalidDataException(
                $"API v1 output exitStatus does not match process exit {exitCode}.");
        }
    }

    private static void ValidateStream(string operation, string output, int exitCode)
    {
        var lines = output.Split('\n');
        if (lines.Length < 2 || lines[^1].Length != 0)
            throw new InvalidDataException("API v1 stream is not LF terminated.");

        var expectedSequence = 1L;
        var emittedCount = 0L;
        var terminalCount = 0;
        foreach (var line in lines[..^1])
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var record = root.GetProperty("record").GetString();
            var schemaKey = operation + "." + record;
            if (!Package.Value.StreamSchemas.TryGetValue(schemaKey, out var schema))
            {
                throw new InvalidDataException(
                    $"API v1 stream contains unknown record '{record}'.");
            }

            var result = schema.Evaluate(
                root,
                new EvaluationOptions { OutputFormat = OutputFormat.List });
            if (!result.IsValid)
            {
                throw new InvalidDataException(
                    $"API v1 stream record does not match '{schemaKey}' schema:" +
                    $"{Environment.NewLine}{result}");
            }

            if (record == "item")
            {
                if (terminalCount != 0 || root.GetProperty("sequence").GetInt64() != expectedSequence)
                    throw new InvalidDataException("API v1 stream item sequence is invalid.");

                expectedSequence++;
                emittedCount++;
                continue;
            }

            terminalCount++;
            if (root.GetProperty("emittedCount").GetInt64() != emittedCount ||
                root.GetProperty("exitStatus").GetInt32() != exitCode)
            {
                throw new InvalidDataException(
                    "API v1 stream terminal does not match the emitted records or process exit.");
            }
        }

        if (terminalCount != 1)
            throw new InvalidDataException("API v1 stream must contain one terminal result.");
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

        return new SchemaPackage(
            LoadSchemas(Path.Combine(SchemaDirectory(), "operations"), options),
            LoadSchemas(Path.Combine(SchemaDirectory(), "stream"), options));
    }

    private static IReadOnlyDictionary<string, JsonSchema> LoadSchemas(
        string directory,
        BuildOptions options) =>
        Directory.EnumerateFiles(directory, "*.schema.json")
            .ToDictionary(
                path => Path.GetFileName(path)[..^".schema.json".Length],
                path => BuildSchema(path, options),
                StringComparer.Ordinal);

    private static JsonSchema BuildSchema(string path, BuildOptions options)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return JsonSchema.Build(document.RootElement.Clone(), options);
    }

    private static string SchemaDirectory() => Path.Combine(
        RepositoryRoot(),
        "reference",
        "cli-api",
        "v1",
        "schema");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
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
