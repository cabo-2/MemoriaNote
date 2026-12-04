using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies XCLI-1410 through the production CLI entry point.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class PageTagWorkflowIntegrationTests
{
    private const string EditedTextEnvironmentVariable =
        "MEMORIA_NOTE_TEST_EDITOR_TEXT";

    /// <summary>Verifies ls filters before limit and renders the explicit tag-set projection.</summary>
    [Test]
    public async Task Ls_TagFiltersAndProjection_UseCanonicalTagSets()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Alpha",
            "shared",
            ["slash\\value", "project A", "active", "quote\"value", "$value"]);
        await SchemaV2TestNotebook.CreatePageAsync(path, "Beta", "shared", ["active"]);
        await SchemaV2TestNotebook.CreatePageAsync(path, "Gamma", "shared", []);
        await SchemaV2TestNotebook.CreatePageAsync(path, "Other", "shared", ["project A"]);

        var filtered = await harness.RunAsync(
            "ls",
            "--tag", "project*",
            "--tag", "act*",
            "--limit", "1",
            "--show-tags",
            "A*");
        var untagged = await harness.RunAsync("ls", "--untagged");
        var longWithTags = await harness.RunAsync(
            "ls", "--long", "--show-tags", "--tag", "active");
        var longWithoutTags = await harness.RunAsync("ls", "--long", "--limit", "1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(filtered.ExitCode, Is.Zero, filtered.StandardError);
            Assert.That(
                Lines(filtered.StandardOutput),
                Is.EqualTo(new[]
                {
                    "Alpha  {\"\\$value\" \"active\" \"project A\" " +
                    "\"quote\\\"value\" \"slash\\\\value\"}"
                }));
            Assert.That(Lines(untagged.StandardOutput), Is.EqualTo(new[] { "Gamma" }));
            Assert.That(longWithTags.StandardOutput, Does.Contain("NAME  PAGE-TAGS"));
            Assert.That(longWithTags.StandardOutput,
                Does.Contain("Alpha  {\"\\$value\" \"active\" \"project A\""));
            Assert.That(longWithTags.StandardOutput, Does.Contain(" {} "));
            Assert.That(longWithoutTags.StandardOutput, Does.Not.Contain("PAGE-TAGS"));
            Assert.That(longWithoutTags.StandardOutput,
                Does.EndWith("Alpha" + Environment.NewLine));
            Assert.That(filtered.StandardError, Is.Empty);
            Assert.That(untagged.StandardError, Is.Empty);
            Assert.That(longWithTags.StandardError, Is.Empty);
            Assert.That(longWithoutTags.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies find combines body, name, and each tag condition before limit.</summary>
    [Test]
    public async Task Find_NameBodyAndTags_AreCombinedWithAnd()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(path, "A-first", "shared body", []);
        var beta = await SchemaV2TestNotebook.CreatePageAsync(
            path, "B-target", "shared body", ["active", "project A"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            path, "B-other", "different", ["active", "project A"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            path, "C-other", "shared body", ["active"]);

        var result = await harness.RunAsync(
            "find",
            "shared",
            "--name", "B*",
            "--tag", "active",
            "--tag", "project*",
            "--limit", "1",
            "--no-snippet");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(Lines(result.StandardOutput),
                Is.EqualTo(new[] { $"{beta.PageId} B-target" }));
            Assert.That(result.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies exact target mismatch blocks output, editor, prompt, and mutation.</summary>
    [Test]
    public async Task ExactCommands_TagMismatch_HasNoSideEffects()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var page = await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Target",
            "original body",
            ["active", "project A"]);
        await SchemaV2TestNotebook.CreatePageAsync(path, "Loose", "loose body", []);
        var missingEditor = Path.Combine(harness.TemporaryDirectory, "missing-editor");

        var catMatch = await harness.RunAsync("cat", "--tag", "project*", "Target");
        var catById = await harness.RunAsync(
            "cat", "--id", page.PageId.ToString(), "--tag", "active");
        var catMismatch = await harness.RunAsync("cat", "--tag", "missing", "Target");
        var editMismatch = await harness.RunAsync(
            "edit", "--tag", "missing", "--editor", missingEditor, "Target");
        var renameMismatch = await harness.RunAsync(
            "rename", "--tag", "missing", "Target", "Renamed");
        var deleteMismatch = await harness.RunAsync(
            "delete", "--tag", "missing", "Target");
        var untaggedMatch = await harness.RunAsync("cat", "--untagged", "Loose");
        var after = await SchemaV2TestNotebook.FindByIdAsync(path, page.PageId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(catMatch.ExitCode, Is.Zero);
            Assert.That(catMatch.StandardOutput, Is.EqualTo("original body"));
            Assert.That(catById.ExitCode, Is.Zero);
            Assert.That(catById.StandardOutput, Is.EqualTo("original body"));
            AssertMismatch(catMismatch);
            AssertMismatch(editMismatch);
            AssertMismatch(renameMismatch);
            AssertMismatch(deleteMismatch);
            Assert.That(untaggedMatch.ExitCode, Is.Zero);
            Assert.That(untaggedMatch.StandardOutput, Is.EqualTo("loose body"));
            Assert.That(after, Is.Not.Null);
            Assert.That(after!.Name, Is.EqualTo("Target"));
            Assert.That(after.Text, Is.EqualTo("original body"));
            Assert.That(after.Revision, Is.EqualTo(1));
        }
    }

    /// <summary>Verifies new stores canonical literal initial tags atomically.</summary>
    [Test]
    public async Task New_InitialTags_AreLiteralCanonicalAndValidatedBeforeEditor()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        harness.SetEnvironmentVariable("EDITOR", harness.TestEditorExecutablePath);
        harness.ConfigureEnvironmentEditor();
        harness.SetEnvironmentVariable(EditedTextEnvironmentVariable, "created body");

        var created = await harness.RunAsync(
            "new",
            "Tagged",
            "--tag", "project-*",
            "--tag", "alpha",
            "--tag", "alpha");
        var page = await SchemaV2TestNotebook.FindByNameAsync(path, "Tagged");

        harness.SetEnvironmentVariable(
            "EDITOR",
            Path.Combine(harness.TemporaryDirectory, "missing-editor"));
        var invalid = await harness.RunAsync("new", "Invalid", "--tag", " bad");
        var invalidPage = await SchemaV2TestNotebook.FindByNameAsync(path, "Invalid");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created.ExitCode, Is.Zero, created.StandardError);
            Assert.That(page, Is.Not.Null);
            Assert.That(page!.Text, Is.EqualTo("created body"));
            Assert.That(page.Tags, Is.EqualTo(new[] { "alpha", "project-*" }));
            Assert.That(invalid.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalid.StandardOutput, Is.Empty);
            Assert.That(invalid.StandardError, Does.Contain("tag label is invalid"));
            Assert.That(invalidPage, Is.Null);
        }
    }

    /// <summary>Verifies invalid filter combinations fail before workspace resolution.</summary>
    [Test]
    public async Task TagFilterConflict_IsRejectedBeforeWorkspaceResolution()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("ls", "--tag", "active", "--untagged");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("cannot be used together"));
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

    private static void AssertMismatch(CliInProcessResult result)
    {
        Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
        Assert.That(result.StandardOutput, Is.Empty);
        Assert.That(result.StandardError, Does.Contain("tag conditions"));
    }

    private static string[] Lines(string output) => output.Split(
        new[] { '\r', '\n' },
        StringSplitOptions.RemoveEmptyEntries);
}
