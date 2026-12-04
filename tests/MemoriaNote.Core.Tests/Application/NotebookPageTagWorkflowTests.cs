using MemoriaNote.Application;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Application;

/// <summary>Verifies the XCLI-1410 tag query and page workflow contracts.</summary>
[TestFixture]
[Category("Functional")]
public sealed class NotebookPageTagWorkflowTests
{
    /// <summary>Verifies label and filter validation is canonical and I/O-free.</summary>
    [Test]
    public void TagValidator_CanonicalizesAndClassifiesInput()
    {
        var labels = new List<string> { "日本語", "alpha", "alpha" };
        var canonical = NotebookPageTagValidator.ValidateLabels(labels);
        labels[0] = "changed";

        var patterns = new List<string> { "project-*", "active", "active" };
        var filter = NotebookPageTagValidator.ValidateFilter(
            new NotebookPageTagFilter(patterns));
        patterns[0] = "changed";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(canonical.IsSuccess, Is.True);
            Assert.That(canonical.Value, Is.EqualTo(new[] { "alpha", "日本語" }));
            Assert.That(filter.IsSuccess, Is.True);
            Assert.That(filter.Value!.Patterns,
                Is.EqualTo(new[] { "project-*", "active" }));
            Assert.That(
                NotebookPageTagValidator.ValidateLabels(
                    [string.Concat(Enumerable.Repeat("😀", 64))]).IsSuccess,
                Is.True);
            Assert.That(
                NotebookPageTagValidator.ValidateLabels(["A", "a", "é", "e\u0301"])
                    .Value,
                Is.EqualTo(new[] { "A", "a", "e\u0301", "é" }));
            AssertFailure(
                NotebookPageTagValidator.ValidateLabels([" leading"]),
                "tag.invalid_label");
            AssertFailure(
                NotebookPageTagValidator.ValidateLabels(["trailing "]),
                "tag.invalid_label");
            AssertFailure(
                NotebookPageTagValidator.ValidateLabels(["control\nvalue"]),
                "tag.invalid_label");
            AssertFailure(
                NotebookPageTagValidator.ValidateLabels([new string('x', 65)]),
                "tag.invalid_label");
            AssertFailure(
                NotebookPageTagValidator.ValidateLabels(["\ud800"]),
                "tag.invalid_label");
            AssertFailure(
                NotebookPageTagValidator.ValidatePattern(string.Empty),
                "tag.pattern.empty");
            AssertFailure(
                NotebookPageTagValidator.ValidatePattern("[z-a]"),
                "tag.pattern.invalid");
            AssertFailure(
                NotebookPageTagValidator.ValidateFilter(
                    new NotebookPageTagFilter(["active"], untagged: true)),
                "tag.filter.conflict");
        }
    }

    /// <summary>Verifies name, body, tag, projection, limit, and exact preconditions.</summary>
    [Test]
    public async Task Application_TagWorkflow_UsesAuthoritativeState()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.GetPath("tags.mnote");
        var opened = await NotebookApplication.CreateAsync(
            new NotebookCreateRequest(path, "Tags"));
        Assert.That(opened.IsSuccess, Is.True);
        await using var session = opened.Value!;

        var alpha = Require(await session.Pages.CreateAsync(
            new NotebookPageCreateRequest(
                "Alpha",
                "shared body",
                ["project A", "active", "literal-*", "active"])));
        var beta = Require(await session.Pages.CreateAsync(
            new NotebookPageCreateRequest("Beta", "shared body", ["active"])));
        Require(await session.Pages.CreateAsync(
            new NotebookPageCreateRequest("Gamma", "shared body", [])));
        Require(await session.Pages.CreateAsync(
            new NotebookPageCreateRequest("Delta", "other body", ["project A"])));

        var filtered = Require(await session.Pages.QuerySummariesAsync(
            new NotebookPageQueryRequest(
                new NotebookPageQueryFilter(
                    "A*",
                    new NotebookPageTagFilter(
                        ["project*", "act?ve", "literal-\\*"])),
                NotebookPageQueryProjection.SummaryWithTags,
                limit: 1)));
        var afterFilterLimit = Require(await session.Pages.QuerySummariesAsync(
            new NotebookPageQueryRequest(
                new NotebookPageQueryFilter(
                    tags: new NotebookPageTagFilter(["active"])),
                NotebookPageQueryProjection.Summary,
                limit: 2)));
        var untagged = Require(await session.Pages.QuerySummariesAsync(
            new NotebookPageQueryRequest(
                new NotebookPageQueryFilter(
                    tags: new NotebookPageTagFilter([], untagged: true)),
                NotebookPageQueryProjection.SummaryWithTags)));

        var searchStart = await session.Pages.StartBodySearchAsync(
            new NotebookBodySearchRequest(
                "shared",
                new NotebookBodySearchFilter(
                    "B*",
                    new NotebookPageTagFilter(["act*"])),
                NotebookBodySearchSort.Name));
        Assert.That(searchStart.IsSuccess, Is.True);
        await using var search = searchStart.Value!;
        var searchBatch = Require(await search.ReadAsync());

        var byName = await session.Pages.ResolveAsync(
            PageSelector.FromName("Alpha"),
            new NotebookPageTagFilter(["project*", "act?ve", "literal-\\*"]));
        var prefix = beta.PageId.ToString().Replace("-", string.Empty)[..8];
        Assert.That(PageSelector.TryFromPageId(prefix, out var idSelector), Is.True);
        var byId = await session.Pages.ResolveAsync(
            idSelector,
            new NotebookPageTagFilter(["active"]));
        var mismatch = await session.Pages.ResolveAsync(
            PageSelector.FromName("Alpha"),
            new NotebookPageTagFilter(["missing"]));

        var countBeforeInvalidCreate = Require(await session.Pages.CountAsync());
        var invalidCreate = await session.Pages.CreateAsync(
            new NotebookPageCreateRequest("Invalid", "body", [" bad"]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(alpha.Tags,
                Is.EqualTo(new[] { "active", "literal-*", "project A" }));
            Assert.That(filtered.Select(page => page.Name), Is.EqualTo(new[] { "Alpha" }));
            Assert.That(filtered.Single().Tags,
                Is.EqualTo(new[] { "active", "literal-*", "project A" }));
            Assert.That(afterFilterLimit.Select(page => page.Name),
                Is.EqualTo(new[] { "Alpha", "Beta" }));
            Assert.That(afterFilterLimit, Has.All.Property("Tags").Null);
            Assert.That(untagged.Select(page => page.Name),
                Is.EqualTo(new[] { "Gamma" }));
            Assert.That(untagged.Single().Tags, Is.Empty);
            Assert.That(searchBatch.Hits.Select(hit => hit.Name),
                Is.EqualTo(new[] { "Beta" }));
            Assert.That(byName.Value!.PageId, Is.EqualTo(alpha.PageId));
            Assert.That(byId.Value!.PageId, Is.EqualTo(beta.PageId));
            AssertFailure(mismatch, "page.tag_mismatch");
            AssertFailure(invalidCreate, "tag.invalid_label");
            Assert.That(Require(await session.Pages.CountAsync()),
                Is.EqualTo(countBeforeInvalidCreate));
        }
    }

    private static T Require<T>(NotebookOperationResult<T> result)
    {
        Assert.That(result.IsSuccess, Is.True, result.Failure?.Message);
        return result.Value!;
    }

    private static void AssertFailure<T>(
        NotebookOperationResult<T> result,
        string code)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Failure!.Code, Is.EqualTo(code));
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "MemoriaNote.Tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        private string Path { get; }

        internal string GetPath(string fileName) => System.IO.Path.Combine(Path, fileName);

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
