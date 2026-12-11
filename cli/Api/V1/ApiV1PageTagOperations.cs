#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    internal ApiV1PageTagOperations(
        ApiV1CommandExecutor executor,
        NotebookTargetResolver notebookResolver)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _notebookResolver = notebookResolver ??
            throw new ArgumentNullException(nameof(notebookResolver));
    }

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
