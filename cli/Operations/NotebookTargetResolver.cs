#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Operations
{
    internal sealed class NotebookTargetResolver
    {
        private readonly NotebookTargetReferenceResolver _referenceResolver;
        private readonly INotebookApplicationOpener _applicationOpener;

        internal NotebookTargetResolver(
            WorkspaceTargetResolver workspaceResolver,
            IWorkspaceConfigurationStore workspaceConfigurationStore,
            INotebookApplicationOpener applicationOpener)
        {
            _referenceResolver = new NotebookTargetReferenceResolver(
                workspaceResolver,
                workspaceConfigurationStore);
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
            var reference = _referenceResolver.Resolve(request);
            if (!reference.IsSuccess)
            {
                return InvocationResult<ResolvedNotebookTarget>.Failed(
                    reference.Failure!);
            }

            var target = reference.Value!;
            var opened = await _applicationOpener.OpenAsync(
                    target.DatabasePath,
                    target.CreateContext(),
                    cancellationToken)
                .ConfigureAwait(false);
            if (!opened.IsSuccess)
            {
                return InvocationResult<ResolvedNotebookTarget>.Failed(
                    opened.Failure!);
            }

            return InvocationResult<ResolvedNotebookTarget>.Succeeded(
                new ResolvedNotebookTarget(
                    target.WorkspacePath,
                    target.NotebookFileName,
                    target.DatabasePath,
                    opened.Value!));
        }
    }
}
