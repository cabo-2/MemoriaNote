using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>
/// Verifies notebook creation through the production CLI entry point.
/// </summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class CreateNotebookIntegrationTests
{
    /// <summary>
    /// Verifies that create writes a current live notebook relative to the working directory.
    /// </summary>
    [Test]
    public async Task Create_InCurrentDirectory_CreatesVerifiedNotebookWithoutConfiguration()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");

        var result = await harness.RunAsync("create", "work");

        var metadata = await SchemaV2TestNotebook.GetMetadataAsync(notebookPath);
        var identity = await SchemaV2TestNotebook.ReadIdentityAsync(notebookPath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardOutput, Does.Contain(notebookPath));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(File.Exists(notebookPath), Is.True);
            Assert.That(metadata.Values["Title"], Is.EqualTo("work"));
            Assert.That(metadata.Values.ContainsKey("Name"), Is.False);
            Assert.That(metadata.Values.ContainsKey("Version"), Is.False);
            Assert.That(identity.ApplicationId, Is.EqualTo(0x6A43DE53));
            Assert.That(identity.UserVersion, Is.EqualTo(2));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
            Assert.That(
                File.Exists(Path.Combine(
                    harness.WorkingDirectory,
                    "mn-workspace.toml")),
                Is.False);
        }
    }

    /// <summary>
    /// Verifies that the global workspace option changes the base of a relative notebook path.
    /// </summary>
    [Test]
    public async Task Create_WithWorkspace_CreatesRelativeToExplicitWorkspace()
    {
        using var harness = new CliInProcessHarness();
        var workspacePath = Path.Combine(harness.WorkingDirectory, "notes");
        Directory.CreateDirectory(workspacePath);

        var result = await harness.RunAsync(
            "--workspace",
            "notes",
            "create",
            "work.mnote");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(
                File.Exists(Path.Combine(workspacePath, "work.mnote")),
                Is.True);
            Assert.That(
                File.Exists(Path.Combine(harness.WorkingDirectory, "work.mnote")),
                Is.False);
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies that create help documents its required file and global workspace.</summary>
    [Test]
    public async Task CreateHelp_DescribesNotebookAndWorkspaceArguments()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("create", "--help");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardOutput, Does.Contain("Usage: mn create"));
            Assert.That(result.StandardOutput, Does.Contain("<notebook>"));
            Assert.That(result.StandardOutput, Does.Contain("--workspace <directory>"));
            Assert.That(result.StandardOutput, Does.Contain(".mnote"));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies that create reports its required notebook argument as invalid input.</summary>
    [Test]
    public async Task Create_WithoutNotebookFile_ReturnsValidationFailure()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("create");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo(2));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("notebook is required"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies that create never replaces an existing output file.</summary>
    [Test]
    public async Task Create_WhenFileExists_PreservesFileAndReturnsConflict()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        const string existingContent = "not a notebook";
        await File.WriteAllTextAsync(notebookPath, existingContent);

        var result = await harness.RunAsync("create", "work.mnote");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo(4));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.StartWith("Error: "));
            Assert.That(
                await File.ReadAllTextAsync(notebookPath),
                Is.EqualTo(existingContent));
        }
    }

    /// <summary>Verifies that create rejects a non-live-notebook extension.</summary>
    [Test]
    public async Task Create_WithInvalidExtension_ReturnsValidationFailure()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("create", "work.db");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo(2));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain(".mnote"));
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
        }
    }

    /// <summary>Verifies that create cannot escape the selected workspace.</summary>
    [Test]
    public async Task Create_OutsideWorkspace_ReturnsValidationFailure()
    {
        using var harness = new CliInProcessHarness();
        var workspacePath = Path.Combine(harness.WorkingDirectory, "notes");
        Directory.CreateDirectory(workspacePath);

        var result = await harness.RunAsync(
            "--workspace",
            workspacePath,
            "create",
            "../outside.mnote");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo(2));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("without path separators"));
            Assert.That(
                File.Exists(Path.Combine(harness.WorkingDirectory, "outside.mnote")),
                Is.False);
        }
    }

    /// <summary>Verifies that create reports a missing workspace as not found.</summary>
    [Test]
    public async Task Create_WithMissingWorkspace_ReturnsNotFound()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "--workspace",
            "missing",
            "create",
            "work.mnote");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo(3));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(
                result.StandardError,
                Is.EqualTo(
                    "Error: The workspace directory does not exist: " +
                    $"{CliMessage.Quote(Path.Combine(
                        harness.WorkingDirectory,
                        "missing"))}." +
                    Environment.NewLine));
        }
    }

    /// <summary>Verifies that create maps an unavailable output path to storage failure.</summary>
    [Test]
    public async Task Create_WhenOutputPathIsDirectory_ReturnsConflict()
    {
        using var harness = new CliInProcessHarness();
        var outputPath = Path.Combine(harness.WorkingDirectory, "blocked.mnote");
        Directory.CreateDirectory(outputPath);

        var result = await harness.RunAsync("create", "blocked.mnote");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.StartWith("Error: "));
            Assert.That(Directory.Exists(outputPath), Is.True);
        }
    }
}
