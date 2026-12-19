#nullable enable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Domain.Queries;
using MemoriaNote.Domain.Repositories;
using MemoriaNote.Persistence.Repositories;

namespace MemoriaNote.Application;

internal sealed class NotebookPageCandidateApplicationAdapter :
    INotebookPageCandidateApplication
{
    private readonly NotebookId _notebookId;
    private readonly INotebookPageReader _reader;
    private readonly NotebookSessionLifetime _lifetime;

    internal NotebookPageCandidateApplicationAdapter(
        NotebookId notebookId,
        INotebookPageReader reader,
        NotebookSessionLifetime lifetime)
    {
        _notebookId = notebookId ?? throw new ArgumentNullException(nameof(notebookId));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _lifetime = lifetime ?? throw new ArgumentNullException(nameof(lifetime));
    }

    public async Task<NotebookOperationResult<IReadOnlyList<NotebookPageCandidate>>>
        QueryAsync(
            NotebookPageCandidateQueryRequest request,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        var failure = Validate(request, out var prefix, out var tagFilter);
        if (failure is not null)
        {
            return NotebookOperationResult<IReadOnlyList<NotebookPageCandidate>>.Failed(
                failure);
        }

        var result = await NotebookBoundedQueryExecutor.ExecuteAsync(
                token => _reader.QueryCandidatesAsync(
                    _notebookId,
                    new RepositoryPageCandidateQuery(
                        prefix!,
                        request.PrefixKind switch
                        {
                            NotebookPageCandidatePrefixKind.Name =>
                                RepositoryPageCandidatePrefixKind.Name,
                            NotebookPageCandidatePrefixKind.PageId =>
                                RepositoryPageCandidatePrefixKind.PageId,
                            _ => throw new ArgumentOutOfRangeException(nameof(request))
                        },
                        tagFilter,
                        request.Limit),
                    token),
                request.Deadline,
                "page.candidate.query",
                "page.candidate.timeout",
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return NotebookOperationResult<IReadOnlyList<NotebookPageCandidate>>.Failed(
                result.Failure!);
        }

        return NotebookOperationResult<IReadOnlyList<NotebookPageCandidate>>.Succeeded(
            result.Value!
                .Select(candidate => new NotebookPageCandidate(
                    candidate.PageId,
                    candidate.Name))
                .ToArray());
    }

    private static NotebookFailure? Validate(
        NotebookPageCandidateQueryRequest request,
        out string? prefix,
        out PageTagFilter? tagFilter)
    {
        prefix = null;
        tagFilter = null;
        if (!Enum.IsDefined(request.PrefixKind))
        {
            return NotebookFailureFactory.Validation(
                "page.candidate.invalid_prefix_kind",
                "The page candidate prefix kind is not supported.");
        }
        if (request.Limit is <= 0 or > NotebookPageCandidateQueryRequest.MaximumLimit)
        {
            return NotebookFailureFactory.Validation(
                "page.candidate.invalid_limit",
                $"A page candidate limit must be between 1 and " +
                $"{NotebookPageCandidateQueryRequest.MaximumLimit}.");
        }
        if (!NotebookBoundedQueryExecutor.IsValidDeadline(request.Deadline))
        {
            return NotebookFailureFactory.Validation(
                "page.candidate.invalid_deadline",
                "A page candidate deadline must be greater than zero.");
        }

        if (request.PrefixKind == NotebookPageCandidatePrefixKind.PageId)
        {
            if (request.Prefix.Length > 32 ||
                request.Prefix.Any(character => !Uri.IsHexDigit(character)))
            {
                return NotebookFailureFactory.Validation(
                    "page.candidate.invalid_id_prefix",
                    "A page candidate ID prefix must contain at most 32 hexadecimal characters.");
            }
            prefix = request.Prefix.ToLowerInvariant();
        }
        else
        {
            var prefixFailure = NotebookCandidatePrefixValidator.Validate(
                request.Prefix,
                maximumScalarCount: 255,
                "page.candidate.invalid_name_prefix",
                "A page candidate name prefix is invalid.");
            if (prefixFailure is not null)
                return prefixFailure;
            prefix = request.Prefix;
        }

        return NotebookPageFilterValidation.ValidateTagFilter(
            request.TagFilter,
            out tagFilter);
    }
}

internal sealed class NotebookPageTagReadApplicationAdapter :
    INotebookPageTagReadApplication
{
    private readonly NotebookPageTagReadService _service;

    internal NotebookPageTagReadApplicationAdapter(
        NotebookId notebookId,
        INotebookPageTagReader reader,
        NotebookSessionLifetime lifetime)
    {
        _service = new NotebookPageTagReadService(notebookId, reader, lifetime);
    }

    public Task<NotebookOperationResult<NotebookPageTagSnapshot>> ResolveAsync(
        PageSelector selector,
        CancellationToken cancellationToken = default) =>
        _service.ResolveAsync(selector, cancellationToken);

    public Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryCatalogAsync(
            NotebookTagCatalogQueryRequest request,
            CancellationToken cancellationToken = default) =>
        _service.QueryCatalogAsync(request, cancellationToken);

    public Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryCandidatesAsync(
            NotebookTagCandidateQueryRequest request,
            CancellationToken cancellationToken = default) =>
        _service.QueryCandidatesAsync(request, cancellationToken);

    public Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryMutationCandidatesAsync(
            NotebookTagMutationCandidateQueryRequest request,
            CancellationToken cancellationToken = default) =>
        _service.QueryMutationCandidatesAsync(request, cancellationToken);
}

internal sealed class NotebookPageTagReadService
{
    private readonly NotebookId _notebookId;
    private readonly INotebookPageTagReader _reader;
    private readonly NotebookSessionLifetime _lifetime;

    internal NotebookPageTagReadService(
        NotebookId notebookId,
        INotebookPageTagReader reader,
        NotebookSessionLifetime lifetime)
    {
        _notebookId = notebookId ?? throw new ArgumentNullException(nameof(notebookId));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _lifetime = lifetime ?? throw new ArgumentNullException(nameof(lifetime));
    }

    internal async Task<NotebookOperationResult<NotebookPageTagSnapshot>> ResolveAsync(
        PageSelector selector,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selector);
        _lifetime.ThrowIfDisposed();
        if (selector.IsName)
        {
            return await ReadSnapshotAsync(
                    () => _reader.FindTagSnapshotByNameAsync(
                        _notebookId,
                        selector.Name,
                        cancellationToken),
                    "page_tags.read_by_name",
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var matches = await NotebookOperationExecutor.ExecuteAsync(
                () => _reader.ListTagSnapshotsByIdPrefixAsync(
                    _notebookId,
                    selector.PageIdPrefix,
                    maximumCount: 2,
                    cancellationToken),
                "page_tags.resolve_id_prefix",
                cancellationToken)
            .ConfigureAwait(false);
        if (!matches.IsSuccess)
        {
            return NotebookOperationResult<NotebookPageTagSnapshot>.Failed(
                matches.Failure!);
        }
        if (matches.Value!.Count == 0)
        {
            return NotebookOperationResult<NotebookPageTagSnapshot>.Failed(
                NotebookFailureFactory.NotFound(
                    "page.not_found",
                    "No page matches the Page ID prefix."));
        }
        if (matches.Value.Count > 1)
        {
            return NotebookOperationResult<NotebookPageTagSnapshot>.Failed(
                NotebookFailureFactory.Conflict(
                    "page.ambiguous_id_prefix",
                    "The Page ID prefix matches more than one page."));
        }

        return NotebookOperationResult<NotebookPageTagSnapshot>.Succeeded(
            Map(matches.Value[0]));
    }

    internal async Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryCatalogAsync(
            NotebookTagCatalogQueryRequest request,
            CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        if (!Enum.IsDefined(request.Projection))
        {
            return CatalogFailure(NotebookFailureFactory.Validation(
                "tag.catalog.invalid_projection",
                "The tag catalog projection is not supported."));
        }
        if (request.Limit <= 0)
        {
            return CatalogFailure(NotebookFailureFactory.Validation(
                "tag.catalog.invalid_limit",
                "A tag catalog limit must be greater than zero."));
        }

        MemoriaNoteGlob? pattern = null;
        if (request.Pattern is not null)
        {
            var validated = NotebookPageTagValidator.ValidatePattern(request.Pattern);
            if (!validated.IsSuccess)
                return CatalogFailure(validated.Failure!);
            if (!MemoriaNoteGlobParser.TryParse(request.Pattern, out pattern, out _))
                throw new InvalidOperationException("Validated tag pattern did not parse.");
        }

        var result = await NotebookOperationExecutor.ExecuteAsync(
                () => _reader.QueryTagCatalogAsync(
                    _notebookId,
                    new RepositoryTagCatalogQuery(
                        pattern,
                        request.Projection switch
                        {
                            NotebookTagCatalogProjection.Label =>
                                RepositoryTagCatalogProjection.Label,
                            NotebookTagCatalogProjection.LabelWithUsageCount =>
                                RepositoryTagCatalogProjection.LabelWithUsageCount,
                            _ => throw new ArgumentOutOfRangeException(nameof(request))
                        },
                        request.Limit),
                    cancellationToken),
                "tag.catalog.query",
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return CatalogFailure(result.Failure!);

        return NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>.Succeeded(
            Map(result.Value!));
    }

    internal async Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryCandidatesAsync(
            NotebookTagCandidateQueryRequest request,
            CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        if (request.Limit is <= 0 or > NotebookTagCandidateQueryRequest.MaximumLimit)
        {
            return CatalogFailure(NotebookFailureFactory.Validation(
                "tag.candidate.invalid_limit",
                $"A tag candidate limit must be between 1 and " +
                $"{NotebookTagCandidateQueryRequest.MaximumLimit}."));
        }
        if (!NotebookBoundedQueryExecutor.IsValidDeadline(request.Deadline))
        {
            return CatalogFailure(NotebookFailureFactory.Validation(
                "tag.candidate.invalid_deadline",
                "A tag candidate deadline must be greater than zero."));
        }
        var prefixFailure = NotebookCandidatePrefixValidator.Validate(
            request.Prefix,
            maximumScalarCount: 64,
            "tag.candidate.invalid_prefix",
            "A tag candidate prefix is invalid.");
        if (prefixFailure is not null)
            return CatalogFailure(prefixFailure);

        var result = await NotebookBoundedQueryExecutor.ExecuteAsync(
                token => _reader.QueryTagCandidatesAsync(
                    _notebookId,
                    new RepositoryTagCandidateQuery(request.Prefix, request.Limit),
                    token),
                request.Deadline,
                "tag.candidate.query",
                "tag.candidate.timeout",
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return CatalogFailure(result.Failure!);

        return NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>.Succeeded(
            Map(result.Value!));
    }

    internal async Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryMutationCandidatesAsync(
            NotebookTagMutationCandidateQueryRequest request,
            CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        if (request.MutationKind is not (NotebookPageTagMutationKind.Add or
            NotebookPageTagMutationKind.Remove))
        {
            return CatalogFailure(NotebookFailureFactory.Validation(
                "tag.mutation_candidate.invalid_kind",
                "A tag mutation candidate kind must be add or remove."));
        }

        var resolved = await ResolveAsync(request.Selector, cancellationToken)
            .ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return CatalogFailure(resolved.Failure!);

        var catalog = await QueryCandidatesAsync(
                new NotebookTagCandidateQueryRequest(
                    request.Prefix,
                    request.Limit,
                    request.Deadline),
                cancellationToken)
            .ConfigureAwait(false);
        if (!catalog.IsSuccess)
            return catalog;

        var current = resolved.Value!.Tags.ToHashSet(StringComparer.Ordinal);
        var candidates = catalog.Value!
            .Where(candidate => request.MutationKind == NotebookPageTagMutationKind.Add
                ? !current.Contains(candidate.Label)
                : current.Contains(candidate.Label))
            .Take(request.Limit)
            .ToArray();
        return NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>
            .Succeeded(candidates);
    }

    private async Task<NotebookOperationResult<NotebookPageTagSnapshot>>
        ReadSnapshotAsync(
            Func<Task<RepositoryPageTagSnapshot?>> readAsync,
            string operationCode,
            CancellationToken cancellationToken)
    {
        var result = await NotebookOperationExecutor.ExecuteAsync(
                readAsync,
                operationCode,
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return NotebookOperationResult<NotebookPageTagSnapshot>.Failed(
                result.Failure!);
        }
        return result.Value is null
            ? NotebookOperationResult<NotebookPageTagSnapshot>.Failed(
                NotebookFailureFactory.NotFound(
                    "page.not_found",
                    "The page does not exist."))
            : NotebookOperationResult<NotebookPageTagSnapshot>.Succeeded(
                Map(result.Value));
    }

    internal static NotebookPageTagSnapshot Map(RepositoryPageTagSnapshot snapshot) =>
        new(
            snapshot.NotebookId,
            snapshot.PageId,
            snapshot.Name,
            snapshot.Revision,
            snapshot.Tags);

    private static IReadOnlyList<NotebookTagCatalogEntry> Map(
        IReadOnlyList<RepositoryTagCatalogEntry> entries) =>
        entries.Select(entry => new NotebookTagCatalogEntry(
            entry.Label,
            entry.UsageCount)).ToArray();

    private static NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>
        CatalogFailure(NotebookFailure failure) =>
        NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>.Failed(failure);
}

internal static class NotebookBoundedQueryExecutor
{
    private static readonly TimeSpan MaximumDeadline =
        TimeSpan.FromMilliseconds(uint.MaxValue - 1d);

    internal static bool IsValidDeadline(TimeSpan deadline) =>
        deadline > TimeSpan.Zero && deadline <= MaximumDeadline;

    internal static async Task<NotebookOperationResult<T>> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        TimeSpan deadline,
        string operationCode,
        string timeoutCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadlineCancellation = new CancellationTokenSource();
        deadlineCancellation.CancelAfter(deadline);
        using var effectiveCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            deadlineCancellation.Token);
        try
        {
            return NotebookOperationResult<T>.Succeeded(
                await operation(effectiveCancellation.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (deadlineCancellation.IsCancellationRequested)
        {
            return NotebookOperationResult<T>.Failed(
                NotebookFailureFactory.Timeout(
                    timeoutCode,
                    "The operation exceeded its execution time limit."));
        }
        catch (Exception exception) when (NotebookFailureFactory.IsClassifiable(exception))
        {
            return NotebookOperationResult<T>.Failed(
                NotebookFailureFactory.FromException(exception, operationCode));
        }
    }
}

internal static class NotebookCandidatePrefixValidator
{
    internal static NotebookFailure? Validate(
        string prefix,
        int maximumScalarCount,
        string failureCode,
        string failureMessage)
    {
        var scalarCount = 0;
        var remaining = prefix.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(
                remaining,
                out var rune,
                out var consumed);
            if (status != OperationStatus.Done ||
                Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control)
            {
                return NotebookFailureFactory.Validation(failureCode, failureMessage);
            }

            scalarCount++;
            if (scalarCount > maximumScalarCount)
                return NotebookFailureFactory.Validation(failureCode, failureMessage);
            remaining = remaining[consumed..];
        }

        return null;
    }
}
