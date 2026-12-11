#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Parsing;
using System.Linq;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Builds the API namespace and explicitly registered full-literal leaves.</summary>
internal static class ApiV1CommandTreeFactory
{
    internal static Command Create(
        CliCommandMetadata metadata,
        IEnumerable<ApiV1OperationRegistration> registrations,
        ApiV1OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(registrations);
        ArgumentNullException.ThrowIfNull(registry);

        var api = Command(
            "api",
            "Run a versioned machine-readable CLI operation",
            metadata);
        var v1 = Command(
            "v1",
            "Run a MemoriaNote CLI API v1 operation",
            metadata);
        api.Subcommands.Add(v1);

        foreach (var registration in registrations)
        {
            var leaf = Command(
                registration.Operation,
                registration.Description,
                metadata);
            registration.Configure?.Invoke(leaf, metadata);
            registry.Add(registration.Operation, leaf);
            v1.Subcommands.Add(leaf);
        }

        if (v1.Subcommands.Count == 0)
        {
            v1.Validators.Add(result =>
            {
                if (!result.Children.OfType<CommandResult>().Any())
                    result.AddError("An API operation is required.");
            });
        }

        return api;
    }

    private static Command Command(
        string name,
        string description,
        CliCommandMetadata metadata)
    {
        var command = new Command(name, description);
        command.Options.Add(new HelpOption("--help")
        {
            Description = "Show help information.",
            Recursive = false,
            Action = new CliHelpAction(metadata)
        });
        return command;
    }
}
