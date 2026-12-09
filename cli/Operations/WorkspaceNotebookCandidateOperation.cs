#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;

namespace MemoriaNote.Cli.Operations;

internal interface IWorkspaceNotebookCandidateSource
{
    Task<IReadOnlyList<WorkspaceNotebookCandidate>> QueryAsync(
        string workspacePath,
        WorkspaceNotebookCandidateQueryRequest request,
        CancellationToken cancellationToken);
}

internal sealed class WorkspaceNotebookCandidateSource : IWorkspaceNotebookCandidateSource
{
    private readonly WorkspaceNotebookCandidateUseCase _useCase;

    internal WorkspaceNotebookCandidateSource(
        WorkspaceNotebookCandidateUseCase useCase)
    {
        _useCase = useCase ?? throw new ArgumentNullException(nameof(useCase));
    }

    public Task<IReadOnlyList<WorkspaceNotebookCandidate>> QueryAsync(
        string workspacePath,
        WorkspaceNotebookCandidateQueryRequest request,
        CancellationToken cancellationToken) =>
        _useCase.QueryAsync(workspacePath, request, cancellationToken);
}

internal sealed class WorkspaceNotebookCandidateOperation
{
    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly IWorkspaceNotebookCandidateSource _source;

    internal WorkspaceNotebookCandidateOperation(
        WorkspaceTargetResolver workspaceResolver,
        IWorkspaceNotebookCandidateSource source)
    {
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    internal async Task<InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>> QueryAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targetRequest);
        if (prefix is null)
            throw new ArgumentNullException(nameof(prefix));

        var workspace = _workspaceResolver.Resolve(targetRequest);
        if (!workspace.IsSuccess)
        {
            return InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>.Failed(
                workspace.Failure!);
        }

        if (limit is <= 0 or > WorkspaceNotebookCandidateQueryRequest.MaximumLimit)
        {
            return ValidationFailure(
                "notebook.candidate.invalid_limit",
                $"A notebook candidate limit must be between 1 and " +
                $"{WorkspaceNotebookCandidateQueryRequest.MaximumLimit}.",
                workspace.Value!);
        }
        if (!BoundedQueryDeadline.IsValid(deadline))
        {
            return ValidationFailure(
                "notebook.candidate.invalid_deadline",
                "A notebook candidate deadline must be greater than zero.",
                workspace.Value!);
        }

        using var deadlineCancellation = new CancellationTokenSource();
        deadlineCancellation.CancelAfter(deadline);
        using var effectiveCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            deadlineCancellation.Token);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidates = await _source.QueryAsync(
                    workspace.Value!,
                    new WorkspaceNotebookCandidateQueryRequest(prefix, limit),
                    effectiveCancellation.Token)
                .ConfigureAwait(false);
            return InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>.Succeeded(
                candidates);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (deadlineCancellation.IsCancellationRequested)
        {
            return InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>.Failed(
                new InvocationFailure(
                    InvocationFailureCategory.Timeout,
                    "notebook.candidate.timeout",
                    "The notebook candidate query exceeded its execution time limit.",
                    new InvocationTargetContext(workspace.Value!)));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StorageFailure(
                InvocationFailureCategory.AccessOrBusy,
                "notebook.candidate.access",
                exception,
                workspace.Value!);
        }
        catch (IOException exception)
        {
            return StorageFailure(
                InvocationFailureCategory.UnexpectedStorage,
                "notebook.candidate.read",
                exception,
                workspace.Value!);
        }
    }

    private static InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>
        ValidationFailure(
            string code,
            string detail,
            string workspacePath) =>
        InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>.Failed(
            new InvocationFailure(
                InvocationFailureCategory.Validation,
                code,
                detail,
                new InvocationTargetContext(workspacePath)));

    private static InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>
        StorageFailure(
            InvocationFailureCategory category,
            string code,
            Exception exception,
            string workspacePath) =>
        InvocationResult<IReadOnlyList<WorkspaceNotebookCandidate>>.Failed(
            new InvocationFailure(
                category,
                code,
                exception.Message,
                new InvocationTargetContext(workspacePath)));
}

internal static class BoundedQueryDeadline
{
    private static readonly TimeSpan Maximum =
        TimeSpan.FromMilliseconds(uint.MaxValue - 1d);

    internal static bool IsValid(TimeSpan deadline) =>
        deadline > TimeSpan.Zero && deadline <= Maximum;
}
