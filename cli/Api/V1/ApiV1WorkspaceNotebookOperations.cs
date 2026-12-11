#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Runs API v1 workspace and notebook operations.</summary>
internal sealed class ApiV1WorkspaceNotebookOperations
{
    private static readonly HashSet<string> ManagedMetadataKeys = new(
        ["Title", "Description", "Author", "Tag", "ReadOnly", "CreateTime"],
        StringComparer.Ordinal);

    private readonly ApiV1CommandExecutor _executor;
    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly WorkspaceStatusUseCase _workspaceStatus;
    private readonly WorkspaceNotebookListUseCase _notebookList;
    private readonly WorkspaceSelectionUseCase _workspaceSelection;
    private readonly NotebookTargetResolver _notebookResolver;

    internal ApiV1WorkspaceNotebookOperations(
        ApiV1CommandExecutor executor,
        WorkspaceTargetResolver workspaceResolver,
        WorkspaceStatusUseCase workspaceStatus,
        WorkspaceNotebookListUseCase notebookList,
        WorkspaceSelectionUseCase workspaceSelection,
        NotebookTargetResolver notebookResolver)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _workspaceStatus = workspaceStatus ??
            throw new ArgumentNullException(nameof(workspaceStatus));
        _notebookList = notebookList ?? throw new ArgumentNullException(nameof(notebookList));
        _workspaceSelection = workspaceSelection ??
            throw new ArgumentNullException(nameof(workspaceSelection));
        _notebookResolver = notebookResolver ??
            throw new ArgumentNullException(nameof(notebookResolver));
    }

    internal Task<int> GetWorkspaceStatusAsync(
        string? workspaceOption,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.WorkspaceStatus,
            output,
            ApiV1JsonSerializerContext.Default.WorkspaceStatusResponse,
            token => GetWorkspaceStatusResponseAsync(workspaceOption, token),
            cancellationToken);

    internal Task<int> ListNotebooksAsync(
        string? workspaceOption,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksList,
            output,
            ApiV1JsonSerializerContext.Default.NotebookListResponse,
            token => GetNotebookListResponseAsync(workspaceOption, token),
            cancellationToken);

    internal Task<int> CreateNotebookAsync(
        string? workspaceOption,
        string notebook,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksCreate,
            output,
            ApiV1JsonSerializerContext.Default.NotebookCreateResponse,
            token => CreateNotebookResponseAsync(workspaceOption, notebook, token),
            cancellationToken);

    internal Task<int> SelectNotebookAsync(
        string? workspaceOption,
        string? notebook,
        bool root,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksSelect,
            output,
            ApiV1JsonSerializerContext.Default.NotebookSelectResponse,
            token => SelectNotebookResponseAsync(
                workspaceOption,
                notebook,
                root,
                token),
            cancellationToken);

    internal Task<int> GetNotebookMetadataAsync(
        string? workspaceOption,
        string? notebookOption,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksMetadataGet,
            output,
            ApiV1JsonSerializerContext.Default.NotebookMetadataResponse,
            token => GetNotebookMetadataResponseAsync(
                workspaceOption,
                notebookOption,
                token),
            cancellationToken);

    internal Task<int> UpdateNotebookMetadataAsync(
        string? workspaceOption,
        string? notebookOption,
        string? title,
        string? description,
        string? author,
        string? tag,
        string? readOnly,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksMetadataUpdate,
            output,
            ApiV1JsonSerializerContext.Default.NotebookMetadataUpdateResponse,
            token => UpdateNotebookMetadataResponseAsync(
                workspaceOption,
                notebookOption,
                title,
                description,
                author,
                tag,
                readOnly,
                token),
            cancellationToken);

    private async Task<ApiV1Response<ApiV1WorkspaceStatusData>>
        GetWorkspaceStatusResponseAsync(
            string? workspaceOption,
            CancellationToken cancellationToken)
    {
        var workspace = ResolveWorkspace(workspaceOption);
        if (!workspace.IsSuccess)
        {
            return MapWorkspaceFailure<ApiV1WorkspaceStatusData>(
                ApiV1OperationCatalog.WorkspaceStatus,
                workspace.Failure!);
        }

        var status = await _workspaceStatus
            .InspectAsync(workspace.Value!, cancellationToken)
            .ConfigureAwait(false);
        var data = MapStatusData(status);
        return status.Status switch
        {
            WorkspaceStatusKind.Root or
            WorkspaceStatusKind.Ready or
            WorkspaceStatusKind.ReadOnly => ApiV1ResponseFactory.Success(
                ApiV1OperationCatalog.WorkspaceStatus,
                data),
            WorkspaceStatusKind.Missing => ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1ErrorRegistry.NotebookNotFound,
                NotebookNotFoundDetails(status),
                data),
            WorkspaceStatusKind.Invalid when
                status.Subject == WorkspaceStatusSubject.Workspace =>
                ApiV1ResponseFactory.Failure(
                    ApiV1OperationCatalog.WorkspaceStatus,
                    ApiV1ErrorRegistry.WorkspaceConfigurationInvalid,
                    new ApiV1WorkspaceDetails(status.WorkspacePath),
                    data),
            WorkspaceStatusKind.Invalid when status.FormatVersion == 1 =>
                ApiV1ResponseFactory.Failure(
                    ApiV1OperationCatalog.WorkspaceStatus,
                    ApiV1ErrorRegistry.NotebookLegacyFormat,
                    NotebookPathDetails(status),
                    data),
            WorkspaceStatusKind.Invalid => ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1ErrorRegistry.NotebookInvalid,
                NotebookPathDetails(status),
                data),
            WorkspaceStatusKind.Unsupported when
                status.Subject == WorkspaceStatusSubject.Workspace =>
                ApiV1ResponseFactory.Failure(
                    ApiV1OperationCatalog.WorkspaceStatus,
                    ApiV1ErrorRegistry.WorkspaceConfigurationUnsupported,
                    new ApiV1WorkspaceDetails(
                        status.WorkspacePath,
                        ParseFormatVersion(status.UnsupportedFormatVersion)),
                    data),
            WorkspaceStatusKind.Unsupported => ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1ErrorRegistry.NotebookUnsupportedFormat,
                NotebookPathDetails(status),
                data),
            _ => throw new InvalidOperationException("Unknown workspace status.")
        };
    }

    private async Task<ApiV1Response<ApiV1NotebookListData>>
        GetNotebookListResponseAsync(
            string? workspaceOption,
            CancellationToken cancellationToken)
    {
        var workspace = ResolveWorkspace(workspaceOption);
        if (!workspace.IsSuccess)
        {
            return MapWorkspaceFailure<ApiV1NotebookListData>(
                ApiV1OperationCatalog.NotebooksList,
                workspace.Failure!);
        }

        var workspacePath = workspace.Value!;
        try
        {
            var entries = await _notebookList
                .ListAsync(workspacePath, cancellationToken)
                .ConfigureAwait(false);
            var data = new ApiV1NotebookListData(
                workspacePath,
                entries.Select(entry => MapListEntry(workspacePath, entry)).ToArray());
            return ApiV1ResponseFactory.Success(
                ApiV1OperationCatalog.NotebooksList,
                data);
        }
        catch (UnsupportedWorkspaceConfigurationVersionException exception)
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookListData>(
                ApiV1OperationCatalog.NotebooksList,
                ApiV1ErrorRegistry.WorkspaceConfigurationUnsupported,
                new ApiV1WorkspaceDetails(workspacePath, exception.FormatVersion));
        }
        catch (WorkspaceConfigurationFormatException)
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookListData>(
                ApiV1OperationCatalog.NotebooksList,
                ApiV1ErrorRegistry.WorkspaceConfigurationInvalid,
                new ApiV1WorkspaceDetails(workspacePath));
        }
    }

    private async Task<ApiV1Response<ApiV1NotebookCreateData>>
        CreateNotebookResponseAsync(
            string? workspaceOption,
            string notebook,
            CancellationToken cancellationToken)
    {
        var workspace = ResolveWorkspace(workspaceOption);
        if (!workspace.IsSuccess)
        {
            return MapWorkspaceFailure<ApiV1NotebookCreateData>(
                ApiV1OperationCatalog.NotebooksCreate,
                workspace.Failure!);
        }

        if (!TryParseNotebookName(notebook, out var fileName))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookCreateData>(
                ApiV1OperationCatalog.NotebooksCreate,
                ApiV1ErrorRegistry.NotebookNameInvalid,
                new ApiV1NotebookNameDetails(notebook));
        }

        var workspacePath = workspace.Value!;
        var path = Path.Combine(workspacePath, fileName!.Value);
        var title = Path.GetFileNameWithoutExtension(fileName.Value);
        var created = await NotebookApplication
            .CreateAsync(
                new NotebookCreateRequest(path, title),
                cancellationToken)
            .ConfigureAwait(false);
        if (!created.IsSuccess)
        {
            return MapNotebookFailure<ApiV1NotebookCreateData>(
                ApiV1OperationCatalog.NotebooksCreate,
                created.Failure!,
                workspacePath,
                fileName,
                path);
        }

        await using var session = created.Value!;
        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksCreate,
            new ApiV1NotebookCreateData(new ApiV1NotebookDescriptor(
                fileName.Value,
                path,
                session.Notebook.FormatVersion,
                readOnly: false)));
    }

    private async Task<ApiV1Response<ApiV1NotebookSelectData>>
        SelectNotebookResponseAsync(
            string? workspaceOption,
            string? notebook,
            bool root,
            CancellationToken cancellationToken)
    {
        var workspace = ResolveWorkspace(workspaceOption);
        if (!workspace.IsSuccess)
        {
            return MapWorkspaceFailure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                workspace.Failure!);
        }

        var workspacePath = workspace.Value!;
        try
        {
            WorkspaceSelectionResult selection;
            if (root)
            {
                selection = _workspaceSelection.SelectRootWithResult(workspacePath);
            }
            else
            {
                if (!TryParseNotebookName(notebook!, out var fileName))
                {
                    return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                        ApiV1OperationCatalog.NotebooksSelect,
                        ApiV1ErrorRegistry.NotebookNameInvalid,
                        new ApiV1NotebookNameDetails(notebook!));
                }

                selection = await _workspaceSelection
                    .SelectWithResultAsync(
                        workspacePath,
                        fileName!,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return ApiV1ResponseFactory.Success(
                ApiV1OperationCatalog.NotebooksSelect,
                new ApiV1NotebookSelectData(
                    workspacePath,
                    SelectionReference(workspacePath, selection.Before),
                    SelectionReference(workspacePath, selection.After),
                    selection.Changed));
        }
        catch (UnsupportedWorkspaceConfigurationVersionException exception)
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                ApiV1ErrorRegistry.WorkspaceConfigurationUnsupported,
                new ApiV1WorkspaceDetails(workspacePath, exception.FormatVersion));
        }
        catch (WorkspaceConfigurationFormatException)
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                ApiV1ErrorRegistry.WorkspaceConfigurationInvalid,
                new ApiV1WorkspaceDetails(workspacePath));
        }
        catch (UnsupportedNotebookFormatVersionException exception)
        {
            var path = Path.Combine(workspacePath, NotebookFileName.FromInput(notebook!).Value);
            return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                ApiV1ErrorRegistry.NotebookUnsupportedFormat,
                new ApiV1NotebookPathDetails(
                    path,
                    ParseFormatVersion(exception.FormatVersion)));
        }
        catch (LegacyNotebookFormatException exception)
        {
            var path = Path.Combine(workspacePath, NotebookFileName.FromInput(notebook!).Value);
            return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                ApiV1ErrorRegistry.NotebookLegacyFormat,
                new ApiV1NotebookPathDetails(path, exception.FormatVersion));
        }
        catch (FileNotFoundException)
        {
            var fileName = NotebookFileName.FromInput(notebook!);
            return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                ApiV1ErrorRegistry.NotebookNotFound,
                new ApiV1NotebookNotFoundDetails(
                    workspacePath,
                    fileName.Value,
                    Path.Combine(workspacePath, fileName.Value)));
        }
        catch (InvalidDataException)
        {
            var fileName = NotebookFileName.FromInput(notebook!);
            return ApiV1ResponseFactory.Failure<ApiV1NotebookSelectData>(
                ApiV1OperationCatalog.NotebooksSelect,
                ApiV1ErrorRegistry.NotebookInvalid,
                new ApiV1NotebookPathDetails(
                    Path.Combine(workspacePath, fileName.Value)));
        }
    }

    private async Task<ApiV1Response<ApiV1NotebookMetadataData>>
        GetNotebookMetadataResponseAsync(
            string? workspaceOption,
            string? notebookOption,
            CancellationToken cancellationToken)
    {
        var targetResult = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!targetResult.IsSuccess)
        {
            return MapTargetFailure<ApiV1NotebookMetadataData>(
                ApiV1OperationCatalog.NotebooksMetadataGet,
                targetResult.Failure!,
                notebookOption);
        }

        await using var target = targetResult.Value!;
        var loaded = await target.Metadata
            .GetAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!loaded.IsSuccess)
        {
            return MapNotebookFailure<ApiV1NotebookMetadataData>(
                ApiV1OperationCatalog.NotebooksMetadataGet,
                loaded.Failure!,
                target.WorkspacePath,
                target.NotebookFileName,
                target.DatabasePath);
        }

        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksMetadataGet,
            MapMetadataData(target, loaded.Value!));
    }

    private async Task<ApiV1Response<ApiV1NotebookMetadataUpdateData>>
        UpdateNotebookMetadataResponseAsync(
            string? workspaceOption,
            string? notebookOption,
            string? title,
            string? description,
            string? author,
            string? tag,
            string? readOnly,
            CancellationToken cancellationToken)
    {
        var update = MetadataUpdate.Create(
            title,
            description,
            author,
            tag,
            readOnly);
        if (update is null)
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookMetadataUpdateData>(
                ApiV1OperationCatalog.NotebooksMetadataUpdate,
                ApiV1ErrorRegistry.MetadataInvalidChange,
                new ApiV1MetadataInvalidChangeDetails());
        }
        if (update.Field == ApiV1MetadataField.ReadOnly &&
            update.Value is not ("true" or "false"))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookMetadataUpdateData>(
                ApiV1OperationCatalog.NotebooksMetadataUpdate,
                ApiV1ErrorRegistry.MetadataInvalidChange,
                new ApiV1MetadataInvalidChangeDetails("read-only"));
        }

        var targetResult = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!targetResult.IsSuccess)
        {
            return MapTargetFailure<ApiV1NotebookMetadataUpdateData>(
                ApiV1OperationCatalog.NotebooksMetadataUpdate,
                targetResult.Failure!,
                notebookOption);
        }

        await using var target = targetResult.Value!;
        var before = await target.Metadata
            .GetAsync(cancellationToken)
            .ConfigureAwait(false);
        if (!before.IsSuccess)
        {
            return MapNotebookFailure<ApiV1NotebookMetadataUpdateData>(
                ApiV1OperationCatalog.NotebooksMetadataUpdate,
                before.Failure!,
                target.WorkspacePath,
                target.NotebookFileName,
                target.DatabasePath);
        }

        before.Value!.Values.TryGetValue(update.Key, out var beforeValue);
        var storedValue = update.Field == ApiV1MetadataField.ReadOnly
            ? bool.Parse(update.Value).ToString(CultureInfo.InvariantCulture)
            : update.Value;
        var updated = await target.Metadata
            .UpdateAsync(
                new NotebookMetadataChangeSet(
                    new Dictionary<string, string?>
                    {
                        [update.Key] = storedValue
                    }),
                cancellationToken)
            .ConfigureAwait(false);
        if (!updated.IsSuccess)
        {
            var response = MapNotebookFailure<ApiV1NotebookMetadataUpdateData>(
                ApiV1OperationCatalog.NotebooksMetadataUpdate,
                updated.Failure!,
                target.WorkspacePath,
                target.NotebookFileName,
                target.DatabasePath);
            if (response.Error?.Code == ApiV1ErrorRegistry.NotebookInvalid.Code &&
                updated.Failure!.Category == NotebookFailureCategory.Validation)
            {
                return ApiV1ResponseFactory.Failure<ApiV1NotebookMetadataUpdateData>(
                    ApiV1OperationCatalog.NotebooksMetadataUpdate,
                    ApiV1ErrorRegistry.MetadataInvalidChange,
                    new ApiV1MetadataInvalidChangeDetails(update.FieldName));
            }
            return response;
        }

        updated.Value!.Values.TryGetValue(update.Key, out var afterValue);
        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksMetadataUpdate,
            new ApiV1NotebookMetadataUpdateData(
                Descriptor(target, updated.Value),
                update.Field,
                beforeValue,
                afterValue,
                !string.Equals(beforeValue, afterValue, StringComparison.Ordinal)));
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

    private InvocationResult<string> ResolveWorkspace(string? workspaceOption) =>
        _workspaceResolver.Resolve(new InvocationTargetRequest(
            Environment.CurrentDirectory,
            workspaceOption));

    private static ApiV1Response<TData> MapWorkspaceFailure<TData>(
        string operation,
        InvocationFailure failure)
        where TData : class
    {
        var (definition, details) = failure.Code switch
        {
            InvocationFailureCodes.WorkspacePathInvalid =>
                (ApiV1ErrorRegistry.WorkspacePathInvalid,
                    (ApiV1Details)new ApiV1PathDetails(null)),
            InvocationFailureCodes.WorkspacePathNotDirectory =>
                (ApiV1ErrorRegistry.WorkspacePathNotDirectory,
                    new ApiV1PathDetails(failure.Detail)),
            InvocationFailureCodes.WorkspaceDirectoryMissing =>
                (ApiV1ErrorRegistry.WorkspaceNotFound,
                    new ApiV1WorkspaceDetails(failure.Detail!)),
            _ => throw new InvalidOperationException(
                "Unknown workspace target failure.")
        };
        return ApiV1ResponseFactory.Failure<TData>(
            operation,
            definition,
            details);
    }

    private static ApiV1Response<TData> MapTargetFailure<TData>(
        string operation,
        InvocationFailure failure,
        string? notebookOption)
        where TData : class
    {
        if (failure.Code is
            InvocationFailureCodes.WorkspacePathInvalid or
            InvocationFailureCodes.WorkspacePathNotDirectory or
            InvocationFailureCodes.WorkspaceDirectoryMissing)
        {
            return MapWorkspaceFailure<TData>(operation, failure);
        }

        var target = failure.Target;
        var workspacePath = target?.WorkspacePath;
        ApiV1ErrorDefinition definition;
        ApiV1Details details;
        switch (failure.Code)
        {
            case InvocationFailureCodes.WorkspaceConfigurationInvalid:
                definition = ApiV1ErrorRegistry.WorkspaceConfigurationInvalid;
                details = new ApiV1WorkspaceDetails(workspacePath!);
                break;
            case InvocationFailureCodes.WorkspaceConfigurationUnsupported:
                definition = ApiV1ErrorRegistry.WorkspaceConfigurationUnsupported;
                details = new ApiV1WorkspaceDetails(workspacePath!);
                break;
            case InvocationFailureCodes.NotebookNameInvalid:
                definition = ApiV1ErrorRegistry.NotebookNameInvalid;
                details = new ApiV1NotebookNameDetails(notebookOption!);
                break;
            case InvocationFailureCodes.NotebookSelectionMissing:
                definition = ApiV1ErrorRegistry.WorkspaceSelectionMissing;
                details = new ApiV1WorkspaceDetails(workspacePath!);
                break;
            case InvocationFailureCodes.WorkspaceConfigurationAccess:
            case InvocationFailureCodes.WorkspaceConfigurationRead:
                definition = ApiV1ErrorRegistry.StorageFailure;
                details = new ApiV1StorageFailureDetails();
                break;
            default:
                var notebook = target?.Notebook ??
                    throw new InvalidOperationException(
                        "A notebook target failure requires notebook identity.");
                var path = Path.Combine(workspacePath!, notebook.Value);
                (definition, details) = MapNotebookFailureDetails(failure, path);
                if (definition == ApiV1ErrorRegistry.NotebookNotFound)
                {
                    details = new ApiV1NotebookNotFoundDetails(
                        workspacePath!,
                        notebook.Value,
                        path);
                }
                break;
        }

        return ApiV1ResponseFactory.Failure<TData>(
            operation,
            definition,
            details);
    }

    private static (ApiV1ErrorDefinition Definition, ApiV1Details Details)
        MapNotebookFailureDetails(
            InvocationFailure failure,
            string path)
    {
        if (failure.Code == "notebook.missing")
            return (ApiV1ErrorRegistry.NotebookNotFound, new ApiV1NotebookPathDetails(path));
        if (failure.Code == "format.legacy")
        {
            return (
                ApiV1ErrorRegistry.NotebookLegacyFormat,
                new ApiV1NotebookPathDetails(path, formatVersion: 1));
        }
        if (failure.Code == "format.unsupported")
        {
            return (
                ApiV1ErrorRegistry.NotebookUnsupportedFormat,
                new ApiV1NotebookPathDetails(path));
        }
        if (failure.Code == "notebook.read_only")
            return (ApiV1ErrorRegistry.NotebookReadOnly, new ApiV1NotebookPathDetails(path));
        if (failure.Category == InvocationFailureCategory.Timeout)
            return (ApiV1ErrorRegistry.OperationTimeout, new ApiV1TimeoutDetails());
        if (failure.Code.EndsWith(".busy", StringComparison.Ordinal))
            return (ApiV1ErrorRegistry.NotebookBusy, new ApiV1NotebookPathDetails(path));
        if (failure.Category is InvocationFailureCategory.AccessOrBusy or
            InvocationFailureCategory.UnexpectedStorage)
        {
            return (ApiV1ErrorRegistry.StorageFailure, new ApiV1StorageFailureDetails());
        }

        return (ApiV1ErrorRegistry.NotebookInvalid, new ApiV1NotebookPathDetails(path));
    }

    private static ApiV1Response<TData> MapNotebookFailure<TData>(
        string operation,
        NotebookFailure failure,
        string workspacePath,
        NotebookFileName notebook,
        string path)
        where TData : class
    {
        ApiV1ErrorDefinition definition;
        ApiV1Details details;
        if (failure.Code == "notebook.destination_exists")
        {
            definition = ApiV1ErrorRegistry.NotebookDestinationConflict;
            details = new ApiV1NotebookPathDetails(path);
        }
        else if (failure.Code == "notebook.missing")
        {
            definition = ApiV1ErrorRegistry.NotebookNotFound;
            details = new ApiV1NotebookNotFoundDetails(
                workspacePath,
                notebook.Value,
                path);
        }
        else if (failure.Code == "format.legacy")
        {
            definition = ApiV1ErrorRegistry.NotebookLegacyFormat;
            details = new ApiV1NotebookPathDetails(path);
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
        else if (failure.Category == NotebookFailureCategory.Timeout)
        {
            definition = ApiV1ErrorRegistry.OperationTimeout;
            details = new ApiV1TimeoutDetails();
        }
        else if (failure.Code.EndsWith(".busy", StringComparison.Ordinal))
        {
            definition = ApiV1ErrorRegistry.NotebookBusy;
            details = new ApiV1NotebookPathDetails(path);
        }
        else if (failure.Category is NotebookFailureCategory.AccessOrBusy or
            NotebookFailureCategory.UnexpectedStorage)
        {
            definition = ApiV1ErrorRegistry.StorageFailure;
            details = new ApiV1StorageFailureDetails();
        }
        else if (failure.Category is NotebookFailureCategory.Format or
            NotebookFailureCategory.DerivedData)
        {
            definition = ApiV1ErrorRegistry.NotebookInvalid;
            details = new ApiV1NotebookPathDetails(path);
        }
        else
        {
            definition = ApiV1ErrorRegistry.NotebookInvalid;
            details = new ApiV1NotebookPathDetails(path);
        }

        return ApiV1ResponseFactory.Failure<TData>(
            operation,
            definition,
            details);
    }

    private static ApiV1NotebookMetadataData MapMetadataData(
        ResolvedNotebookTarget target,
        NotebookMetadataSnapshot snapshot)
    {
        return new ApiV1NotebookMetadataData(
            Descriptor(target, snapshot),
            new ApiV1ManagedMetadata(
                RequiredMetadataValue(snapshot, "Title"),
                RequiredMetadataValue(snapshot, "Description"),
                RequiredMetadataValue(snapshot, "Author"),
                RequiredMetadataValue(snapshot, "Tag"),
                IsReadOnly(snapshot),
                MetadataValue(snapshot, "CreateTime")),
            snapshot.Values
                .Where(entry => !ManagedMetadataKeys.Contains(entry.Key))
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => new ApiV1MetadataExtension(entry.Key, entry.Value))
                .ToArray());
    }

    private static ApiV1NotebookDescriptor Descriptor(
        ResolvedNotebookTarget target,
        NotebookMetadataSnapshot snapshot) =>
        new(
            target.NotebookFileName.Value,
            target.DatabasePath,
            target.Notebook.FormatVersion,
            IsReadOnly(snapshot));

    private static bool IsReadOnly(NotebookMetadataSnapshot snapshot) =>
        string.Equals(
            RequiredMetadataValue(snapshot, "ReadOnly"),
            bool.TrueString,
            StringComparison.Ordinal);

    private static string RequiredMetadataValue(
        NotebookMetadataSnapshot snapshot,
        string key) =>
        MetadataValue(snapshot, key) ??
        throw new InvalidDataException(
            "Validated notebook metadata is missing a required value.");

    private static string? MetadataValue(
        NotebookMetadataSnapshot snapshot,
        string key) =>
        snapshot.Values.TryGetValue(key, out var value) ? value : null;

    private static ApiV1WorkspaceStatusData MapStatusData(
        WorkspaceStatusResult status)
    {
        var formatVersion = status.FormatVersion ??
            ParseFormatVersion(status.UnsupportedFormatVersion);
        return new ApiV1WorkspaceStatusData(
            status.WorkspacePath,
            status.CurrentNotebook is null
                ? null
                : new ApiV1NotebookReference(
                    status.CurrentNotebook.Value,
                    Path.Combine(status.WorkspacePath, status.CurrentNotebook.Value)),
            status.Status switch
            {
                WorkspaceStatusKind.Root => ApiV1WorkspaceStatusKind.Root,
                WorkspaceStatusKind.Ready => ApiV1WorkspaceStatusKind.Ready,
                WorkspaceStatusKind.Missing => ApiV1WorkspaceStatusKind.Missing,
                WorkspaceStatusKind.Invalid => ApiV1WorkspaceStatusKind.Invalid,
                WorkspaceStatusKind.Unsupported => ApiV1WorkspaceStatusKind.Unsupported,
                WorkspaceStatusKind.ReadOnly => ApiV1WorkspaceStatusKind.ReadOnly,
                _ => throw new ArgumentOutOfRangeException(nameof(status))
            },
            status.Subject switch
            {
                WorkspaceStatusSubject.Workspace => ApiV1WorkspaceStatusSubject.Workspace,
                WorkspaceStatusSubject.Notebook => ApiV1WorkspaceStatusSubject.Notebook,
                _ => throw new ArgumentOutOfRangeException(nameof(status))
            },
            formatVersion);
    }

    private static ApiV1NotebookListEntry MapListEntry(
        string workspacePath,
        WorkspaceNotebookListEntry entry) =>
        new(
            entry.FileName,
            Path.Combine(workspacePath, entry.FileName),
            entry.IsCurrent,
            entry.Status switch
            {
                WorkspaceNotebookStatusKind.Ready => ApiV1NotebookStatusKind.Ready,
                WorkspaceNotebookStatusKind.ReadOnly => ApiV1NotebookStatusKind.ReadOnly,
                WorkspaceNotebookStatusKind.Missing => ApiV1NotebookStatusKind.Missing,
                WorkspaceNotebookStatusKind.Invalid => ApiV1NotebookStatusKind.Invalid,
                WorkspaceNotebookStatusKind.Unsupported =>
                    ApiV1NotebookStatusKind.Unsupported,
                _ => throw new ArgumentOutOfRangeException(nameof(entry))
            },
            entry.EntryKind switch
            {
                WorkspaceNotebookEntryKind.File => ApiV1NotebookEntryKind.File,
                WorkspaceNotebookEntryKind.SymbolicLink =>
                    ApiV1NotebookEntryKind.SymbolicLink,
                null => null,
                _ => throw new ArgumentOutOfRangeException(nameof(entry))
            },
            entry.LegacyFormatVersion ?? ParseFormatVersion(entry.FormatVersion));

    private static ApiV1NotebookNotFoundDetails NotebookNotFoundDetails(
        WorkspaceStatusResult status)
    {
        var notebook = status.CurrentNotebook ??
            throw new InvalidOperationException("A missing status requires a selection.");
        return new ApiV1NotebookNotFoundDetails(
            status.WorkspacePath,
            notebook.Value,
            Path.Combine(status.WorkspacePath, notebook.Value));
    }

    private static ApiV1NotebookPathDetails NotebookPathDetails(
        WorkspaceStatusResult status)
    {
        var notebook = status.CurrentNotebook ??
            throw new InvalidOperationException("A notebook status requires a selection.");
        return new ApiV1NotebookPathDetails(
            Path.Combine(status.WorkspacePath, notebook.Value),
            status.FormatVersion ??
                ParseFormatVersion(status.UnsupportedFormatVersion));
    }

    private static long? ParseFormatVersion(string? value) =>
        long.TryParse(
            value,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var version) && version > 0
            ? version
            : null;

    private static bool TryParseNotebookName(
        string value,
        out NotebookFileName? notebook)
    {
        try
        {
            notebook = NotebookFileName.FromInput(value);
            return true;
        }
        catch (ArgumentException)
        {
            notebook = null;
            return false;
        }
    }

    private static ApiV1NotebookReference? SelectionReference(
        string workspacePath,
        NotebookFileName? notebook) =>
        notebook is null
            ? null
            : new ApiV1NotebookReference(
                notebook.Value,
                Path.Combine(workspacePath, notebook.Value));

    private sealed record MetadataUpdate(
        ApiV1MetadataField Field,
        string FieldName,
        string Key,
        string Value)
    {
        internal static MetadataUpdate? Create(
            string? title,
            string? description,
            string? author,
            string? tag,
            string? readOnly)
        {
            var updates = new List<MetadataUpdate>();
            Add(updates, ApiV1MetadataField.Title, "title", "Title", title);
            Add(
                updates,
                ApiV1MetadataField.Description,
                "description",
                "Description",
                description);
            Add(updates, ApiV1MetadataField.Author, "author", "Author", author);
            Add(updates, ApiV1MetadataField.Tag, "tag", "Tag", tag);
            Add(
                updates,
                ApiV1MetadataField.ReadOnly,
                "read-only",
                "ReadOnly",
                readOnly);
            return updates.Count == 1 ? updates[0] : null;
        }

        private static void Add(
            ICollection<MetadataUpdate> updates,
            ApiV1MetadataField field,
            string fieldName,
            string key,
            string? value)
        {
            if (value is not null)
                updates.Add(new MetadataUpdate(field, fieldName, key, value));
        }
    }
}
