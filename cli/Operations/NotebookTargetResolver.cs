#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Operations
{
    internal sealed class NotebookTargetResolver
    {
        private readonly WorkspaceTargetResolver _workspaceResolver;
        private readonly IWorkspaceConfigurationStore _workspaceConfigurationStore;
        private readonly INotebookApplicationOpener _applicationOpener;

        internal NotebookTargetResolver(
            WorkspaceTargetResolver workspaceResolver,
            IWorkspaceConfigurationStore workspaceConfigurationStore,
            INotebookApplicationOpener applicationOpener)
        {
            _workspaceResolver = workspaceResolver ??
                throw new ArgumentNullException(nameof(workspaceResolver));
            _workspaceConfigurationStore = workspaceConfigurationStore ??
                throw new ArgumentNullException(nameof(workspaceConfigurationStore));
            _applicationOpener = applicationOpener ??
                throw new ArgumentNullException(nameof(applicationOpener));
        }

        internal async Task<InvocationResult<ResolvedNotebookTarget>> ResolveAsync(
            InvocationTargetRequest request,
            CancellationToken cancellationToken)
        {
            if (request is null)
                throw new ArgumentNullException(nameof(request));

            cancellationToken.ThrowIfCancellationRequested();
            var workspace = _workspaceResolver.Resolve(request);
            if (!workspace.IsSuccess)
            {
                return InvocationResult<ResolvedNotebookTarget>.Failed(
                    workspace.Failure!);
            }

            var workspacePath = workspace.Value!;
            var notebookResult = ResolveNotebookFileName(request, workspacePath);
            if (!notebookResult.IsSuccess)
            {
                return InvocationResult<ResolvedNotebookTarget>.Failed(
                    notebookResult.Failure!);
            }

            var notebook = notebookResult.Value!;
            var databasePath = Path.Combine(workspacePath, notebook.FileName.Value);
            var context = new InvocationTargetContext(
                workspacePath,
                notebook.FileName,
                notebook.Source);
            var opened = await _applicationOpener.OpenAsync(
                    databasePath,
                    context,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!opened.IsSuccess)
            {
                return InvocationResult<ResolvedNotebookTarget>.Failed(
                    opened.Failure!);
            }

            return InvocationResult<ResolvedNotebookTarget>.Succeeded(
                new ResolvedNotebookTarget(
                    workspacePath,
                    notebook.FileName,
                    databasePath,
                    opened.Value!));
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
                return InvocationResult<NotebookReference>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.Format,
                        InvocationFailureCodes.WorkspaceConfigurationUnsupported,
                        exception.Message,
                        new InvocationTargetContext(workspacePath)));
            }
            catch (WorkspaceConfigurationFormatException exception)
            {
                return InvocationResult<NotebookReference>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.Format,
                        InvocationFailureCodes.WorkspaceConfigurationInvalid,
                        exception.Message,
                        new InvocationTargetContext(workspacePath)));
            }
            catch (UnauthorizedAccessException exception)
            {
                return InvocationResult<NotebookReference>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.AccessOrBusy,
                        InvocationFailureCodes.WorkspaceConfigurationAccess,
                        exception.Message,
                        new InvocationTargetContext(workspacePath)));
            }
            catch (IOException exception)
            {
                return InvocationResult<NotebookReference>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.UnexpectedStorage,
                        InvocationFailureCodes.WorkspaceConfigurationRead,
                        exception.Message,
                        new InvocationTargetContext(workspacePath)));
            }

            var selected = loaded.Configuration.CurrentNotebook;
            return selected is null
                ? SelectionMissing(workspacePath)
                : InvocationResult<NotebookReference>.Succeeded(
                    new NotebookReference(
                        selected,
                        InvocationNotebookSource.SavedSelection));
        }

        private static InvocationResult<NotebookReference> SelectionMissing(
            string workspacePath)
        {
            return InvocationResult<NotebookReference>.Failed(
                new InvocationFailure(
                    InvocationFailureCategory.Conflict,
                    InvocationFailureCodes.NotebookSelectionMissing,
                    target: new InvocationTargetContext(workspacePath)));
        }

        private static string ArgumentReason(ArgumentException exception)
        {
            var message = exception.Message;
            if (string.IsNullOrEmpty(exception.ParamName))
                return message;

            var parameterMarker = $"(Parameter '{exception.ParamName}')";
            var markerIndex = message.LastIndexOf(
                parameterMarker,
                StringComparison.Ordinal);
            return markerIndex < 0
                ? message
                : message.Substring(0, markerIndex).TrimEnd();
        }

        private sealed class NotebookReference
        {
            internal NotebookReference(
                NotebookFileName fileName,
                InvocationNotebookSource source)
            {
                FileName = fileName;
                Source = source;
            }

            internal NotebookFileName FileName { get; }

            internal InvocationNotebookSource Source { get; }
        }
    }
}
