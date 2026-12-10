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

    /// <summary>Verifies unimplemented and malformed leaves cannot claim JSON framing.</summary>
    [TestCase("api v2 workspace.status")]
    [TestCase("api v1 workspace.status")]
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
