#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Domain.Queries;
using MemoriaNote.Domain.Repositories;
using MemoriaNote.Persistence;
using MemoriaNote.Persistence.Repositories;

namespace MemoriaNote.Application;

internal sealed class NotebookMetadataApplicationAdapter : INotebookMetadataApplication
{
    private readonly NotebookId _notebookId;
    private readonly INotebookMetadataReader _reader;
    private readonly INotebookMetadataWriter _writer;
    private readonly NotebookSessionLifetime _lifetime;

    internal NotebookMetadataApplicationAdapter(
        NotebookId notebookId,
        INotebookMetadataReader reader,
        INotebookMetadataWriter writer,
        NotebookSessionLifetime lifetime)
    {
        _notebookId = notebookId;
        _reader = reader;
        _writer = writer;
        _lifetime = lifetime;
    }

    public Task<NotebookOperationResult<NotebookMetadataSnapshot>> GetAsync(
        CancellationToken cancellationToken = default)
    {
        _lifetime.ThrowIfDisposed();
        return NotebookOperationExecutor.ExecuteAsync(
            async () => Map(await _reader
                .LoadAsync(_notebookId, cancellationToken)
                .ConfigureAwait(false)),
            "metadata.read",
            cancellationToken);
    }

    public Task<NotebookOperationResult<NotebookMetadataSnapshot>> UpdateAsync(
        NotebookMetadataChangeSet request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        return NotebookOperationExecutor.ExecuteAsync(
            async () => Map(await _writer
                .UpdateAsync(
                    _notebookId,
                    new NotebookMetadataChanges(request.Changes.ToDictionary(
                        change => change.Key,
                        change => change.Value!,
                        StringComparer.Ordinal)),
                    cancellationToken)
                .ConfigureAwait(false)),
            "metadata.update",
            cancellationToken);
    }

    private static NotebookMetadataSnapshot Map(
        Domain.Repositories.NotebookMetadataSnapshot snapshot)
    {
        return new NotebookMetadataSnapshot(
            snapshot.NotebookId,
            snapshot.Values.ToDictionary(
                entry => entry.Key,
                entry => (string?)entry.Value,
                StringComparer.Ordinal));
    }
}

internal sealed class NotebookPageApplicationAdapter : INotebookPageApplication
{
    private readonly NotebookId _notebookId;
    private readonly INotebookMetadataReader _metadataReader;
    private readonly INotebookPageReader _reader;
    private readonly INotebookBodySearchReader _bodySearchReader;
    private readonly INotebookPageWriter _writer;
    private readonly NotebookSessionLifetime _lifetime;

    internal NotebookPageApplicationAdapter(
        NotebookId notebookId,
        INotebookMetadataReader metadataReader,
        INotebookPageReader reader,
        INotebookBodySearchReader bodySearchReader,
        INotebookPageWriter writer,
        NotebookSessionLifetime lifetime)
    {
        _notebookId = notebookId;
        _metadataReader = metadataReader;
        _reader = reader;
        _bodySearchReader = bodySearchReader;
        _writer = writer;
        _lifetime = lifetime;
    }

    public async Task<NotebookOperationResult<NotebookPage>> ResolveAsync(
        PageSelector selector,
        NotebookPageTagFilter? tagFilter = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selector);
        _lifetime.ThrowIfDisposed();
        var tagFailure = NotebookPageFilterValidation.ValidateTagFilter(
            tagFilter,
            out var validatedTagFilter);
        if (tagFailure is not null)
            return NotebookOperationResult<NotebookPage>.Failed(tagFailure);

        var resolved = selector.IsName
            ? await GetByNameAsync(selector.Name, cancellationToken).ConfigureAwait(false)
            : await ResolveByIdPrefixAsync(
                    selector.PageIdPrefix,
                    cancellationToken)
                .ConfigureAwait(false);
        if (!resolved.IsSuccess || validatedTagFilter is null)
            return resolved;
        if (validatedTagFilter.Matches(resolved.Value!.Tags))
            return resolved;

        return NotebookOperationResult<NotebookPage>.Failed(
            NotebookFailureFactory.Conflict(
                "page.tag_mismatch",
                "The page does not satisfy the requested tag conditions."));
    }

    public async Task<NotebookOperationResult<NotebookPage>> GetByIdAsync(
        PageId pageId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageId);
        _lifetime.ThrowIfDisposed();
        return await ReadAsync(
                () => _reader.FindByIdAsync(_notebookId, pageId, cancellationToken),
                "page.read",
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<NotebookOperationResult<NotebookPage>> GetByNameAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        _lifetime.ThrowIfDisposed();
        return await ReadAsync(
                () => _reader.FindByNameAsync(_notebookId, name, cancellationToken),
                "page.read_by_name",
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<NotebookOperationResult<NotebookPage>> ResolveByIdPrefixAsync(
        string pageIdPrefix,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageIdPrefix);
        _lifetime.ThrowIfDisposed();
        if (!PageSelector.TryFromPageId(pageIdPrefix, out var selector))
        {
            return NotebookOperationResult<NotebookPage>.Failed(
                NotebookFailureFactory.Validation(
                    "page.invalid_id_prefix",
                    "A Page ID prefix must contain 4 to 32 hexadecimal characters."));
        }

        var matches = await NotebookOperationExecutor.ExecuteAsync(
                () => _reader.ListByIdPrefixAsync(
                    _notebookId,
                    selector.PageIdPrefix,
                    maximumCount: 2,
                    cancellationToken),
                "page.resolve_id_prefix",
                cancellationToken)
            .ConfigureAwait(false);
        if (!matches.IsSuccess)
        {
            return NotebookOperationResult<NotebookPage>.Failed(matches.Failure!);
        }
        if (matches.Value!.Count == 0)
        {
            return NotebookOperationResult<NotebookPage>.Failed(
                NotebookFailureFactory.NotFound(
                    "page.not_found",
                    "No page matches the Page ID prefix."));
        }
        if (matches.Value.Count > 1)
        {
            return NotebookOperationResult<NotebookPage>.Failed(
                NotebookFailureFactory.Conflict(
                    "page.ambiguous_id_prefix",
                    "The Page ID prefix matches more than one page."));
        }

        return NotebookOperationResult<NotebookPage>.Succeeded(Map(matches.Value[0]));
    }

    public Task<NotebookOperationResult<int>> CountAsync(
        CancellationToken cancellationToken = default)
    {
        _lifetime.ThrowIfDisposed();
        return NotebookOperationExecutor.ExecuteAsync(
            () => _reader.CountAsync(_notebookId, cancellationToken),
            "page.count",
            cancellationToken);
    }

    public Task<NotebookOperationResult<IReadOnlyList<NotebookPageSummary>>> ListSummariesAsync(
        int skipCount,
        int takeCount,
        CancellationToken cancellationToken = default)
    {
        _lifetime.ThrowIfDisposed();
        return NotebookOperationExecutor.ExecuteAsync<IReadOnlyList<NotebookPageSummary>>(
            async () => (await _reader.ListSummariesAsync(
                    _notebookId,
                    skipCount,
                    takeCount,
                    cancellationToken)
                .ConfigureAwait(false)).Select(Map).ToArray(),
            "page.list_summaries",
            cancellationToken);
    }

    public async Task<NotebookOperationResult<IReadOnlyList<NotebookPageSummary>>> QuerySummariesAsync(
        NotebookPageQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var started = await StartPageQueryAsync(request, cancellationToken)
            .ConfigureAwait(false);
        if (!started.IsSuccess)
        {
            return NotebookOperationResult<IReadOnlyList<NotebookPageSummary>>.Failed(
                started.Failure!);
        }

        await using var session = started.Value!;
        var summaries = new List<NotebookPageSummary>();
        while (true)
        {
            var read = await session.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (!read.IsSuccess)
            {
                return NotebookOperationResult<IReadOnlyList<NotebookPageSummary>>.Failed(
                    read.Failure!);
            }

            summaries.AddRange(read.Value!.Summaries);
            if (read.Value.IsCompleted)
            {
                return NotebookOperationResult<IReadOnlyList<NotebookPageSummary>>.Succeeded(
                    summaries.AsReadOnly());
            }
        }
    }

    public Task<NotebookOperationResult<NotebookPageQuerySession>> StartPageQueryAsync(
        NotebookPageQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        var failure = ValidatePageQuery(request, out var query);
        if (failure is not null)
        {
            return Task.FromResult(
                NotebookOperationResult<NotebookPageQuerySession>.Failed(failure));
        }

        return NotebookPageQuerySession.StartAsync(
            token => _reader.StartQueryAsync(_notebookId, query!, token),
            _lifetime,
            cancellationToken);
    }

    private static NotebookFailure? ValidatePageQuery(
        NotebookPageQueryRequest request,
        out RepositoryPageQuery? query)
    {
        query = null;
        if (!Enum.IsDefined(request.Sort))
        {
            return NotebookFailureFactory.Validation(
                "page.query.invalid_sort",
                "The page query sort is not supported.");
        }
        if (request.Limit <= 0)
        {
            return NotebookFailureFactory.Validation(
                "page.query.invalid_limit",
                "A page query limit must be greater than zero.");
        }

        if (!Enum.IsDefined(request.Projection))
        {
            return NotebookFailureFactory.Validation(
                "page.query.invalid_projection",
                "The page query projection is not supported.");
        }
        var patternFailure = NotebookPageFilterValidation.ValidateNamePattern(
            request.Filter?.NamePattern,
            "page.query",
            out var pattern);
        if (patternFailure is not null)
            return patternFailure;
        var tagFailure = NotebookPageFilterValidation.ValidateTagFilter(
            request.Filter?.Tags,
            out var tagFilter);
        if (tagFailure is not null)
            return tagFailure;

        query = new RepositoryPageQuery(
            pattern,
            tagFilter,
            request.Projection switch
            {
                NotebookPageQueryProjection.Summary =>
                    RepositoryPageQueryProjection.Summary,
                NotebookPageQueryProjection.SummaryWithTags =>
                    RepositoryPageQueryProjection.SummaryWithTags,
                _ => throw new ArgumentOutOfRangeException(nameof(request))
            },
            request.Sort switch
            {
                NotebookPageQuerySort.Name => RepositoryPageQuerySort.Name,
                NotebookPageQuerySort.Updated => RepositoryPageQuerySort.Updated,
                NotebookPageQuerySort.Created => RepositoryPageQuerySort.Created,
                _ => throw new ArgumentOutOfRangeException(nameof(request))
            },
            request.Reverse,
            request.Limit);
        return null;
    }

    public async Task<NotebookOperationResult<NotebookBodySearchSession>> StartBodySearchAsync(
        NotebookBodySearchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        if (!Enum.IsDefined(request.Sort))
        {
            return NotebookOperationResult<NotebookBodySearchSession>.Failed(
                NotebookFailureFactory.Validation(
                    "page.search.invalid_sort",
                    "The body-search sort is not supported."));
        }
        if (!Enum.IsDefined(request.CaseSensitivity))
        {
            return NotebookOperationResult<NotebookBodySearchSession>.Failed(
                NotebookFailureFactory.Validation(
                    "page.search.invalid_case_sensitivity",
                    "The body-search case sensitivity is not supported."));
        }
        var patternFailure = NotebookPageFilterValidation.ValidateNamePattern(
            request.Filter?.NamePattern,
            "page.search.name",
            out var namePattern);
        if (patternFailure is not null)
        {
            return NotebookOperationResult<NotebookBodySearchSession>.Failed(
                patternFailure);
        }
        var tagFailure = NotebookPageFilterValidation.ValidateTagFilter(
            request.Filter?.Tags,
            out var tagFilter);
        if (tagFailure is not null)
        {
            return NotebookOperationResult<NotebookBodySearchSession>.Failed(tagFailure);
        }
        return await NotebookBodySearchOperation.StartAsync(
                _notebookId,
                _bodySearchReader,
                request.Query,
                namePattern,
                tagFilter,
                request.Sort switch
                {
                    NotebookBodySearchSort.Name => RepositoryBodySearchSort.Name,
                    NotebookBodySearchSort.Updated => RepositoryBodySearchSort.Updated,
                    _ => throw new ArgumentOutOfRangeException(nameof(request))
                },
                request.Limit,
                request.IncludeSnippet,
                request.CaseSensitivity switch
                {
                    NotebookBodySearchCaseSensitivity.Insensitive =>
                        RepositoryBodySearchCaseSensitivity.Insensitive,
                    NotebookBodySearchCaseSensitivity.Sensitive =>
                        RepositoryBodySearchCaseSensitivity.Sensitive,
                    _ => throw new ArgumentOutOfRangeException(nameof(request))
                },
                request.Timeout,
                _lifetime,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<NotebookOperationResult<NotebookPage>> CreateAsync(
        NotebookPageCreateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        var validatedTags = NotebookPageTagValidator.ValidateLabels(request.Tags);
        if (!validatedTags.IsSuccess)
            return NotebookOperationResult<NotebookPage>.Failed(validatedTags.Failure!);
        var writeFailure = await CheckWritableAsync(cancellationToken).ConfigureAwait(false);
        if (writeFailure is not null)
            return NotebookOperationResult<NotebookPage>.Failed(writeFailure);
        var result = await NotebookOperationExecutor.ExecuteAsync(
                () => _writer.CreateAsync(
                    _notebookId,
                    new RepositoryPageCreateRequest(
                        request.Name,
                        request.Text,
                        validatedTags.Value!),
                    cancellationToken),
                "page.create",
                cancellationToken)
            .ConfigureAwait(false);
        return MapWrite(result);
    }

    public async Task<NotebookOperationResult<NotebookPage>> ReplaceAsync(
        PageId pageId,
        long expectedRevision,
        NotebookPageReplaceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageId);
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        var validatedTags = NotebookPageTagValidator.ValidateLabels(request.Tags);
        if (!validatedTags.IsSuccess)
            return NotebookOperationResult<NotebookPage>.Failed(validatedTags.Failure!);
        var writeFailure = await CheckWritableAsync(cancellationToken).ConfigureAwait(false);
        if (writeFailure is not null)
            return NotebookOperationResult<NotebookPage>.Failed(writeFailure);
        var result = await NotebookOperationExecutor.ExecuteAsync(
                () => _writer.UpdateAsync(
                    _notebookId,
                    pageId,
                    expectedRevision,
                    new RepositoryPageUpdateRequest(
                        request.Name,
                        request.Text,
                        validatedTags.Value!),
                    cancellationToken),
                "page.replace",
                cancellationToken)
            .ConfigureAwait(false);
        return MapWrite(result);
    }

    public async Task<NotebookOperationResult<bool>> DeleteAsync(
        PageId pageId,
        long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageId);
        _lifetime.ThrowIfDisposed();
        var writeFailure = await CheckWritableAsync(cancellationToken).ConfigureAwait(false);
        if (writeFailure is not null)
            return NotebookOperationResult<bool>.Failed(writeFailure);
        var result = await NotebookOperationExecutor.ExecuteAsync(
                () => _writer.DeleteAsync(
                    _notebookId,
                    pageId,
                    expectedRevision,
                    cancellationToken),
                "page.delete",
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return NotebookOperationResult<bool>.Failed(result.Failure!);

        return result.Value!.Status switch
        {
            RepositoryPageWriteStatus.Success => NotebookOperationResult<bool>.Succeeded(true),
            RepositoryPageWriteStatus.NotFound => NotebookOperationResult<bool>.Failed(
                NotebookFailureFactory.NotFound("page.not_found", "The page does not exist.")),
            RepositoryPageWriteStatus.RevisionConflict => NotebookOperationResult<bool>.Failed(
                NotebookFailureFactory.Conflict(
                    "page.revision_conflict",
                    "The page revision has changed.")),
            RepositoryPageWriteStatus.NameConflict => throw new InvalidOperationException(
                "A delete operation cannot report a page name conflict."),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
    }

    private async Task<NotebookOperationResult<NotebookPage>> ReadAsync(
        Func<Task<RepositoryPage>> readAsync,
        string operationCode,
        CancellationToken cancellationToken)
    {
        var result = await NotebookOperationExecutor
            .ExecuteAsync(readAsync, operationCode, cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return NotebookOperationResult<NotebookPage>.Failed(result.Failure!);
        if (result.Value is null)
        {
            return NotebookOperationResult<NotebookPage>.Failed(
                NotebookFailureFactory.NotFound(
                    "page.not_found",
                    "The page does not exist."));
        }

        return NotebookOperationResult<NotebookPage>.Succeeded(Map(result.Value));
    }

    private async Task<NotebookFailure?> CheckWritableAsync(
        CancellationToken cancellationToken)
    {
        var metadata = await NotebookOperationExecutor.ExecuteAsync(
                () => _metadataReader.LoadAsync(_notebookId, cancellationToken),
                "page.read_metadata",
                cancellationToken)
            .ConfigureAwait(false);
        if (!metadata.IsSuccess)
            return metadata.Failure;

        return metadata.Value!.Values.TryGetValue("ReadOnly", out var value) &&
               string.Equals(value, bool.TrueString, StringComparison.Ordinal)
            ? NotebookFailureFactory.Conflict(
                "notebook.read_only",
                "The notebook is read-only.")
            : null;
    }

    private static NotebookOperationResult<NotebookPage> MapWrite(
        NotebookOperationResult<RepositoryPageWriteResult> result)
    {
        if (!result.IsSuccess)
            return NotebookOperationResult<NotebookPage>.Failed(result.Failure!);

        return result.Value!.Status switch
        {
            RepositoryPageWriteStatus.Success =>
                NotebookOperationResult<NotebookPage>.Succeeded(Map(result.Value.Page)),
            RepositoryPageWriteStatus.NotFound => NotebookOperationResult<NotebookPage>.Failed(
                NotebookFailureFactory.NotFound("page.not_found", "The page does not exist.")),
            RepositoryPageWriteStatus.RevisionConflict =>
                NotebookOperationResult<NotebookPage>.Failed(
                    NotebookFailureFactory.Conflict(
                        "page.revision_conflict",
                        "The page revision has changed.")),
            RepositoryPageWriteStatus.NameConflict => NotebookOperationResult<NotebookPage>.Failed(
                NotebookFailureFactory.Conflict(
                    "page.name_conflict",
                    "Another page has the same name.")),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
    }

    private static NotebookPage Map(RepositoryPage page) => new(
        page.NotebookId,
        page.PageId,
        page.Name,
        page.CreateTimeUtc,
        page.UpdateTimeUtc,
        page.Revision,
        page.Tags,
        page.Text);

    private static NotebookPageSummary Map(RepositoryPageSummary page) => new(
        page.NotebookId,
        page.PageId,
        page.Name,
        page.CreateTimeUtc,
        page.UpdateTimeUtc,
        page.Revision);

}

internal sealed class NotebookPageTagApplicationAdapter : INotebookPageTagApplication
{
    private readonly NotebookId _notebookId;
    private readonly INotebookPageTagReader _reader;
    private readonly INotebookPageTagWriter _writer;
    private readonly NotebookSessionLifetime _lifetime;

    internal NotebookPageTagApplicationAdapter(
        NotebookId notebookId,
        INotebookPageTagReader reader,
        INotebookPageTagWriter writer,
        NotebookSessionLifetime lifetime)
    {
        _notebookId = notebookId;
        _reader = reader;
        _writer = writer;
        _lifetime = lifetime;
    }

    public async Task<NotebookOperationResult<NotebookPageTagSnapshot>> ResolveAsync(
        PageSelector selector,
        CancellationToken cancellationToken = default)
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

    public async Task<NotebookOperationResult<NotebookPageTagMutationResult>> MutateAsync(
        PageId pageId,
        long expectedRevision,
        NotebookPageTagMutationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageId);
        ArgumentNullException.ThrowIfNull(request);
        _lifetime.ThrowIfDisposed();
        if (!Enum.IsDefined(request.Kind))
        {
            return MutationFailure(NotebookFailureFactory.Validation(
                "tag.mutation.invalid_kind",
                "The page-tag mutation kind is not supported."));
        }
        if (expectedRevision <= 0)
        {
            return MutationFailure(NotebookFailureFactory.Validation(
                "page.invalid_revision",
                "The expected page revision must be greater than zero."));
        }

        var validated = NotebookPageTagValidator.ValidateLabels(request.Labels);
        if (!validated.IsSuccess)
            return MutationFailure(validated.Failure!);
        if ((request.Kind is NotebookPageTagMutationKind.Add or
                NotebookPageTagMutationKind.Remove) &&
            validated.Value!.Count == 0)
        {
            return MutationFailure(NotebookFailureFactory.Validation(
                "tag.mutation.empty",
                "Add and remove operations require at least one tag label."));
        }

        var state = await NotebookOperationExecutor.ExecuteAsync(
                () => _reader.ReadTagMutationStateAsync(
                    _notebookId,
                    pageId,
                    cancellationToken),
                "page_tags.read_mutation_state",
                cancellationToken)
            .ConfigureAwait(false);
        if (!state.IsSuccess)
            return MutationFailure(state.Failure!);
        if (state.Value!.Snapshot is null)
        {
            return MutationFailure(NotebookFailureFactory.NotFound(
                "page.not_found",
                "The page does not exist."));
        }
        if (state.Value.IsReadOnly)
        {
            return MutationFailure(NotebookFailureFactory.Conflict(
                "notebook.read_only",
                "The notebook is read-only."));
        }

        var current = state.Value.Snapshot;
        if (current.Revision != expectedRevision)
        {
            return MutationFailure(NotebookFailureFactory.Conflict(
                "page.revision_conflict",
                "The page revision has changed."));
        }

        var resultTags = ResultTags(current.Tags, request.Kind, validated.Value!);
        if (current.Tags.SequenceEqual(resultTags, StringComparer.Ordinal))
        {
            return NotebookOperationResult<NotebookPageTagMutationResult>.Succeeded(
                new NotebookPageTagMutationResult(changed: false, Map(current)));
        }

        var written = await NotebookOperationExecutor.ExecuteAsync(
                () => _writer.UpdateTagsAsync(
                    _notebookId,
                    pageId,
                    expectedRevision,
                    resultTags,
                    cancellationToken),
                "page_tags.mutate",
                cancellationToken)
            .ConfigureAwait(false);
        if (!written.IsSuccess)
            return MutationFailure(written.Failure!);

        return written.Value!.Status switch
        {
            RepositoryPageTagWriteStatus.Success =>
                NotebookOperationResult<NotebookPageTagMutationResult>.Succeeded(
                    new NotebookPageTagMutationResult(
                        changed: true,
                        Map(written.Value.Snapshot!))),
            RepositoryPageTagWriteStatus.NotFound => MutationFailure(
                NotebookFailureFactory.NotFound(
                    "page.not_found",
                    "The page does not exist.")),
            RepositoryPageTagWriteStatus.RevisionConflict => MutationFailure(
                NotebookFailureFactory.Conflict(
                    "page.revision_conflict",
                    "The page revision has changed.")),
            RepositoryPageTagWriteStatus.ReadOnly => MutationFailure(
                NotebookFailureFactory.Conflict(
                    "notebook.read_only",
                    "The notebook is read-only.")),
            _ => throw new ArgumentOutOfRangeException(nameof(written))
        };
    }

    public async Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryCatalogAsync(
            NotebookTagCatalogQueryRequest request,
            CancellationToken cancellationToken = default)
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
            result.Value!
                .Select(entry => new NotebookTagCatalogEntry(
                    entry.Label,
                    entry.UsageCount))
                .ToArray());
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

    private static IReadOnlyList<string> ResultTags(
        IReadOnlyList<string> current,
        NotebookPageTagMutationKind kind,
        IReadOnlyList<string> input)
    {
        IEnumerable<string> result = kind switch
        {
            NotebookPageTagMutationKind.Add => current.Concat(input),
            NotebookPageTagMutationKind.Remove => current.Where(
                tag => !input.Contains(tag, StringComparer.Ordinal)),
            NotebookPageTagMutationKind.Replace => input,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var canonical = NotebookPageTagValidator.ValidateLabels(result.ToArray());
        if (!canonical.IsSuccess)
            throw new InvalidOperationException("A validated tag mutation became invalid.");
        return canonical.Value!;
    }

    private static NotebookPageTagSnapshot Map(RepositoryPageTagSnapshot snapshot) =>
        new(
            snapshot.NotebookId,
            snapshot.PageId,
            snapshot.Name,
            snapshot.Revision,
            snapshot.Tags);

    private static NotebookOperationResult<NotebookPageTagMutationResult>
        MutationFailure(NotebookFailure failure) =>
        NotebookOperationResult<NotebookPageTagMutationResult>.Failed(failure);

    private static NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>
        CatalogFailure(NotebookFailure failure) =>
        NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>.Failed(failure);
}

internal static class NotebookOperationExecutor
{
    internal static async Task<NotebookOperationResult<T>> ExecuteAsync<T>(
        Func<Task<T>> operation,
        string operationCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return NotebookOperationResult<T>.Succeeded(
                await operation().ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (NotebookFailureFactory.IsClassifiable(exception))
        {
            return NotebookOperationResult<T>.Failed(
                NotebookFailureFactory.FromException(exception, operationCode));
        }
    }

}

internal static class NotebookFailureFactory
{
    internal static NotebookFailure Validation(string code, string message) =>
        new(NotebookFailureCategory.Validation, code, message);

    internal static NotebookFailure NotFound(string code, string message) =>
        new(NotebookFailureCategory.NotFound, code, message);

    internal static NotebookFailure Conflict(string code, string message) =>
        new(NotebookFailureCategory.Conflict, code, message);

    internal static NotebookFailure Format(string code, string message) =>
        new(NotebookFailureCategory.Format, code, message);

    internal static NotebookFailure DerivedData(string code, string message) =>
        new(NotebookFailureCategory.DerivedData, code, message);

    internal static NotebookFailure Timeout(string code, string message) =>
        new(NotebookFailureCategory.Timeout, code, message);

    internal static bool IsClassifiable(Exception exception) =>
        exception is ArgumentException or InvalidDataException or IOException or
        NotebookBodySearchIndexException or
        UnauthorizedAccessException || NotebookStorageFailureClassifier.CanClassify(exception);

    internal static NotebookFailure FromException(Exception exception, string operationCode)
    {
        return exception switch
        {
            NotebookBodySearchCaseSensitivityException => Validation(
                $"{operationCode}.unsupported_case_sensitivity",
                "The selected body-search candidate does not support " +
                "case-sensitive matching."),
            NotebookBodySearchValidationException => Validation(
                $"{operationCode}.keyword_too_short",
                "Trigram body search requires every keyword to contain at least " +
                "three Unicode scalars."),
            NotebookBodySearchIndexException => DerivedData(
                $"{operationCode}.index_invalid",
                "The selected body-search index is missing or invalid."),
            ArgumentException => Validation(
                $"{operationCode}.invalid_value",
                "The operation contains an invalid value."),
            InvalidDataException => Format(
                $"{operationCode}.invalid_data",
                "The notebook contains invalid persisted data."),
            NotebookRecognitionConcurrentChangeException => new NotebookFailure(
                NotebookFailureCategory.AccessOrBusy,
                $"{operationCode}.busy",
                "The notebook changed while its format was being recognized."),
            UnauthorizedAccessException => new NotebookFailure(
                NotebookFailureCategory.AccessOrBusy,
                $"{operationCode}.access_denied",
                "Access to the notebook was denied."),
            IOException => new NotebookFailure(
                NotebookFailureCategory.AccessOrBusy,
                $"{operationCode}.io_failure",
                "The notebook could not be accessed."),
            _ => FromStorageFailure(
                NotebookStorageFailureClassifier.Classify(exception),
                operationCode)
        };
    }

    private static NotebookFailure FromStorageFailure(
        NotebookStorageFailureKind failure,
        string operationCode)
    {
        return failure switch
        {
            NotebookStorageFailureKind.Busy => new NotebookFailure(
                NotebookFailureCategory.AccessOrBusy,
                $"{operationCode}.busy",
                "The notebook is busy or locked."),
            NotebookStorageFailureKind.Access => new NotebookFailure(
                NotebookFailureCategory.AccessOrBusy,
                $"{operationCode}.access_failure",
                "The notebook could not be accessed."),
            NotebookStorageFailureKind.Constraint => Validation(
                $"{operationCode}.invalid_data",
                "The operation contains conflicting or invalid logical data."),
            NotebookStorageFailureKind.Unexpected => new NotebookFailure(
                NotebookFailureCategory.UnexpectedStorage,
                $"{operationCode}.storage_failure",
                "The storage provider could not complete the operation."),
            _ => throw new ArgumentOutOfRangeException(nameof(failure))
        };
    }
}
