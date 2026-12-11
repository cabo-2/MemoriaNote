using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies API v1 page read and query workflows.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class ApiV1PageReadIntegrationTests
{
    /// <summary>Verifies get returns the lossless page snapshot and tag preconditions.</summary>
    [Test]
    public async Task PagesGet_ReturnsCompleteSnapshotAndTypedMismatch()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "work")).ExitCode, Is.Zero);
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var page = await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "日本語 page",
            "body\r\nwith trailing LF\n",
            ["project", "work"]);

        var result = await harness.RunAsync(
            "api", "v1", "pages.get", "--id", page.PageId.ToString(), "--tag", "work");
        var mismatch = await harness.RunAsync(
            "api", "v1", "pages.get", "--id", page.PageId.ToString(), "--untagged");

        using var document = JsonDocument.Parse(result.StandardOutput);
        using var mismatchDocument = JsonDocument.Parse(mismatch.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(data.GetProperty("pageId").GetString(),
                Is.EqualTo(page.PageId.ToString()));
            Assert.That(data.GetProperty("name").GetString(), Is.EqualTo("日本語 page"));
            Assert.That(data.GetProperty("body").GetString(),
                Is.EqualTo("body\r\nwith trailing LF\n"));
            Assert.That(data.GetProperty("revision").GetInt64(), Is.EqualTo(1));
            Assert.That(data.GetProperty("tags").EnumerateArray().Select(value => value.GetString()),
                Is.EqualTo(new[] { "project", "work" }));
            Assert.That(data.GetProperty("createTimeUtc").GetString(),
                Does.Match("^\\d{4}-\\d{2}-\\d{2}T.*\\.\\d{7}Z$"));
            Assert.That(mismatch.ExitCode, Is.EqualTo((int)ApiV1ExitStatus.Conflict));
            Assert.That(mismatch.StandardError, Is.Empty);
            Assert.That(
                mismatchDocument.RootElement.GetProperty("error").GetProperty("code")
                    .GetString(),
                Is.EqualTo("page.tag_mismatch"));
        }
    }

    /// <summary>Verifies list lookahead, null tag projection, and NDJSON framing.</summary>
    [Test]
    public async Task PagesList_SupportsBoundedSingleAndExplicitStreamModes()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "work")).ExitCode, Is.Zero);
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(notebookPath, "Alpha", "a", ["x"]);
        await SchemaV2TestNotebook.CreatePageAsync(notebookPath, "Beta", "b", ["y"]);

        var single = await harness.RunAsync(
            "api", "v1", "pages.list", "--limit", "1");
        var stream = await harness.RunAsync(
            "api", "v1", "pages.list", "--include-tags", "--stream");

        using var document = JsonDocument.Parse(single.StandardOutput);
        var data = document.RootElement.GetProperty("data");
        var records = stream.StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line))
            .ToArray();
        try
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(single.ExitCode, Is.Zero, single.StandardError);
                Assert.That(data.GetProperty("hasMore").GetBoolean(), Is.True);
                Assert.That(data.GetProperty("pages").GetArrayLength(), Is.EqualTo(1));
                Assert.That(data.GetProperty("pages")[0].GetProperty("name").GetString(),
                    Is.EqualTo("Alpha"));
                Assert.That(data.GetProperty("pages")[0].GetProperty("tags").ValueKind,
                    Is.EqualTo(JsonValueKind.Null));
                Assert.That(stream.ExitCode, Is.Zero, stream.StandardError);
                Assert.That(records, Has.Length.EqualTo(3));
                Assert.That(records[0].RootElement.GetProperty("record").GetString(),
                    Is.EqualTo("item"));
                Assert.That(records[0].RootElement.GetProperty("sequence").GetInt64(),
                    Is.EqualTo(1));
                Assert.That(records[0].RootElement.GetProperty("data").GetProperty("tags")
                    .ValueKind, Is.EqualTo(JsonValueKind.Array));
                Assert.That(records[2].RootElement.GetProperty("record").GetString(),
                    Is.EqualTo("result"));
                Assert.That(records[2].RootElement.GetProperty("emittedCount").GetInt64(),
                    Is.EqualTo(2));
                Assert.That(records[2].RootElement.GetProperty("hasMore").GetBoolean(),
                    Is.False);
            }
        }
        finally
        {
            foreach (var record in records)
                record.Dispose();
        }
    }

    /// <summary>Verifies find returns structured UTF-16 snippet ranges in both modes.</summary>
    [Test]
    public async Task PagesFind_ReturnsStructuredSnippetsAndTerminalResult()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("use", "work")).ExitCode, Is.Zero);
        var notebookPath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            notebookPath,
            "Search",
            "emoji 😀 release readiness");

        var single = await harness.RunAsync(
            "api", "v1", "pages.find", "release", "readiness");
        var stream = await harness.RunAsync(
            "api", "v1", "pages.find", "release", "--no-snippet", "--stream");

        using var document = JsonDocument.Parse(single.StandardOutput);
        var page = document.RootElement.GetProperty("data").GetProperty("pages")[0];
        var snippet = page.GetProperty("snippet");
        var lines = stream.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        using var item = JsonDocument.Parse(lines[0]);
        using var terminal = JsonDocument.Parse(lines[1]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(single.ExitCode, Is.Zero, single.StandardError);
            Assert.That(snippet.GetProperty("offsetUnit").GetString(),
                Is.EqualTo("utf16-code-unit"));
            Assert.That(snippet.GetProperty("matches").GetArrayLength(), Is.EqualTo(2));
            Assert.That(stream.ExitCode, Is.Zero, stream.StandardError);
            Assert.That(item.RootElement.GetProperty("data").GetProperty("snippet").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(terminal.RootElement.GetProperty("record").GetString(),
                Is.EqualTo("result"));
            Assert.That(terminal.RootElement.GetProperty("hasMore").GetBoolean(), Is.False);
        }
    }
}
