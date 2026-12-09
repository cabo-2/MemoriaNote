#nullable enable

using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Operations;

internal sealed class ReadOnlyOperationComposition
{
    private ReadOnlyOperationComposition(
        WorkspaceNotebookCandidateOperation workspaceNotebooks,
        SharedReadOperationFacade notebookReads)
    {
        WorkspaceNotebooks = workspaceNotebooks;
        NotebookReads = notebookReads;
    }

    internal WorkspaceNotebookCandidateOperation WorkspaceNotebooks { get; }

    internal SharedReadOperationFacade NotebookReads { get; }

    internal static ReadOnlyOperationComposition CreateDefault()
    {
        var workspaceResolver = new WorkspaceTargetResolver();
        var configurationStore = new WorkspaceConfigurationStore();
        var workspaceNotebooks = new WorkspaceNotebookCandidateOperation(
            workspaceResolver,
            new WorkspaceNotebookCandidateSource());
        var targetResolver = new ReadOnlyNotebookTargetResolver(
            workspaceResolver,
            configurationStore,
            new ReadOnlyNotebookApplicationOpener());
        return new ReadOnlyOperationComposition(
            workspaceNotebooks,
            new SharedReadOperationFacade(targetResolver));
    }
}
