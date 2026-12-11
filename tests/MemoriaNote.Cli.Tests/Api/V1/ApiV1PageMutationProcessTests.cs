using System.Text;
using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 page mutations at the raw process boundary.</summary>
[TestFixture]
[Category("Process")]
public sealed class ApiV1PageMutationProcessTests
{
    /// <summary>Verifies creation, no-change semantics, concurrency, and explicit deletion.</summary>
    [Test]
    public async Task PageMutationWorkflow_PreservesNoChangeAndRequiresCurrentRevision()
    {
        using var harness = new CliProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "work")).ExitCode, Is.Zero);

        var created = await RunWithBodyAsync(
            harness,
            "first body\n",
            "pages.create", "Target", "--body-stdin", "--tag", "work");
        using var createdDocument = JsonDocument.Parse(created.StandardOutput);
        var createdData = createdDocument.RootElement.GetProperty("data");
        var pageId = createdData.GetProperty("pageId").GetString()!;
        var initialRevision = createdData.GetProperty("revision").GetInt64();
        var initialUpdateTime = createdData.GetProperty("updateTimeUtc").GetString();

        var unchangedUpdate = await RunWithBodyAsync(
            harness,
            "first body\n",
            "pages.update",
            "--id", pageId,
            "--expected-revision", initialRevision.ToString(),
            "--body-stdin",
            "--tag", "work");
        using var unchangedUpdateDocument = JsonDocument.Parse(
            unchangedUpdate.StandardOutput);
        var unchangedUpdateData = unchangedUpdateDocument.RootElement.GetProperty("data");

        var updated = await RunWithBodyAsync(
            harness,
            "second body",
            "pages.update",
            "--id", pageId,
            "--expected-revision", initialRevision.ToString(),
            "--body-stdin");
        using var updatedDocument = JsonDocument.Parse(updated.StandardOutput);
        var updatedData = updatedDocument.RootElement.GetProperty("data");
        var updatedRevision = updatedData.GetProperty("revision").GetInt64();

        var unchangedRename = await harness.RunAsync(
            "api", "v1", "pages.rename",
            "--id", pageId,
            "--expected-revision", updatedRevision.ToString(),
            "Target");
        var staleRename = await harness.RunAsync(
            "api", "v1", "pages.rename",
            "--id", pageId,
            "--expected-revision", initialRevision.ToString(),
            "Target");
        using var unchangedRenameDocument = JsonDocument.Parse(
            unchangedRename.StandardOutput);
        using var staleRenameDocument = JsonDocument.Parse(staleRename.StandardOutput);

        var dryRun = await harness.RunAsync(
            "api", "v1", "pages.delete",
            "--id", pageId,
            "--expected-revision", updatedRevision.ToString(),
            "--dry-run");
        var afterDryRun = await harness.RunAsync(
            "api", "v1", "pages.get", "--id", pageId);
        var deleted = await harness.RunAsync(
            "api", "v1", "pages.delete",
            "--id", pageId,
            "--expected-revision", updatedRevision.ToString(),
            "--execute");
        var afterDelete = await harness.RunAsync(
            "api", "v1", "pages.get", "--id", pageId);
        using var dryRunDocument = JsonDocument.Parse(dryRun.StandardOutput);
        using var deletedDocument = JsonDocument.Parse(deleted.StandardOutput);
        using var afterDeleteDocument = JsonDocument.Parse(afterDelete.StandardOutput);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created.ExitCode, Is.Zero, created.StandardError);
            Assert.That(initialRevision, Is.EqualTo(1));
            Assert.That(unchangedUpdate.ExitCode, Is.Zero, unchangedUpdate.StandardError);
            Assert.That(unchangedUpdateData.GetProperty("changed").GetBoolean(), Is.False);
            Assert.That(unchangedUpdateData.GetProperty("revision").GetInt64(),
                Is.EqualTo(initialRevision));
            Assert.That(unchangedUpdateData.GetProperty("updateTimeUtc").GetString(),
                Is.EqualTo(initialUpdateTime));
            Assert.That(updated.ExitCode, Is.Zero, updated.StandardError);
            Assert.That(updatedData.GetProperty("changed").GetBoolean(), Is.True);
            Assert.That(updatedRevision, Is.EqualTo(initialRevision + 1));
            Assert.That(unchangedRename.ExitCode, Is.Zero, unchangedRename.StandardError);
            Assert.That(
                unchangedRenameDocument.RootElement.GetProperty("data")
                    .GetProperty("changed").GetBoolean(),
                Is.False);
            Assert.That(staleRename.ExitCode,
                Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(
                staleRenameDocument.RootElement.GetProperty("error")
                    .GetProperty("code").GetString(),
                Is.EqualTo("page.revision_conflict"));
            Assert.That(
                dryRunDocument.RootElement.GetProperty("data").GetProperty("dryRun")
                    .GetBoolean(),
                Is.True);
            Assert.That(
                dryRunDocument.RootElement.GetProperty("data").GetProperty("deleted")
                    .GetBoolean(),
                Is.False);
            Assert.That(afterDryRun.ExitCode, Is.Zero, afterDryRun.StandardError);
            Assert.That(deleted.ExitCode, Is.Zero, deleted.StandardError);
            Assert.That(
                deletedDocument.RootElement.GetProperty("data").GetProperty("changed")
                    .GetBoolean(),
                Is.True);
            Assert.That(afterDelete.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.NotFound));
            Assert.That(
                afterDeleteDocument.RootElement.GetProperty("error").GetProperty("code")
                    .GetString(),
                Is.EqualTo("page.not_found"));
        }
    }

    /// <summary>Verifies body input rejects a UTF-8 byte-order mark without creating a page.</summary>
    [Test]
    public async Task PagesCreate_WithUtf8Bom_ReturnsTypedEncodingFailure()
    {
        using var harness = new CliProcessHarness();
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync(
            "api", "v1", "notebooks.select", "work")).ExitCode, Is.Zero);
        var input = Encoding.UTF8.Preamble.ToArray()
            .Concat(Encoding.UTF8.GetBytes("body"))
            .ToArray();

        var result = await harness.RunWithStandardInputAsync(
            ["api", "v1", "pages.create", "Target", "--body-stdin"],
            input,
            TimeSpan.FromSeconds(30));
        var list = await harness.RunAsync("api", "v1", "pages.list");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using var listDocument = JsonDocument.Parse(list.StandardOutput);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                document.RootElement.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("request.invalid_encoding"));
            Assert.That(
                listDocument.RootElement.GetProperty("data").GetProperty("pages")
                    .GetArrayLength(),
                Is.Zero);
        }
    }

    private static Task<CliProcessResult> RunWithBodyAsync(
        CliProcessHarness harness,
        string body,
        params string[] operationArguments) =>
        harness.RunAsync(
            new[] { "api", "v1" }.Concat(operationArguments),
            body,
            TimeSpan.FromSeconds(30));
}
