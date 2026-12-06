using System.Text;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies one-page file publication through the production CLI entry point.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class PageGetIntegrationTests
{
    /// <summary>Verifies tag options before arguments publish exact BOM-free page text.</summary>
    [Test]
    public async Task Get_TagPreconditionsBeforeArguments_PublishesExactBody()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        const string text = "first\r\n日本語\n";
        var page = await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Tagged Page",
            text,
            ["active", "project-a"]);

        var result = await harness.RunAsync(
            "get",
            "--tag", "active",
            "--tag", "project-*",
            "Tagged Page",
            "tagged.md");
        var path = Path.Combine(harness.WorkingDirectory, "tagged.md");
        var bytes = await File.ReadAllBytesAsync(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain("Get completed:"));
            Assert.That(result.StandardOutput, Does.Contain("page=\"Tagged Page\""));
            Assert.That(result.StandardOutput, Does.Contain(page.PageId.Value.ToString("D")));
            Assert.That(result.StandardOutput, Does.Contain("destination="));
            Assert.That(result.StandardOutput, Does.Not.Contain(text));
            Assert.That(bytes, Is.EqualTo(Encoding.UTF8.GetBytes(text)));
        }
    }

    /// <summary>Verifies options after arguments are accepted and untagged uses authoritative tags.</summary>
    [Test]
    public async Task Get_UntaggedAfterArguments_PublishesMatchingPage()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Loose",
            "loose body",
            []);

        var result = await harness.RunAsync(
            "get",
            "Loose",
            "loose.txt",
            "--untagged");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(harness.WorkingDirectory, "loose.txt")),
                Is.EqualTo("loose body"));
        }
    }

    /// <summary>Verifies tag mismatch blocks temporary and final output creation.</summary>
    [Test]
    public async Task Get_TagMismatch_ReturnsConflictWithoutPublication()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Tagged",
            "secret body",
            ["active"]);
        var path = Path.Combine(harness.WorkingDirectory, "mismatch.txt");

        var result = await harness.RunAsync(
            "get",
            "Tagged",
            path,
            "--tag",
            "missing");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("tag conditions"));
            Assert.That(File.Exists(path), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory)
                    .Select(Path.GetFileName),
                Has.None.StartsWith(".mn-get-"));
        }
    }

    /// <summary>Verifies existing destinations are preserved and missing parents are not created.</summary>
    [Test]
    public async Task Get_ExistingDestinationAndMissingParent_ClassifiesFailures()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(notebookPath, "Page", "new body");
        var existingPath = Path.Combine(harness.WorkingDirectory, "existing.txt");
        await File.WriteAllTextAsync(existingPath, "original");
        var missingParent = Path.Combine(harness.WorkingDirectory, "missing");

        var existing = await harness.RunAsync("get", "Page", existingPath);
        var missing = await harness.RunAsync(
            "get",
            "Page",
            Path.Combine(missingParent, "output.txt"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(existing.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(existing.StandardOutput, Is.Empty);
            Assert.That(existing.StandardError, Does.Contain("already exists"));
            Assert.That(await File.ReadAllTextAsync(existingPath), Is.EqualTo("original"));
            Assert.That(missing.ExitCode, Is.EqualTo((int)CliExitCode.NotFound));
            Assert.That(missing.StandardOutput, Is.Empty);
            Assert.That(missing.StandardError, Does.Contain("parent directory"));
            Assert.That(Directory.Exists(missingParent), Is.False);
        }
    }

    /// <summary>Verifies get remains available for read-only notebooks and does not mutate a page.</summary>
    [Test]
    public async Task Get_ReadOnlyNotebook_PublishesWithoutChangingPage()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var before = await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Read only",
            "body",
            ["tag"]);
        await SchemaV2TestNotebook.UpdateMetadataAsync(
            notebookPath,
            new Dictionary<string, string?> { ["ReadOnly"] = "True" });

        var result = await harness.RunAsync("get", "Read only", "readonly.txt");
        var after = await SchemaV2TestNotebook.FindByNameAsync(notebookPath, "Read only");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(harness.WorkingDirectory, "readonly.txt")),
                Is.EqualTo("body"));
            Assert.That(after, Is.Not.Null);
            Assert.That(after!.PageId.Value, Is.EqualTo(before.PageId.Value));
            Assert.That(after.Revision, Is.EqualTo(before.Revision));
            Assert.That(after.CreateTimeUtc, Is.EqualTo(before.CreateTimeUtc));
            Assert.That(after.UpdateTimeUtc, Is.EqualTo(before.UpdateTimeUtc));
            Assert.That(after.Tags, Is.EqualTo(before.Tags));
            Assert.That(after.Text, Is.EqualTo(before.Text));
        }
    }

    /// <summary>Verifies a missing exact page leaves the destination absent.</summary>
    [Test]
    public async Task Get_MissingPage_ReturnsNotFoundWithoutPublication()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "missing.txt");

        var result = await harness.RunAsync("get", "Missing", path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.NotFound));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("No page matched"));
            Assert.That(File.Exists(path), Is.False);
        }
    }

    /// <summary>Verifies mutually exclusive tag options fail before workspace resolution.</summary>
    [Test]
    public async Task Get_ConflictingTagOptions_FailBeforeWorkspaceResolution()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "get",
            "--tag",
            "active",
            "--untagged",
            "Page",
            "output.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("cannot be used together"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies get exposes name-only selection and does not accept --id.</summary>
    [Test]
    public async Task Get_HelpAndParser_ExposeNameOnlyTarget()
    {
        using var harness = new CliInProcessHarness();

        var help = await harness.RunAsync("get", "--help");
        var byId = await harness.RunAsync(
            "get",
            "--id",
            "abcd",
            "output.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(help.ExitCode, Is.Zero);
            Assert.That(help.StandardOutput, Does.Contain("<page-name> <file>"));
            Assert.That(help.StandardOutput, Does.Contain("--tag <tag-pattern>"));
            Assert.That(help.StandardOutput, Does.Contain("--untagged"));
            Assert.That(help.StandardOutput, Does.Contain("--notebook <notebook>"));
            Assert.That(help.StandardOutput, Does.Not.Contain("--id"));
            Assert.That(byId.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(byId.StandardOutput, Is.Empty);
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    private static async Task<CliInProcessHarness> CreateHarnessAsync()
    {
        var harness = new CliInProcessHarness();
        var create = await harness.RunAsync("create", "work.mnote");
        var use = await harness.RunAsync("use", "work");
        if (create.ExitCode != 0 || use.ExitCode != 0)
        {
            harness.Dispose();
            throw new InvalidOperationException(create.StandardError + use.StandardError);
        }
        return harness;
    }
}
