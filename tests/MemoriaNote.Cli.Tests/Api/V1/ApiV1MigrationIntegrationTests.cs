using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 migration through production wiring.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1MigrationIntegrationTests
{
    /// <summary>Verifies default warning filtering retains complete summary counts.</summary>
    [Test]
    public async Task Migrate_DefaultReportLevel_ReturnsWarningsAndCompleteCounts()
    {
        using var harness = new CliInProcessHarness();
        var source = CreateLegacySource(harness, "legacy.mnote");
        InsertPage(source, 1, "11111111-1111-4111-8111-111111111111", "Memo", 1);
        InsertPage(source, 2, "22222222-2222-4222-8222-222222222222", "Memo", 2);
        var destination = Path.Combine(harness.WorkingDirectory, "migrated.mnote");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.migrate", source,
            "--output", destination);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(data.GetProperty("reportLevel").GetString(),
                Is.EqualTo("warning"));
            Assert.That(data.GetProperty("counts").GetProperty("sourcePages").GetInt64(),
                Is.EqualTo(2));
            Assert.That(data.GetProperty("counts").GetProperty("migratedPages").GetInt64(),
                Is.EqualTo(2));
            Assert.That(data.GetProperty("warningCount").GetInt32(),
                Is.GreaterThanOrEqualTo(1));
            Assert.That(data.GetProperty("infoCount").GetInt32(),
                Is.GreaterThanOrEqualTo(1));
            Assert.That(data.GetProperty("issues").EnumerateArray().All(issue =>
                issue.GetProperty("severity").GetString() != "info"), Is.True);
            Assert.That(data.GetProperty("outputPublished").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(File.Exists(destination), Is.True);
        }
    }

    /// <summary>Verifies report filtering does not alter summary counts or dry-run state.</summary>
    [Test]
    public async Task Migrate_ErrorReportLevel_DryRunFiltersIssuesOnly()
    {
        using var harness = new CliInProcessHarness();
        var source = CreateLegacySource(harness, "legacy.mnote");
        InsertPage(source, 1, "11111111-1111-4111-8111-111111111111", "Memo", 1);
        InsertPage(source, 2, "22222222-2222-4222-8222-222222222222", "Memo", 2);
        var destination = Path.Combine(harness.WorkingDirectory, "dry.mnote");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.migrate", source,
            "--output", destination,
            "--dry-run",
            "--report-level", "error");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(data.GetProperty("warningCount").GetInt32(),
                Is.GreaterThanOrEqualTo(1));
            Assert.That(data.GetProperty("infoCount").GetInt32(),
                Is.GreaterThanOrEqualTo(1));
            Assert.That(data.GetProperty("reportedIssueCount").GetInt32(), Is.Zero);
            Assert.That(data.GetProperty("dryRun").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("outputPublished").GetBoolean(), Is.False);
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.False);
            Assert.That(File.Exists(destination), Is.False);
        }
    }

    /// <summary>Verifies page-local errors publish a validated data-bearing partial result.</summary>
    [Test]
    public async Task Migrate_PageError_ReturnsPartialDataAndExitSix()
    {
        using var harness = new CliInProcessHarness();
        var source = CreateLegacySource(harness, "legacy.mnote");
        InsertPage(source, 1, "11111111-1111-4111-8111-111111111111", "Valid", 1);
        InsertPage(
            source,
            2,
            "22222222-2222-4222-8222-222222222222",
            "Invalid",
            1,
            createTime: "2026-01-02 00:00:00",
            updateTime: "2026-01-01 00:00:00");
        var destination = Path.Combine(harness.WorkingDirectory, "partial.mnote");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.migrate", source,
            "--output", destination);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Partial));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo("partial"));
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("operation.partial"));
            Assert.That(root.GetProperty("error").GetProperty("details")
                .GetProperty("causeCode").GetString(),
                Is.EqualTo("migration.page_errors"));
            Assert.That(data.GetProperty("hasPageErrors").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("counts").GetProperty("migratedPages").GetInt64(),
                Is.EqualTo(1));
            Assert.That(data.GetProperty("counts").GetProperty("skippedPages").GetInt64(),
                Is.EqualTo(1));
            Assert.That(data.GetProperty("outputPublished").GetBoolean(), Is.True);
            Assert.That(File.Exists(destination), Is.True);
        }
    }

    /// <summary>Verifies current-format input is a typed fatal validation failure.</summary>
    [Test]
    public async Task Migrate_CurrentSource_ReturnsDedicatedErrorWithoutData()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "current")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "current.mnote");
        var destination = Path.Combine(harness.WorkingDirectory, "unused.mnote");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.migrate", source,
            "--output", destination);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("data").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("migration.current_source"));
            Assert.That(root.GetProperty("error").GetProperty("details")
                .GetProperty("formatVersion").GetInt32(), Is.EqualTo(2));
            Assert.That(File.Exists(destination), Is.False);
        }
    }

    private static string CreateLegacySource(CliInProcessHarness harness, string name)
    {
        var path = Path.Combine(harness.WorkingDirectory, name);
        using var legacy = new TemporaryNotebookDatabase();
        legacy.CreateNotebook(
            Path.GetFileNameWithoutExtension(name),
            Path.GetFileNameWithoutExtension(name),
            path);
        return path;
    }

    private static void InsertPage(
        string databasePath,
        long rowId,
        string pageId,
        string name,
        long index,
        string createTime = "2026-01-01 00:00:00",
        string updateTime = "2026-01-01 00:00:00")
    {
        using var connection = new SqliteConnection("Data Source=" + databasePath);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Pages(
                Rowid, Uuid, Name, "Index", Tags, ContentType,
                CreateTime, UpdateTime, IsErased, Text)
            VALUES(
                $rowId, $pageId, $name, $index, NULL, 'T',
                $createTime, $updateTime, 0, 'body');
            """;
        command.Parameters.AddWithValue("$rowId", rowId);
        command.Parameters.AddWithValue("$pageId", pageId);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$index", index);
        command.Parameters.AddWithValue("$createTime", createTime);
        command.Parameters.AddWithValue("$updateTime", updateTime);
        command.ExecuteNonQuery();
    }
}
