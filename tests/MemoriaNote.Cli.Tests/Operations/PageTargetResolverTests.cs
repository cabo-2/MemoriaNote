using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Operations;

/// <summary>Verifies presentation-neutral exact page target resolution.</summary>
[TestFixture]
public sealed class PageTargetResolverTests
{
    /// <summary>Verifies exact names and Page ID prefixes resolve the same page.</summary>
    [Test]
    public async Task ResolveAsync_NameAndIdPrefix_ReturnCompletePage()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await CreateSessionAsync(directory.Path);
        var created = await CreatePageAsync(session);
        var prefix = created.PageId.Value.ToString("N")[..8];

        var byName = await PageTargetResolver.ResolveAsync(
            session.Pages,
            PageSelector.FromName(created.Name),
            CancellationToken.None);
        Assert.That(
            PageSelector.TryFromPageId(prefix, out var idSelector),
            Is.True);
        var byId = await PageTargetResolver.ResolveAsync(
            session.Pages,
            idSelector,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(byName.IsSuccess, Is.True, byName.Failure?.Detail);
            Assert.That(byName.Value?.PageId, Is.EqualTo(created.PageId));
            Assert.That(byName.Value?.Revision, Is.EqualTo(created.Revision));
            Assert.That(byName.Value?.Text, Is.EqualTo("page body"));
            Assert.That(byId.IsSuccess, Is.True, byId.Failure?.Detail);
            Assert.That(byId.Value?.PageId, Is.EqualTo(created.PageId));
        }
    }

    /// <summary>Verifies tag preconditions use the authoritative page snapshot.</summary>
    [Test]
    public async Task ResolveAsync_TagPrecondition_ReturnsPageOrTypedMismatch()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await CreateSessionAsync(directory.Path);
        var created = await CreatePageAsync(session);
        var selector = PageSelector.FromName(created.Name);

        var match = await PageTargetResolver.ResolveAsync(
            session.Pages,
            selector,
            new NotebookPageTagFilter(["active"]),
            CancellationToken.None);
        var mismatch = await PageTargetResolver.ResolveAsync(
            session.Pages,
            selector,
            new NotebookPageTagFilter(["missing"]),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(match.IsSuccess, Is.True, match.Failure?.Detail);
            Assert.That(match.Value?.PageId, Is.EqualTo(created.PageId));
            Assert.That(mismatch.IsSuccess, Is.False);
            Assert.That(mismatch.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Conflict));
            Assert.That(mismatch.Failure?.Code, Is.EqualTo("page.tag_mismatch"));
        }
    }

    /// <summary>Verifies missing targets retain the Application failure category and code.</summary>
    [Test]
    public async Task ResolveAsync_MissingPage_ReturnsTypedNotFound()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await CreateSessionAsync(directory.Path);

        var result = await PageTargetResolver.ResolveAsync(
            session.Pages,
            PageSelector.FromName("missing"),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.NotFound));
            Assert.That(result.Failure?.Code, Is.EqualTo("page.not_found"));
        }
    }

    /// <summary>Verifies tag consumers receive the existing body-free snapshot.</summary>
    [Test]
    public async Task ResolveTagsAsync_UsesBodyFreeApplicationContract()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await CreateSessionAsync(directory.Path);
        var created = await CreatePageAsync(session);

        var result = await PageTargetResolver.ResolveTagsAsync(
            session.PageTags,
            PageSelector.FromName(created.Name),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True, result.Failure?.Detail);
            Assert.That(result.Value?.PageId, Is.EqualTo(created.PageId));
            Assert.That(result.Value?.Name, Is.EqualTo(created.Name));
            Assert.That(result.Value?.Revision, Is.EqualTo(created.Revision));
            Assert.That(result.Value?.Tags, Is.EqualTo(new[] { "active" }));
        }
    }

    /// <summary>Verifies caller cancellation is not converted to a failure value.</summary>
    [Test]
    public async Task PageResolvers_CallerCancellation_Propagates()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await CreateSessionAsync(directory.Path);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await PageTargetResolver.ResolveAsync(
                session.Pages,
                PageSelector.FromName("page"),
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(
            async () => await PageTargetResolver.ResolveTagsAsync(
                session.PageTags,
                PageSelector.FromName("page"),
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private static async Task<NotebookApplicationSession> CreateSessionAsync(
        string directory)
    {
        var path = Path.Combine(directory, "work.mnote");
        var result = await NotebookApplication.CreateAsync(
            new NotebookCreateRequest(path, "work"));
        Assert.That(result.IsSuccess, Is.True, result.Failure?.Message);
        return result.Value!;
    }

    private static async Task<NotebookPage> CreatePageAsync(
        NotebookApplicationSession session)
    {
        var result = await session.Pages.CreateAsync(
            new NotebookPageCreateRequest("page", "page body", ["active"]));
        Assert.That(result.IsSuccess, Is.True, result.Failure?.Message);
        return result.Value!;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-page-target-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
