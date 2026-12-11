#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Describes one implemented API v1 leaf command.</summary>
internal sealed class ApiV1OperationRegistration
{
    internal ApiV1OperationRegistration(
        string operation,
        string description,
        Action<Command, CliCommandMetadata>? configure = null)
    {
        if (!ApiV1OperationCatalog.IsCovered(operation))
        {
            throw new ArgumentOutOfRangeException(
                nameof(operation),
                operation,
                "The operation is not part of API v1 coverage.");
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        Operation = operation;
        Description = description;
        Configure = configure;
    }

    internal string Operation { get; }

    internal string Description { get; }

    internal Action<Command, CliCommandMetadata>? Configure { get; }
}

/// <summary>Maps implemented dotted operation tokens to their exact leaf commands.</summary>
internal sealed class ApiV1OperationRegistry
{
    private readonly Dictionary<string, Command> _commandsByOperation =
        new(StringComparer.Ordinal);
    private readonly Dictionary<Command, string> _operationsByCommand = new();

    internal int Count => _commandsByOperation.Count;

    internal IReadOnlyCollection<string> Operations => _commandsByOperation.Keys;

    internal void Add(string operation, Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!ApiV1OperationCatalog.IsCovered(operation))
        {
            throw new ArgumentOutOfRangeException(
                nameof(operation),
                operation,
                "The operation is not part of API v1 coverage.");
        }
        if (!string.Equals(command.Name, operation, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The API command name must exactly match its operation token.",
                nameof(command));
        }
        if (!_commandsByOperation.TryAdd(operation, command))
            throw new InvalidOperationException($"API v1 operation '{operation}' is duplicated.");

        _operationsByCommand.Add(command, operation);
    }

    internal bool TryGetOperation(Command command, out string? operation)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _operationsByCommand.TryGetValue(command, out operation);
    }
}
