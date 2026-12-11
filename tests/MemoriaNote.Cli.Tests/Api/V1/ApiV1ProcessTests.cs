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

    /// <summary>Verifies unimplemented and malformed leaves cannot claim JSON framing.</summary>
    [TestCase("api v2 workspace.status")]
    [TestCase("api v1 pages.get")]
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
