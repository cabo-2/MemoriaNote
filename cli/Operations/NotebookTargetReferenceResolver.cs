#nullable enable

using System;
using System.IO;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Operations;

internal sealed class ResolvedNotebookReference
{
    internal ResolvedNotebookReference(
        string workspacePath,
        NotebookFileName notebookFileName,
        string databasePath,
        InvocationNotebookSource source)
    {
        WorkspacePath = workspacePath ?? throw new ArgumentNullException(nameof(workspacePath));
        NotebookFileName = notebookFileName ??
            throw new ArgumentNullException(nameof(notebookFileName));
        DatabasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));
        Source = source;
    }

    internal string WorkspacePath { get; }

    internal NotebookFileName NotebookFileName { get; }

    internal string DatabasePath { get; }

    internal InvocationNotebookSource Source { get; }

    internal InvocationTargetContext CreateContext() =>
        new(WorkspacePath, NotebookFileName, Source);
}

internal sealed class NotebookTargetReferenceResolver
{
    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly IWorkspaceConfigurationStore _workspaceConfigurationStore;

    internal NotebookTargetReferenceResolver(
        WorkspaceTargetResolver workspaceResolver,
        IWorkspaceConfigurationStore workspaceConfigurationStore)
    {
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _workspaceConfigurationStore = workspaceConfigurationStore ??
            throw new ArgumentNullException(nameof(workspaceConfigurationStore));
    }

    internal InvocationResult<ResolvedNotebookReference> Resolve(
        InvocationTargetRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var workspace = _workspaceResolver.Resolve(request);
        if (!workspace.IsSuccess)
        {
            return InvocationResult<ResolvedNotebookReference>.Failed(
                workspace.Failure!);
        }

        var workspacePath = workspace.Value!;
        var notebookResult = ResolveNotebookFileName(request, workspacePath);
        if (!notebookResult.IsSuccess)
        {
            return InvocationResult<ResolvedNotebookReference>.Failed(
                notebookResult.Failure!);
        }

        var notebook = notebookResult.Value!;
        return InvocationResult<ResolvedNotebookReference>.Succeeded(
            new ResolvedNotebookReference(
                workspacePath,
                notebook.FileName,
                Path.Combine(workspacePath, notebook.FileName.Value),
                notebook.Source));
    }

    private InvocationResult<NotebookReference> ResolveNotebookFileName(
        InvocationTargetRequest request,
        string workspacePath)
    {
        if (request.NotebookOverride is not null)
        {
            try
            {
                return InvocationResult<NotebookReference>.Succeeded(
                    new NotebookReference(
                        NotebookFileName.FromInput(request.NotebookOverride),
                        InvocationNotebookSource.Explicit));
            }
            catch (ArgumentException exception)
            {
                return InvocationResult<NotebookReference>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.Validation,
                        InvocationFailureCodes.NotebookNameInvalid,
                        ArgumentReason(exception),
                        new InvocationTargetContext(workspacePath)));
            }
        }

        if (!request.AllowSavedSelection)
            return SelectionMissing(workspacePath);

        WorkspaceConfigurationLoadResult loaded;
        try
        {
            loaded = _workspaceConfigurationStore.Load(workspacePath);
        }
        catch (UnsupportedWorkspaceConfigurationVersionException exception)
        {
            return ConfigurationFailure(
                InvocationFailureCategory.Format,
                InvocationFailureCodes.WorkspaceConfigurationUnsupported,
                exception,
                workspacePath);
        }
        catch (WorkspaceConfigurationFormatException exception)
        {
            return ConfigurationFailure(
                InvocationFailureCategory.Format,
                InvocationFailureCodes.WorkspaceConfigurationInvalid,
                exception,
                workspacePath);
        }
        catch (UnauthorizedAccessException exception)
        {
            return ConfigurationFailure(
                InvocationFailureCategory.AccessOrBusy,
                InvocationFailureCodes.WorkspaceConfigurationAccess,
                exception,
                workspacePath);
        }
        catch (IOException exception)
        {
            return ConfigurationFailure(
                InvocationFailureCategory.UnexpectedStorage,
                InvocationFailureCodes.WorkspaceConfigurationRead,
                exception,
                workspacePath);
        }

        var selected = loaded.Configuration.CurrentNotebook;
        return selected is null
            ? SelectionMissing(workspacePath)
            : InvocationResult<NotebookReference>.Succeeded(
                new NotebookReference(
                    selected,
                    InvocationNotebookSource.SavedSelection));
    }

    private static InvocationResult<NotebookReference> ConfigurationFailure(
        InvocationFailureCategory category,
        string code,
        Exception exception,
        string workspacePath) =>
        InvocationResult<NotebookReference>.Failed(
            new InvocationFailure(
                category,
                code,
                exception.Message,
                new InvocationTargetContext(workspacePath)));

    private static InvocationResult<NotebookReference> SelectionMissing(
        string workspacePath) =>
        InvocationResult<NotebookReference>.Failed(
            new InvocationFailure(
                InvocationFailureCategory.Conflict,
                InvocationFailureCodes.NotebookSelectionMissing,
                target: new InvocationTargetContext(workspacePath)));

    private static string ArgumentReason(ArgumentException exception)
    {
        var message = exception.Message;
        if (string.IsNullOrEmpty(exception.ParamName))
            return message;

        var parameterMarker = $"(Parameter '{exception.ParamName}')";
        var markerIndex = message.LastIndexOf(parameterMarker, StringComparison.Ordinal);
        return markerIndex < 0
            ? message
            : message.Substring(0, markerIndex).TrimEnd();
    }

    private sealed record NotebookReference(
        NotebookFileName FileName,
        InvocationNotebookSource Source);
}
