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
}
