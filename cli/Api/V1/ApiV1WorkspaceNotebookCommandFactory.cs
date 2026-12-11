#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Registers API v1 workspace and notebook command leaves.</summary>
internal static class ApiV1WorkspaceNotebookCommandFactory
{
    internal static IReadOnlyList<ApiV1OperationRegistration> Create(
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        ArgumentNullException.ThrowIfNull(getOperations);
        return
        [
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.WorkspaceStatus,
                "Inspect workspace and selected notebook status",
                (command, metadata) => ConfigureWorkspaceStatus(
                    command,
                    metadata,
                    getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksList,
                "List workspace notebooks and validation status",
                (command, metadata) => ConfigureNotebookList(
                    command,
                    metadata,
                    getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksCreate,
                "Create a current-format workspace notebook",
                (command, metadata) => ConfigureNotebookCreate(
                    command,
                    metadata,
                    getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksSelect,
                "Select a workspace notebook or the workspace root",
                (command, metadata) => ConfigureNotebookSelect(
                    command,
                    metadata,
                    getOperations))
        ];
    }

    private static void ConfigureWorkspaceStatus(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        var workspace = WorkspaceOption();
        command.Options.Add(workspace);
        metadata.SetCompletion(
            workspace,
            new CliCompletionHint(CliCompletionKind.Directory));
        command.SetAction((result, cancellationToken) =>
            getOperations().GetWorkspaceStatusAsync(
                result.GetValue(workspace),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureNotebookList(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        var workspace = WorkspaceOption();
        command.Options.Add(workspace);
        metadata.SetCompletion(
            workspace,
            new CliCompletionHint(CliCompletionKind.Directory));
        command.SetAction((result, cancellationToken) =>
            getOperations().ListNotebooksAsync(
                result.GetValue(workspace),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureNotebookCreate(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        var notebook = new Argument<string>("notebook")
        {
            Description = "Notebook file name in the workspace root; .mnote is optional",
            Arity = ArgumentArity.ExactlyOne
        };
        var workspace = WorkspaceOption();
        command.Arguments.Add(notebook);
        command.Options.Add(workspace);
        SetWorkspaceCompletion(metadata, workspace);
        command.SetAction((result, cancellationToken) =>
            getOperations().CreateNotebookAsync(
                result.GetValue(workspace),
                result.GetValue(notebook)!,
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureNotebookSelect(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        var notebook = new Argument<string>("notebook")
        {
            Description = "Notebook file name in the workspace root; .mnote is optional",
            Arity = ArgumentArity.ZeroOrOne
        };
        var root = new Option<bool>("--root")
        {
            Description = "Select the workspace root",
            Arity = ArgumentArity.Zero
        };
        var workspace = WorkspaceOption();
        command.Arguments.Add(notebook);
        command.Options.Add(root);
        command.Options.Add(workspace);
        SetWorkspaceCompletion(metadata, workspace);
        command.Validators.Add(result =>
        {
            if ((result.GetValue(notebook) is null) == !result.GetValue(root))
            {
                result.AddError(
                    "Specify exactly one of <notebook> or --root.");
            }
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().SelectNotebookAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(root),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static Option<string> WorkspaceOption() =>
        new("--workspace")
        {
            Description = "Use this directory as the workspace for this invocation",
            HelpName = "directory",
            Arity = ArgumentArity.ExactlyOne
        };

    private static void SetWorkspaceCompletion(
        CliCommandMetadata metadata,
        Option<string> workspace) =>
        metadata.SetCompletion(
            workspace,
            new CliCompletionHint(CliCompletionKind.Directory));
}
