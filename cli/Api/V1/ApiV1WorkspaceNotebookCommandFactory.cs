#nullable enable

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Linq;
using MemoriaNote.Cli.Commands;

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
                    getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksMetadataGet,
                "Read managed and extension notebook metadata",
                (command, metadata) => ConfigureMetadataGet(
                    command,
                    metadata,
                    getOperations)),
            new ApiV1OperationRegistration(
                ApiV1OperationCatalog.NotebooksMetadataUpdate,
                "Atomically update one notebook metadata field",
                (command, metadata) => ConfigureMetadataUpdate(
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
            new CliCompletionHint(CliCompletionKind.ExistingDirectory));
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
            new CliCompletionHint(CliCompletionKind.ExistingDirectory));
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

    private static void ConfigureMetadataGet(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        command.Options.Add(workspace);
        command.Options.Add(notebook);
        SetWorkspaceCompletion(metadata, workspace);
        command.SetAction((result, cancellationToken) =>
            getOperations().GetNotebookMetadataAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.InvocationConfiguration.Output,
                cancellationToken));
    }

    private static void ConfigureMetadataUpdate(
        Command command,
        CliCommandMetadata metadata,
        Func<ApiV1WorkspaceNotebookOperations> getOperations)
    {
        var workspace = WorkspaceOption();
        var notebook = NotebookOption();
        var title = MetadataOption("--title", "title", "Set the notebook title");
        var description = MetadataOption(
            "--description",
            "description",
            "Set the notebook description");
        var author = MetadataOption("--author", "author", "Set the notebook author");
        var tag = MetadataOption("--tag", "tag", "Set the notebook metadata tag");
        var readOnly = MetadataOption(
            "--read-only",
            "true|false",
            "Set whether the notebook is read-only");
        command.Options.Add(workspace);
        command.Options.Add(notebook);
        command.Options.Add(title);
        command.Options.Add(description);
        command.Options.Add(author);
        command.Options.Add(tag);
        command.Options.Add(readOnly);
        SetWorkspaceCompletion(metadata, workspace);
        metadata.SetCompletion(
            readOnly,
            new CliCompletionHint(CliCompletionKind.Values, "true", "false"));
        command.Validators.Add(result =>
        {
            var specifiedCount = new[]
            {
                result.GetValue(title),
                result.GetValue(description),
                result.GetValue(author),
                result.GetValue(tag),
                result.GetValue(readOnly)
            }.Count(value => value is not null);
            if (specifiedCount != 1)
                result.AddError("Specify exactly one metadata update option.");
        });
        command.SetAction((result, cancellationToken) =>
            getOperations().UpdateNotebookMetadataAsync(
                result.GetValue(workspace),
                result.GetValue(notebook),
                result.GetValue(title),
                result.GetValue(description),
                result.GetValue(author),
                result.GetValue(tag),
                result.GetValue(readOnly),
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

    private static Option<string> NotebookOption() =>
        new("--notebook")
        {
            Description = "Use this workspace-root notebook; .mnote is optional",
            HelpName = "notebook",
            Arity = ArgumentArity.ExactlyOne
        };

    private static Option<string> MetadataOption(
        string name,
        string helpName,
        string description) =>
        new(name)
        {
            Description = description,
            HelpName = helpName,
            Arity = ArgumentArity.ExactlyOne
        };

    private static void SetWorkspaceCompletion(
        CliCommandMetadata metadata,
        Option<string> workspace) =>
        metadata.SetCompletion(
            workspace,
            new CliCompletionHint(CliCompletionKind.ExistingDirectory));
}
