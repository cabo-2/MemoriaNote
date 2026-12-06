using System.Text;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies one-file page creation through the production CLI entry point.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class PagePutIntegrationTests
{
    /// <summary>Verifies the leaf name, exact text, and canonical literal tags are stored.</summary>
    [Test]
    public async Task Put_DefaultNameAndTags_CreatesOneAtomicPage()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var sourcePath = Path.Combine(harness.WorkingDirectory, "notes.md");
        const string text = "first\r\nsecond\n";
        await File.WriteAllBytesAsync(
            sourcePath,
            Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray());

        var result = await harness.RunAsync(
            "put",
            "notes.md",
            "--tag", "project-*",
            "--tag", "alpha",
            "--tag", "alpha");
        var page = await SchemaV2TestNotebook.FindByNameAsync(notebookPath, "notes.md");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain("Put completed:"));
            Assert.That(result.StandardOutput, Does.Contain("page=\"notes.md\""));
            Assert.That(result.StandardOutput, Does.Contain("tags=2"));
            Assert.That(page, Is.Not.Null);
            Assert.That(page!.Text, Is.EqualTo(text));
            Assert.That(page.Tags, Is.EqualTo(new[] { "alpha", "project-*" }));
            Assert.That(page.Revision, Is.EqualTo(1));
            Assert.That(result.StandardOutput, Does.Contain(page.PageId.Value.ToString("D")));
        }
    }

    /// <summary>Verifies --name completely replaces the physical leaf name.</summary>
    [Test]
    public async Task Put_NameOverride_UsesExactLogicalName()
    {
        using var harness = await CreateHarnessAsync();
        var sourcePath = Path.Combine(harness.WorkingDirectory, "physical.txt");
        await File.WriteAllTextAsync(sourcePath, "body");

        var result = await harness.RunAsync(
            "put",
            sourcePath,
            "--name",
            "Logical.md");
        var logical = await SchemaV2TestNotebook.FindByNameAsync(
            Path.Combine(harness.WorkingDirectory, "work.mnote"),
            "Logical.md");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(logical, Is.Not.Null);
            Assert.That(logical!.Text, Is.EqualTo("body"));
            Assert.That(logical.Tags, Is.Empty);
        }
    }

    /// <summary>Verifies a name conflict leaves the original page unchanged.</summary>
    [Test]
    public async Task Put_ExistingPage_ReturnsConflictWithoutChangingPage()
    {
        using var harness = await CreateHarnessAsync();
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var sourcePath = Path.Combine(harness.WorkingDirectory, "same.txt");
        await File.WriteAllTextAsync(sourcePath, "first");
        var first = await harness.RunAsync("put", sourcePath, "--tag", "original");
        await File.WriteAllTextAsync(sourcePath, "replacement");

        var second = await harness.RunAsync("put", sourcePath, "--tag", "new");
        var page = await SchemaV2TestNotebook.FindByNameAsync(notebookPath, "same.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.ExitCode, Is.Zero, first.StandardError);
            Assert.That(second.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(second.StandardOutput, Is.Empty);
            Assert.That(second.StandardError, Does.Contain("already exists"));
            Assert.That(page, Is.Not.Null);
            Assert.That(page!.Text, Is.EqualTo("first"));
            Assert.That(page.Tags, Is.EqualTo(new[] { "original" }));
            Assert.That(page.Revision, Is.EqualTo(1));
        }
    }

    /// <summary>Verifies invalid UTF-8 and non-regular sources create no page.</summary>
    [Test]
    public async Task Put_InvalidUtf8AndDirectory_ReturnValidationWithoutPages()
    {
        using var harness = await CreateHarnessAsync();
        var invalidPath = Path.Combine(harness.WorkingDirectory, "invalid.txt");
        await File.WriteAllBytesAsync(invalidPath, [0x61, 0xc3, 0x28]);

        var invalid = await harness.RunAsync("put", invalidPath);
        var directory = await harness.RunAsync(
            "put",
            harness.WorkingDirectory,
            "--name",
            "Directory");
        var pages = await SchemaV2TestNotebook.ListAsync(
            Path.Combine(harness.WorkingDirectory, "work.mnote"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(invalid.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalid.StandardError, Does.Contain("valid UTF-8"));
            Assert.That(directory.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(directory.StandardError, Does.Contain("regular file"));
            Assert.That(pages, Is.Empty);
        }
    }

    /// <summary>Verifies invalid labels and page names fail before notebook resolution.</summary>
    [Test]
    public async Task Put_InvalidLogicalInput_FailsBeforeWorkspaceResolution()
    {
        using var harness = new CliInProcessHarness();
        var sourcePath = Path.Combine(harness.WorkingDirectory, "source.txt");
        await File.WriteAllTextAsync(sourcePath, "body");

        var invalidTag = await harness.RunAsync(
            "put",
            sourcePath,
            "--tag",
            " bad");
        var invalidName = await harness.RunAsync(
            "put",
            sourcePath,
            "--name",
            new string('x', 256));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(invalidTag.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalidTag.StandardError, Does.Contain("tag label is invalid"));
            Assert.That(invalidName.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalidName.StandardError, Does.Contain("at most 255"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies a logical read-only notebook rejects creation.</summary>
    [Test]
    public async Task Put_ReadOnlyNotebook_ReturnsConflictWithoutCreatingPage()
    {
        using var harness = await CreateHarnessAsync();
        var sourcePath = Path.Combine(harness.WorkingDirectory, "readonly.txt");
        await File.WriteAllTextAsync(sourcePath, "body");
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.UpdateMetadataAsync(
            notebookPath,
            new Dictionary<string, string?> { ["ReadOnly"] = "True" });

        var result = await harness.RunAsync("put", sourcePath);
        var page = await SchemaV2TestNotebook.FindByNameAsync(
            notebookPath,
            "readonly.txt");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("read-only"));
            Assert.That(page, Is.Null);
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
