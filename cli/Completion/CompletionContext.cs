#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Completion;

internal sealed class CompletionContext
{
    internal CompletionContext(
        bool isValid,
        Command command,
        Symbol? currentSymbol,
        CliCompletionHint? currentHint,
        string prefix,
        string? workspaceOverride,
        string? notebookOverride,
        IReadOnlyList<string> tagPatterns,
        IReadOnlyList<string> tagLabels,
        bool untagged,
        bool rootSelection,
        string? pageName,
        string? pageNamePattern,
        string? pageId)
    {
        IsValid = isValid;
        Command = command ?? throw new ArgumentNullException(nameof(command));
        CurrentSymbol = currentSymbol;
        CurrentHint = currentHint;
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        WorkspaceOverride = workspaceOverride;
        NotebookOverride = notebookOverride;
        TagPatterns = tagPatterns ?? throw new ArgumentNullException(nameof(tagPatterns));
        TagLabels = tagLabels ?? throw new ArgumentNullException(nameof(tagLabels));
        Untagged = untagged;
        RootSelection = rootSelection;
        PageName = pageName;
        PageNamePattern = pageNamePattern;
        PageId = pageId;
    }

    internal bool IsValid { get; }

    internal Command Command { get; }

    internal Symbol? CurrentSymbol { get; }

    internal CliCompletionHint? CurrentHint { get; }

    internal string Prefix { get; }

    internal string? WorkspaceOverride { get; }

    internal string? NotebookOverride { get; }

    internal IReadOnlyList<string> TagPatterns { get; }

    internal IReadOnlyList<string> TagLabels { get; }

    internal bool Untagged { get; }

    internal bool RootSelection { get; }

    internal string? PageName { get; }

    internal string? PageNamePattern { get; }

    internal string? PageId { get; }
}
