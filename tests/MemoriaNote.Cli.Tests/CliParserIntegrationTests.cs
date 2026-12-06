using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies parser-only contracts through the production CLI entry point.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class CliParserIntegrationTests
{
    /// <summary>Verifies undocumented System.CommandLine help aliases stay unavailable.</summary>
    [TestCase("-h")]
    [TestCase("-?")]
    [TestCase("/h")]
    [TestCase("/?")]
    public async Task AdditionalHelpAlias_IsUnrecognized(string alias)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(alias);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain(alias));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies response-file expansion is not added by the parser migration.</summary>
    [Test]
    public async Task ResponseFileToken_IsAnUnrecognizedCommand()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("@arguments.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("@arguments.txt"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies POSIX short-option bundling is not added by the migration.</summary>
    [Test]
    public async Task PosixOptionBundle_IsUnrecognized()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("notebooks", "list", "-ll");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("-ll"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies required and mutually exclusive inputs fail before execution.</summary>
    [TestCase("create", "notebook is required")]
    [TestCase("use", "exactly one of <notebook> or --root")]
    [TestCase("notebooks restore", "--target <notebook>")]
    [TestCase("notebooks import", "import directory")]
    [TestCase("notebooks export", "export directory")]
    [TestCase("edit", "exactly one of <page-name> or --id")]
    [TestCase("new", "A page name is required")]
    [TestCase("put", "An input file is required")]
    [TestCase("get", "A page name is required")]
    [TestCase("cat", "exactly one of <page-name> or --id")]
    [TestCase("rename", "either <page-name> <new-name> or --id")]
    [TestCase("delete --force", "exactly one of <page-name> or --id")]
    public async Task MissingRequiredInput_ReturnsParserValidation(
        string arguments,
        string expectedDiagnostic)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(arguments.Split(' '));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain(expectedDiagnostic).IgnoreCase);
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies config does not accept a workspace option it does not use.</summary>
    [Test]
    public async Task Config_WithWorkspaceOption_IsUnrecognized()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "config",
            "--workspace",
            harness.WorkingDirectory);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(
                result.StandardError,
                Does.StartWith("Error: Unrecognized option '--workspace'"));
            Assert.That(result.StandardError, Does.Contain("--help"));
            Assert.That(result.StandardOutput, Is.Empty);
        }
    }

    /// <summary>Verifies ls rejects unsupported sort values before resolving a notebook.</summary>
    [Test]
    public async Task Ls_WithInvalidSort_ReturnsParserValidation()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("ls", "--sort", "relevance");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(
                result.StandardError,
                Does.Contain("Sort must be name, updated, or created."));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
        }
    }

    /// <summary>Verifies ls accepts at most one positional page-name pattern.</summary>
    [Test]
    public async Task Ls_WithMultiplePatterns_ReturnsParserValidation()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("ls", "first-*", "second-*");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("second-*"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies removed legacy commands are unknown and have no side effects.</summary>
    [TestCase("work")]
    [TestCase("import")]
    [TestCase("export")]
    [TestCase("list")]
    public async Task RemovedLegacyCommand_IsUnrecognizedWithoutCreatingConfiguration(
        string command)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(command);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(
                result.StandardError,
                Does.StartWith(
                    $"Error: Unrecognized command or argument '{command}'"));
            Assert.That(result.StandardError, Does.Contain("--help"));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
        }
    }
}
