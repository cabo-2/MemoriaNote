#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Registers API v1 notebook maintenance command leaves.</summary>
internal static class ApiV1MaintenanceCommandFactory
{
    internal static IReadOnlyList<ApiV1OperationRegistration> Create(
        Func<ApiV1MaintenanceOperations> getOperations)
    {
        ArgumentNullException.ThrowIfNull(getOperations);
        return
        [
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksCheck,
                "Check a current-format notebook without changing it",
                (command, metadata) => ConfigureCheck(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksRepair,
                "Rebuild a current-format notebook into a validated new output",
                (command, metadata) => ConfigureRepair(command, metadata, getOperations))
        ];
    }

    private static void ConfigureCheck(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1MaintenanceOperations> getOperations)
    {
        var source = FileArgument("source", "Existing current-format notebook file");
        command.Arguments.Add(source);
        metadata.SetCompletion(source, new CliCompletionHint(CliCompletionKind.ExistingFile));
        command.SetAction((result, cancellationToken) =>
            getOperations().CheckAsync(
                result.GetValue(source)!,
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureRepair(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1MaintenanceOperations> getOperations)
    {
        var source = FileArgument("source", "Existing current-format notebook file");
        var output = new Option<string>("--output")
        {
            Description = "New repaired current-format notebook file",
            HelpName = "notebook",
            Arity = ArgumentArity.ExactlyOne,
            Required = true
        };
        command.Arguments.Add(source);
        command.Options.Add(output);
        metadata.SetCompletion(source, new CliCompletionHint(CliCompletionKind.ExistingFile));
        metadata.SetCompletion(output, new CliCompletionHint(CliCompletionKind.ExistingFile));
        command.SetAction((result, cancellationToken) =>
            getOperations().RepairAsync(
                result.GetValue(source)!,
                result.GetValue(output)!,
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static Argument<string> FileArgument(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.ExactlyOne
        };
}
