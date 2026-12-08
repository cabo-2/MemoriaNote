#nullable enable

using System;

namespace MemoriaNote.Cli.Operations
{
    internal sealed class InvocationTargetRequest
    {
        internal InvocationTargetRequest(
            string currentDirectory,
            string? workspaceOverride = null,
            string? notebookOverride = null,
            bool allowSavedSelection = true)
        {
            if (string.IsNullOrWhiteSpace(currentDirectory))
            {
                throw new ArgumentException(
                    "A current directory is required.",
                    nameof(currentDirectory));
            }

            CurrentDirectory = currentDirectory;
            WorkspaceOverride = workspaceOverride;
            NotebookOverride = notebookOverride;
            AllowSavedSelection = allowSavedSelection;
        }

        internal string CurrentDirectory { get; }

        internal string? WorkspaceOverride { get; }

        internal string? NotebookOverride { get; }

        internal bool AllowSavedSelection { get; }
    }
}
