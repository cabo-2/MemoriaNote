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
    private readonly ApiV1CommandExecutor _executor;
    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly WorkspaceStatusUseCase _workspaceStatus;
    private readonly WorkspaceNotebookListUseCase _notebookList;
    private readonly WorkspaceSelectionUseCase _workspaceSelection;

    internal ApiV1WorkspaceNotebookOperations(
        ApiV1CommandExecutor executor,
        WorkspaceTargetResolver workspaceResolver,
        WorkspaceStatusUseCase workspaceStatus,
        WorkspaceNotebookListUseCase notebookList,
        WorkspaceSelectionUseCase workspaceSelection)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _workspaceStatus = workspaceStatus ??
            throw new ArgumentNullException(nameof(workspaceStatus));
        _notebookList = notebookList ?? throw new ArgumentNullException(nameof(notebookList));
        _workspaceSelection = workspaceSelection ??
            throw new ArgumentNullException(nameof(workspaceSelection));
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
                    new ApiV1PathDetails(failure.Detail)),
            _ => throw new InvalidOperationException(
                "Unknown workspace target failure.")
        };
        return ApiV1ResponseFactory.Failure<TData>(
            operation,
            definition,
            details);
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
            ParseFormatVersion(entry.FormatVersion));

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
}
