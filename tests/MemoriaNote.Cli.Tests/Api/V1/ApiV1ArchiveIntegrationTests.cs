using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 archive workflows through production wiring.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1ArchiveIntegrationTests
{
    /// <summary>Verifies backup writes only JSON to stdout and an archive to its path.</summary>
    [Test]
    public async Task Backup_FilePath_PublishesArchiveAndJsonWithoutChangingSelection()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "source")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "source")).ExitCode, Is.Zero);
        var archive = Path.Combine(harness.WorkingDirectory, "backup.zip");
        var configuration = Path.Combine(
            harness.WorkingDirectory,
            WorkspaceConfigurationStore.FileName);
        var selectionBefore = await File.ReadAllBytesAsync(configuration);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.backup", archive);

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.StartWith("{"));
            Assert.That(root.GetProperty("operation").GetString(),
                Is.EqualTo("notebooks.backup"));
            Assert.That(data.GetProperty("archivePath").GetString(), Is.EqualTo(archive));
            Assert.That(data.GetProperty("archivePublished").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("validation").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(File.Exists(archive), Is.True);
            Assert.That((await File.ReadAllBytesAsync(archive)).Take(2),
                Is.EqualTo(new byte[] { 0x50, 0x4b }));
            Assert.That(await File.ReadAllBytesAsync(configuration),
                Is.EqualTo(selectionBefore));
        }
    }

    /// <summary>Verifies restore dry-run and publication share counts and preserve selection.</summary>
    [Test]
    public async Task Restore_DryRunThenPublish_ReturnsTypedResults()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "source")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "source")).ExitCode, Is.Zero);
        var archive = Path.Combine(harness.WorkingDirectory, "backup.zip");
        var restored = Path.Combine(harness.WorkingDirectory, "restored.mnote");
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.backup", archive)).ExitCode, Is.Zero);
        var configuration = Path.Combine(
            harness.WorkingDirectory,
            WorkspaceConfigurationStore.FileName);
        var selectionBefore = await File.ReadAllBytesAsync(configuration);

        var dryRun = await harness.RunAsync(
            "api", "v1", "notebooks.restore", archive,
            "--target", "restored", "--dry-run");
        var published = await harness.RunAsync(
            "api", "v1", "notebooks.restore", archive,
            "--target", "restored");

        using var dryDocument = JsonDocument.Parse(dryRun.StandardOutput);
        using var publishedDocument = JsonDocument.Parse(published.StandardOutput);
        var dryData = dryDocument.RootElement.GetProperty("data");
        var publishedData = publishedDocument.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dryRun.ExitCode, Is.Zero, dryRun.StandardError);
            Assert.That(published.ExitCode, Is.Zero, published.StandardError);
            Assert.That(dryRun.StandardError, Is.Empty);
            Assert.That(published.StandardError, Is.Empty);
            Assert.That(dryData.GetProperty("dryRun").GetBoolean(), Is.True);
            Assert.That(dryData.GetProperty("outputPublished").GetBoolean(), Is.False);
            Assert.That(dryData.GetProperty("changed").GetBoolean(), Is.False);
            Assert.That(publishedData.GetProperty("dryRun").GetBoolean(), Is.False);
            Assert.That(publishedData.GetProperty("outputPublished").GetBoolean(), Is.True);
            Assert.That(publishedData.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(publishedData.GetProperty("destination").GetProperty("path")
                .GetString(), Is.EqualTo(restored));
            Assert.That(File.Exists(restored), Is.True);
            Assert.That(await File.ReadAllBytesAsync(configuration),
                Is.EqualTo(selectionBefore));
        }
    }

    /// <summary>Verifies malformed archives return complete validation data.</summary>
    [Test]
    public async Task Restore_MalformedArchive_ReturnsValidationReport()
    {
        using var harness = new CliInProcessHarness();
        var archive = Path.Combine(harness.WorkingDirectory, "broken.zip");
        await File.WriteAllTextAsync(archive, "not a zip archive");
        var destination = Path.Combine(harness.WorkingDirectory, "unused.mnote");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.restore", archive,
            "--target", "unused", "--dry-run");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("archive.validation_failed"));
            Assert.That(data.GetProperty("validation").GetProperty("classification")
                .GetString(), Is.EqualTo("malformed-zip"));
            Assert.That(data.GetProperty("validation").GetProperty("issueCount")
                .GetInt32(), Is.GreaterThan(0));
            Assert.That(File.Exists(destination), Is.False);
        }
    }

    /// <summary>Verifies an existing archive is a conflict and is never overwritten.</summary>
    [Test]
    public async Task Backup_ExistingDestination_ReturnsConflict()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "source")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "source")).ExitCode, Is.Zero);
        var archive = Path.Combine(harness.WorkingDirectory, "existing.zip");
        await File.WriteAllTextAsync(archive, "keep me");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.backup", archive);

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(document.RootElement.GetProperty("error").GetProperty("code")
                .GetString(), Is.EqualTo("destination.conflict"));
            Assert.That(await File.ReadAllTextAsync(archive), Is.EqualTo("keep me"));
        }
    }
}
