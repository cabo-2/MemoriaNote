using System.Security.Cryptography;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Operations;

/// <summary>Verifies capability-limited shared read composition and total deadlines.</summary>
[TestFixture]
[NonParallelizable]
public sealed class ReadOnlyOperationCompositionTests
{
    /// <summary>Verifies read operations ignore malformed selection when a target is explicit.</summary>
    [Test]
    public async Task Composition_QueriesCandidatesWithoutWorkspaceOrDatabaseWrites()
    {
        using var directory = new TemporaryDirectory();
        var databasePath = directory.GetPath("work.mnote");
        var created = await NotebookApplication.CreateAsync(
            new NotebookCreateRequest(databasePath, "Work"));
        Assert.That(created.IsSuccess, Is.True);
        await using (created.Value!)
        {
            Require(await created.Value!.Pages.CreateAsync(
                new NotebookPageCreateRequest(
                    "Alpha",
                    "body must not be projected",
                    ["active", "project-a"])));
            Require(await created.Value.Pages.CreateAsync(
                new NotebookPageCreateRequest("Beta", "body", ["review"])));
        }

        File.WriteAllText(
            directory.GetPath(WorkspaceConfigurationStore.FileName),
            "not valid toml = [");
        var before = directory.Snapshot();
        var composition = ReadOnlyOperationComposition.CreateDefault();
        var target = new InvocationTargetRequest(
            directory.Path,
            notebookOverride: "work");

        var notebooks = await composition.WorkspaceNotebooks.QueryAsync(
            new InvocationTargetRequest(directory.Path),
            "work",
            limit: 10,
            TimeSpan.FromSeconds(2),
            CancellationToken.None);
        var pages = await composition.NotebookReads.QueryPageCandidatesAsync(
            target,
            new NotebookPageCandidateQueryRequest(
                "A",
                NotebookPageCandidatePrefixKind.Name,
                new NotebookPageTagFilter(["active"]),
                limit: 10,
                TimeSpan.FromSeconds(2)),
            CancellationToken.None);
        var tags = await composition.NotebookReads.QueryTagCandidatesAsync(
            target,
            new NotebookTagCandidateQueryRequest(
                "project",
                limit: 10,
                TimeSpan.FromSeconds(2)),
            CancellationToken.None);
        var snapshot = await composition.NotebookReads.ResolvePageTagsAsync(
            target,
            PageSelector.FromName("Alpha"),
            TimeSpan.FromSeconds(2),
            CancellationToken.None);
        var addTags = await composition.NotebookReads.QueryTagMutationCandidatesAsync(
            target,
            new NotebookTagMutationCandidateQueryRequest(
                PageSelector.FromName("Alpha"),
                NotebookPageTagMutationKind.Add,
                string.Empty,
                limit: 10,
                TimeSpan.FromSeconds(2)),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notebooks.Value?.Select(candidate => candidate.FileName.Value),
                Is.EqualTo(new[] { "work.mnote" }));
            Assert.That(pages.Value?.Select(candidate => candidate.Name),
                Is.EqualTo(new[] { "Alpha" }));
            Assert.That(tags.Value?.Select(candidate => candidate.Label),
                Is.EqualTo(new[] { "project-a" }));
            Assert.That(snapshot.Value?.Name, Is.EqualTo("Alpha"));
            Assert.That(addTags.Value?.Select(candidate => candidate.Label),
                Is.EqualTo(new[] { "review" }));
            Assert.That(directory.Snapshot(), Is.EqualTo(before));
        }
    }

    /// <summary>Verifies the total deadline includes read-only notebook opening.</summary>
    [Test]
    public async Task Facade_MapsOpeningDeadlineToTypedTimeout()
    {
        using var directory = new TemporaryDirectory();
        File.WriteAllText(directory.GetPath("work.mnote"), string.Empty);
        var targetResolver = new ReadOnlyNotebookTargetResolver(
            new WorkspaceTargetResolver(),
            new ThrowingConfigurationStore(),
            new BlockingOpener());
        var facade = new SharedReadOperationFacade(targetResolver);

        var result = await facade.QueryPageCandidatesAsync(
            new InvocationTargetRequest(
                directory.Path,
                notebookOverride: "work"),
            new NotebookPageCandidateQueryRequest(
                string.Empty,
                NotebookPageCandidatePrefixKind.Name,
                tagFilter: null,
                limit: 1,
                TimeSpan.FromMilliseconds(10)),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Timeout));
            Assert.That(result.Failure?.Code, Is.EqualTo("page.candidate.timeout"));
        }
    }

    private static T Require<T>(NotebookOperationResult<T> result)
    {
        Assert.That(result.IsSuccess, Is.True, result.Failure?.Message);
        return result.Value!;
    }

    private sealed class BlockingOpener : IReadOnlyNotebookApplicationOpener
    {
        public async Task<InvocationResult<NotebookReadApplicationSession>> OpenAsync(
            string databasePath,
            InvocationTargetContext target,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class ThrowingConfigurationStore : IWorkspaceConfigurationStore
    {
        public WorkspaceConfigurationLoadResult Load(string workspacePath) =>
            throw new InvalidOperationException("Explicit targets must not load selection.");

        public void Save(
            string workspacePath,
            WorkspaceConfiguration configuration) =>
            throw new InvalidOperationException();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-read-composition-tests",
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
