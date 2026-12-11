using System.Collections.Generic;
using MemoriaNote.Application;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Commands
{
    internal interface ICommandOutput
    {
        void Write(string value);

        void WriteLine(string value);

        void WriteError(string value);

        void WriteErrorLine(string value);

        void WritePageList(
            IReadOnlyList<PageListItem> pages,
            bool longFormat,
            bool includeHeader = true);

        void WriteBodySearchHits(IReadOnlyList<BodySearchCommandHit> hits);

        void WriteWorkspaceNotebookList(
            IReadOnlyList<WorkspaceNotebookListEntry> entries,
            bool longFormat);

        void WriteTagCatalog(
            IReadOnlyList<NotebookTagCatalogEntry> entries,
            bool longFormat);

        void WriteTagLabels(IReadOnlyList<string> labels);
    }
}
