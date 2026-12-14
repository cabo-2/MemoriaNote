#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;

namespace MemoriaNote.Cli.Completion;

internal interface ICompletionReadOperations
{
    Task<IReadOnlyList<CompletionNotebookCandidate>?> QueryWorkspaceNotebooksAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken);
}

internal readonly record struct CompletionNotebookCandidate(
    string FileName,
    bool IsReadOnly);

internal sealed class CompletionReadOperations : ICompletionReadOperations
{
    private readonly ReadOnlyOperationComposition _composition;

    private CompletionReadOperations(ReadOnlyOperationComposition composition)
    {
        _composition = composition ?? throw new ArgumentNullException(nameof(composition));
    }

    internal static CompletionReadOperations CreateDefault() =>
        new(ReadOnlyOperationComposition.CreateDefault());

    public async Task<IReadOnlyList<CompletionNotebookCandidate>?>
        QueryWorkspaceNotebooksAsync(
            InvocationTargetRequest targetRequest,
            string prefix,
            int limit,
            TimeSpan deadline,
            CancellationToken cancellationToken)
    {
        var result = await _composition.WorkspaceNotebooks.QueryAsync(
                targetRequest,
                prefix,
                limit,
                deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return null;

        return result.Value!
            .Select(candidate => new CompletionNotebookCandidate(
                candidate.FileName.Value,
                candidate.Status == WorkspaceNotebookStatusKind.ReadOnly))
            .ToArray();
    }
}

internal sealed class CompletionCandidateProvider
{
    internal static readonly TimeSpan DefaultDeadline = TimeSpan.FromMilliseconds(200);

    private readonly CompletionContextResolver _contextResolver;
    private readonly ICompletionReadOperations _readOperations;
    private readonly TimeSpan _deadline;

    internal CompletionCandidateProvider(
        CompletionContextResolver contextResolver,
        ICompletionReadOperations readOperations,
        TimeSpan? deadline = null)
    {
        _contextResolver = contextResolver ??
            throw new ArgumentNullException(nameof(contextResolver));
        _readOperations = readOperations ??
            throw new ArgumentNullException(nameof(readOperations));
        _deadline = deadline ?? DefaultDeadline;
        if (_deadline <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(deadline));
    }

    internal async Task<IReadOnlyList<CompletionCandidate>> QueryAsync(
        string currentDirectory,
        IReadOnlyList<string> tokens,
        int currentIndex,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(currentDirectory))
        {
            throw new ArgumentException(
                "A current directory is required.",
                nameof(currentDirectory));
        }

        var context = _contextResolver.Resolve(tokens, currentIndex);
        if (!IsUseNotebookContext(context))
            return Array.Empty<CompletionCandidate>();

        var result = await _readOperations.QueryWorkspaceNotebooksAsync(
                new InvocationTargetRequest(
                    currentDirectory,
                    workspaceOverride: context.WorkspaceOverride),
                context.Prefix,
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        return result
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                candidate.FileName,
                candidate.FileName,
                candidate.IsReadOnly
                    ? "read-only"
                    : string.Empty))
            .ToArray();
    }

    private static bool IsUseNotebookContext(CompletionContext context) =>
        context.IsValid &&
        context.Command.Name == "use" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.Notebook;
}
