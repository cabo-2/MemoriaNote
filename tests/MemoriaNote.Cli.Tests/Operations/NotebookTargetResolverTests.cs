using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Operations;

/// <summary>Verifies typed notebook selection, open, failure, and lifetime behavior.</summary>
[TestFixture]
public sealed class NotebookTargetResolverTests
{
    /// <summary>Verifies an explicit target bypasses saved selection and opens exactly once.</summary>
    [Test]
    public async Task ResolveAsync_ExplicitTarget_SkipsConfigurationAndOpensOnce()
    {
        using var directory = new TemporaryDirectory();
        var databasePath = await CreateNotebookAsync(directory.Path, "work.mnote");
        var store = new StubConfigurationStore(
            _ => throw new AssertionException("Configuration must not be loaded."));
        var opener = new CountingNotebookOpener();
        var resolver = CreateResolver(store, opener);

        var result = await resolver.ResolveAsync(
            new InvocationTargetRequest(
                directory.Path,
                notebookOverride: "work"),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True, result.Failure?.Detail);
        await using var target = result.Value!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(store.LoadCount, Is.Zero);
            Assert.That(opener.OpenCount, Is.EqualTo(1));
            Assert.That(target.WorkspacePath, Is.EqualTo(directory.Path));
            Assert.That(target.NotebookFileName.Value, Is.EqualTo("work.mnote"));
            Assert.That(target.DatabasePath, Is.EqualTo(databasePath));
        }
    }

    /// <summary>Verifies a saved missing target does not fall back or retry.</summary>
    [Test]
    public async Task ResolveAsync_MissingSavedSelection_PreservesSourceAndDoesNotFallback()
    {
        using var directory = new TemporaryDirectory();
        await CreateNotebookAsync(directory.Path, "available.mnote");
        var store = SelectedStore("missing.mnote");
        var opener = new CountingNotebookOpener();
        var resolver = CreateResolver(store, opener);

        var result = await resolver.ResolveAsync(
            new InvocationTargetRequest(directory.Path),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(opener.OpenCount, Is.EqualTo(1));
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.NotFound));
            Assert.That(result.Failure?.Code, Is.EqualTo("notebook.missing"));
            Assert.That(result.Failure?.Target?.Notebook?.Value, Is.EqualTo(
                "missing.mnote"));
            Assert.That(result.Failure?.Target?.NotebookSource, Is.EqualTo(
                InvocationNotebookSource.SavedSelection));
        }
    }

    /// <summary>Verifies an empty selection remains a conflict without opening a notebook.</summary>
    [Test]
    public async Task ResolveAsync_NoSelection_ReturnsConflictWithoutOpen()
    {
        using var directory = new TemporaryDirectory();
        var store = new StubConfigurationStore(_ =>
            new WorkspaceConfigurationLoadResult(
                WorkspaceConfiguration.CreateRoot(),
                WorkspaceConfigurationLoadStatus.Missing));
        var opener = new CountingNotebookOpener();
        var resolver = CreateResolver(store, opener);

        var result = await resolver.ResolveAsync(
            new InvocationTargetRequest(directory.Path),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Conflict));
            Assert.That(result.Failure?.Code, Is.EqualTo(
                InvocationFailureCodes.NotebookSelectionMissing));
            Assert.That(opener.OpenCount, Is.Zero);
        }
    }

    /// <summary>Verifies malformed configuration becomes a presentation-neutral failure.</summary>
    [Test]
    public async Task ResolveAsync_InvalidConfiguration_ReturnsTypedFormatFailure()
    {
        using var directory = new TemporaryDirectory();
        var store = new StubConfigurationStore(_ =>
            throw new WorkspaceConfigurationFormatException("invalid configuration"));
        var opener = new CountingNotebookOpener();
        var resolver = CreateResolver(store, opener);

        var result = await resolver.ResolveAsync(
            new InvocationTargetRequest(directory.Path),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Format));
            Assert.That(result.Failure?.Code, Is.EqualTo(
                InvocationFailureCodes.WorkspaceConfigurationInvalid));
            Assert.That(result.Failure?.Detail, Is.EqualTo("invalid configuration"));
            Assert.That(opener.OpenCount, Is.Zero);
        }
    }

    /// <summary>Verifies invalid explicit names fail before configuration or notebook I/O.</summary>
    [Test]
    public async Task ResolveAsync_InvalidExplicitName_ReturnsValidationWithoutParameterText()
    {
        using var directory = new TemporaryDirectory();
        var store = new StubConfigurationStore(
            _ => throw new AssertionException("Configuration must not be loaded."));
        var opener = new CountingNotebookOpener();
        var resolver = CreateResolver(store, opener);

        var result = await resolver.ResolveAsync(
            new InvocationTargetRequest(
                directory.Path,
                notebookOverride: "nested/work.mnote"),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Validation));
            Assert.That(result.Failure?.Code, Is.EqualTo(
                InvocationFailureCodes.NotebookNameInvalid));
            Assert.That(result.Failure?.Detail, Does.Contain("path separators"));
            Assert.That(result.Failure?.Detail, Does.Not.Contain("Parameter"));
            Assert.That(store.LoadCount, Is.Zero);
            Assert.That(opener.OpenCount, Is.Zero);
        }
    }

    /// <summary>Verifies caller cancellation propagates instead of becoming a failure value.</summary>
    [Test]
    public void ResolveAsync_CallerCancellation_Propagates()
    {
        using var directory = new TemporaryDirectory();
        var resolver = CreateResolver(
            SelectedStore("work.mnote"),
            new CountingNotebookOpener());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await resolver.ResolveAsync(
                new InvocationTargetRequest(directory.Path),
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    /// <summary>Verifies disposing the resolved target closes its Application session.</summary>
    [Test]
    public async Task ResolvedTarget_DisposeAsync_ClosesApplicationSession()
    {
        using var directory = new TemporaryDirectory();
        await CreateNotebookAsync(directory.Path, "work.mnote");
        var resolver = CreateResolver(
            SelectedStore("work.mnote"),
            new CountingNotebookOpener());
        var result = await resolver.ResolveAsync(
            new InvocationTargetRequest(directory.Path),
            CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True, result.Failure?.Detail);
        var target = result.Value!;

        await target.DisposeAsync();

        Assert.That(
            async () => await target.Pages.CountAsync(),
            Throws.InstanceOf<ObjectDisposedException>());
    }

    private static NotebookTargetResolver CreateResolver(
        IWorkspaceConfigurationStore store,
        INotebookApplicationOpener opener)
    {
        return new NotebookTargetResolver(
            new WorkspaceTargetResolver(),
            store,
            opener);
    }

    private static StubConfigurationStore SelectedStore(string fileName)
    {
        return new StubConfigurationStore(_ =>
            new WorkspaceConfigurationLoadResult(
                WorkspaceConfiguration.CreateSelected(
                    NotebookFileName.FromStoredValue(fileName)),
                WorkspaceConfigurationLoadStatus.Loaded));
    }

    private static async Task<string> CreateNotebookAsync(
        string directory,
        string fileName)
    {
        var path = Path.Combine(directory, fileName);
        var created = await NotebookApplication.CreateAsync(
            new NotebookCreateRequest(path, fileName));
        Assert.That(created.IsSuccess, Is.True, created.Failure?.Message);
        await created.Value!.DisposeAsync();
        return path;
    }

    private sealed class CountingNotebookOpener : INotebookApplicationOpener
    {
        private readonly NotebookApplicationOpener _inner = new();

        internal int OpenCount { get; private set; }

        public Task<InvocationResult<NotebookApplicationSession>> OpenAsync(
            string databasePath,
            InvocationTargetContext target,
            CancellationToken cancellationToken)
        {
            OpenCount++;
            return _inner.OpenAsync(databasePath, target, cancellationToken);
        }
    }

    private sealed class StubConfigurationStore : IWorkspaceConfigurationStore
    {
        private readonly Func<string, WorkspaceConfigurationLoadResult> _load;

        internal StubConfigurationStore(
            Func<string, WorkspaceConfigurationLoadResult> load)
        {
            _load = load;
        }

        internal int LoadCount { get; private set; }

        public WorkspaceConfigurationLoadResult Load(string workspacePath)
        {
            LoadCount++;
            return _load(workspacePath);
        }

        public void Save(
            string workspacePath,
            WorkspaceConfiguration configuration)
        {
            throw new AssertionException("Target resolution must not save configuration.");
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-notebook-target-tests",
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
