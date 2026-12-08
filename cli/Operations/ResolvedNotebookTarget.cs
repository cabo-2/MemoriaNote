#nullable enable

using System;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Operations
{
    internal sealed class ResolvedNotebookTarget : IAsyncDisposable
    {
        private readonly NotebookApplicationSession _application;

        internal ResolvedNotebookTarget(
            string workspacePath,
            NotebookFileName notebookFileName,
            string databasePath,
            NotebookApplicationSession application)
        {
            WorkspacePath = workspacePath ??
                throw new ArgumentNullException(nameof(workspacePath));
            NotebookFileName = notebookFileName ??
                throw new ArgumentNullException(nameof(notebookFileName));
            DatabasePath = databasePath ??
                throw new ArgumentNullException(nameof(databasePath));
            _application = application ??
                throw new ArgumentNullException(nameof(application));
        }

        internal string WorkspacePath { get; }

        internal NotebookFileName NotebookFileName { get; }

        internal string DatabasePath { get; }

        internal NotebookDescriptor Notebook => _application.Notebook;

        internal INotebookMetadataApplication Metadata => _application.Metadata;

        internal INotebookPageApplication Pages => _application.Pages;

        internal INotebookPageTagApplication PageTags => _application.PageTags;

        public ValueTask DisposeAsync() => _application.DisposeAsync();
    }
}
