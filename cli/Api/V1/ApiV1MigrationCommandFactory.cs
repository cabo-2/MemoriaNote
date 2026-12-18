#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Registers the API v1 notebook migration command leaf.</summary>
internal static class ApiV1MigrationCommandFactory
{
    internal static IReadOnlyList<ApiV1OperationRegistration> Create(
        Func<ApiV1MigrationOperations> getOperations)
    {
        ArgumentNullException.ThrowIfNull(getOperations);
        return
        [
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksMigrate,
                "Migrate a schema v1 notebook or CM1 archive to a new notebook",
                (command, metadata) => Configure(command, metadata, getOperations))
        ];
    }

    private static void Configure(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1MigrationOperations> getOperations)
    {
        var source = FileArgument("source", "Schema v1 notebook or CM1 archive file");
        var output = FileOption("--output", "notebook", "New current-format notebook file");
        output.Required = true;
        var resolution = FileOption(
            "--resolution",
            "file",
            "Optional versioned page resolution JSON file");
        var dryRun = new Option<bool>("--dry-run")
        {
            Description = "Validate and transform without creating the output",
            Arity = ArgumentArity.Zero
        };
        var reportLevel = new Option<string>("--report-level")
        {
            Description = "Report detail: error, warning (default), or info",
            HelpName = "level",
            Arity = ArgumentArity.ExactlyOne
        };
        command.Arguments.Add(source);
        command.Options.Add(output);
        command.Options.Add(resolution);
        command.Options.Add(dryRun);
        command.Options.Add(reportLevel);
        metadata.SetCompletion(source, new CliCompletionHint(CliCompletionKind.ExistingFile));
        metadata.SetCompletion(output, new CliCompletionHint(CliCompletionKind.ExistingFile));
        metadata.SetCompletion(resolution, new CliCompletionHint(CliCompletionKind.ExistingFile));
        metadata.SetCompletion(
            reportLevel,
            new CliCompletionHint(CliCompletionKind.Values, "error", "warning", "info"));
        command.Validators.Add(result =>
        {
            var value = result.GetValue(reportLevel);
            if (value is not null && value is not ("error" or "warning" or "info"))
                result.AddError("The report level must be error, warning, or info.");
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().MigrateAsync(
                result.GetValue(source)!,
                result.GetValue(output)!,
                result.GetValue(resolution),
                result.GetValue(dryRun),
                result.GetValue(reportLevel),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static Argument<string> FileArgument(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<string> FileOption(
        string name,
        string helpName,
        string description) =>
        new(name)
        {
            Description = description,
            HelpName = helpName,
            Arity = ArgumentArity.ExactlyOne
        };
}
