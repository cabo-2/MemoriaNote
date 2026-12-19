using System;
using System.Collections.Generic;
using System.CommandLine;
using MemoriaNote.Cli.Api.V1;

namespace MemoriaNote.Cli.Commands
{
    /// <summary>Contains the production command tree and its parser configuration.</summary>
    internal sealed class CliCommandTree
    {
        internal CliCommandTree(
            RootCommand rootCommand,
            ParserConfiguration parserConfiguration,
            CliCommandMetadata metadata,
            ApiV1OperationRegistry apiV1Operations)
        {
            RootCommand = rootCommand ??
                throw new ArgumentNullException(nameof(rootCommand));
            ParserConfiguration = parserConfiguration ??
                throw new ArgumentNullException(nameof(parserConfiguration));
            Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
            ApiV1Operations = apiV1Operations ??
                throw new ArgumentNullException(nameof(apiV1Operations));
        }

        internal RootCommand RootCommand { get; }

        internal ParserConfiguration ParserConfiguration { get; }

        internal CliCommandMetadata Metadata { get; }

        internal ApiV1OperationRegistry ApiV1Operations { get; }
    }

    internal enum CliCompletionKind
    {
        None,
        Values,
        ExistingFile,
        NewFilePath,
        NewFilePathFromPageName,
        ExistingDirectory,
        NewDirectoryPath,
        Executable,
        Notebook,
        PageName,
        PageNamePattern,
        PageId,
        TagLabel,
        TagPattern
    }

    internal enum CliCompletionContextRole
    {
        None,
        Workspace,
        Notebook,
        PageName,
        PageNamePattern,
        PageId,
        RenamePageName,
        RenameReplacementName,
        TagLabel,
        TagPattern,
        Untagged,
        RootSelection
    }

    /// <summary>Describes static shell completion behavior for a command symbol.</summary>
    internal sealed class CliCompletionHint
    {
        internal CliCompletionHint(
            CliCompletionKind kind,
            params string[] values)
            : this(kind, CliCompletionContextRole.None, values)
        {
        }

        internal CliCompletionHint(
            CliCompletionKind kind,
            CliCompletionContextRole contextRole,
            params string[] values)
        {
            Kind = kind;
            ContextRole = contextRole;
            Values = values ?? Array.Empty<string>();
        }

        internal CliCompletionKind Kind { get; }

        internal CliCompletionContextRole ContextRole { get; }

        internal IReadOnlyList<string> Values { get; }
    }

    /// <summary>Stores presentation metadata attached to production command symbols.</summary>
    internal sealed class CliCommandMetadata
    {
        readonly Dictionary<Command, string> _usage = new();
        readonly Dictionary<Command, string> _extendedHelp = new();
        readonly Dictionary<Symbol, CliCompletionHint> _completion = new();

        internal void SetUsage(Command command, string usage)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (string.IsNullOrWhiteSpace(usage))
                throw new ArgumentException("A usage string is required.", nameof(usage));
            _usage.Add(command, usage);
        }

        internal bool TryGetUsage(Command command, out string usage)
        {
            return _usage.TryGetValue(command, out usage);
        }

        internal void SetExtendedHelp(Command command, string text)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("Extended help text is required.", nameof(text));
            _extendedHelp.Add(command, text);
        }

        internal bool TryGetExtendedHelp(Command command, out string text)
        {
            return _extendedHelp.TryGetValue(command, out text);
        }

        internal void SetCompletion(Symbol symbol, CliCompletionHint hint)
        {
            ArgumentNullException.ThrowIfNull(symbol);
            ArgumentNullException.ThrowIfNull(hint);
            _completion.Add(symbol, hint);
        }

        internal CliCompletionHint GetCompletion(Symbol symbol)
        {
            return _completion.TryGetValue(symbol, out var hint) ? hint : null;
        }
    }
}
