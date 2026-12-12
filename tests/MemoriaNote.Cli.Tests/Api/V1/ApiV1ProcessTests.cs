using System.Text.Json;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies the initial API v1 namespace at the raw process boundary.</summary>
[TestFixture]
[Category("Process")]
public sealed class ApiV1ProcessTests
{
    /// <summary>Verifies namespace help is successful human text on stdout only.</summary>
    [TestCase("api")]
    [TestCase("api v1")]
    public async Task NamespaceHelp_WritesHumanTextToStdoutOnly(string commandPath)
    {
        using var harness = new CliProcessHarness();

        var result = await harness.RunAsync(
            commandPath.Split(' ').Append("--help").ToArray());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardOutput, Does.Contain($"Usage: mn {commandPath}"));
            Assert.That(result.StandardOutput, Does.Not.Contain("memorianote.cli-api"));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutputBytes.Take(3),
                Is.Not.EqualTo(new byte[] { 0xef, 0xbb, 0xbf }));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.TemporaryDirectory),
                Is.Empty);
        }
    }

    /// <summary>Verifies the status leaf writes one complete JSON document.</summary>
    [Test]
    public async Task WorkspaceStatus_AtRoot_WritesVersionedJson()
    {
        using var harness = new CliProcessHarness();

        var result = await harness.RunAsync("api", "v1", "workspace.status");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var root = document.RootElement;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutputBytes[0], Is.EqualTo((byte)'{'));
            Assert.That(result.StandardOutputBytes[^1], Is.EqualTo((byte)'\n'));
            Assert.That(root.GetProperty("operation").GetString(),
                Is.EqualTo("workspace.status"));
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo("success"));
            Assert.That(root.GetProperty("data").GetProperty("workspacePath").GetString(),
                Is.EqualTo(harness.WorkingDirectory));
            Assert.That(root.GetProperty("data").GetProperty("status").GetString(),
                Is.EqualTo("root"));
            Assert.That(root.GetProperty("data").GetProperty("formatVersion").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
        }
    }

    /// <summary>Verifies create, select, update, and get across process boundaries.</summary>
    [Test]
    public async Task NotebookWorkflow_AcrossProcesses_PreservesJsonContract()
    {
        using var harness = new CliProcessHarness();

        var created = await harness.RunAsync(
            "api", "v1", "notebooks.create", "process");
        var selected = await harness.RunAsync(
            "api", "v1", "notebooks.select", "process");
        var updated = await harness.RunAsync(
            "api",
            "v1",
            "notebooks.metadata.update",
            "--description",
            "日本語 metadata");
        var loaded = await harness.RunAsync(
            "api", "v1", "notebooks.metadata.get");

        using var createdDocument = JsonDocument.Parse(created.StandardOutput);
        using var selectedDocument = JsonDocument.Parse(selected.StandardOutput);
        using var updatedDocument = JsonDocument.Parse(updated.StandardOutput);
        using var loadedDocument = JsonDocument.Parse(loaded.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(created.ExitCode, Is.Zero, created.StandardError);
            Assert.That(selected.ExitCode, Is.Zero, selected.StandardError);
            Assert.That(updated.ExitCode, Is.Zero, updated.StandardError);
            Assert.That(loaded.ExitCode, Is.Zero, loaded.StandardError);
            Assert.That(created.StandardError, Is.Empty);
            Assert.That(selected.StandardError, Is.Empty);
            Assert.That(updated.StandardError, Is.Empty);
            Assert.That(loaded.StandardError, Is.Empty);
            Assert.That(
                createdDocument.RootElement.GetProperty("operation").GetString(),
                Is.EqualTo("notebooks.create"));
            Assert.That(
                selectedDocument.RootElement.GetProperty("data").GetProperty("changed")
                    .GetBoolean(),
                Is.True);
            Assert.That(
                updatedDocument.RootElement.GetProperty("data").GetProperty("after")
                    .GetString(),
                Is.EqualTo("日本語 metadata"));
            Assert.That(
                loadedDocument.RootElement.GetProperty("data").GetProperty("managed")
                    .GetProperty("description").GetString(),
                Is.EqualTo("日本語 metadata"));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies unimplemented and malformed leaves cannot claim JSON framing.</summary>
    [TestCase("api v2 workspace.status")]
    [TestCase("api v1 notebooks.migrate")]
    [TestCase("api v1 workspace status")]
    public async Task UnknownBoundary_WritesNoJsonBytesAndReturnsValidation(
        string arguments)
    {
        using var harness = new CliProcessHarness();

        var result = await harness.RunAsync(arguments.Split(' '));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutputBytes, Is.Empty);
            Assert.That(result.StandardError, Is.Not.Empty);
            Assert.That(result.StandardError, Does.Not.Contain("memorianote.cli-api"));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
        }
    }
}
