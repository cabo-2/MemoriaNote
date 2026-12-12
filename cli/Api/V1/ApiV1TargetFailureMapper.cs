#nullable enable

using System;
using System.IO;
using MemoriaNote.Cli.Operations;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Maps shared workspace and notebook target failures to API v1 errors.</summary>
internal static class ApiV1TargetFailureMapper
{
    internal static ApiV1Response<TData> MapWorkspace<TData>(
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
            _ => throw new InvalidOperationException("Unknown workspace target failure.")
        };
        return ApiV1ResponseFactory.Failure<TData>(operation, definition, details);
    }

    internal static ApiV1Response<TData> MapNotebook<TData>(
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
            return MapWorkspace<TData>(operation, failure);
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

        return ApiV1ResponseFactory.Failure<TData>(operation, definition, details);
    }

    private static (ApiV1ErrorDefinition Definition, ApiV1Details Details)
        MapNotebookFailureDetails(InvocationFailure failure, string path)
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
}
