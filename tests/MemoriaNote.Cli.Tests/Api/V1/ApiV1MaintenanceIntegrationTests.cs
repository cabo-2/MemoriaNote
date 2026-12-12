using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 notebook maintenance through production wiring.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1MaintenanceIntegrationTests
{
    /// <summary>Verifies a valid notebook produces a complete read-only layer report.</summary>
    [Test]
    public async Task Check_ValidNotebook_ReturnsCompleteReportWithoutChangingSource()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "source")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "source.mnote");
        var before = await File.ReadAllBytesAsync(source);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.check", "source.mnote");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("operation").GetString(),
                Is.EqualTo("notebooks.check"));
            Assert.That(data.GetProperty("sourcePath").GetString(), Is.EqualTo(source));
            Assert.That(data.GetProperty("valid").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("sourceModified").GetBoolean(), Is.False);
            Assert.That(data.GetProperty("issueCount").GetInt32(), Is.Zero);
            Assert.That(data.GetProperty("layers").GetArrayLength(), Is.EqualTo(6));
            Assert.That(await File.ReadAllBytesAsync(source), Is.EqualTo(before));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies a completed check issue is a data-bearing validation failure.</summary>
    [Test]
    public async Task Check_TriggerIssue_ReturnsDataAndStableError()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "broken")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "broken.mnote");
        await ExecuteAsync(source, "DROP TRIGGER Pages_TagsUpdate;");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.check", source);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(data.GetProperty("valid").GetBoolean(), Is.False);
            Assert.That(data.GetProperty("issueCount").GetInt32(), Is.EqualTo(1));
            Assert.That(data.GetProperty("layers")[2].GetProperty("status").GetString(),
                Is.EqualTo("failed"));
            Assert.That(data.GetProperty("layers")[2].GetProperty("issues")[0]
                .GetProperty("code").GetString(), Is.EqualTo("trigger-missing"));
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("notebook.check_issues"));
        }
    }

    /// <summary>Verifies repair publishes a validated output without changing selection.</summary>
    [Test]
    public async Task Repair_DerivedDefect_PublishesTypedResultWithoutSelectionChange()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "source")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "source")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "source.mnote");
        var output = Path.Combine(harness.WorkingDirectory, "repaired.mnote");
        var configuration = Path.Combine(
            harness.WorkingDirectory,
            WorkspaceConfigurationStore.FileName);
        await ExecuteAsync(source, "DROP TRIGGER Pages_TagsUpdate;");
        var selectionBefore = await File.ReadAllBytesAsync(configuration);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.repair", source, "--output", output);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(data.GetProperty("preflightStatus").GetString(),
                Is.EqualTo("repairable"));
            Assert.That(data.GetProperty("outputPublished").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("sourceModified").GetBoolean(), Is.False);
            Assert.That(data.GetProperty("logicalFingerprint").GetString(),
                Does.Match("^[0-9a-f]{64}:[0-9a-f]{64}$"));
            Assert.That(File.Exists(output), Is.True);
            Assert.That(await File.ReadAllBytesAsync(configuration),
                Is.EqualTo(selectionBefore));
        }
    }

    /// <summary>Verifies repair refusal is complete data rather than a fatal error.</summary>
    [Test]
    public async Task Repair_AuthoritativeDefect_ReturnsRefusalData()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "invalid")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "invalid.mnote");
        var output = Path.Combine(harness.WorkingDirectory, "unused.mnote");
        await ExecuteAsync(
            source,
            "UPDATE Metadata SET Value = 'secret-invalid' WHERE Key = 'ReadOnly';");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.repair", source, "--output", output);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(data.GetProperty("preflightStatus").GetString(),
                Is.EqualTo("refused"));
            Assert.That(data.GetProperty("issues")[0].GetProperty("code").GetString(),
                Is.EqualTo("authoritative-value-invalid"));
            Assert.That(data.GetProperty("outputPublished").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("notebook.repair_refused"));
            Assert.That(result.StandardOutput, Does.Not.Contain("secret-invalid"));
            Assert.That(File.Exists(output), Is.False);
        }
    }

    private static async Task ExecuteAsync(string path, string commandText)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = commandText;
        await command.ExecuteNonQueryAsync();
    }
}
