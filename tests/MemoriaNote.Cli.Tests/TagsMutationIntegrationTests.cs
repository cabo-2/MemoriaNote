using MemoriaNote.Cli.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the XCLI-1420 page-tag mutation commands.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class TagsMutationIntegrationTests
{
    /// <summary>Verifies add, remove, replace, clear, and no-change behavior.</summary>
    [Test]
    public async Task TagsMutation_UpdatesOnlyCanonicalPageTags()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var original = await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Target",
            "body remains unchanged",
            ["active"]);
        var prefix = original.PageId.ToString().Replace("-", string.Empty)[..8];

        var added = await harness.RunAsync(
            "tags", "add", "--tag", "project", "Target");
        var duplicateAdd = await harness.RunAsync(
            "tags", "add", "Target", "--tag", "project");
        var missingRemove = await harness.RunAsync(
            "tags", "remove", "--id", prefix, "--tag", "missing");
        var removed = await harness.RunAsync(
            "tags", "remove", "--tag", "active", "--id", prefix);
        var replaced = await harness.RunAsync(
            "tags", "replace", "Target",
            "--tag", "zeta", "--tag", "alpha", "--tag", "alpha");
        var beforeClear = await SchemaV2TestNotebook.FindByIdAsync(path, original.PageId);
        var cleared = await harness.RunAsync("tags", "clear", "Target");
        var after = await SchemaV2TestNotebook.FindByIdAsync(path, original.PageId);
        var catalog = await harness.RunAsync("tags", "list");

        using (Assert.EnterMultipleScope())
        {
            AssertSuccess(added, "changed; count=2");
            AssertSuccess(duplicateAdd, "unchanged; count=2");
            AssertSuccess(missingRemove, "unchanged; count=2");
            AssertSuccess(removed, "changed; count=1");
            AssertSuccess(replaced, "changed; count=2");
            AssertSuccess(cleared, "changed; count=0");
            Assert.That(added.StandardOutput, Does.Contain(original.PageId.ToString()));
            Assert.That(added.StandardOutput, Does.Contain("\"Target\""));
            Assert.That(beforeClear, Is.Not.Null);
            Assert.That(beforeClear!.Tags, Is.EqualTo(new[] { "alpha", "zeta" }));
            Assert.That(beforeClear.Revision, Is.EqualTo(4));
            Assert.That(after, Is.Not.Null);
            Assert.That(after!.PageId, Is.EqualTo(original.PageId));
            Assert.That(after.Name, Is.EqualTo(original.Name));
            Assert.That(after.Text, Is.EqualTo(original.Text));
            Assert.That(after.CreateTimeUtc, Is.EqualTo(original.CreateTimeUtc));
            Assert.That(after.Tags, Is.Empty);
            Assert.That(after.Revision, Is.EqualTo(5));
            Assert.That(catalog.ExitCode, Is.Zero, catalog.StandardError);
            Assert.That(catalog.StandardOutput, Is.Empty);
        }
    }

    /// <summary>Verifies read-only refusal leaves the page unchanged.</summary>
    [Test]
    public async Task TagsMutation_ReadOnlyNotebook_HasNoSideEffects()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var page = await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Target",
            "body",
            ["active"]);
        await SchemaV2TestNotebook.UpdateMetadataAsync(
            path,
            new Dictionary<string, string?> { ["ReadOnly"] = "True" });

        var result = await harness.RunAsync(
            "tags", "add", "--tag", "blocked", "Target");
        var after = await SchemaV2TestNotebook.FindByIdAsync(path, page.PageId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("read-only"));
            Assert.That(after, Is.Not.Null);
            Assert.That(after!.Tags, Is.EqualTo(new[] { "active" }));
            Assert.That(after.Revision, Is.EqualTo(page.Revision));
        }
    }

    /// <summary>Verifies required and invalid labels fail before workspace resolution.</summary>
    [Test]
    public async Task TagsMutation_InvalidInput_IsRejectedBeforeWorkspaceResolution()
    {
        using var harness = new CliInProcessHarness();

        var missing = await harness.RunAsync("tags", "add", "Target");
        var invalid = await harness.RunAsync(
            "tags", "replace", "--tag", " bad", "Target");
        var conflictingTarget = await harness.RunAsync(
            "tags", "clear", "Target", "--id", "1234");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missing.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(missing.StandardError, Does.Contain("at least one --tag"));
            Assert.That(invalid.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalid.StandardError, Does.Contain("tag label is invalid"));
            Assert.That(conflictingTarget.ExitCode,
                Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(conflictingTarget.StandardError,
                Does.Contain("exactly one"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies stale no-change requests map to the CLI conflict diagnostic.</summary>
    [Test]
    public async Task TagsMutation_RevisionConflict_UsesConflictExitAndErrorOutput()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var opened = await NotebookApplication.OpenAsync(new NotebookOpenRequest(path));
        Assert.That(opened.IsSuccess, Is.True, opened.Failure?.Message);
        await using var session = opened.Value!;
        var created = await session.Pages.CreateAsync(
            new NotebookPageCreateRequest("Target", "body", ["active"]));
        Assert.That(created.IsSuccess, Is.True, created.Failure?.Message);
        var first = await session.PageTags.MutateAsync(
            created.Value!.PageId,
            created.Value.Revision,
            new NotebookPageTagMutationRequest(
                NotebookPageTagMutationKind.Add,
                ["project"]));
        Assert.That(first.IsSuccess, Is.True, first.Failure?.Message);
        var stale = await session.PageTags.MutateAsync(
            created.Value.PageId,
            created.Value.Revision,
            new NotebookPageTagMutationRequest(
                NotebookPageTagMutationKind.Replace,
                ["active", "project"]));
        Assert.That(stale.IsSuccess, Is.False);

        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        var output = new ConsoleCommandOutput(standardOutput, standardError);
        var executor = new CliCommandExecutor(
            output,
            new CliErrorMapper(),
            NullLogger<CliCommandExecutor>.Instance);
        var exitCode = await executor.ExecuteAsync(
            _ => NotebookApplicationFailureMapper.ToCliResult(stale.Failure),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(standardOutput.ToString(), Is.Empty);
            Assert.That(
                standardError.ToString(),
                Is.EqualTo("Error: The page revision has changed." + Environment.NewLine));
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

    private static void AssertSuccess(CliInProcessResult result, string summary)
    {
        Assert.That(result.ExitCode, Is.Zero, result.StandardError);
        Assert.That(result.StandardOutput, Does.Contain(summary));
        Assert.That(result.StandardError, Is.Empty);
    }
}
