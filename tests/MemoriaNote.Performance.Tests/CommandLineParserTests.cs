using MemoriaNote.Performance.CommandLine;

namespace MemoriaNote.Performance.Tests;

/// <summary>Verifies the harness command-line contract.</summary>
[TestFixture]
public sealed class CommandLineParserTests
{
    /// <summary>Verifies an empty invocation displays help.</summary>
    [Test]
    public void Parse_EmptyArguments_ReturnsHelp()
    {
        Assert.That(CommandLineParser.Parse([]), Is.TypeOf<HelpCommand>());
    }

    /// <summary>Verifies scenario selection is repeatable without allowing duplicate scalar options.</summary>
    [Test]
    public void Parse_RunWithRepeatedScenario_PreservesSelection()
    {
        var command = (RunCommand)CommandLineParser.Parse(
        [
            "run",
            "--scenario-manifest", "scenarios.json",
            "--executable", "mn",
            "--artifact-id", "artifact",
            "--product-version", "1.0.0",
            "--source-commit", "abcdef0",
            "--rid", "linux-x64",
            "--deployment-kind", "self-contained",
            "--artifact-input-kind", "publish-directory",
            "--scenario-support-level", "test",
            "--environment-label", "local",
            "--output", "result.json",
            "--dataset-archive", "fixture.zip",
            "--fixture-descriptor", "fixture.json",
            "--zsh-executable", "/usr/bin/zsh",
            "--completion-script", "_mn",
            "--zsh-driver", "driver.zsh",
            "--completion-protocol-version", "1",
            "--zsh-version", "zsh 5.9",
            "--scenario", "first",
            "--scenario", "second"
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(command.Options.ScenarioIds, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(command.Options.ScenarioSupportLevel, Is.EqualTo("test"));
            Assert.That(command.Options.DatasetArchivePath, Is.EqualTo("fixture.zip"));
            Assert.That(command.Options.FixtureDescriptorPath, Is.EqualTo("fixture.json"));
            Assert.That(command.Options.ZshExecutablePath, Is.EqualTo("/usr/bin/zsh"));
            Assert.That(command.Options.CompletionScriptPath, Is.EqualTo("_mn"));
            Assert.That(command.Options.ZshDriverPath, Is.EqualTo("driver.zsh"));
            Assert.That(command.Options.CompletionProtocolVersion, Is.EqualTo(1));
            Assert.That(command.Options.ZshVersion, Is.EqualTo("zsh 5.9"));
        }
    }

    /// <summary>Verifies the completion protocol version is a positive integer.</summary>
    [Test]
    public void Parse_RunWithInvalidCompletionProtocol_IsRejected()
    {
        Assert.That(
            () => CommandLineParser.Parse(
            [
                "run",
                "--scenario-manifest", "scenarios.json",
                "--executable", "mn",
                "--artifact-id", "artifact",
                "--product-version", "1.0.0",
                "--source-commit", "abcdef0",
                "--rid", "linux-x64",
                "--deployment-kind", "native-aot",
                "--artifact-input-kind", "extracted-archive",
                "--scenario-support-level", "phase-17",
                "--environment-label", "local",
                "--output", "result.json",
                "--completion-protocol-version", "0"
            ]),
            Throws.TypeOf<CommandLineException>()
                .With.Message.Contains("positive integer"));
    }

    /// <summary>Verifies a required option omission is a usage error.</summary>
    [Test]
    public void Parse_RunWithoutRequiredOptions_IsRejected()
    {
        Assert.That(
            () => CommandLineParser.Parse(["run"]),
            Throws.TypeOf<CommandLineException>()
                .With.Message.Contains("--scenario-manifest"));
    }
}
