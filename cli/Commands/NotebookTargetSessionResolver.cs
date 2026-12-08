using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli
{
    internal interface INotebookTargetSessionResolver
    {
        Task<NotebookTargetSession> ResolveAsync(
            string workspaceOption,
            string notebookOption,
            CancellationToken cancellationToken);
    }

    internal sealed class NotebookTargetSession : IAsyncDisposable
    {
        readonly ResolvedNotebookTarget _target;

        internal NotebookTargetSession(ResolvedNotebookTarget target)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
        }

        internal string DatabasePath => _target.DatabasePath;

        internal NotebookDescriptor Notebook => _target.Notebook;

        internal INotebookMetadataApplication Metadata => _target.Metadata;

        internal INotebookPageApplication Pages => _target.Pages;

        internal INotebookPageTagApplication PageTags => _target.PageTags;

        public ValueTask DisposeAsync() => _target.DisposeAsync();
    }

    internal sealed class NotebookTargetConflictException : Exception
    {
        internal NotebookTargetConflictException(string message)
            : base(message)
        {
        }
    }

    internal sealed class NotebookTargetNotFoundException : Exception
    {
        internal NotebookTargetNotFoundException(string message)
            : base(message)
        {
        }

        internal NotebookTargetNotFoundException(
            string message,
            Exception innerException)
            : base(message, innerException)
        {
        }
    }

    internal sealed class NotebookTargetValidationException : Exception
    {
        internal NotebookTargetValidationException(
            string message,
            Exception innerException)
            : base(message, innerException)
        {
        }

        internal NotebookTargetValidationException(string message)
            : base(message)
        {
        }
    }

    internal sealed class NotebookTargetSessionResolver : INotebookTargetSessionResolver
    {
        readonly NotebookTargetResolver _resolver;

        internal NotebookTargetSessionResolver(
            IWorkspaceConfigurationStore workspaceConfigurationStore)
        {
            if (workspaceConfigurationStore == null)
                throw new ArgumentNullException(nameof(workspaceConfigurationStore));

            _resolver = new NotebookTargetResolver(
                new WorkspaceTargetResolver(),
                workspaceConfigurationStore,
                new NotebookApplicationOpener());
        }

        public async Task<NotebookTargetSession> ResolveAsync(
            string workspaceOption,
            string notebookOption,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolved = await _resolver.ResolveAsync(
                    new InvocationTargetRequest(
                        Directory.GetCurrentDirectory(),
                        workspaceOption,
                        notebookOption),
                    cancellationToken)
                .ConfigureAwait(false);
            if (!resolved.IsSuccess)
                throw HumanOperationFailureMapper.ToNotebookTargetException(
                    resolved.Failure!);

            return new NotebookTargetSession(resolved.Value!);
        }
    }

}
