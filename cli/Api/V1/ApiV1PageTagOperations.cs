#nullable enable

using System;
using System.Collections.Generic;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Runs API v1 page and tag operations.</summary>
internal sealed class ApiV1PageTagOperations
{
    private readonly ApiV1CommandExecutor _executor;
    private readonly NotebookTargetResolver _notebookResolver;
    private readonly ApiV1BodyInputReader _bodyInput;

    internal ApiV1PageTagOperations(
        ApiV1CommandExecutor executor,
        NotebookTargetResolver notebookResolver,
        ApiV1BodyInputReader bodyInput)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _notebookResolver = notebookResolver ??
            throw new ArgumentNullException(nameof(notebookResolver));
        _bodyInput = bodyInput ?? throw new ArgumentNullException(nameof(bodyInput));
    }

    internal Task<int> CreatePageAsync(
        string? workspaceOption,
        string? notebookOption,
        string name,
        IReadOnlyList<string> tags,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesCreate,
            output,
            ApiV1JsonSerializerContext.Default.PageResponse,
            token => CreatePageResponseAsync(
                workspaceOption,
                notebookOption,
                name,
                tags,
                token),
            cancellationToken);

    internal Task<int> UpdatePageAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesUpdate,
            output,
            ApiV1JsonSerializerContext.Default.PageMutationResponse,
            token => UpdatePageResponseAsync(
                workspaceOption,
                notebookOption,
                pageId,
                expectedRevision,
                tagPatterns,
                untagged,
                token),
            cancellationToken);

    internal Task<int> GetPageAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageName,
        string? pageId,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesGet,
            output,
            ApiV1JsonSerializerContext.Default.PageResponse,
            token => GetPageResponseAsync(
                workspaceOption,
                notebookOption,
                pageName,
                pageId,
                tagPatterns,
                untagged,
                token),
            cancellationToken);

    internal Task<int> ListPagesAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageNamePattern,
        string? sort,
        bool reverse,
        int? limit,
        bool includeTags,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        bool stream,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        if (stream)
        {
            return StreamPagesAsync(
                workspaceOption,
                notebookOption,
                pageNamePattern,
                sort,
                reverse,
                limit,
                includeTags,
                tagPatterns,
                untagged,
                output,
                cancellationToken);
        }

        return _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesList,
            output,
            ApiV1JsonSerializerContext.Default.PageListResponse,
            token => ListPagesResponseAsync(
                workspaceOption,
                notebookOption,
                pageNamePattern,
                sort,
                reverse,
                limit,
                includeTags,
                tagPatterns,
                untagged,
                token),
            cancellationToken);
    }

    internal Task<int> FindPagesAsync(
        string? workspaceOption,
        string? notebookOption,
        IReadOnlyList<string> keywords,
        string? sort,
        int? limit,
        bool caseSensitive,
        bool noSnippet,
        string? pageNamePattern,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        bool stream,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        if (stream)
        {
            return StreamFindAsync(
                workspaceOption,
                notebookOption,
                keywords,
                sort,
                limit,
                caseSensitive,
                noSnippet,
                pageNamePattern,
                tagPatterns,
                untagged,
                output,
                cancellationToken);
        }

        return _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesFind,
            output,
            ApiV1JsonSerializerContext.Default.PageFindResponse,
            token => FindPagesResponseAsync(
                workspaceOption,
                notebookOption,
                keywords,
                sort,
                limit,
                caseSensitive,
                noSnippet,
                pageNamePattern,
                tagPatterns,
                untagged,
                token),
            cancellationToken);
    }

    internal Task<int> RenamePageAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        string newName,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesRename,
            output,
            ApiV1JsonSerializerContext.Default.PageMutationResponse,
            token => RenamePageResponseAsync(
                workspaceOption,
                notebookOption,
                pageId,
                expectedRevision,
                newName,
                tagPatterns,
                untagged,
                token),
            cancellationToken);

    internal Task<int> DeletePageAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        bool dryRun,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.PagesDelete,
            output,
            ApiV1JsonSerializerContext.Default.PageDeleteResponse,
            token => DeletePageResponseAsync(
                workspaceOption,
                notebookOption,
                pageId,
                expectedRevision,
                dryRun,
                tagPatterns,
                untagged,
                token),
            cancellationToken);

    internal Task<int> ListTagsAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pattern,
        int? limit,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.TagsList,
            output,
            ApiV1JsonSerializerContext.Default.TagCatalogResponse,
            token => ListTagsResponseAsync(
                workspaceOption,
                notebookOption,
                pattern,
                limit,
                token),
            cancellationToken);

    internal Task<int> GetTagsAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageName,
        string? pageId,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.TagsGet,
            output,
            ApiV1JsonSerializerContext.Default.PageTagsResponse,
            token => GetTagsResponseAsync(
                workspaceOption,
                notebookOption,
                pageName,
                pageId,
                token),
            cancellationToken);

    internal Task<int> MutateTagsAsync(
        string operation,
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        IReadOnlyList<string> labels,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            operation,
            output,
            ApiV1JsonSerializerContext.Default.TagMutationResponse,
            token => MutateTagsResponseAsync(
                operation,
                workspaceOption,
                notebookOption,
                pageId,
                expectedRevision,
                labels,
                token),
            cancellationToken);

    private async Task<ApiV1Response<ApiV1PageData>> CreatePageResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string name,
        IReadOnlyList<string> tags,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesCreate;
        if (!IsValidPageName(name))
        {
            return ApiV1ResponseFactory.Failure<ApiV1PageData>(
                operation,
                ApiV1ErrorRegistry.PageInvalidName,
                new ApiV1EmptyDetails());
        }
        if (!TryValidateLabels(
            operation,
            tags,
            out var canonicalTags,
            out ApiV1Response<ApiV1PageData>? labelFailure))
        {
            return labelFailure!;
        }

        var body = await _bodyInput.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (body.Error is not null)
            return BodyFailure<ApiV1PageData>(operation, body.Error);

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var created = await resolved.Pages.CreateAsync(
                new NotebookPageCreateRequest(name, body.Body!, canonicalTags!),
                cancellationToken)
            .ConfigureAwait(false);
        return created.IsSuccess
            ? ApiV1ResponseFactory.Success(operation, MapPage(created.Value!))
            : MapPageFailure<ApiV1PageData>(operation, created.Failure!);
    }

    private async Task<ApiV1Response<ApiV1PageMutationData>> UpdatePageResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesUpdate;
        if (!TryCreateMutationSelector<ApiV1PageMutationData>(
            operation,
            pageId,
            expectedRevision,
            out var selector,
            out var pageIdValue,
            out var inputFailure))
        {
            return inputFailure!;
        }
        if (!TryCreateTagFilter(
            operation,
            tagPatterns,
            untagged,
            out var filter,
            out ApiV1Response<ApiV1PageMutationData>? filterFailure))
        {
            return filterFailure!;
        }

        var body = await _bodyInput.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (body.Error is not null)
            return BodyFailure<ApiV1PageMutationData>(operation, body.Error);

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageMutationData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var current = await resolved.Pages.ResolveAsync(
                selector!,
                filter,
                cancellationToken)
            .ConfigureAwait(false);
        if (!current.IsSuccess)
        {
            return MapPageFailure<ApiV1PageMutationData>(
                operation,
                current.Failure!,
                pageId: pageId);
        }
        var writable = await CheckWritableAsync<ApiV1PageMutationData>(
                operation,
                resolved,
                cancellationToken)
            .ConfigureAwait(false);
        if (writable is not null)
            return writable;
        if (current.Value!.Revision != expectedRevision)
            return RevisionConflict<ApiV1PageMutationData>(operation, pageId!, expectedRevision!.Value);
        if (string.Equals(current.Value.Text, body.Body, StringComparison.Ordinal))
        {
            return ApiV1ResponseFactory.Success(
                operation,
                MapMutation(current.Value, expectedRevision.Value, changed: false));
        }

        var updated = await resolved.Pages.ReplaceAsync(
                pageIdValue!,
                expectedRevision.Value,
                new NotebookPageReplaceRequest(
                    current.Value.Name,
                    body.Body!,
                    current.Value.Tags),
                cancellationToken)
            .ConfigureAwait(false);
        return updated.IsSuccess
            ? ApiV1ResponseFactory.Success(
                operation,
                MapMutation(updated.Value!, expectedRevision.Value, changed: true))
            : MapMutationFailure<ApiV1PageMutationData>(
                operation,
                updated.Failure!,
                pageId!,
                expectedRevision.Value);
    }

    private async Task<ApiV1Response<ApiV1PageMutationData>> RenamePageResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        string newName,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesRename;
        if (!IsValidPageName(newName))
        {
            return ApiV1ResponseFactory.Failure<ApiV1PageMutationData>(
                operation,
                ApiV1ErrorRegistry.PageInvalidName,
                new ApiV1EmptyDetails());
        }
        if (!TryCreateMutationSelector<ApiV1PageMutationData>(
            operation,
            pageId,
            expectedRevision,
            out var selector,
            out var pageIdValue,
            out var inputFailure))
        {
            return inputFailure!;
        }
        if (!TryCreateTagFilter(
            operation,
            tagPatterns,
            untagged,
            out var filter,
            out ApiV1Response<ApiV1PageMutationData>? filterFailure))
        {
            return filterFailure!;
        }

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageMutationData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var current = await resolved.Pages.ResolveAsync(
                selector!,
                filter,
                cancellationToken)
            .ConfigureAwait(false);
        if (!current.IsSuccess)
        {
            return MapPageFailure<ApiV1PageMutationData>(
                operation,
                current.Failure!,
                pageId: pageId);
        }
        var writable = await CheckWritableAsync<ApiV1PageMutationData>(
                operation,
                resolved,
                cancellationToken)
            .ConfigureAwait(false);
        if (writable is not null)
            return writable;
        if (current.Value!.Revision != expectedRevision)
            return RevisionConflict<ApiV1PageMutationData>(operation, pageId!, expectedRevision!.Value);
        if (string.Equals(current.Value.Name, newName, StringComparison.Ordinal))
        {
            return ApiV1ResponseFactory.Success(
                operation,
                MapMutation(current.Value, expectedRevision.Value, changed: false));
        }

        var renamed = await resolved.Pages.ReplaceAsync(
                pageIdValue!,
                expectedRevision.Value,
                new NotebookPageReplaceRequest(
                    newName,
                    current.Value.Text,
                    current.Value.Tags),
                cancellationToken)
            .ConfigureAwait(false);
        return renamed.IsSuccess
            ? ApiV1ResponseFactory.Success(
                operation,
                MapMutation(renamed.Value!, expectedRevision.Value, changed: true))
            : MapMutationFailure<ApiV1PageMutationData>(
                operation,
                renamed.Failure!,
                pageId!,
                expectedRevision.Value);
    }

    private async Task<ApiV1Response<ApiV1PageDeleteData>> DeletePageResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        bool dryRun,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesDelete;
        if (!TryCreateMutationSelector<ApiV1PageDeleteData>(
            operation,
            pageId,
            expectedRevision,
            out var selector,
            out var pageIdValue,
            out var inputFailure))
        {
            return inputFailure!;
        }
        if (!TryCreateTagFilter(
            operation,
            tagPatterns,
            untagged,
            out var filter,
            out ApiV1Response<ApiV1PageDeleteData>? filterFailure))
        {
            return filterFailure!;
        }

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageDeleteData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var current = await resolved.Pages.ResolveAsync(
                selector!,
                filter,
                cancellationToken)
            .ConfigureAwait(false);
        if (!current.IsSuccess)
        {
            return MapPageFailure<ApiV1PageDeleteData>(
                operation,
                current.Failure!,
                pageId: pageId);
        }
        if (!dryRun)
        {
            var writable = await CheckWritableAsync<ApiV1PageDeleteData>(
                    operation,
                    resolved,
                    cancellationToken)
                .ConfigureAwait(false);
            if (writable is not null)
                return writable;
        }
        if (current.Value!.Revision != expectedRevision)
            return RevisionConflict<ApiV1PageDeleteData>(operation, pageId!, expectedRevision!.Value);
        if (dryRun)
        {
            return ApiV1ResponseFactory.Success(
                operation,
                MapDelete(current.Value, expectedRevision.Value, dryRun: true, deleted: false));
        }

        var deleted = await resolved.Pages.DeleteAsync(
                pageIdValue!,
                expectedRevision.Value,
                cancellationToken)
            .ConfigureAwait(false);
        return deleted.IsSuccess
            ? ApiV1ResponseFactory.Success(
                operation,
                MapDelete(current.Value, expectedRevision.Value, dryRun: false, deleted: true))
            : MapMutationFailure<ApiV1PageDeleteData>(
                operation,
                deleted.Failure!,
                pageId!,
                expectedRevision.Value);
    }

    private async Task<ApiV1Response<ApiV1TagCatalogData>> ListTagsResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pattern,
        int? limit,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.TagsList;
        if (limit <= 0)
        {
            return ApiV1ResponseFactory.Failure<ApiV1TagCatalogData>(
                operation,
                ApiV1ErrorRegistry.PageQueryInvalidLimit,
                new ApiV1PageQueryLimitDetails(1, maximum: null, actual: limit));
        }
        if (pattern is not null &&
            !NotebookPageTagValidator.ValidatePattern(pattern).IsSuccess)
        {
            return ApiV1ResponseFactory.Failure<ApiV1TagCatalogData>(
                operation,
                ApiV1ErrorRegistry.TagInvalidPattern,
                new ApiV1TagIndexDetails(0));
        }

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1TagCatalogData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var queried = await resolved.PageTags.QueryCatalogAsync(
                new NotebookTagCatalogQueryRequest(
                    pattern,
                    NotebookTagCatalogProjection.LabelWithUsageCount,
                    limit),
                cancellationToken)
            .ConfigureAwait(false);
        if (!queried.IsSuccess)
        {
            return MapPageFailure<ApiV1TagCatalogData>(
                operation,
                queried.Failure!);
        }

        return ApiV1ResponseFactory.Success(
            operation,
            new ApiV1TagCatalogData(queried.Value!
                .Select(entry => new ApiV1TagCatalogEntryData(
                    entry.Label,
                    entry.UsageCount ?? throw new InvalidOperationException(
                        "A usage-count tag projection returned no count.")))
                .ToArray()));
    }

    private async Task<ApiV1Response<ApiV1PageTagsData>> GetTagsResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageName,
        string? pageId,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.TagsGet;
        if (!TryCreateSelector(pageName, pageId, allowPrefix: true, out var selector))
        {
            return ApiV1ResponseFactory.Failure<ApiV1PageTagsData>(
                operation,
                ApiV1ErrorRegistry.PageInvalidId,
                SelectorDetails(pageName, pageId));
        }

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageTagsData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var read = await resolved.PageTags.ResolveAsync(selector!, cancellationToken)
            .ConfigureAwait(false);
        if (!read.IsSuccess)
        {
            return MapPageFailure<ApiV1PageTagsData>(
                operation,
                read.Failure!,
                pageName,
                pageId);
        }

        return ApiV1ResponseFactory.Success(operation, MapTags(read.Value!));
    }

    private async Task<ApiV1Response<ApiV1TagMutationData>> MutateTagsResponseAsync(
        string operation,
        string? workspaceOption,
        string? notebookOption,
        string? pageId,
        long? expectedRevision,
        IReadOnlyList<string> labels,
        CancellationToken cancellationToken)
    {
        if (operation is not (
            ApiV1OperationCatalog.TagsAdd or
            ApiV1OperationCatalog.TagsRemove or
            ApiV1OperationCatalog.TagsReplace or
            ApiV1OperationCatalog.TagsClear))
        {
            throw new ArgumentOutOfRangeException(nameof(operation));
        }
        if (!TryCreateMutationSelector<ApiV1TagMutationData>(
            operation,
            pageId,
            expectedRevision,
            out _,
            out var pageIdValue,
            out var inputFailure))
        {
            return inputFailure!;
        }
        if (operation != ApiV1OperationCatalog.TagsClear && labels.Count == 0)
        {
            return ApiV1ResponseFactory.Failure<ApiV1TagMutationData>(
                operation,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(option: "--tag"));
        }
        if (!TryValidateLabels(
            operation,
            labels,
            out var canonicalLabels,
            out ApiV1Response<ApiV1TagMutationData>? labelFailure))
        {
            return labelFailure!;
        }

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1TagMutationData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var kind = operation switch
        {
            ApiV1OperationCatalog.TagsAdd => NotebookPageTagMutationKind.Add,
            ApiV1OperationCatalog.TagsRemove => NotebookPageTagMutationKind.Remove,
            ApiV1OperationCatalog.TagsReplace or ApiV1OperationCatalog.TagsClear =>
                NotebookPageTagMutationKind.Replace,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        var mutated = await resolved.PageTags.MutateAsync(
                pageIdValue!,
                expectedRevision!.Value,
                new NotebookPageTagMutationRequest(kind, canonicalLabels!),
                cancellationToken)
            .ConfigureAwait(false);
        if (mutated.IsSuccess)
        {
            return ApiV1ResponseFactory.Success(
                operation,
                MapTagMutation(mutated.Value!, expectedRevision.Value));
        }
        if (mutated.Failure!.Code == "page.revision_conflict")
        {
            return RevisionConflict<ApiV1TagMutationData>(
                operation,
                pageId!,
                expectedRevision.Value);
        }
        if (mutated.Failure.Code == "notebook.read_only")
        {
            return ApiV1ResponseFactory.Failure<ApiV1TagMutationData>(
                operation,
                ApiV1ErrorRegistry.NotebookReadOnly,
                new ApiV1NotebookPathDetails(resolved.DatabasePath));
        }
        return MapPageFailure<ApiV1TagMutationData>(
            operation,
            mutated.Failure,
            pageId: pageId);
    }

    private async Task<ApiV1Response<ApiV1PageData>> GetPageResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageName,
        string? pageId,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesGet;
        if (!TryCreateSelector(pageName, pageId, allowPrefix: true, out var selector))
        {
            return ApiV1ResponseFactory.Failure<ApiV1PageData>(
                operation,
                ApiV1ErrorRegistry.PageInvalidId,
                SelectorDetails(pageName, pageId));
        }
        if (!TryCreateTagFilter(
            operation,
            tagPatterns,
            untagged,
            out var filter,
            out ApiV1Response<ApiV1PageData>? filterFailure))
        {
            return filterFailure!;
        }

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var read = await resolved.Pages.ResolveAsync(
                selector!,
                filter,
                cancellationToken)
            .ConfigureAwait(false);
        if (!read.IsSuccess)
        {
            return MapPageFailure<ApiV1PageData>(
                operation,
                read.Failure!,
                pageName,
                pageId);
        }

        return ApiV1ResponseFactory.Success(operation, MapPage(read.Value!));
    }

    private async Task<ApiV1Response<ApiV1PageListData>> ListPagesResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageNamePattern,
        string? sort,
        bool reverse,
        int? limit,
        bool includeTags,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesList;
        var prepared = PreparePageQuery<ApiV1PageListData>(
            operation,
            pageNamePattern,
            sort,
            reverse,
            limit,
            includeTags,
            tagPatterns,
            untagged);
        if (prepared.Failure is not null)
            return prepared.Failure;

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageListData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var queried = await resolved.Pages.QuerySummariesAsync(
                prepared.Request!,
                cancellationToken)
            .ConfigureAwait(false);
        if (!queried.IsSuccess)
        {
            return MapPageFailure<ApiV1PageListData>(
                operation,
                queried.Failure!);
        }

        var values = queried.Value!;
        var hasMore = limit.HasValue && values.Count > limit.Value;
        var pages = values
            .Take(limit ?? int.MaxValue)
            .Select(MapSummary)
            .ToArray();
        return ApiV1ResponseFactory.Success(
            operation,
            new ApiV1PageListData(pages, hasMore));
    }

    private async Task<ApiV1Response<ApiV1PageFindData>> FindPagesResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        IReadOnlyList<string> keywords,
        string? sort,
        int? limit,
        bool caseSensitive,
        bool noSnippet,
        string? pageNamePattern,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesFind;
        var prepared = PrepareBodySearch<ApiV1PageFindData>(
            operation,
            keywords,
            sort,
            limit,
            caseSensitive,
            noSnippet,
            pageNamePattern,
            tagPatterns,
            untagged);
        if (prepared.Failure is not null)
            return prepared.Failure;

        var target = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!target.IsSuccess)
        {
            return MapTargetFailure<ApiV1PageFindData>(
                operation,
                target.Failure!,
                notebookOption);
        }

        await using var resolved = target.Value!;
        var started = await resolved.Pages.StartBodySearchAsync(
                prepared.Request!,
                cancellationToken)
            .ConfigureAwait(false);
        if (!started.IsSuccess)
        {
            return MapPageFailure<ApiV1PageFindData>(
                operation,
                started.Failure!);
        }

        await using var search = started.Value!;
        var pages = new List<ApiV1PageFindItemData>();
        while (true)
        {
            var read = await search.ReadAsync(
                    NotebookBodySearchSession.MaximumBatchSize,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!read.IsSuccess)
            {
                return MapPageFailure<ApiV1PageFindData>(
                    operation,
                    read.Failure!);
            }

            pages.AddRange(read.Value!.Hits.Select(MapFindItem));
            if (read.Value.IsCompleted)
            {
                return ApiV1ResponseFactory.Success(
                    operation,
                    new ApiV1PageFindData(pages.AsReadOnly(), read.Value.HasMore));
            }
        }
    }

    private async Task<int> StreamPagesAsync(
        string? workspaceOption,
        string? notebookOption,
        string? pageNamePattern,
        string? sort,
        bool reverse,
        int? limit,
        bool includeTags,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesList;
        var writer = new ApiV1StreamWriter<ApiV1PageSummaryData>(
            output,
            operation,
            ApiV1JsonSerializerContext.Default.PageSummaryStreamItem,
            ApiV1JsonSerializerContext.Default.ApiV1StreamResult);
        var prepared = PreparePageQuery<ApiV1EmptyData>(
            operation,
            pageNamePattern,
            sort,
            reverse,
            limit,
            includeTags,
            tagPatterns,
            untagged);
        if (prepared.Failure is not null)
            return await WriteFailureAsync(writer, prepared.Failure.Error!, cancellationToken);

        try
        {
            var target = await ResolveNotebookAsync(
                    workspaceOption,
                    notebookOption,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!target.IsSuccess)
            {
                var response = MapTargetFailure<ApiV1EmptyData>(
                    operation,
                    target.Failure!,
                    notebookOption);
                return await WriteFailureAsync(writer, response.Error!, cancellationToken);
            }

            await using var resolved = target.Value!;
            var started = await resolved.Pages.StartPageQueryAsync(
                    prepared.Request!,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!started.IsSuccess)
            {
                var response = MapPageFailure<ApiV1EmptyData>(
                    operation,
                    started.Failure!);
                return await WriteFailureAsync(writer, response.Error!, cancellationToken);
            }

            await using var query = started.Value!;
            while (true)
            {
                var read = await query.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (!read.IsSuccess)
                    return await WriteStreamFailureAsync(writer, read.Failure!, cancellationToken);

                foreach (var summary in read.Value!.Summaries)
                {
                    if (limit.HasValue && writer.EmittedCount >= limit.Value)
                    {
                        await writer.WriteResultAsync(
                            ApiV1Outcome.Success,
                            ApiV1ExitStatus.Success,
                            hasMore: true,
                            cancellationToken: cancellationToken);
                        return (int)ApiV1ExitStatus.Success;
                    }
                    await writer.WriteItemAsync(MapSummary(summary), cancellationToken)
                        .ConfigureAwait(false);
                }

                if (!read.Value.IsCompleted)
                    continue;
                await writer.WriteResultAsync(
                    ApiV1Outcome.Success,
                    ApiV1ExitStatus.Success,
                    hasMore: false,
                    cancellationToken: cancellationToken);
                return (int)ApiV1ExitStatus.Success;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return await WriteCanceledAsync(writer);
        }
    }

    private async Task<int> StreamFindAsync(
        string? workspaceOption,
        string? notebookOption,
        IReadOnlyList<string> keywords,
        string? sort,
        int? limit,
        bool caseSensitive,
        bool noSnippet,
        string? pageNamePattern,
        IReadOnlyList<string> tagPatterns,
        bool untagged,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        const string operation = ApiV1OperationCatalog.PagesFind;
        var writer = new ApiV1StreamWriter<ApiV1PageFindItemData>(
            output,
            operation,
            ApiV1JsonSerializerContext.Default.PageFindStreamItem,
            ApiV1JsonSerializerContext.Default.ApiV1StreamResult);
        var prepared = PrepareBodySearch<ApiV1EmptyData>(
            operation,
            keywords,
            sort,
            limit,
            caseSensitive,
            noSnippet,
            pageNamePattern,
            tagPatterns,
            untagged);
        if (prepared.Failure is not null)
            return await WriteFailureAsync(writer, prepared.Failure.Error!, cancellationToken);

        try
        {
            var target = await ResolveNotebookAsync(
                    workspaceOption,
                    notebookOption,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!target.IsSuccess)
            {
                var response = MapTargetFailure<ApiV1EmptyData>(
                    operation,
                    target.Failure!,
                    notebookOption);
                return await WriteFailureAsync(writer, response.Error!, cancellationToken);
            }

            await using var resolved = target.Value!;
            var started = await resolved.Pages.StartBodySearchAsync(
                    prepared.Request!,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!started.IsSuccess)
            {
                var response = MapPageFailure<ApiV1EmptyData>(operation, started.Failure!);
                return await WriteFailureAsync(writer, response.Error!, cancellationToken);
            }

            await using var search = started.Value!;
            while (true)
            {
                var read = await search.ReadAsync(
                        NotebookBodySearchSession.DefaultBatchSize,
                        cancellationToken)
                    .ConfigureAwait(false);
                if (!read.IsSuccess)
                    return await WriteStreamFailureAsync(writer, read.Failure!, cancellationToken);

                foreach (var hit in read.Value!.Hits)
                {
                    await writer.WriteItemAsync(MapFindItem(hit), cancellationToken)
                        .ConfigureAwait(false);
                }
                if (!read.Value.IsCompleted)
                    continue;
                await writer.WriteResultAsync(
                    ApiV1Outcome.Success,
                    ApiV1ExitStatus.Success,
                    read.Value.HasMore,
                    cancellationToken: cancellationToken);
                return (int)ApiV1ExitStatus.Success;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return await WriteCanceledAsync(writer);
        }
    }

    private static bool TryCreateMutationSelector<TData>(
        string operation,
        string? pageId,
        long? expectedRevision,
        out PageSelector? selector,
        out PageId? pageIdValue,
        out ApiV1Response<TData>? failure)
        where TData : class
    {
        selector = null;
        pageIdValue = null;
        failure = null;
        if (!Guid.TryParseExact(pageId, "D", out var guid) || guid == Guid.Empty)
        {
            failure = ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageInvalidId,
                new ApiV1PageSelectorDetails(pageId: pageId));
            return false;
        }
        if (expectedRevision <= 0)
        {
            failure = ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageInvalidRevision,
                new ApiV1PageRevisionDetails(expectedRevision));
            return false;
        }

        pageIdValue = PageId.FromGuid(guid);
        PageSelector.TryFromPageId(pageId, out selector);
        return true;
    }

    private static bool TryValidateLabels<TData>(
        string operation,
        IReadOnlyList<string> labels,
        out IReadOnlyList<string>? canonical,
        out ApiV1Response<TData>? failure)
        where TData : class
    {
        canonical = null;
        failure = null;
        for (var index = 0; index < labels.Count; index++)
        {
            if (NotebookPageTagValidator.ValidateLabels([labels[index]]).IsSuccess)
                continue;
            failure = ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.TagInvalidLabel,
                new ApiV1TagIndexDetails(index));
            return false;
        }

        var validated = NotebookPageTagValidator.ValidateLabels(labels);
        if (!validated.IsSuccess)
        {
            failure = ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.TagInvalidLabel,
                new ApiV1TagIndexDetails(0));
            return false;
        }
        canonical = validated.Value;
        return true;
    }

    private static bool IsValidPageName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) ||
            !string.Equals(name, name.Trim(), StringComparison.Ordinal))
        {
            return false;
        }

        var count = 0;
        var remaining = name.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(remaining, out var rune, out var consumed);
            if (status != OperationStatus.Done ||
                Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control)
            {
                return false;
            }
            count++;
            if (count > 255)
                return false;
            remaining = remaining[consumed..];
        }
        return true;
    }

    private static ApiV1Response<TData> BodyFailure<TData>(
        string operation,
        ApiV1ErrorDefinition error)
        where TData : class =>
        ApiV1ResponseFactory.Failure<TData>(
            operation,
            error,
            error == ApiV1ErrorRegistry.RequestInvalidEncoding
                ? new ApiV1InvalidEncodingDetails()
                : new ApiV1EmptyDetails());

    private static async Task<ApiV1Response<TData>?> CheckWritableAsync<TData>(
        string operation,
        ResolvedNotebookTarget target,
        CancellationToken cancellationToken)
        where TData : class
    {
        var metadata = await target.Metadata.GetAsync(cancellationToken).ConfigureAwait(false);
        if (!metadata.IsSuccess)
            return MapPageFailure<TData>(operation, metadata.Failure!);
        if (!metadata.Value!.Values.TryGetValue("ReadOnly", out var value) ||
            !bool.TryParse(value, out var readOnly) ||
            !readOnly)
        {
            return null;
        }

        return ApiV1ResponseFactory.Failure<TData>(
            operation,
            ApiV1ErrorRegistry.NotebookReadOnly,
            new ApiV1NotebookPathDetails(target.DatabasePath));
    }

    private static ApiV1Response<TData> RevisionConflict<TData>(
        string operation,
        string pageId,
        long expectedRevision)
        where TData : class =>
        ApiV1ResponseFactory.Failure<TData>(
            operation,
            ApiV1ErrorRegistry.PageRevisionConflict,
            new ApiV1PageRevisionConflictDetails(pageId, expectedRevision));

    private static ApiV1Response<TData> MapMutationFailure<TData>(
        string operation,
        NotebookFailure failure,
        string pageId,
        long expectedRevision)
        where TData : class =>
        failure.Code == "page.revision_conflict"
            ? RevisionConflict<TData>(operation, pageId, expectedRevision)
            : MapPageFailure<TData>(operation, failure, pageId: pageId);

    private static PreparedPageQuery<TData> PreparePageQuery<TData>(
        string operation,
        string? pageNamePattern,
        string? sort,
        bool reverse,
        int? limit,
        bool includeTags,
        IReadOnlyList<string> tagPatterns,
        bool untagged)
        where TData : class
    {
        if (limit <= 0)
        {
            return PreparedPageQuery<TData>.Failed(ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageQueryInvalidLimit,
                new ApiV1PageQueryLimitDetails(1, maximum: null, actual: limit)));
        }
        if (!TryParsePageSort(sort, out var parsedSort))
        {
            return PreparedPageQuery<TData>.Failed(ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageQueryInvalidSort,
                new ApiV1PageQuerySortDetails(
                    sort,
                    ["name", "updated", "created"])));
        }
        if (!TryCreateTagFilter(
            operation,
            tagPatterns,
            untagged,
            out var tagFilter,
            out ApiV1Response<TData>? filterFailure))
        {
            return PreparedPageQuery<TData>.Failed(filterFailure!);
        }

        var lookaheadLimit = limit is null or int.MaxValue
            ? limit
            : limit.Value + 1;
        return PreparedPageQuery<TData>.Succeeded(new NotebookPageQueryRequest(
            new NotebookPageQueryFilter(pageNamePattern, tagFilter),
            includeTags
                ? NotebookPageQueryProjection.SummaryWithTags
                : NotebookPageQueryProjection.Summary,
            parsedSort,
            reverse,
            lookaheadLimit));
    }

    private static PreparedBodySearch<TData> PrepareBodySearch<TData>(
        string operation,
        IReadOnlyList<string> keywords,
        string? sort,
        int? limit,
        bool caseSensitive,
        bool noSnippet,
        string? pageNamePattern,
        IReadOnlyList<string> tagPatterns,
        bool untagged)
        where TData : class
    {
        if (keywords.Count == 0)
        {
            return PreparedBodySearch<TData>.Failed(ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageSearchInvalidQuery,
                new ApiV1PageQueryFilterDetails()));
        }
        var effectiveLimit = limit ?? NotebookBodySearchRequest.DefaultLimit;
        if (effectiveLimit is <= 0 or > NotebookBodySearchRequest.MaximumLimit)
        {
            return PreparedBodySearch<TData>.Failed(ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageQueryInvalidLimit,
                new ApiV1PageQueryLimitDetails(
                    1,
                    NotebookBodySearchRequest.MaximumLimit,
                    effectiveLimit)));
        }
        if (!TryParseSearchSort(sort, out var parsedSort))
        {
            return PreparedBodySearch<TData>.Failed(ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.PageQueryInvalidSort,
                new ApiV1PageQuerySortDetails(sort, ["name", "updated"])));
        }
        if (!TryCreateTagFilter(
            operation,
            tagPatterns,
            untagged,
            out var tagFilter,
            out ApiV1Response<TData>? filterFailure))
        {
            return PreparedBodySearch<TData>.Failed(filterFailure!);
        }

        return PreparedBodySearch<TData>.Succeeded(new NotebookBodySearchRequest(
            string.Join(" ", keywords),
            new NotebookBodySearchFilter(pageNamePattern, tagFilter),
            parsedSort,
            effectiveLimit,
            includeSnippet: !noSnippet,
            caseSensitivity: caseSensitive
                ? NotebookBodySearchCaseSensitivity.Sensitive
                : NotebookBodySearchCaseSensitivity.Insensitive));
    }

    private static bool TryCreateTagFilter<TData>(
        string operation,
        IReadOnlyList<string> patterns,
        bool untagged,
        out NotebookPageTagFilter? filter,
        out ApiV1Response<TData>? failure)
        where TData : class
    {
        filter = null;
        failure = null;
        if (patterns.Count > 0 && untagged)
        {
            failure = ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.TagFilterConflict,
                new ApiV1EmptyDetails());
            return false;
        }

        for (var index = 0; index < patterns.Count; index++)
        {
            if (NotebookPageTagValidator.ValidatePattern(patterns[index]).IsSuccess)
                continue;
            failure = ApiV1ResponseFactory.Failure<TData>(
                operation,
                ApiV1ErrorRegistry.TagInvalidPattern,
                new ApiV1TagIndexDetails(index));
            return false;
        }

        if (patterns.Count > 0 || untagged)
            filter = new NotebookPageTagFilter(patterns, untagged);
        return true;
    }

    private Task<InvocationResult<ResolvedNotebookTarget>> ResolveNotebookAsync(
        string? workspaceOption,
        string? notebookOption,
        CancellationToken cancellationToken) =>
        _notebookResolver.ResolveAsync(
            new InvocationTargetRequest(
                Environment.CurrentDirectory,
                workspaceOption,
                notebookOption),
            cancellationToken);

    private static bool TryCreateSelector(
        string? pageName,
        string? pageId,
        bool allowPrefix,
        out PageSelector? selector)
    {
        selector = null;
        if ((pageName is null) == (pageId is null))
            return false;
        if (pageName is not null)
        {
            if (string.IsNullOrWhiteSpace(pageName))
                return false;
            selector = PageSelector.FromName(pageName);
            return true;
        }
        if (!PageSelector.TryFromPageId(pageId!, out selector))
            return false;
        return allowPrefix || Guid.TryParseExact(pageId, "D", out var value) && value != Guid.Empty;
    }

    private static bool TryParsePageSort(string? value, out NotebookPageQuerySort sort)
    {
        switch (value)
        {
            case null:
            case "name":
                sort = NotebookPageQuerySort.Name;
                return true;
            case "updated":
                sort = NotebookPageQuerySort.Updated;
                return true;
            case "created":
                sort = NotebookPageQuerySort.Created;
                return true;
            default:
                sort = default;
                return false;
        }
    }

    private static bool TryParseSearchSort(string? value, out NotebookBodySearchSort sort)
    {
        switch (value)
        {
            case null:
            case "name":
                sort = NotebookBodySearchSort.Name;
                return true;
            case "updated":
                sort = NotebookBodySearchSort.Updated;
                return true;
            default:
                sort = default;
                return false;
        }
    }

    private static ApiV1Response<TData> MapTargetFailure<TData>(
        string operation,
        InvocationFailure failure,
        string? notebookOption)
        where TData : class
    {
        var target = failure.Target;
        var workspacePath = target?.WorkspacePath ?? Environment.CurrentDirectory;
        ApiV1ErrorDefinition definition;
        ApiV1Details details;
        switch (failure.Code)
        {
            case InvocationFailureCodes.WorkspacePathInvalid:
                definition = ApiV1ErrorRegistry.WorkspacePathInvalid;
                details = new ApiV1PathDetails(null);
                break;
            case InvocationFailureCodes.WorkspacePathNotDirectory:
                definition = ApiV1ErrorRegistry.WorkspacePathNotDirectory;
                details = new ApiV1PathDetails(failure.Detail);
                break;
            case InvocationFailureCodes.WorkspaceDirectoryMissing:
                definition = ApiV1ErrorRegistry.WorkspaceNotFound;
                details = new ApiV1WorkspaceDetails(failure.Detail!);
                break;
            case InvocationFailureCodes.WorkspaceConfigurationInvalid:
                definition = ApiV1ErrorRegistry.WorkspaceConfigurationInvalid;
                details = new ApiV1WorkspaceDetails(workspacePath);
                break;
            case InvocationFailureCodes.WorkspaceConfigurationUnsupported:
                definition = ApiV1ErrorRegistry.WorkspaceConfigurationUnsupported;
                details = new ApiV1WorkspaceDetails(workspacePath);
                break;
            case InvocationFailureCodes.NotebookNameInvalid:
                definition = ApiV1ErrorRegistry.NotebookNameInvalid;
                details = new ApiV1NotebookNameDetails(notebookOption!);
                break;
            case InvocationFailureCodes.NotebookSelectionMissing:
                definition = ApiV1ErrorRegistry.WorkspaceSelectionMissing;
                details = new ApiV1WorkspaceDetails(workspacePath);
                break;
            case InvocationFailureCodes.WorkspaceConfigurationAccess:
            case InvocationFailureCodes.WorkspaceConfigurationRead:
                definition = ApiV1ErrorRegistry.StorageFailure;
                details = new ApiV1StorageFailureDetails();
                break;
            default:
                var notebook = target?.Notebook;
                var path = notebook is null
                    ? failure.Detail ?? string.Empty
                    : Path.Combine(workspacePath, notebook.Value);
                if (failure.Code == "notebook.missing")
                {
                    definition = ApiV1ErrorRegistry.NotebookNotFound;
                    details = new ApiV1NotebookNotFoundDetails(
                        workspacePath,
                        notebook?.Value ?? notebookOption ?? string.Empty,
                        path);
                }
                else if (failure.Code == "format.legacy")
                {
                    definition = ApiV1ErrorRegistry.NotebookLegacyFormat;
                    details = new ApiV1NotebookPathDetails(path, 1);
                }
                else if (failure.Code == "format.unsupported")
                {
                    definition = ApiV1ErrorRegistry.NotebookUnsupportedFormat;
                    details = new ApiV1NotebookPathDetails(path);
                }
                else if (failure.Code == "notebook.read_only")
                {
                    definition = ApiV1ErrorRegistry.NotebookReadOnly;
                    details = new ApiV1NotebookPathDetails(path);
                }
                else if (failure.Category == InvocationFailureCategory.Timeout)
                {
                    definition = ApiV1ErrorRegistry.OperationTimeout;
                    details = new ApiV1TimeoutDetails();
                }
                else if (failure.Code.EndsWith(".busy", StringComparison.Ordinal))
                {
                    definition = ApiV1ErrorRegistry.NotebookBusy;
                    details = new ApiV1NotebookPathDetails(path);
                }
                else
                {
                    definition = failure.Category is
                        InvocationFailureCategory.AccessOrBusy or
                        InvocationFailureCategory.UnexpectedStorage
                            ? ApiV1ErrorRegistry.StorageFailure
                            : ApiV1ErrorRegistry.NotebookInvalid;
                    details = definition == ApiV1ErrorRegistry.StorageFailure
                        ? new ApiV1StorageFailureDetails()
                        : new ApiV1NotebookPathDetails(path);
                }
                break;
        }

        return ApiV1ResponseFactory.Failure<TData>(operation, definition, details);
    }

    private static ApiV1Response<TData> MapPageFailure<TData>(
        string operation,
        NotebookFailure failure,
        string? pageName = null,
        string? pageId = null)
        where TData : class
    {
        ApiV1ErrorDefinition definition;
        ApiV1Details details;
        if (failure.Code == "page.not_found")
        {
            definition = ApiV1ErrorRegistry.PageNotFound;
            details = SelectorDetails(pageName, pageId);
        }
        else if (failure.Code == "page.ambiguous_id_prefix")
        {
            definition = ApiV1ErrorRegistry.PageAmbiguousIdPrefix;
            details = new ApiV1PageSelectorDetails(pageIdPrefix: pageId);
        }
        else if (failure.Code == "page.tag_mismatch")
        {
            definition = ApiV1ErrorRegistry.PageTagMismatch;
            details = Guid.TryParseExact(pageId, "D", out _)
                ? new ApiV1PageIdDetails(pageId!)
                : SelectorDetails(pageName, pageId);
        }
        else if (failure.Code == "page.name_conflict")
        {
            definition = ApiV1ErrorRegistry.PageNameConflict;
            details = new ApiV1EmptyDetails();
        }
        else if (failure.Code == "page.revision_conflict")
        {
            definition = ApiV1ErrorRegistry.PageRevisionConflict;
            details = new ApiV1PageRevisionConflictDetails(pageId ?? string.Empty, 0);
        }
        else if (failure.Code == "notebook.read_only")
        {
            definition = ApiV1ErrorRegistry.NotebookReadOnly;
            details = new ApiV1NotebookPathDetails(string.Empty);
        }
        else if (failure.Code == "tag.invalid_label")
        {
            definition = ApiV1ErrorRegistry.TagInvalidLabel;
            details = new ApiV1TagIndexDetails(0);
        }
        else if (failure.Code.StartsWith("tag.pattern.", StringComparison.Ordinal))
        {
            definition = ApiV1ErrorRegistry.TagInvalidPattern;
            details = new ApiV1TagIndexDetails(0);
        }
        else if (failure.Code == "tag.filter.conflict")
        {
            definition = ApiV1ErrorRegistry.TagFilterConflict;
            details = new ApiV1EmptyDetails();
        }
        else if (failure.Code.Contains("invalid_limit", StringComparison.Ordinal))
        {
            definition = ApiV1ErrorRegistry.PageQueryInvalidLimit;
            details = new ApiV1PageQueryLimitDetails(1, null, null);
        }
        else if (failure.Code.Contains("invalid_sort", StringComparison.Ordinal))
        {
            definition = ApiV1ErrorRegistry.PageQueryInvalidSort;
            details = new ApiV1PageQuerySortDetails(null, []);
        }
        else if (failure.Code.StartsWith("page.search.", StringComparison.Ordinal) &&
            failure.Category == NotebookFailureCategory.Validation)
        {
            definition = ApiV1ErrorRegistry.PageSearchInvalidQuery;
            details = new ApiV1PageQueryFilterDetails();
        }
        else if (failure.Category == NotebookFailureCategory.Timeout)
        {
            definition = ApiV1ErrorRegistry.OperationTimeout;
            details = new ApiV1TimeoutDetails();
        }
        else if (failure.Category is NotebookFailureCategory.AccessOrBusy or
            NotebookFailureCategory.UnexpectedStorage)
        {
            definition = ApiV1ErrorRegistry.StorageFailure;
            details = new ApiV1StorageFailureDetails();
        }
        else
        {
            definition = ApiV1ErrorRegistry.PageQueryInvalidFilter;
            details = new ApiV1PageQueryFilterDetails();
        }
        return ApiV1ResponseFactory.Failure<TData>(operation, definition, details);
    }

    private static ApiV1PageSelectorDetails SelectorDetails(
        string? pageName,
        string? pageId)
    {
        if (pageName is not null)
            return new ApiV1PageSelectorDetails(pageName: pageName);
        if (Guid.TryParseExact(pageId, "D", out _))
            return new ApiV1PageSelectorDetails(pageId: pageId);
        return new ApiV1PageSelectorDetails(pageIdPrefix: pageId);
    }

    private static ApiV1PageData MapPage(NotebookPage page) => new(
        ApiV1PageValue.Id(page.PageId.Value),
        page.Name,
        ApiV1PageValue.Timestamp(page.CreateTimeUtc),
        ApiV1PageValue.Timestamp(page.UpdateTimeUtc),
        page.Revision,
        page.Tags,
        page.Text);

    private static ApiV1PageSummaryData MapSummary(NotebookPageSummary page) => new(
        ApiV1PageValue.Id(page.PageId.Value),
        page.Name,
        ApiV1PageValue.Timestamp(page.CreateTimeUtc),
        ApiV1PageValue.Timestamp(page.UpdateTimeUtc),
        page.Revision,
        page.Tags);

    private static ApiV1PageFindItemData MapFindItem(NotebookBodySearchHit hit) => new(
        ApiV1PageValue.Id(hit.PageId.Value),
        hit.Name,
        ApiV1PageValue.Timestamp(hit.UpdateTimeUtc),
        hit.Snippet is null
            ? null
            : new ApiV1SearchSnippetData(
                hit.Snippet.Text,
                hit.Snippet.Matches
                    .Select(match => new ApiV1SearchMatchData(match.Start, match.Length))
                    .ToArray()));

    private static ApiV1PageMutationData MapMutation(
        NotebookPage page,
        long previousRevision,
        bool changed) =>
        new(
            ApiV1PageValue.Id(page.PageId.Value),
            page.Name,
            previousRevision,
            page.Revision,
            changed,
            ApiV1PageValue.Timestamp(page.UpdateTimeUtc));

    private static ApiV1PageDeleteData MapDelete(
        NotebookPage page,
        long previousRevision,
        bool dryRun,
        bool deleted) =>
        new(
            ApiV1PageValue.Id(page.PageId.Value),
            page.Name,
            previousRevision,
            page.Revision,
            changed: deleted,
            dryRun,
            deleted,
            ApiV1PageValue.Timestamp(page.UpdateTimeUtc));

    private static ApiV1PageTagsData MapTags(NotebookPageTagSnapshot snapshot) =>
        new(
            ApiV1PageValue.Id(snapshot.PageId.Value),
            snapshot.Name,
            snapshot.Revision,
            snapshot.Tags);

    private static ApiV1TagMutationData MapTagMutation(
        NotebookPageTagMutationResult result,
        long previousRevision) =>
        new(
            ApiV1PageValue.Id(result.Snapshot.PageId.Value),
            result.Snapshot.Name,
            previousRevision,
            result.Snapshot.Revision,
            result.Changed,
            result.Snapshot.Tags);

    private static async Task<int> WriteFailureAsync<TData>(
        ApiV1StreamWriter<TData> writer,
        ApiV1Error error,
        CancellationToken cancellationToken)
        where TData : class
    {
        var exit = ApiV1ErrorRegistry.Get(error.Code).ExitStatus;
        await writer.WriteResultAsync(
            ApiV1Outcome.Failure,
            exit,
            hasMore: false,
            error,
            cancellationToken);
        return (int)exit;
    }

    private static async Task<int> WriteStreamFailureAsync<TData>(
        ApiV1StreamWriter<TData> writer,
        NotebookFailure failure,
        CancellationToken cancellationToken)
        where TData : class
    {
        var response = MapPageFailure<ApiV1EmptyData>(
            ApiV1OperationCatalog.PagesList,
            failure);
        if (writer.EmittedCount == 0)
            return await WriteFailureAsync(writer, response.Error!, cancellationToken);

        var error = new ApiV1Error(
            ApiV1ErrorRegistry.OperationPartial,
            new ApiV1PartialStreamDetails(writer.EmittedCount, response.Error!.Code));
        await writer.WriteResultAsync(
            ApiV1Outcome.Partial,
            ApiV1ExitStatus.Partial,
            hasMore: true,
            error,
            CancellationToken.None);
        return (int)ApiV1ExitStatus.Partial;
    }

    private static async Task<int> WriteCanceledAsync<TData>(
        ApiV1StreamWriter<TData> writer)
        where TData : class
    {
        if (writer.EmittedCount > 0)
        {
            var partial = new ApiV1Error(
                ApiV1ErrorRegistry.OperationPartial,
                new ApiV1PartialStreamDetails(
                    writer.EmittedCount,
                    ApiV1ErrorRegistry.OperationCanceled.Code));
            await writer.WriteResultAsync(
                ApiV1Outcome.Partial,
                ApiV1ExitStatus.Partial,
                hasMore: true,
                partial,
                CancellationToken.None);
            return (int)ApiV1ExitStatus.Partial;
        }

        var canceled = new ApiV1Error(
            ApiV1ErrorRegistry.OperationCanceled,
            new ApiV1EmptyDetails());
        await writer.WriteResultAsync(
            ApiV1Outcome.Canceled,
            ApiV1ExitStatus.Canceled,
            hasMore: false,
            canceled,
            CancellationToken.None);
        return (int)ApiV1ExitStatus.Canceled;
    }

    private sealed record PreparedPageQuery<TData>(
        NotebookPageQueryRequest? Request,
        ApiV1Response<TData>? Failure)
        where TData : class
    {
        internal static PreparedPageQuery<TData> Succeeded(NotebookPageQueryRequest request) =>
            new(request, null);

        internal static PreparedPageQuery<TData> Failed(ApiV1Response<TData> failure) =>
            new(null, failure);
    }

    private sealed record PreparedBodySearch<TData>(
        NotebookBodySearchRequest? Request,
        ApiV1Response<TData>? Failure)
        where TData : class
    {
        internal static PreparedBodySearch<TData> Succeeded(NotebookBodySearchRequest request) =>
            new(request, null);

        internal static PreparedBodySearch<TData> Failed(ApiV1Response<TData> failure) =>
            new(null, failure);
    }
}
