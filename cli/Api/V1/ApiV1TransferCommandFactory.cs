#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Registers API v1 bulk text transfer command leaves.</summary>
internal static class ApiV1TransferCommandFactory
{
    internal static IReadOnlyList<ApiV1OperationRegistration> Create(
        Func<ApiV1TransferOperations> getOperations)
    {
        ArgumentNullException.ThrowIfNull(getOperations);
        return
        [
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksImport,
                "Import flat strict-UTF-8 text files into a notebook",
                (command, metadata) => ConfigureImport(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksExport,
                "Export notebook pages as flat UTF-8 text files",
                (command, metadata) => ConfigureExport(command, metadata, getOperations))
        ];
    }

    private static void ConfigureImport(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1TransferOperations> getOperations)
    {
        var directory = DirectoryArgument("directory", "Existing source directory");
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        var extensions = new Option<string[]>("--extension")
        {
            Description = "Select this literal file suffix; may be repeated",
            HelpName = "suffix",
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false,
            CustomParser = result => result.Tokens.Select(token => token.Value).ToArray()
        };
        var stripExtension = BoolOption(
            "--strip-extension",
            "Remove the selected extension from each imported page name");
        var conflict = StringOption(
            "--on-conflict",
            "policy",
            "Existing-name policy: fail (default), skip, or replace");
        var dryRun = BoolOption(
            "--dry-run",
            "Validate and summarize without changing the notebook");
        command.Arguments.Add(directory);
        command.Options.Add(workspace);
        command.Options.Add(notebook);
        command.Options.Add(extensions);
        command.Options.Add(stripExtension);
        command.Options.Add(conflict);
        command.Options.Add(dryRun);
        metadata.SetCompletion(
            directory,
            new CliCompletionHint(CliCompletionKind.ExistingDirectory));
        SetWorkspaceCompletion(metadata, workspace);
        metadata.SetCompletion(
            conflict,
            new CliCompletionHint(CliCompletionKind.Values, "fail", "skip", "replace"));
        command.Validators.Add(result =>
        {
            var value = result.GetValue(conflict);
            if (value is not null && value is not ("fail" or "skip" or "replace"))
                result.AddError("The conflict policy must be fail, skip, or replace.");
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().ImportAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(directory)!,
                result.GetValue(extensions),
                result.GetValue(stripExtension),
                result.GetValue(conflict),
                result.GetValue(dryRun),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureExport(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1TransferOperations> getOperations)
    {
        var directory = DirectoryArgument("directory", "New destination directory");
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        var appendText = BoolOption(
            "--append-txt",
            "Append .txt after every encoded complete page name");
        var conflict = StringOption(
            "--name-conflict",
            "policy",
            "Output-name policy: fail (default) or id-suffix");
        command.Arguments.Add(directory);
        command.Options.Add(workspace);
        command.Options.Add(notebook);
        command.Options.Add(appendText);
        command.Options.Add(conflict);
        metadata.SetCompletion(
            directory,
            new CliCompletionHint(CliCompletionKind.NewDirectoryPath));
        SetWorkspaceCompletion(metadata, workspace);
        metadata.SetCompletion(
            conflict,
            new CliCompletionHint(CliCompletionKind.Values, "fail", "id-suffix"));
        command.Validators.Add(result =>
        {
            var value = result.GetValue(conflict);
            if (value is not null && value is not ("fail" or "id-suffix"))
                result.AddError("The name conflict policy must be fail or id-suffix.");
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().ExportAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(directory)!,
                result.GetValue(appendText),
                result.GetValue(conflict),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static Argument<string> DirectoryArgument(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<string> WorkspaceOption() =>
        StringOption("--workspace", "directory", "Use this directory as the workspace");

    private static Option<string> NotebookOption() =>
        StringOption("--notebook", "notebook", "Use this workspace-root notebook");

    private static Option<string> StringOption(
        string name,
        string helpName,
        string description) =>
        new(name)
        {
            Description = description,
            HelpName = helpName,
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<bool> BoolOption(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.Zero
        };

    private static void SetWorkspaceCompletion(
        CliCommandMetadata metadata,
        Option<string> workspace)
    {
        metadata.SetCompletion(workspace, new CliCompletionHint(CliCompletionKind.ExistingDirectory));
    }
}
