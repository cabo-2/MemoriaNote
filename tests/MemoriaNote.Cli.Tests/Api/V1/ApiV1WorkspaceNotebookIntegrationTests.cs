using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 workspace and notebook workflows through production wiring.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1WorkspaceNotebookIntegrationTests
{
    /// <summary>Verifies status reports the selected current-format notebook.</summary>
    [Test]
    public async Task WorkspaceStatus_WithSelectedNotebook_ReturnsReadyDescriptor()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "work")).ExitCode, Is.Zero);
        var configurationPath = Path.Combine(
            harness.WorkingDirectory,
            "mn-workspace.toml");
        var configurationBefore = await File.ReadAllBytesAsync(configurationPath);

        var result = await harness.RunAsync("api", "v1", "workspace.status");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("operation").GetString(),
                Is.EqualTo("workspace.status"));
            Assert.That(data.GetProperty("status").GetString(), Is.EqualTo("ready"));
            Assert.That(data.GetProperty("subject").GetString(), Is.EqualTo("notebook"));
            Assert.That(data.GetProperty("formatVersion").GetInt64(), Is.EqualTo(2));
            Assert.That(data.GetProperty("selection").GetProperty("name").GetString(),
                Is.EqualTo("work.mnote"));
            Assert.That(data.GetProperty("selection").GetProperty("path").GetString(),
                Is.EqualTo(notebookPath));
            Assert.That(
                await File.ReadAllBytesAsync(configurationPath),
                Is.EqualTo(configurationBefore));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies a missing selection returns complete state and a typed failure.</summary>
    [Test]
    public async Task WorkspaceStatus_MissingSelectedNotebook_ReturnsDataAndNotFound()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "gone.mnote");
        Assert.That((await harness.RunAsync("create", "gone")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "gone")).ExitCode, Is.Zero);
        File.Delete(notebookPath);

        var result = await harness.RunAsync("api", "v1", "workspace.status");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.NotFound));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo("failure"));
            Assert.That(root.GetProperty("data").GetProperty("status").GetString(),
                Is.EqualTo("missing"));
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("notebook.not_found"));
            Assert.That(
                root.GetProperty("error").GetProperty("details").GetProperty("path")
                    .GetString(),
                Is.EqualTo(notebookPath));
        }
    }

    /// <summary>Verifies list preserves ordinal order and entry-local invalid states.</summary>
    [Test]
    public async Task NotebooksList_ReturnsStableTypedEntriesWithoutTopLevelFailure()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "zeta")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("create", "alpha")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "zeta")).ExitCode, Is.Zero);
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "middle.mnote"),
            "not a notebook");
        File.Delete(Path.Combine(harness.WorkingDirectory, "zeta.mnote"));

        var result = await harness.RunAsync("api", "v1", "notebooks.list");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var entries = root.GetProperty("data").GetProperty("entries");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo("success"));
            Assert.That(entries.GetArrayLength(), Is.EqualTo(3));
            Assert.That(entries.EnumerateArray().Select(entry =>
                    entry.GetProperty("name").GetString()),
                Is.EqualTo(new[] { "alpha.mnote", "middle.mnote", "zeta.mnote" }));
            Assert.That(entries[0].GetProperty("status").GetString(), Is.EqualTo("ready"));
            Assert.That(entries[0].GetProperty("formatVersion").GetInt64(), Is.EqualTo(2));
            Assert.That(entries[1].GetProperty("status").GetString(), Is.EqualTo("invalid"));
            Assert.That(entries[1].GetProperty("formatVersion").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(entries[2].GetProperty("status").GetString(), Is.EqualTo("missing"));
            Assert.That(entries[2].GetProperty("entryKind").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(entries[2].GetProperty("isCurrent").GetBoolean(), Is.True);
        }
    }

    /// <summary>Verifies recognized option validation is a JSON API failure.</summary>
    [Test]
    public async Task WorkspaceStatus_WithUnknownOption_ReturnsRequestInvalidJson()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "api",
            "v1",
            "workspace.status",
            "--unknown");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("request.invalid"));
        }
    }

    /// <summary>Verifies create publishes a descriptor without changing selection.</summary>
    [Test]
    public async Task NotebooksCreate_CreatesNotebookWithoutWorkspaceSelection()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "created.mnote");
        var configurationPath = Path.Combine(
            harness.WorkingDirectory,
            "mn-workspace.toml");

        var result = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.create",
            "created");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        var notebook = root.GetProperty("data").GetProperty("notebook");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(root.GetProperty("operation").GetString(),
                Is.EqualTo("notebooks.create"));
            Assert.That(notebook.GetProperty("name").GetString(),
                Is.EqualTo("created.mnote"));
            Assert.That(notebook.GetProperty("path").GetString(),
                Is.EqualTo(notebookPath));
            Assert.That(notebook.GetProperty("formatVersion").GetInt32(), Is.EqualTo(2));
            Assert.That(notebook.GetProperty("readOnly").GetBoolean(), Is.False);
            Assert.That(File.Exists(notebookPath), Is.True);
            Assert.That(File.Exists(configurationPath), Is.False);
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies create refuses to replace an existing destination.</summary>
    [Test]
    public async Task NotebooksCreate_ExistingDestination_ReturnsConflictAndPreservesFile()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "existing.mnote");
        const string content = "existing content";
        await File.WriteAllTextAsync(notebookPath, content);

        var result = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.create",
            "existing");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("notebook.destination_conflict"));
            Assert.That(await File.ReadAllTextAsync(notebookPath), Is.EqualTo(content));
        }
    }

    /// <summary>Verifies select reports exact transitions and no-change state.</summary>
    [Test]
    public async Task NotebooksSelect_ReportsBeforeAfterAndNoChange()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "first")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "second")).ExitCode, Is.Zero);

        var first = await harness.RunAsync(
            "api", "v1", "notebooks.select", "first");
        var second = await harness.RunAsync(
            "api", "v1", "notebooks.select", "second");
        var unchanged = await harness.RunAsync(
            "api", "v1", "notebooks.select", "second");

        using var firstDocument = JsonDocument.Parse(first.StandardOutput);
        using var secondDocument = JsonDocument.Parse(second.StandardOutput);
        using var unchangedDocument = JsonDocument.Parse(unchanged.StandardOutput);
        var firstData = firstDocument.RootElement.GetProperty("data");
        var secondData = secondDocument.RootElement.GetProperty("data");
        var unchangedData = unchangedDocument.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.ExitCode, Is.Zero, first.StandardError);
            Assert.That(firstData.GetProperty("before").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(firstData.GetProperty("after").GetProperty("name").GetString(),
                Is.EqualTo("first.mnote"));
            Assert.That(firstData.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(second.ExitCode, Is.Zero, second.StandardError);
            Assert.That(secondData.GetProperty("before").GetProperty("name").GetString(),
                Is.EqualTo("first.mnote"));
            Assert.That(secondData.GetProperty("after").GetProperty("name").GetString(),
                Is.EqualTo("second.mnote"));
            Assert.That(secondData.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(unchanged.ExitCode, Is.Zero, unchanged.StandardError);
            Assert.That(unchangedData.GetProperty("before").GetProperty("name").GetString(),
                Is.EqualTo("second.mnote"));
            Assert.That(unchangedData.GetProperty("after").GetProperty("name").GetString(),
                Is.EqualTo("second.mnote"));
            Assert.That(unchangedData.GetProperty("changed").GetBoolean(), Is.False);
        }
    }

    /// <summary>Verifies root selection is explicit and idempotent.</summary>
    [Test]
    public async Task NotebooksSelect_RootReportsTransition()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "work")).ExitCode, Is.Zero);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.select", "--root");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(data.GetProperty("before").GetProperty("name").GetString(),
                Is.EqualTo("work.mnote"));
            Assert.That(data.GetProperty("after").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.True);
        }
    }

    /// <summary>Verifies an invalid selection leaves prior state unchanged.</summary>
    [Test]
    public async Task NotebooksSelect_MissingNotebookPreservesSelection()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "selected")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "selected")).ExitCode, Is.Zero);
        var configurationPath = Path.Combine(
            harness.WorkingDirectory,
            "mn-workspace.toml");
        var before = await File.ReadAllBytesAsync(configurationPath);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.select", "missing");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.NotFound));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("notebook.not_found"));
            Assert.That(await File.ReadAllBytesAsync(configurationPath), Is.EqualTo(before));
        }
    }

    /// <summary>Verifies select requires exactly one target through JSON validation.</summary>
    [TestCase("api v1 notebooks.select")]
    [TestCase("api v1 notebooks.select work --root")]
    public async Task NotebooksSelect_InvalidTargetCount_ReturnsRequestInvalid(
        string arguments)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(arguments.Split(' '));

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("request.invalid"));
        }
    }
}
