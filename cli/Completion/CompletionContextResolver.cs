#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Completion;

internal sealed class CompletionContextResolver
{
    private readonly RootCommand _root;
    private readonly CliCommandMetadata _metadata;

    internal CompletionContextResolver(
        RootCommand root,
        CliCommandMetadata metadata)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
        _metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
    }

    internal CompletionContext Resolve(
        IReadOnlyList<string> tokens,
        int currentIndex)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        if (currentIndex < 1 || currentIndex >= tokens.Count)
            throw new ArgumentOutOfRangeException(nameof(currentIndex));
        if (tokens.Any(token => token is null))
            throw new ArgumentException("Completion tokens cannot contain null.", nameof(tokens));

        var state = new ResolverState(_root, _metadata);
        for (var index = 1; index < currentIndex; index++)
        {
            if (!state.Consume(tokens[index]))
                return state.CreateContext(isValid: false, currentSymbol: null, prefix: string.Empty);
        }

        return state.ResolveCurrent(tokens[currentIndex]);
    }

    private sealed class ResolverState
    {
        private readonly CliCommandMetadata _metadata;
        private readonly HashSet<Option> _seenSingleValueOptions = new();
        private readonly List<string> _tagPatterns = new();
        private readonly List<string> _tagLabels = new();
        private Command _command;
        private Option? _pendingOption;
        private int _argumentIndex;
        private bool _afterSeparator;
        private string? _workspaceOverride;
        private string? _notebookOverride;
        private bool _untagged;
        private bool _rootSelection;
        private string? _pageName;
        private string? _pageNamePattern;
        private string? _pageId;
        private string? _renamePageName;
        private string? _renameReplacementName;

        internal ResolverState(Command root, CliCommandMetadata metadata)
        {
            _command = root;
            _metadata = metadata;
        }

        internal bool Consume(string token)
        {
            if (_pendingOption is not null)
            {
                var option = _pendingOption;
                _pendingOption = null;
                return ApplyValue(option, token);
            }

            if (!_afterSeparator && token == "--")
            {
                _afterSeparator = true;
                return true;
            }

            if (!_afterSeparator && token.StartsWith("-", StringComparison.Ordinal))
            {
                if (!TryFindOption(token, out var option, out var attachedValue))
                    return false;
                if (!MarkOption(option!))
                    return false;
                if (option!.Arity.MaximumNumberOfValues == 0)
                    return ApplyFlag(option);
                if (attachedValue is not null)
                    return ApplyValue(option, attachedValue);
                _pendingOption = option;
                return true;
            }

            if (!_afterSeparator && TryFindSubcommand(token, out var subcommand))
            {
                _command = subcommand!;
                _argumentIndex = 0;
                return true;
            }

            var argument = CurrentArgument();
            if (argument is null || !ApplyValue(argument, token))
                return false;
            AdvanceArgument(argument);
            return true;
        }

        internal CompletionContext ResolveCurrent(string token)
        {
            if (_pendingOption is not null)
            {
                return IsSemanticallyValid(_pendingOption)
                    ? CreateContext(true, _pendingOption, token)
                    : CreateContext(false, null, string.Empty);
            }

            if (!_afterSeparator && token.StartsWith("-", StringComparison.Ordinal))
            {
                if (TryFindOption(token, out var option, out var attachedValue) &&
                    option!.Arity.MaximumNumberOfValues > 0 &&
                    attachedValue is not null)
                {
                    return IsSemanticallyValid(option)
                        ? CreateContext(true, option, attachedValue)
                        : CreateContext(false, null, string.Empty);
                }

                return CreateContext(IsSemanticallyValid(null), null, token);
            }

            if (!_afterSeparator && _command.Subcommands.Any() &&
                CurrentArgument() is null)
            {
                return CreateContext(IsSemanticallyValid(null), null, token);
            }

            var argument = CurrentArgument();
            return IsSemanticallyValid(argument)
                ? CreateContext(true, argument, token)
                : CreateContext(false, null, string.Empty);
        }

        internal CompletionContext CreateContext(
            bool isValid,
            Symbol? currentSymbol,
            string prefix)
        {
            var currentHint = EffectiveCurrentHint(currentSymbol);
            return new CompletionContext(
                isValid,
                _command,
                currentSymbol,
                currentHint,
                prefix,
                _workspaceOverride,
                _notebookOverride,
                _tagPatterns.ToArray(),
                _tagLabels.ToArray(),
                _untagged,
                _rootSelection,
                EffectivePageName(currentHint),
                _pageNamePattern,
                _pageId);
        }

        private CliCompletionHint? EffectiveCurrentHint(Symbol? currentSymbol)
        {
            if (currentSymbol is null)
                return null;

            var hint = _metadata.GetCompletion(currentSymbol);
            return hint?.ContextRole == CliCompletionContextRole.RenamePageName &&
                _pageId is not null
                ? null
                : hint;
        }

        private string? EffectivePageName(CliCompletionHint? currentHint) =>
            _pageName ?? (_pageId is null &&
                currentHint?.ContextRole != CliCompletionContextRole.PageId
                    ? _renamePageName
                    : null);

        private bool TryFindOption(
            string token,
            out Option? option,
            out string? attachedValue)
        {
            var separator = token.IndexOf('=');
            var optionName = separator < 0 ? token : token[..separator];
            attachedValue = separator < 0 ? null : token[(separator + 1)..];
            option = CliHelpTextGenerator.ApplicableOptions(_command)
                .FirstOrDefault(candidate => candidate.Name == optionName ||
                    candidate.Aliases.Contains(optionName, StringComparer.Ordinal));
            return option is not null;
        }

        private bool TryFindSubcommand(string token, out Command? command)
        {
            command = _command.Subcommands.FirstOrDefault(candidate =>
                candidate.Name == token ||
                candidate.Aliases.Contains(token, StringComparer.Ordinal));
            return command is not null;
        }

        private bool MarkOption(Option option)
        {
            if (option.ValueType.IsArray)
                return true;
            return _seenSingleValueOptions.Add(option);
        }

        private bool ApplyFlag(Option option)
        {
            var role = _metadata.GetCompletion(option)?.ContextRole ??
                CliCompletionContextRole.None;
            switch (role)
            {
                case CliCompletionContextRole.None:
                    return true;
                case CliCompletionContextRole.Untagged:
                    _untagged = true;
                    return true;
                case CliCompletionContextRole.RootSelection:
                    _rootSelection = true;
                    return true;
                default:
                    return false;
            }
        }

        private bool ApplyValue(Symbol symbol, string value)
        {
            var role = _metadata.GetCompletion(symbol)?.ContextRole ??
                CliCompletionContextRole.None;
            switch (role)
            {
                case CliCompletionContextRole.None:
                    return true;
                case CliCompletionContextRole.Workspace:
                    _workspaceOverride = value;
                    return true;
                case CliCompletionContextRole.Notebook:
                    _notebookOverride = value;
                    return true;
                case CliCompletionContextRole.PageName:
                    _pageName = value;
                    return true;
                case CliCompletionContextRole.PageNamePattern:
                    _pageNamePattern = value;
                    return true;
                case CliCompletionContextRole.PageId:
                    _pageId = value;
                    return true;
                case CliCompletionContextRole.RenamePageName:
                    _renamePageName = value;
                    return true;
                case CliCompletionContextRole.RenameReplacementName:
                    _renameReplacementName = value;
                    return true;
                case CliCompletionContextRole.TagLabel:
                    _tagLabels.Add(value);
                    return true;
                case CliCompletionContextRole.TagPattern:
                    _tagPatterns.Add(value);
                    return true;
                default:
                    return false;
            }
        }

        private Argument? CurrentArgument()
        {
            if (_argumentIndex >= _command.Arguments.Count)
                return null;
            return _command.Arguments[_argumentIndex];
        }

        private void AdvanceArgument(Argument argument)
        {
            if (!argument.ValueType.IsArray &&
                argument.Arity.MaximumNumberOfValues <= 1)
            {
                _argumentIndex++;
            }
        }

        private bool IsSemanticallyValid(Symbol? currentSymbol)
        {
            var currentRole = currentSymbol is null
                ? CliCompletionContextRole.None
                : _metadata.GetCompletion(currentSymbol)?.ContextRole ??
                    CliCompletionContextRole.None;
            if (_untagged && _tagPatterns.Count > 0)
                return false;
            if (_untagged && currentRole == CliCompletionContextRole.TagPattern)
                return false;
            if (_pageName is not null && _pageId is not null)
                return false;
            if (_pageName is not null && currentRole == CliCompletionContextRole.PageId)
                return false;
            if (_pageId is not null && currentRole == CliCompletionContextRole.PageName)
                return false;
            if (_renameReplacementName is not null &&
                currentRole == CliCompletionContextRole.PageId)
            {
                return false;
            }
            if (_pageId is not null && _renamePageName is not null &&
                currentRole == CliCompletionContextRole.RenameReplacementName)
            {
                return false;
            }
            if (_rootSelection && _notebookOverride is not null)
                return false;
            if (_rootSelection && currentRole == CliCompletionContextRole.Notebook)
                return false;
            return true;
        }
    }
}
