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

    /// <summary>Verifies a missing workspace uses workspace-specific typed details.</summary>
    [Test]
    public async Task WorkspaceStatus_MissingWorkspaceReturnsNormalizedDetails()
    {
        using var harness = new CliInProcessHarness();
        var expectedPath = Path.Combine(harness.WorkingDirectory, "absent");

        var result = await harness.RunAsync(
            "api",
            "v1",
            "workspace.status",
            "--workspace",
            "absent");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var error = document.RootElement.GetProperty("error");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.NotFound));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(error.GetProperty("code").GetString(),
                Is.EqualTo("workspace.not_found"));
            Assert.That(error.GetProperty("details").GetProperty("workspacePath").GetString(),
                Is.EqualTo(expectedPath));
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

    /// <summary>Verifies legacy notebook selection has a stable format classification.</summary>
    [Test]
    public async Task NotebooksSelect_LegacyNotebookReturnsVersionedValidation()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "legacy.mnote");
        using (var legacy = new TemporaryNotebookDatabase())
            legacy.CreateNotebook("legacy", "Legacy", notebookPath);

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.select", "legacy");
        var listed = await harness.RunAsync(
            "api", "v1", "notebooks.list");
        var humanListed = await harness.RunAsync(
            "notebooks", "list", "--long");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using var listedDocument = JsonDocument.Parse(listed.StandardOutput);
        var error = document.RootElement.GetProperty("error");
        var entry = listedDocument.RootElement.GetProperty("data")
            .GetProperty("entries")[0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(error.GetProperty("code").GetString(),
                Is.EqualTo("notebook.legacy_format"));
            Assert.That(error.GetProperty("details").GetProperty("path").GetString(),
                Is.EqualTo(notebookPath));
            Assert.That(error.GetProperty("details").GetProperty("formatVersion").GetInt64(),
                Is.EqualTo(1));
            Assert.That(listed.ExitCode, Is.Zero, listed.StandardError);
            Assert.That(entry.GetProperty("status").GetString(), Is.EqualTo("invalid"));
            Assert.That(entry.GetProperty("formatVersion").GetInt64(), Is.EqualTo(1));
            Assert.That(humanListed.ExitCode, Is.Zero, humanListed.StandardError);
            Assert.That(
                humanListed.StandardOutput,
                Does.Match(@"invalid\s+file\s+-\s+legacy\.mnote"));
            Assert.That(
                File.Exists(Path.Combine(harness.WorkingDirectory, "mn-workspace.toml")),
                Is.False);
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

    /// <summary>Verifies metadata get separates managed and extension values.</summary>
    [Test]
    public async Task MetadataGet_ReturnsLosslessManagedAndOrdinalExtensions()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "meta.mnote");
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "meta")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "meta")).ExitCode, Is.Zero);
        await SchemaV2TestNotebook.UpdateMetadataAsync(
            notebookPath,
            new Dictionary<string, string?>
            {
                ["Title"] = "API title",
                ["z-extension"] = "z-value",
                ["A-extension"] = null
            });

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.metadata.get");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        var extensions = data.GetProperty("extensions");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(data.GetProperty("notebook").GetProperty("name").GetString(),
                Is.EqualTo("meta.mnote"));
            Assert.That(data.GetProperty("notebook").GetProperty("path").GetString(),
                Is.EqualTo(notebookPath));
            Assert.That(data.GetProperty("managed").GetProperty("title").GetString(),
                Is.EqualTo("API title"));
            Assert.That(data.GetProperty("managed").GetProperty("readOnly").GetBoolean(),
                Is.False);
            Assert.That(extensions.GetArrayLength(), Is.EqualTo(2));
            Assert.That(extensions[0].GetProperty("key").GetString(),
                Is.EqualTo("A-extension"));
            Assert.That(extensions[0].GetProperty("value").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(extensions[1].GetProperty("key").GetString(),
                Is.EqualTo("z-extension"));
            Assert.That(extensions[1].GetProperty("value").GetString(),
                Is.EqualTo("z-value"));
        }
    }

    /// <summary>Verifies an explicit notebook does not read workspace selection state.</summary>
    [Test]
    public async Task MetadataGet_ExplicitNotebookIgnoresSavedSelection()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "selected")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "explicit")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "selected")).ExitCode, Is.Zero);
        File.Delete(Path.Combine(harness.WorkingDirectory, "selected.mnote"));
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "mn-workspace.toml"),
            "invalid = [");

        var result = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.metadata.get",
            "--notebook",
            "explicit");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(
                document.RootElement.GetProperty("data").GetProperty("notebook")
                    .GetProperty("name").GetString(),
                Is.EqualTo("explicit.mnote"));
        }
    }

    /// <summary>Verifies omitted notebook requires a saved selection.</summary>
    [Test]
    public async Task MetadataGet_WithoutSelection_ReturnsTypedConflict()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "api", "v1", "notebooks.metadata.get");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("workspace.selection_missing"));
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("details")
                    .GetProperty("workspacePath").GetString(),
                Is.EqualTo(harness.WorkingDirectory));
        }
    }

    /// <summary>Verifies update treats '-' literally and reports raw before/after values.</summary>
    [Test]
    public async Task MetadataUpdate_LiteralDashReportsChangedAndNoChange()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "update.mnote");
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "update")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "update")).ExitCode, Is.Zero);

        var changed = await harness.RunAsync(
            "api", "v1", "notebooks.metadata.update", "--title", "-");
        var unchanged = await harness.RunAsync(
            "api", "v1", "notebooks.metadata.update", "--title", "-");

        using var changedDocument = JsonDocument.Parse(changed.StandardOutput);
        using var unchangedDocument = JsonDocument.Parse(unchanged.StandardOutput);
        var changedData = changedDocument.RootElement.GetProperty("data");
        var unchangedData = unchangedDocument.RootElement.GetProperty("data");
        var metadata = await SchemaV2TestNotebook.GetMetadataAsync(notebookPath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed.ExitCode, Is.Zero, changed.StandardError);
            Assert.That(changedData.GetProperty("field").GetString(), Is.EqualTo("title"));
            Assert.That(changedData.GetProperty("before").GetString(), Is.EqualTo("update"));
            Assert.That(changedData.GetProperty("after").GetString(), Is.EqualTo("-"));
            Assert.That(changedData.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(unchanged.ExitCode, Is.Zero, unchanged.StandardError);
            Assert.That(unchangedData.GetProperty("before").GetString(), Is.EqualTo("-"));
            Assert.That(unchangedData.GetProperty("after").GetString(), Is.EqualTo("-"));
            Assert.That(unchangedData.GetProperty("changed").GetBoolean(), Is.False);
            Assert.That(metadata.Values["Title"], Is.EqualTo("-"));
        }
    }

    /// <summary>Verifies read-only uses fixed input tokens and storage values.</summary>
    [Test]
    public async Task MetadataUpdate_ReadOnlyReturnsRawTransitionAndDescriptor()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "access")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "access")).ExitCode, Is.Zero);

        var result = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.metadata.update",
            "--read-only",
            "true");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(data.GetProperty("field").GetString(), Is.EqualTo("read-only"));
            Assert.That(data.GetProperty("before").GetString(), Is.EqualTo("False"));
            Assert.That(data.GetProperty("after").GetString(), Is.EqualTo("True"));
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(data.GetProperty("notebook").GetProperty("readOnly").GetBoolean(),
                Is.True);
        }
    }

    /// <summary>Verifies invalid metadata requests do not mutate the notebook.</summary>
    [Test]
    public async Task MetadataUpdate_InvalidRequestsAreTypedAndAtomic()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "atomic.mnote");
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "atomic")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "atomic")).ExitCode, Is.Zero);
        var before = await harness.ReadDatabaseBytesAsync(notebookPath);

        var multiple = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.metadata.update",
            "--title",
            "changed",
            "--author",
            "changed");
        var invalidBoolean = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.metadata.update",
            "--read-only",
            "True");

        using var multipleDocument = JsonDocument.Parse(multiple.StandardOutput);
        using var invalidDocument = JsonDocument.Parse(invalidBoolean.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(multiple.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(
                multipleDocument.RootElement.GetProperty("error").GetProperty("code")
                    .GetString(),
                Is.EqualTo("request.invalid"));
            Assert.That(invalidBoolean.ExitCode,
                Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(
                invalidDocument.RootElement.GetProperty("error").GetProperty("code")
                    .GetString(),
                Is.EqualTo("metadata.invalid_change"));
            Assert.That(
                invalidDocument.RootElement.GetProperty("error").GetProperty("details")
                    .GetProperty("field").GetString(),
                Is.EqualTo("read-only"));
            Assert.That(await harness.ReadDatabaseBytesAsync(notebookPath), Is.EqualTo(before));
        }
    }
}
