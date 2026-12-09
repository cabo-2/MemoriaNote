using MemoriaNote.Application;
using MemoriaNote.Persistence;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Application;

/// <summary>Verifies bounded, read-only workspace notebook candidate queries.</summary>
[TestFixture]
public sealed class WorkspaceNotebookCandidateUseCaseTests
{
    /// <summary>Verifies prefix, live-state filtering, ordering, and limit semantics.</summary>
    [Test]
    public async Task QueryAsync_ReturnsBoundedLiveCandidatesInOrdinalOrder()
    {
        using var directory = new TemporaryDirectory();
        directory.CreateFile("alpine.mnote");
        directory.CreateFile("alpha.mnote");
        directory.CreateFile("archived.mnote");
        directory.CreateFile("zeta.mnote");
        directory.CreateFile("alpha.MNOTE");
        Directory.CreateDirectory(directory.GetPath("also-directory.mnote"));
        var validator = new FakeValidator(new Dictionary<string, ValidationOutcome>
        {
            ["alpha.mnote"] = ValidationOutcome.ReadOnly,
            ["alpine.mnote"] = ValidationOutcome.Ready,
            ["archived.mnote"] = ValidationOutcome.Invalid,
            ["zeta.mnote"] = ValidationOutcome.Ready
        });
        var useCase = new WorkspaceNotebookCandidateUseCase(validator);

        var candidates = await useCase.QueryAsync(
            directory.Path,
            new WorkspaceNotebookCandidateQueryRequest("a", limit: 2));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                candidates.Select(candidate => candidate.FileName.Value),
                Is.EqualTo(new[] { "alpha.mnote", "alpine.mnote" }));
            Assert.That(candidates[0].Status, Is.EqualTo(
                WorkspaceNotebookStatusKind.ReadOnly));
            Assert.That(candidates[1].Status, Is.EqualTo(
                WorkspaceNotebookStatusKind.Ready));
            Assert.That(validator.ValidatedNames, Does.Not.Contain("zeta.mnote"));
            Assert.That(validator.ValidatedNames, Does.Not.Contain("alpha.MNOTE"));
        }
    }

    /// <summary>Verifies invalid request limits are rejected before any I/O.</summary>
    [TestCase(0)]
    [TestCase(WorkspaceNotebookCandidateQueryRequest.MaximumLimit + 1)]
    public void Request_RejectsLimitOutsideHardMaximum(int limit)
    {
        Assert.That(
            () => new WorkspaceNotebookCandidateQueryRequest(string.Empty, limit),
            Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    /// <summary>Verifies caller cancellation is not converted to an empty result.</summary>
    [Test]
    public void QueryAsync_PropagatesCallerCancellation()
    {
        using var directory = new TemporaryDirectory();
        directory.CreateFile("alpha.mnote");
        var useCase = new WorkspaceNotebookCandidateUseCase(
            new BlockingValidator());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await useCase.QueryAsync(
                directory.Path,
                new WorkspaceNotebookCandidateQueryRequest(string.Empty),
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private enum ValidationOutcome
    {
        Ready,
        ReadOnly,
        Invalid
    }

    private sealed class FakeValidator : INotebookFormatValidator
    {
        private readonly IReadOnlyDictionary<string, ValidationOutcome> _outcomes;

        internal FakeValidator(
            IReadOnlyDictionary<string, ValidationOutcome> outcomes)
        {
            _outcomes = outcomes;
        }

        internal List<string> ValidatedNames { get; } = [];

        public Task<NotebookFormatValidation> ValidateCurrentAsync(
            string databasePath,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var name = System.IO.Path.GetFileName(databasePath);
            ValidatedNames.Add(name);
            var outcome = _outcomes[name];
            return outcome switch
            {
                ValidationOutcome.Ready => Task.FromResult(
                    new NotebookFormatValidation(2, isReadOnly: false)),
                ValidationOutcome.ReadOnly => Task.FromResult(
                    new NotebookFormatValidation(2, isReadOnly: true)),
                ValidationOutcome.Invalid => Task.FromException<NotebookFormatValidation>(
                    new InvalidDataException("invalid")),
                _ => throw new ArgumentOutOfRangeException()
            };
        }
    }

    private sealed class BlockingValidator : INotebookFormatValidator
    {
        public async Task<NotebookFormatValidation> ValidateCurrentAsync(
            string databasePath,
            CancellationToken token)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException();
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-workspace-candidate-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        internal string GetPath(string name) => System.IO.Path.Combine(Path, name);

        internal void CreateFile(string name) => File.WriteAllText(GetPath(name), name);

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
