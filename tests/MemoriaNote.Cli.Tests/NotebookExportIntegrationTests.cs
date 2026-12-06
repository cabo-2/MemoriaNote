using System.Text;
using MemoriaNote.Cli.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies safe flat text export through the production CLI entry point.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class NotebookExportIntegrationTests
{
    /// <summary>Verifies help documents the destination, target, and conflict policy.</summary>
    [Test]
    public async Task Help_DescribesExportContract()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("notebooks", "export", "--help");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardOutput, Does.Contain("Usage: mn notebooks export"));
            Assert.That(result.StandardOutput, Does.Contain("<directory>"));
            Assert.That(result.StandardOutput, Does.Contain("--notebook <notebook>"));
            Assert.That(result.StandardOutput, Does.Contain("--append-txt"));
            Assert.That(result.StandardOutput, Does.Contain("--name-conflict <policy>"));
            Assert.That(result.StandardOutput, Does.Contain("UTF-8"));
            Assert.That(result.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies default export preserves portable suffixes and encodes only their stems.</summary>
    [Test]
    public async Task Export_DefaultMode_PreservesPortableExtensions()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = await CreateAndSelectNotebookAsync(harness, "extensions");
        var repository = CreatePageRepository();
        await repository.CreatePageAsync(
            notebookPath, "README.md", "markdown", null, CancellationToken.None);
        await repository.CreatePageAsync(
            notebookPath, "A/B.md", "encoded", null, CancellationToken.None);
        await repository.CreatePageAsync(
            notebookPath, ".gitignore", "hidden", null, CancellationToken.None);
        await repository.CreatePageAsync(
            notebookPath, "memo", "fallback", null, CancellationToken.None);
        var destination = Path.Combine(harness.TemporaryDirectory, "extension-export");

        var result = await harness.RunAsync("notebooks", "export", destination);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(
                await File.ReadAllTextAsync(Path.Combine(destination, "README.md")),
                Is.EqualTo("markdown"));
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(destination, "A%2FB~mn~2~.md")),
                Is.EqualTo("encoded"));
            Assert.That(
                await File.ReadAllTextAsync(Path.Combine(destination, ".gitignore")),
                Is.EqualTo("hidden"));
            Assert.That(
                await File.ReadAllTextAsync(Path.Combine(destination, "memo.txt")),
                Is.EqualTo("fallback"));
        }
    }

    /// <summary>Verifies append mode reproduces the v0.5 complete-component mapping.</summary>
    [Test]
    public async Task Export_AppendTextExtension_ProducesV05CompatibleNames()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = await CreateAndSelectNotebookAsync(harness, "compatibility");
        var repository = CreatePageRepository();
        await repository.CreatePageAsync(
            notebookPath, "memo", "plain", null, CancellationToken.None);
        await repository.CreatePageAsync(
            notebookPath, "memo.txt", "named text", null, CancellationToken.None);
        await repository.CreatePageAsync(
            notebookPath, "A/B.md", "encoded", null, CancellationToken.None);
        var destination = Path.Combine(harness.TemporaryDirectory, "compatibility-export");

        var result = await harness.RunAsync(
            "notebooks",
            "export",
            destination,
            "--append-txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(
                await File.ReadAllTextAsync(Path.Combine(destination, "memo.txt")),
                Is.EqualTo("plain"));
            Assert.That(
                await File.ReadAllTextAsync(Path.Combine(destination, "memo.txt.txt")),
                Is.EqualTo("named text"));
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(destination, "A%2FB.md~mn~2~.txt")),
                Is.EqualTo("encoded"));
        }
    }

    /// <summary>Verifies extensionless and text-suffixed names collide or receive Page ID suffixes.</summary>
    [Test]
    public async Task Export_DefaultTextFallbackCollision_AppliesSelectedPolicy()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = await CreateAndSelectNotebookAsync(harness, "text-collision");
        var repository = CreatePageRepository();
        var plain = await repository.CreatePageAsync(
            notebookPath, "memo", "plain", null, CancellationToken.None);
        var suffixed = await repository.CreatePageAsync(
            notebookPath, "memo.txt", "suffixed", null, CancellationToken.None);
        var failedDestination = Path.Combine(
            harness.TemporaryDirectory,
            "text-collision-failed");
        var suffixedDestination = Path.Combine(
            harness.TemporaryDirectory,
            "text-collision-suffixed");

        var failed = await harness.RunAsync(
            "notebooks",
            "export",
            failedDestination);
        var succeeded = await harness.RunAsync(
            "notebooks",
            "export",
            suffixedDestination,
            "--name-conflict",
            "id-suffix");

        var plainName = "memo~id~" +
            plain.Guid.ToString("D").ToLowerInvariant() + ".txt";
        var suffixedName = "memo~id~" +
            suffixed.Guid.ToString("D").ToLowerInvariant() + ".txt";
        using (Assert.EnterMultipleScope())
        {
            Assert.That(failed.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(failed.StandardOutput, Is.Empty);
            Assert.That(Directory.Exists(failedDestination), Is.False);
            Assert.That(succeeded.ExitCode, Is.Zero, succeeded.StandardError);
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(suffixedDestination, plainName)),
                Is.EqualTo("plain"));
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(suffixedDestination, suffixedName)),
                Is.EqualTo("suffixed"));
        }
    }

    /// <summary>Verifies Page ID suffixes cannot exceed the portable byte limit.</summary>
    [Test]
    public async Task Export_IdSuffixExceedsPortableLimit_RejectsCompletePublication()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = await CreateAndSelectNotebookAsync(harness, "long-collision");
        var repository = CreatePageRepository();
        var stem = new string('a', 251);
        await repository.CreatePageAsync(
            notebookPath, stem, "plain", null, CancellationToken.None);
        await repository.CreatePageAsync(
            notebookPath, stem + ".txt", "suffixed", null, CancellationToken.None);
        var destination = Path.Combine(harness.TemporaryDirectory, "long-export");

        var result = await harness.RunAsync(
            "notebooks",
            "export",
            destination,
            "--name-conflict",
            "id-suffix");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("unique, safe file paths"));
            Assert.That(Directory.Exists(destination), Is.False);
        }
    }

    /// <summary>Verifies selected-notebook export is flat, reversible, and summarized.</summary>
    [Test]
    public async Task Export_SelectedNotebook_CreatesFlatUtf8FilesAndSummary()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = await CreateAndSelectNotebookAsync(harness, "selected");
        var repository = CreatePageRepository();
        const string expected = "Café\r\n日本語\n";
        await repository.CreatePageAsync(
            notebookPath,
            "Plan/2026",
            expected,
            "ignored/path",
            CancellationToken.None);
        var destination = Path.Combine(harness.TemporaryDirectory, "selected-export");

        var result = await harness.RunAsync("notebooks", "export", destination);

        var outputPath = Path.Combine(destination, "Plan%2F2026~mn~2~.txt");
        var bytes = await File.ReadAllBytesAsync(outputPath);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardOutput, Does.StartWith("Export completed: "));
            Assert.That(result.StandardOutput, Does.Contain($"source=\"{notebookPath}\""));
            Assert.That(result.StandardOutput, Does.Contain($"destination=\"{destination}\""));
            Assert.That(result.StandardOutput, Does.Match(@"exported=1\.\r?\n$"));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(Directory.GetDirectories(destination), Is.Empty);
            Assert.That(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), Is.False);
            Assert.That(Encoding.UTF8.GetString(bytes), Is.EqualTo(expected));
        }
    }

    /// <summary>Verifies an explicit notebook overrides current selection without changing it.</summary>
    [Test]
    public async Task Export_ExplicitNotebook_UsesSharedResolverWithoutChangingCurrent()
    {
        using var harness = new CliInProcessHarness();
        await CreateAndSelectNotebookAsync(harness, "current");
        var explicitCreate = await harness.RunAsync("create", "explicit");
        Assert.That(explicitCreate.ExitCode, Is.Zero, explicitCreate.StandardError);
        var explicitPath = Path.Combine(harness.WorkingDirectory, "explicit.mnote");
        await CreatePageRepository().CreatePageAsync(
            explicitPath,
            "Only explicit",
            "explicit text",
            null,
            CancellationToken.None);
        var destination = Path.Combine(harness.TemporaryDirectory, "explicit-export");

        var result = await harness.RunAsync(
            "notebooks",
            "export",
            destination,
            "--notebook",
            "explicit");
        var status = await harness.RunAsync("status");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardOutput, Does.Contain($"source=\"{explicitPath}\""));
            Assert.That(
                await File.ReadAllTextAsync(Path.Combine(destination, "Only explicit.txt")),
                Is.EqualTo("explicit text"));
            Assert.That(status.StandardOutput, Does.Contain("current.mnote"));
        }
    }

    /// <summary>Verifies portable path collisions use stable full Page ID suffixes.</summary>
    [Test]
    public async Task Export_IdSuffixPolicy_ExportsEveryDuplicatePage()
    {
        using var harness = new CliInProcessHarness();
        var notebookPath = await CreateAndSelectNotebookAsync(harness, "duplicates");
        var repository = CreatePageRepository();
        var first = await repository.CreatePageAsync(
            notebookPath,
            "daily",
            "first",
            null,
            CancellationToken.None);
        var second = await repository.CreatePageAsync(
            notebookPath,
            "Daily",
            "second",
            null,
            CancellationToken.None);
        var destination = Path.Combine(harness.TemporaryDirectory, "duplicate-export");

        var succeeded = await harness.RunAsync(
            "notebooks",
            "export",
            destination,
            "--name-conflict",
            "id-suffix");

        var firstName = OperatingSystem.IsWindows()
            ? "daily~id~" + first.Guid.ToString("D").ToLowerInvariant() + ".txt"
            : "daily.txt";
        var secondName = OperatingSystem.IsWindows()
            ? "Daily~id~" + second.Guid.ToString("D").ToLowerInvariant() + ".txt"
            : "Daily.txt";
        using (Assert.EnterMultipleScope())
        {
            Assert.That(succeeded.ExitCode, Is.Zero, succeeded.StandardError);
            Assert.That(succeeded.StandardOutput, Does.Contain("exported=2"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(destination, firstName)), Is.EqualTo("first"));
            Assert.That(await File.ReadAllTextAsync(Path.Combine(destination, secondName)), Is.EqualTo("second"));
        }
    }

    /// <summary>Verifies an existing path is rejected before notebook resolution and preserved.</summary>
    [Test]
    public async Task Export_ExistingDestination_ReturnsConflictWithoutResolvingNotebook()
    {
        using var harness = new CliInProcessHarness();
        var destination = Path.Combine(harness.TemporaryDirectory, "existing");
        Directory.CreateDirectory(destination);
        var existingPath = Path.Combine(destination, "keep.txt");
        await File.WriteAllTextAsync(existingPath, "keep");

        var result = await harness.RunAsync("notebooks", "export", destination);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("already exists"));
            Assert.That(await File.ReadAllTextAsync(existingPath), Is.EqualTo("keep"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies an invalid policy fails before resolving a current notebook.</summary>
    [Test]
    public async Task Export_InvalidNameConflictPolicy_ReturnsValidationBeforeTargetResolution()
    {
        using var harness = new CliInProcessHarness();
        var destination = Path.Combine(harness.TemporaryDirectory, "invalid-policy");

        var result = await harness.RunAsync(
            "notebooks",
            "export",
            destination,
            "--name-conflict",
            "rename");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("fail or id-suffix"));
            Assert.That(Directory.Exists(destination), Is.False);
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    static async Task<string> CreateAndSelectNotebookAsync(
        CliInProcessHarness harness,
        string name)
    {
        var create = await harness.RunAsync("create", name);
        Assert.That(create.ExitCode, Is.Zero, create.StandardError);
        var use = await harness.RunAsync("use", name);
        Assert.That(use.ExitCode, Is.Zero, use.StandardError);
        return Path.Combine(harness.WorkingDirectory, name + ".mnote");
    }

    static SchemaV2TestPageRepository CreatePageRepository()
    {
        return new SchemaV2TestPageRepository();
    }
}
