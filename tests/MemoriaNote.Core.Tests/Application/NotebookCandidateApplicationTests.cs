using System.Security.Cryptography;
using MemoriaNote.Application;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Application;

/// <summary>Verifies bounded page/tag candidates and the capability-limited session.</summary>
[TestFixture]
[Category("Functional")]
public sealed class NotebookCandidateApplicationTests
{
    /// <summary>Verifies prefix, filter, ordering, projection, limit, and read-only state.</summary>
    [Test]
    public async Task ReadOnlySession_QueriesMinimalBoundedCandidatesWithoutSideEffects()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.GetPath("candidates.mnote");
        var created = await NotebookApplication.CreateAsync(
            new NotebookCreateRequest(path, "Candidates"));
        Assert.That(created.IsSuccess, Is.True);

        PageIdReference alpha;
        await using (var writable = created.Value!)
        {
            var alphaPage = Require(await writable.Pages.CreateAsync(
                new NotebookPageCreateRequest(
                    "Alpha",
                    "body must not be projected",
                    ["active", "project-a"])));
            Require(await writable.Pages.CreateAsync(
                new NotebookPageCreateRequest(
                    "Alpine",
                    "another body",
                    ["project-b"])));
            Require(await writable.Pages.CreateAsync(
                new NotebookPageCreateRequest("Beta", "body", ["active", "review"])));
            alpha = new PageIdReference(
                alphaPage.PageId,
                alphaPage.PageId.ToString().Replace("-", string.Empty));
        }

        var before = directory.Snapshot();
        var opened = await NotebookApplication.OpenReadOnlyAsync(
            new NotebookOpenRequest(path));
        Assert.That(opened.IsSuccess, Is.True);
        await using (var session = opened.Value!)
        {
            var names = Require(await session.PageCandidates.QueryAsync(
                new NotebookPageCandidateQueryRequest(
                    "Al",
                    NotebookPageCandidatePrefixKind.Name,
                    new NotebookPageTagFilter(["project-*"]),
                    limit: 1,
                    TimeSpan.FromSeconds(2))));
            var ids = Require(await session.PageCandidates.QueryAsync(
                new NotebookPageCandidateQueryRequest(
                    alpha.Normalized[..6].ToUpperInvariant(),
                    NotebookPageCandidatePrefixKind.PageId,
                    tagFilter: null,
                    limit: 10,
                    TimeSpan.FromSeconds(2))));
            var tags = Require(await session.PageTags.QueryCandidatesAsync(
                new NotebookTagCandidateQueryRequest(
                    "project-",
                    limit: 1,
                    TimeSpan.FromSeconds(2))));
            var snapshot = Require(await session.PageTags.ResolveAsync(
                PageSelector.FromName("Alpha")));
            var addTags = Require(await session.PageTags.QueryMutationCandidatesAsync(
                new NotebookTagMutationCandidateQueryRequest(
                    PageSelector.FromName("Alpha"),
                    NotebookPageTagMutationKind.Add,
                    string.Empty,
                    limit: 10,
                    TimeSpan.FromSeconds(2))));
            var removeTags = Require(await session.PageTags.QueryMutationCandidatesAsync(
                new NotebookTagMutationCandidateQueryRequest(
                    PageSelector.FromName("Alpha"),
                    NotebookPageTagMutationKind.Remove,
                    string.Empty,
                    limit: 10,
                    TimeSpan.FromSeconds(2))));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(names.Select(candidate => candidate.Name),
                    Is.EqualTo(new[] { "Alpha" }));
                Assert.That(ids.Select(candidate => candidate.PageId),
                    Is.EqualTo(new[] { alpha.Id }));
                Assert.That(tags.Select(candidate => candidate.Label),
                    Is.EqualTo(new[] { "project-a" }));
                Assert.That(tags, Has.All.Property("UsageCount").Null);
                Assert.That(snapshot.PageId, Is.EqualTo(alpha.Id));
                Assert.That(addTags.Select(candidate => candidate.Label),
                    Is.EqualTo(new[] { "project-b", "review" }));
                Assert.That(removeTags.Select(candidate => candidate.Label),
                    Is.EqualTo(new[] { "active", "project-a" }));
                Assert.That(session.PageCandidates,
                    Is.Not.InstanceOf<INotebookPageApplication>());
                Assert.That(session.PageTags,
                    Is.Not.InstanceOf<INotebookPageTagApplication>());
            }
        }

        Assert.That(directory.Snapshot(), Is.EqualTo(before));
    }

    /// <summary>Verifies request validation returns stable typed failures.</summary>
    [Test]
    public async Task CandidateQueries_ClassifyInvalidBoundsAndPrefixes()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.GetPath("validation.mnote");
        var created = await NotebookApplication.CreateAsync(
            new NotebookCreateRequest(path, "Validation"));
        await using (created.Value!)
        {
            Require(await created.Value!.Pages.CreateAsync(
                new NotebookPageCreateRequest("Alpha", "body", ["active"])));
        }

        var opened = await NotebookApplication.OpenReadOnlyAsync(
            new NotebookOpenRequest(path));
        await using var session = opened.Value!;

        AssertFailure(
            await session.PageCandidates.QueryAsync(
                new NotebookPageCandidateQueryRequest(
                    string.Empty,
                    NotebookPageCandidatePrefixKind.Name,
                    tagFilter: null,
                    limit: 0,
                    TimeSpan.FromSeconds(1))),
            "page.candidate.invalid_limit");
        AssertFailure(
            await session.PageCandidates.QueryAsync(
                new NotebookPageCandidateQueryRequest(
                    "not-hex",
                    NotebookPageCandidatePrefixKind.PageId,
                    tagFilter: null,
                    limit: 1,
                    TimeSpan.FromSeconds(1))),
            "page.candidate.invalid_id_prefix");
        AssertFailure(
            await session.PageCandidates.QueryAsync(
                new NotebookPageCandidateQueryRequest(
                    string.Empty,
                    NotebookPageCandidatePrefixKind.Name,
                    tagFilter: null,
                    limit: 1,
                    TimeSpan.Zero)),
            "page.candidate.invalid_deadline");
        AssertFailure(
            await session.PageTags.QueryCandidatesAsync(
                new NotebookTagCandidateQueryRequest(
                    "bad\n",
                    limit: 1,
                    TimeSpan.FromSeconds(1))),
            "tag.candidate.invalid_prefix");
        AssertFailure(
            await session.PageTags.QueryCandidatesAsync(
                new NotebookTagCandidateQueryRequest(
                    string.Empty,
                    limit: NotebookTagCandidateQueryRequest.MaximumLimit + 1,
                    TimeSpan.FromSeconds(1))),
            "tag.candidate.invalid_limit");
        AssertFailure(
            await session.PageTags.QueryMutationCandidatesAsync(
                new NotebookTagMutationCandidateQueryRequest(
                    PageSelector.FromName("Alpha"),
                    NotebookPageTagMutationKind.Replace,
                    string.Empty,
                    limit: 1,
                    TimeSpan.FromSeconds(1))),
            "tag.mutation_candidate.invalid_kind");
        AssertFailure(
            await session.PageTags.QueryMutationCandidatesAsync(
                new NotebookTagMutationCandidateQueryRequest(
                    PageSelector.FromName("Missing"),
                    NotebookPageTagMutationKind.Add,
                    string.Empty,
                    limit: 1,
                    TimeSpan.FromSeconds(1))),
            "page.not_found");
    }

    /// <summary>Verifies deadline and caller cancellation remain distinct contracts.</summary>
    [Test]
    public async Task BoundedExecutor_DistinguishesDeadlineAndCallerCancellation()
    {
        var timeout = await NotebookBoundedQueryExecutor.ExecuteAsync(
            async token =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return 1;
            },
            TimeSpan.FromMilliseconds(10),
            "candidate.query",
            "candidate.timeout",
            CancellationToken.None);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(timeout.Failure?.Category, Is.EqualTo(
                NotebookFailureCategory.Timeout));
            Assert.That(timeout.Failure?.Code, Is.EqualTo("candidate.timeout"));
            Assert.That(
                async () => await NotebookBoundedQueryExecutor.ExecuteAsync(
                    _ => Task.FromResult(1),
                    TimeSpan.FromSeconds(1),
                    "candidate.query",
                    "candidate.timeout",
                    cancellation.Token),
                Throws.InstanceOf<OperationCanceledException>());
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
            Assert.That(result.Failure?.Code, Is.EqualTo(code));
        }
    }

    private sealed record PageIdReference(MemoriaNote.Domain.PageId Id, string Normalized);

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-candidate-application-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        internal string GetPath(string name) => System.IO.Path.Combine(Path, name);

        internal IReadOnlyList<FileSnapshot> Snapshot() =>
            Directory.EnumerateFiles(Path)
                .OrderBy(file => file, StringComparer.Ordinal)
                .Select(file => new FileSnapshot(
                    System.IO.Path.GetFileName(file),
                    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))))
                .ToArray();

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }

    private sealed record FileSnapshot(string Name, string Sha256);
}
