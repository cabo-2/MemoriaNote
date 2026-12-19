#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Completion;

internal interface ICompletionReadOperations
{
    Task<IReadOnlyList<CompletionNotebookCandidate>?> QueryWorkspaceNotebooksAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CompletionPageCandidate>?> QueryPagesAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        NotebookPageCandidatePrefixKind prefixKind,
        NotebookPageTagFilter? tagFilter,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CompletionTagCandidate>?> QueryTagsAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CompletionTagCandidate>?> QueryTagMutationTagsAsync(
        InvocationTargetRequest targetRequest,
        PageSelector selector,
        NotebookPageTagMutationKind mutationKind,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken);
}

internal readonly record struct CompletionNotebookCandidate(
    string FileName);

internal readonly record struct CompletionPageCandidate(
    string PageId,
    string Name);

internal readonly record struct CompletionTagCandidate(
    string Label);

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
                candidate.FileName.Value))
            .ToArray();
    }

    public async Task<IReadOnlyList<CompletionPageCandidate>?> QueryPagesAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        NotebookPageCandidatePrefixKind prefixKind,
        NotebookPageTagFilter? tagFilter,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken)
    {
        var result = await _composition.NotebookReads.QueryPageCandidatesAsync(
                targetRequest,
                new NotebookPageCandidateQueryRequest(
                    prefix,
                    prefixKind,
                    tagFilter,
                    limit,
                    deadline),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return null;

        return result.Value!
            .Select(candidate => new CompletionPageCandidate(
                candidate.PageId.ToString(),
                candidate.Name))
            .ToArray();
    }

    public async Task<IReadOnlyList<CompletionTagCandidate>?> QueryTagsAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken)
    {
        var result = await _composition.NotebookReads.QueryTagCandidatesAsync(
                targetRequest,
                new NotebookTagCandidateQueryRequest(
                    prefix,
                    limit,
                    deadline),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return null;

        return result.Value!
            .Select(candidate => new CompletionTagCandidate(candidate.Label))
            .ToArray();
    }

    public async Task<IReadOnlyList<CompletionTagCandidate>?>
        QueryTagMutationTagsAsync(
            InvocationTargetRequest targetRequest,
            PageSelector selector,
            NotebookPageTagMutationKind mutationKind,
            string prefix,
            int limit,
            TimeSpan deadline,
            CancellationToken cancellationToken)
    {
        var result = await _composition.NotebookReads
            .QueryTagMutationCandidatesAsync(
                targetRequest,
                new NotebookTagMutationCandidateQueryRequest(
                    selector,
                    mutationKind,
                    prefix,
                    limit,
                    deadline),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return null;

        return result.Value!
            .Select(candidate => new CompletionTagCandidate(candidate.Label))
            .ToArray();
    }
}

internal sealed class CompletionCandidateProvider
{
    internal const int DefaultDeadlineMilliseconds = 200;
    internal static readonly TimeSpan DefaultDeadline =
        TimeSpan.FromMilliseconds(DefaultDeadlineMilliseconds);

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
        if (!context.IsValid)
            return Array.Empty<CompletionCandidate>();

        if (IsNotebookContext(context))
            return await QueryNotebooksAsync(currentDirectory, context, cancellationToken)
                .ConfigureAwait(false);
        if (IsPagePatternContext(context))
            return await QueryPagePatternsAsync(currentDirectory, context, cancellationToken)
                .ConfigureAwait(false);
        if (IsPageNameContext(context))
            return await QueryPageNamesAsync(currentDirectory, context, cancellationToken)
                .ConfigureAwait(false);
        if (IsPageIdContext(context))
            return await QueryPageIdsAsync(currentDirectory, context, cancellationToken)
                .ConfigureAwait(false);
        if (IsTagPatternContext(context))
            return await QueryTagPatternsAsync(currentDirectory, context, cancellationToken)
                .ConfigureAwait(false);
        if (IsTagMutationContext(context))
            return await QueryTagMutationLabelsAsync(
                    currentDirectory,
                    context,
                    cancellationToken)
                .ConfigureAwait(false);
        if (IsTagLabelContext(context))
            return await QueryTagLabelsAsync(currentDirectory, context, cancellationToken)
                .ConfigureAwait(false);
        return Array.Empty<CompletionCandidate>();
    }

    private async Task<IReadOnlyList<CompletionCandidate>> QueryNotebooksAsync(
        string currentDirectory,
        CompletionContext context,
        CancellationToken cancellationToken)
    {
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
                candidate.FileName))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompletionCandidate>> QueryPagePatternsAsync(
        string currentDirectory,
        CompletionContext context,
        CancellationToken cancellationToken)
    {
        if (!CompletionPattern.TryGetLiteralPrefix(context.Prefix, out var prefix))
            return Array.Empty<CompletionCandidate>();

        var result = await _readOperations.QueryPagesAsync(
                TargetRequest(currentDirectory, context),
                prefix,
                NotebookPageCandidatePrefixKind.Name,
                CreateTagFilter(context),
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        return result
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.PageNamePattern,
                CompletionPattern.EscapeExact(candidate.Name),
                candidate.Name,
                ShortPageId(candidate.PageId)))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompletionCandidate>> QueryPageNamesAsync(
        string currentDirectory,
        CompletionContext context,
        CancellationToken cancellationToken)
    {
        var result = await _readOperations.QueryPagesAsync(
                TargetRequest(currentDirectory, context),
                context.Prefix,
                NotebookPageCandidatePrefixKind.Name,
                CreateTagFilter(context),
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        return result
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.PageName,
                candidate.Name,
                candidate.Name,
                ShortPageId(candidate.PageId)))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompletionCandidate>> QueryPageIdsAsync(
        string currentDirectory,
        CompletionContext context,
        CancellationToken cancellationToken)
    {
        var result = await _readOperations.QueryPagesAsync(
                TargetRequest(currentDirectory, context),
                context.Prefix,
                NotebookPageCandidatePrefixKind.PageId,
                CreateTagFilter(context),
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        return result
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.PageId,
                candidate.PageId,
                candidate.PageId,
                candidate.Name))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompletionCandidate>> QueryTagPatternsAsync(
        string currentDirectory,
        CompletionContext context,
        CancellationToken cancellationToken)
    {
        if (!CompletionPattern.TryGetLiteralPrefix(context.Prefix, out var prefix))
            return Array.Empty<CompletionCandidate>();

        var result = await _readOperations.QueryTagsAsync(
                TargetRequest(currentDirectory, context),
                prefix,
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        return result
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.TagPattern,
                CompletionPattern.EscapeExact(candidate.Label),
                candidate.Label))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompletionCandidate>> QueryTagLabelsAsync(
        string currentDirectory,
        CompletionContext context,
        CancellationToken cancellationToken)
    {
        var result = await _readOperations.QueryTagsAsync(
                TargetRequest(currentDirectory, context),
                context.Prefix,
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        var specifiedLabels = context.TagLabels.ToHashSet(StringComparer.Ordinal);
        return result
            .Where(candidate => !specifiedLabels.Contains(candidate.Label))
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.TagLabel,
                candidate.Label,
                candidate.Label))
            .ToArray();
    }

    private async Task<IReadOnlyList<CompletionCandidate>>
        QueryTagMutationLabelsAsync(
            string currentDirectory,
            CompletionContext context,
            CancellationToken cancellationToken)
    {
        if (!TryCreatePageSelector(context, out var selector))
            return Array.Empty<CompletionCandidate>();

        var mutationKind = context.Command.Name == "add"
            ? NotebookPageTagMutationKind.Add
            : NotebookPageTagMutationKind.Remove;
        var result = await _readOperations.QueryTagMutationTagsAsync(
                TargetRequest(currentDirectory, context),
                selector!,
                mutationKind,
                context.Prefix,
                CompletionCandidateProtocol.MaximumCandidateCount,
                _deadline,
                cancellationToken)
            .ConfigureAwait(false);
        if (result is null)
            return Array.Empty<CompletionCandidate>();

        var specifiedLabels = context.TagLabels.ToHashSet(StringComparer.Ordinal);
        return result
            .Where(candidate => !specifiedLabels.Contains(candidate.Label))
            .Select(candidate => new CompletionCandidate(
                CompletionCandidateKind.TagLabel,
                candidate.Label,
                candidate.Label))
            .ToArray();
    }

    private static bool TryCreatePageSelector(
        CompletionContext context,
        out PageSelector? selector)
    {
        selector = null;
        if (!string.IsNullOrWhiteSpace(context.PageName))
        {
            selector = PageSelector.FromName(context.PageName);
            return true;
        }

        return context.PageId is not null &&
            PageSelector.TryFromPageId(context.PageId, out selector);
    }

    private static InvocationTargetRequest TargetRequest(
        string currentDirectory,
        CompletionContext context) =>
        new(
            currentDirectory,
            workspaceOverride: context.WorkspaceOverride,
            notebookOverride: context.NotebookOverride);

    private static NotebookPageTagFilter? CreateTagFilter(
        CompletionContext context) =>
        context.TagPatterns.Count == 0 && !context.Untagged
            ? null
            : new NotebookPageTagFilter(context.TagPatterns, context.Untagged);

    private static string ShortPageId(string value) =>
        value.Replace("-", string.Empty, StringComparison.Ordinal)[..8];

    private static bool IsNotebookContext(CompletionContext context) =>
        context.Command.Name is
            "use" or "ls" or "cat" or
            "find" or "edit" or "new" or "rename" or "delete" or
            "put" or "get" or "list" or "show" or "add" or "remove" or
            "replace" or "clear" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.Notebook;

    private static bool IsPagePatternContext(CompletionContext context) =>
        context.Command.Name is "ls" or "find" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.PageNamePattern;

    private static bool IsPageNameContext(CompletionContext context) =>
        context.Command.Name is
            "cat" or "edit" or "rename" or "delete" or "get" or
            "show" or "add" or "remove" or "replace" or "clear" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.PageName;

    private static bool IsPageIdContext(CompletionContext context) =>
        context.Command.Name is
            "cat" or "edit" or "rename" or "delete" or
            "show" or "add" or "remove" or "replace" or "clear" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.PageId;

    private static bool IsTagPatternContext(CompletionContext context) =>
        context.Command.Name is
            "ls" or "cat" or "find" or "edit" or "rename" or "delete" or
            "get" or "list" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.TagPattern;

    private static bool IsTagLabelContext(CompletionContext context) =>
        context.Command.Name is "new" or "put" or "replace" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.TagLabel;

    private static bool IsTagMutationContext(CompletionContext context) =>
        context.Command.Name is "add" or "remove" &&
        context.CurrentHint?.Kind == Commands.CliCompletionKind.TagLabel;
}
