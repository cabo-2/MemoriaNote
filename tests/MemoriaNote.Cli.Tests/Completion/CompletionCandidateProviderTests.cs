using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.Completion;
using MemoriaNote.Cli.Operations;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Completion;

/// <summary>Verifies provider dispatch, bounds, and soft-failure behavior.</summary>
[TestFixture]
public sealed class CompletionCandidateProviderTests
{
    /// <summary>Verifies use completion queries the effective workspace with fixed bounds.</summary>
    [Test]
    public async Task QueryAsync_UseNotebook_MapsReadOnlyCandidates()
    {
        var operations = new RecordingReadOperations(
        [
            new CompletionNotebookCandidate("alpha.mnote", IsReadOnly: false),
            new CompletionNotebookCandidate("archive.mnote", IsReadOnly: true)
        ]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "use", "--workspace", "/notes", "a"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.CallCount, Is.EqualTo(1));
            Assert.That(operations.Target?.CurrentDirectory, Is.EqualTo("/current"));
            Assert.That(operations.Target?.WorkspaceOverride, Is.EqualTo("/notes"));
            Assert.That(operations.Prefix, Is.EqualTo("a"));
            Assert.That(operations.Limit,
                Is.EqualTo(CompletionCandidateProtocol.MaximumCandidateCount));
            Assert.That(operations.Deadline,
                Is.EqualTo(CompletionCandidateProvider.DefaultDeadline));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "alpha.mnote", "archive.mnote" }));
            Assert.That(candidates.Select(candidate => candidate.Description),
                Is.EqualTo(new[] { string.Empty, "read-only" }));
        }
    }

    /// <summary>Verifies contexts not yet implemented return a complete empty result.</summary>
    [Test]
    public async Task QueryAsync_UnsupportedContext_DoesNotReadState()
    {
        var operations = new RecordingReadOperations([]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "ls", "pa"],
            currentIndex: 2,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates, Is.Empty);
            Assert.That(operations.CallCount, Is.Zero);
        }
    }

    /// <summary>Verifies contradictory input does not reach read operations.</summary>
    [Test]
    public async Task QueryAsync_InvalidContext_DoesNotReadState()
    {
        var operations = new RecordingReadOperations([]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "use", "--root", string.Empty],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates, Is.Empty);
            Assert.That(operations.CallCount, Is.Zero);
        }
    }

    /// <summary>Verifies typed read failures become a soft empty result.</summary>
    [Test]
    public async Task QueryAsync_ReadFailure_ReturnsNoCandidates()
    {
        var operations = new RecordingReadOperations(result: null);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "use", string.Empty],
            currentIndex: 2,
            CancellationToken.None);

        Assert.That(candidates, Is.Empty);
    }

    /// <summary>Verifies caller cancellation is not converted into a soft result.</summary>
    [Test]
    public void QueryAsync_CallerCancellation_Propagates()
    {
        var operations = new RecordingReadOperations([])
        {
            ThrowCancellation = true
        };
        var provider = CreateProvider(operations);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await provider.QueryAsync(
                "/current",
                ["mn", "use", string.Empty],
                currentIndex: 2,
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private static CompletionCandidateProvider CreateProvider(
        ICompletionReadOperations operations)
    {
        var tree = CliCommandTreeFactory.Create(
            () => throw new InvalidOperationException(
                "Candidate lookup must not create command handlers."));
        return new CompletionCandidateProvider(
            new CompletionContextResolver(tree.RootCommand, tree.Metadata),
            operations);
    }

    private sealed class RecordingReadOperations : ICompletionReadOperations
    {
        private readonly IReadOnlyList<CompletionNotebookCandidate>? _result;

        internal RecordingReadOperations(
            IReadOnlyList<CompletionNotebookCandidate>? result)
        {
            _result = result;
        }

        internal int CallCount { get; private set; }

        internal InvocationTargetRequest? Target { get; private set; }

        internal string? Prefix { get; private set; }

        internal int Limit { get; private set; }

        internal TimeSpan Deadline { get; private set; }

        internal bool ThrowCancellation { get; init; }

        public Task<IReadOnlyList<CompletionNotebookCandidate>?>
            QueryWorkspaceNotebooksAsync(
                InvocationTargetRequest targetRequest,
                string prefix,
                int limit,
                TimeSpan deadline,
                CancellationToken cancellationToken)
        {
            CallCount++;
            Target = targetRequest;
            Prefix = prefix;
            Limit = limit;
            Deadline = deadline;
            if (ThrowCancellation)
                cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_result);
        }
    }
}
