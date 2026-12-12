using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 bulk transfer workflows through production wiring.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1TransferIntegrationTests
{
    /// <summary>Verifies extension-aware import dry-run and publication semantics.</summary>
    [Test]
    public async Task Import_MultipleExtensions_DryRunThenPublishPreservesNames()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "notes")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "notes")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "input");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "memo.txt"), "text body");
        await File.WriteAllTextAsync(Path.Combine(source, "README.md"), "markdown body");
        var configuration = Path.Combine(
            harness.WorkingDirectory,
            WorkspaceConfigurationStore.FileName);
        var selectionBefore = await File.ReadAllBytesAsync(configuration);

        var dryRun = await harness.RunAsync(
            "api", "v1", "notebooks.import", source,
            "--extension", ".txt", "--extension", ".md", "--dry-run");
        var published = await harness.RunAsync(
            "api", "v1", "notebooks.import", source,
            "--extension", ".txt", "--extension", ".md");
        var page = await harness.RunAsync("api", "v1", "pages.get", "README.md");

        using var dryDocument = JsonDocument.Parse(dryRun.StandardOutput);
        using var publishedDocument = JsonDocument.Parse(published.StandardOutput);
        using var pageDocument = JsonDocument.Parse(page.StandardOutput);
        var dryData = dryDocument.RootElement.GetProperty("data");
        var publishedData = publishedDocument.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dryRun.ExitCode, Is.Zero, dryRun.StandardError);
            Assert.That(published.ExitCode, Is.Zero, published.StandardError);
            Assert.That(page.ExitCode, Is.Zero, page.StandardError);
            Assert.That(dryData.GetProperty("createdCount").GetInt32(), Is.EqualTo(2));
            Assert.That(dryData.GetProperty("dryRun").GetBoolean(), Is.True);
            Assert.That(dryData.GetProperty("changed").GetBoolean(), Is.False);
            Assert.That(publishedData.GetProperty("nameMode").GetString(),
                Is.EqualTo("preserve-selected-extension"));
            Assert.That(publishedData.GetProperty("createdCount").GetInt32(), Is.EqualTo(2));
            Assert.That(publishedData.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(pageDocument.RootElement.GetProperty("data").GetProperty("name")
                .GetString(), Is.EqualTo("README.md"));
            Assert.That(pageDocument.RootElement.GetProperty("data").GetProperty("body")
                .GetString(), Is.EqualTo("markdown body"));
            Assert.That(await File.ReadAllBytesAsync(configuration),
                Is.EqualTo(selectionBefore));
        }
    }

    /// <summary>Verifies invalid extensions return their ordinal without echoing values.</summary>
    [Test]
    public async Task Import_InvalidExtension_ReturnsIndexOnly()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "notes")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "notes")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "input");
        Directory.CreateDirectory(source);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.import", source,
            "--extension", ".txt", "--extension", ".bad?");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var error = document.RootElement.GetProperty("error");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(error.GetProperty("code").GetString(),
                Is.EqualTo("import.invalid_extension"));
            Assert.That(error.GetProperty("details").GetProperty("index").GetInt32(),
                Is.EqualTo(1));
            Assert.That(result.StandardOutput, Does.Not.Contain(".bad?"));
        }
    }

    /// <summary>Verifies export naming modes publish complete new directories.</summary>
    [Test]
    public async Task Export_DefaultAndAppendModes_ReturnTypedPublicationResults()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "notes")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "notes")).ExitCode, Is.Zero);
        var source = Path.Combine(harness.WorkingDirectory, "input");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "README.md"), "body");
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.import", source,
            "--extension", ".md")).ExitCode, Is.Zero);
        var preserved = Path.Combine(harness.WorkingDirectory, "preserved");
        var appended = Path.Combine(harness.WorkingDirectory, "appended");

        var defaultResult = await harness.RunAsync(
            "api", "v1", "notebooks.export", preserved);
        var appendResult = await harness.RunAsync(
            "api", "v1", "notebooks.export", appended, "--append-txt");

        using var defaultDocument = JsonDocument.Parse(defaultResult.StandardOutput);
        using var appendDocument = JsonDocument.Parse(appendResult.StandardOutput);
        var defaultData = defaultDocument.RootElement.GetProperty("data");
        var appendData = appendDocument.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(defaultResult.ExitCode, Is.Zero, defaultResult.StandardError);
            Assert.That(appendResult.ExitCode, Is.Zero, appendResult.StandardError);
            Assert.That(defaultData.GetProperty("nameMode").GetString(),
                Is.EqualTo("preserve-portable-extension"));
            Assert.That(appendData.GetProperty("nameMode").GetString(),
                Is.EqualTo("append-text-extension"));
            Assert.That(defaultData.GetProperty("exportedCount").GetInt32(), Is.EqualTo(1));
            Assert.That(defaultData.GetProperty("destinationPublished").GetBoolean(), Is.True);
            Assert.That(File.Exists(Path.Combine(preserved, "README.md")), Is.True);
            Assert.That(File.Exists(Path.Combine(appended, "README.md.txt")), Is.True);
        }
    }

    /// <summary>Verifies export never replaces an existing destination entry.</summary>
    [Test]
    public async Task Export_ExistingDestination_ReturnsConflictAndPreservesEntry()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "notes")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "notes")).ExitCode, Is.Zero);
        var destination = Path.Combine(harness.WorkingDirectory, "existing");
        Directory.CreateDirectory(destination);
        var marker = Path.Combine(destination, "keep.txt");
        await File.WriteAllTextAsync(marker, "keep me");

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.export", destination);

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(document.RootElement.GetProperty("error").GetProperty("code")
                .GetString(), Is.EqualTo("destination.conflict"));
            Assert.That(await File.ReadAllTextAsync(marker), Is.EqualTo("keep me"));
        }
    }
}
