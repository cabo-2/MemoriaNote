#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Registers API v1 archive command leaves.</summary>
internal static class ApiV1ArchiveCommandFactory
{
    internal static IReadOnlyList<ApiV1OperationRegistration> Create(
        Func<ApiV1ArchiveOperations> getOperations)
    {
        ArgumentNullException.ThrowIfNull(getOperations);
        return
        [
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksBackup,
                "Create a validated archive v1/CM2 file",
                (command, metadata) => ConfigureBackup(command, metadata, getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksRestore,
                "Restore an archive v1/CM2 file to a new notebook",
                (command, metadata) => ConfigureRestore(command, metadata, getOperations))
        ];
    }

    private static void ConfigureBackup(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1ArchiveOperations> getOperations)
    {
        var archive = FileArgument("archive", "New archive file");
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Arguments.Add(archive);
        command.Options.Add(workspace);
        command.Options.Add(notebook);
        SetDirectoryCompletion(metadata, workspace);
        metadata.SetCompletion(archive, new CliCompletionHint(CliCompletionKind.ExistingFile));
        command.SetAction((result, cancellationToken) =>
            getOperations().BackupAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(archive)!,
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureRestore(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1ArchiveOperations> getOperations)
    {
        var archive = FileArgument("archive", "Existing archive v1/CM2 file");
        var target = new Option<string>("--target")
        {
            Description = "New notebook file name in the workspace root; .mnote is optional",
            HelpName = "notebook",
            Arity = ArgumentArity.ExactlyOne,
            Required = true
        };
        var dryRun = new Option<bool>("--dry-run")
        {
            Description = "Fully validate without creating a notebook",
            Arity = ArgumentArity.Zero
        };
        var workspace = WorkspaceOption();
        command.Arguments.Add(archive);
        command.Options.Add(target);
        command.Options.Add(dryRun);
        command.Options.Add(workspace);
        SetDirectoryCompletion(metadata, workspace);
        metadata.SetCompletion(archive, new CliCompletionHint(CliCompletionKind.ExistingFile));
        command.SetAction((result, cancellationToken) =>
            getOperations().RestoreAsync(
                result.GetValue(workspace),
                result.GetValue(target)!,
                result.GetValue(archive)!,
                result.GetValue(dryRun),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static Argument<string> FileArgument(string name, string description) =>
        new(name)
        {
            Description = description,
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<string> WorkspaceOption() =>
        new("--workspace")
        {
            Description = "Use this directory as the workspace for this invocation",
            HelpName = "directory",
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<string> NotebookOption() =>
        new("--notebook")
        {
            Description = "Use this workspace-root notebook; .mnote is optional",
            HelpName = "notebook",
            Arity = ArgumentArity.ExactlyOne
        };

    private static void SetDirectoryCompletion(
        CliCommandMetadata metadata,
        Option<string> option) =>
        metadata.SetCompletion(option, new CliCompletionHint(CliCompletionKind.ExistingDirectory));
}
