using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 tag queries and mutations.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1TagIntegrationTests
{
    /// <summary>Verifies catalog counts, page snapshots, no-change, and stale conflicts.</summary>
    [Test]
    public async Task TagWorkflow_ReturnsCanonicalStateAndStableRevisions()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "work")).ExitCode, Is.Zero);
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var target = await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Target",
            "body",
            ["active"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Other",
            "other",
            ["active", "project"]);

        var catalog = await harness.RunAsync("api", "v1", "tags.list");
        var shown = await harness.RunAsync("api", "v1", "tags.get", "Target");
        var added = await harness.RunAsync(
            "api", "v1", "tags.add",
            "--id", target.PageId.ToString(),
            "--expected-revision", "1",
            "--tag", "project");
        using var addedDocument = JsonDocument.Parse(added.StandardOutput);
        var addedRevision = addedDocument.RootElement.GetProperty("data")
            .GetProperty("revision").GetInt64();
        var unchanged = await harness.RunAsync(
            "api", "v1", "tags.add",
            "--id", target.PageId.ToString(),
            "--expected-revision", addedRevision.ToString(),
            "--tag", "active");
        var stale = await harness.RunAsync(
            "api", "v1", "tags.replace",
            "--id", target.PageId.ToString(),
            "--expected-revision", "1",
            "--tag", "active",
            "--tag", "project");
        var replaced = await harness.RunAsync(
            "api", "v1", "tags.replace",
            "--id", target.PageId.ToString(),
            "--expected-revision", addedRevision.ToString(),
            "--tag", "archive");
        using var replacedDocument = JsonDocument.Parse(replaced.StandardOutput);
        var replacedRevision = replacedDocument.RootElement.GetProperty("data")
            .GetProperty("revision").GetInt64();
        var cleared = await harness.RunAsync(
            "api", "v1", "tags.clear",
            "--id", target.PageId.ToString(),
            "--expected-revision", replacedRevision.ToString());
        using var clearedDocument = JsonDocument.Parse(cleared.StandardOutput);
        var clearedRevision = clearedDocument.RootElement.GetProperty("data")
            .GetProperty("revision").GetInt64();
        var unchangedClear = await harness.RunAsync(
            "api", "v1", "tags.clear",
            "--id", target.PageId.ToString(),
            "--expected-revision", clearedRevision.ToString());

        using var catalogDocument = JsonDocument.Parse(catalog.StandardOutput);
        using var shownDocument = JsonDocument.Parse(shown.StandardOutput);
        using var unchangedDocument = JsonDocument.Parse(unchanged.StandardOutput);
        using var staleDocument = JsonDocument.Parse(stale.StandardOutput);
        using var unchangedClearDocument = JsonDocument.Parse(unchangedClear.StandardOutput);
        var entries = catalogDocument.RootElement.GetProperty("data").GetProperty("tags");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(catalog.ExitCode, Is.Zero, catalog.StandardError);
            Assert.That(entries.GetArrayLength(), Is.EqualTo(2));
            Assert.That(entries[0].GetProperty("label").GetString(), Is.EqualTo("active"));
            Assert.That(entries[0].GetProperty("usageCount").GetInt32(), Is.EqualTo(2));
            Assert.That(entries[1].GetProperty("label").GetString(), Is.EqualTo("project"));
            Assert.That(entries[1].GetProperty("usageCount").GetInt32(), Is.EqualTo(1));
            Assert.That(shown.ExitCode, Is.Zero, shown.StandardError);
            Assert.That(
                shownDocument.RootElement.GetProperty("data").GetProperty("pageId")
                    .GetString(),
                Is.EqualTo(target.PageId.ToString()));
            Assert.That(added.ExitCode, Is.Zero, added.StandardError);
            Assert.That(addedRevision, Is.EqualTo(2));
            Assert.That(unchanged.ExitCode, Is.Zero, unchanged.StandardError);
            Assert.That(
                unchangedDocument.RootElement.GetProperty("data").GetProperty("changed")
                    .GetBoolean(),
                Is.False);
            Assert.That(
                unchangedDocument.RootElement.GetProperty("data").GetProperty("revision")
                    .GetInt64(),
                Is.EqualTo(addedRevision));
            Assert.That(stale.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(
                staleDocument.RootElement.GetProperty("error").GetProperty("code")
                    .GetString(),
                Is.EqualTo("page.revision_conflict"));
            Assert.That(replaced.ExitCode, Is.Zero, replaced.StandardError);
            Assert.That(replacedRevision, Is.EqualTo(3));
            Assert.That(cleared.ExitCode, Is.Zero, cleared.StandardError);
            Assert.That(clearedRevision, Is.EqualTo(4));
            Assert.That(unchangedClear.ExitCode, Is.Zero, unchangedClear.StandardError);
            Assert.That(
                unchangedClearDocument.RootElement.GetProperty("data")
                    .GetProperty("changed").GetBoolean(),
                Is.False);
            Assert.That(
                unchangedClearDocument.RootElement.GetProperty("data").GetProperty("tags")
                    .GetArrayLength(),
                Is.Zero);
        }
    }

    /// <summary>Verifies tag validation returns ordinal indexes without echoing values.</summary>
    [Test]
    public async Task TagsAdd_WithInvalidLabel_ReturnsSafeTypedDetails()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "work")).ExitCode, Is.Zero);
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var target = await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Target",
            "body");

        var result = await harness.RunAsync(
            "api", "v1", "tags.add",
            "--id", target.PageId.ToString(),
            "--expected-revision", "1",
            "--tag", "invalid ");

        using var document = JsonDocument.Parse(result.StandardOutput);
        var error = document.RootElement.GetProperty("error");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(error.GetProperty("code").GetString(), Is.EqualTo("tag.invalid_label"));
            Assert.That(error.GetProperty("details").GetProperty("index").GetInt32(),
                Is.Zero);
            Assert.That(result.StandardOutput, Does.Not.Contain("invalid "));
        }
    }
}
