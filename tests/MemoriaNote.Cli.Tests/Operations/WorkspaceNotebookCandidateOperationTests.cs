using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Operations;

/// <summary>Verifies the typed deadline boundary for workspace candidates.</summary>
[TestFixture]
public sealed class WorkspaceNotebookCandidateOperationTests
{
    /// <summary>Verifies deadline cancellation becomes a typed timeout.</summary>
    [Test]
    public async Task QueryAsync_MapsDeadlineToTypedTimeout()
    {
        using var directory = new TemporaryDirectory();
        var operation = CreateOperation(new BlockingSource());

        var result = await operation.QueryAsync(
            new InvocationTargetRequest(directory.Path),
            string.Empty,
            limit: 10,
            TimeSpan.FromMilliseconds(10),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Timeout));
            Assert.That(result.Failure?.Code, Is.EqualTo(
                "notebook.candidate.timeout"));
        }
    }

    /// <summary>Verifies caller cancellation remains cancellation.</summary>
    [Test]
    public void QueryAsync_PropagatesCallerCancellation()
    {
        using var directory = new TemporaryDirectory();
        var operation = CreateOperation(new BlockingSource());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await operation.QueryAsync(
                new InvocationTargetRequest(directory.Path),
                string.Empty,
                limit: 10,
                TimeSpan.FromSeconds(1),
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    /// <summary>Verifies invalid bounds fail before invoking the source.</summary>
    [TestCase(0, 1)]
    [TestCase(101, 1)]
    [TestCase(1, 0)]
    public async Task QueryAsync_RejectsInvalidLimitOrDeadline(
        int limit,
        int deadlineMilliseconds)
    {
        using var directory = new TemporaryDirectory();
        var source = new RecordingSource();
        var operation = CreateOperation(source);

        var result = await operation.QueryAsync(
            new InvocationTargetRequest(directory.Path),
            string.Empty,
            limit,
            TimeSpan.FromMilliseconds(deadlineMilliseconds),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Failure?.Category, Is.EqualTo(
                InvocationFailureCategory.Validation));
            Assert.That(source.CallCount, Is.Zero);
        }
    }

    private static WorkspaceNotebookCandidateOperation CreateOperation(
        IWorkspaceNotebookCandidateSource source) =>
        new(new WorkspaceTargetResolver(), source);

    private sealed class BlockingSource : IWorkspaceNotebookCandidateSource
    {
        public async Task<IReadOnlyList<WorkspaceNotebookCandidate>> QueryAsync(
            string workspacePath,
            WorkspaceNotebookCandidateQueryRequest request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class RecordingSource : IWorkspaceNotebookCandidateSource
    {
        internal int CallCount { get; private set; }

        public Task<IReadOnlyList<WorkspaceNotebookCandidate>> QueryAsync(
            string workspacePath,
            WorkspaceNotebookCandidateQueryRequest request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult<IReadOnlyList<WorkspaceNotebookCandidate>>([]);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-workspace-operation-tests",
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
