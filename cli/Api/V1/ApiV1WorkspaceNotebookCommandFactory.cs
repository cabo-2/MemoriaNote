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

    private static Option<string> WorkspaceOption() =>
        new("--workspace")
        {
            Description = "Use this directory as the workspace for this invocation",
            HelpName = "directory",
            Arity = ArgumentArity.ExactlyOne
        };
}
