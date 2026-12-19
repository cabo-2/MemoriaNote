#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Operations;

internal sealed class SharedReadOperationFacade
{
    private readonly ReadOnlyNotebookTargetResolver _targetResolver;

    internal SharedReadOperationFacade(ReadOnlyNotebookTargetResolver targetResolver)
    {
        _targetResolver = targetResolver ??
            throw new ArgumentNullException(nameof(targetResolver));
    }

    internal Task<InvocationResult<IReadOnlyList<NotebookPageCandidate>>>
        QueryPageCandidatesAsync(
            InvocationTargetRequest targetRequest,
            NotebookPageCandidateQueryRequest query,
            CancellationToken cancellationToken) =>
        ExecuteAsync(
            targetRequest,
            query?.Deadline ?? TimeSpan.Zero,
            "page.candidate.invalid_deadline",
            "page.candidate.timeout",
            (target, token) => target.PageCandidates.QueryAsync(query!, token),
            cancellationToken);

    internal Task<InvocationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryTagCandidatesAsync(
            InvocationTargetRequest targetRequest,
            NotebookTagCandidateQueryRequest query,
            CancellationToken cancellationToken) =>
        ExecuteAsync(
            targetRequest,
            query?.Deadline ?? TimeSpan.Zero,
            "tag.candidate.invalid_deadline",
            "tag.candidate.timeout",
            (target, token) => target.PageTags.QueryCandidatesAsync(query!, token),
            cancellationToken);

    internal Task<InvocationResult<NotebookPageTagSnapshot>> ResolvePageTagsAsync(
        InvocationTargetRequest targetRequest,
        PageSelector selector,
        TimeSpan deadline,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return ExecuteAsync(
            targetRequest,
            deadline,
            "page_tags.read.invalid_deadline",
            "page_tags.read.timeout",
            (target, token) => target.PageTags.ResolveAsync(selector, token),
            cancellationToken);
    }

    internal Task<InvocationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryTagMutationCandidatesAsync(
            InvocationTargetRequest targetRequest,
            NotebookTagMutationCandidateQueryRequest query,
            CancellationToken cancellationToken)
    {
        return ExecuteAsync(
            targetRequest,
            query?.Deadline ?? TimeSpan.Zero,
            "tag.mutation_candidate.invalid_deadline",
            "tag.mutation_candidate.timeout",
            (target, token) => target.PageTags.QueryMutationCandidatesAsync(
                query!,
                token),
            cancellationToken);
    }

    private async Task<InvocationResult<T>> ExecuteAsync<T>(
        InvocationTargetRequest targetRequest,
        TimeSpan deadline,
        string invalidDeadlineCode,
        string timeoutCode,
        Func<ResolvedReadOnlyNotebookTarget,
            CancellationToken,
            Task<NotebookOperationResult<T>>> operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targetRequest);
        ArgumentNullException.ThrowIfNull(operation);
        if (!BoundedQueryDeadline.IsValid(deadline))
        {
            return InvocationResult<T>.Failed(
                new InvocationFailure(
                    InvocationFailureCategory.Validation,
                    invalidDeadlineCode,
                    "A read operation deadline must be greater than zero."));
        }

        using var deadlineCancellation = new CancellationTokenSource();
        deadlineCancellation.CancelAfter(deadline);
        using var effectiveCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            deadlineCancellation.Token);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolved = await _targetResolver.ResolveAsync(
                    targetRequest,
                    effectiveCancellation.Token)
                .ConfigureAwait(false);
            if (!resolved.IsSuccess)
                return InvocationResult<T>.Failed(resolved.Failure!);

            await using var target = resolved.Value!;
            var result = await operation(target, effectiveCancellation.Token)
                .ConfigureAwait(false);
            return result.IsSuccess
                ? InvocationResult<T>.Succeeded(result.Value!)
                : InvocationResult<T>.Failed(
                    InvocationFailureFactory.FromNotebookFailure(
                        result.Failure!,
                        new InvocationTargetContext(
                            target.WorkspacePath,
                            target.NotebookFileName)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (deadlineCancellation.IsCancellationRequested)
        {
            return InvocationResult<T>.Failed(
                new InvocationFailure(
                    InvocationFailureCategory.Timeout,
                    timeoutCode,
                    "The read operation exceeded its execution time limit."));
        }
    }
}
