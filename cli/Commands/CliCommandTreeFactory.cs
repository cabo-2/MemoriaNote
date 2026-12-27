using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Parsing;
using System.Linq;
using MemoriaNote.Application;
using MemoriaNote.Cli.Api.V1;

namespace MemoriaNote.Cli.Commands
{
    /// <summary>Builds the production command tree used by parsing, help, and completion.</summary>
    internal static class CliCommandTreeFactory
    {
        const string NotebookArgumentDescription =
            "Notebook file name in the workspace root; .mnote is optional";
        const string NotebookOptionDescription =
            "Notebook file to use from the workspace root; .mnote is optional";
        const string WorkspaceDescription =
            "Use this directory as the workspace for this invocation";

        internal static CliCommandTree Create(
            Func<CliCommandHandlers> getHandlers,
            IEnumerable<ApiV1OperationRegistration> apiV1Operations = null)
        {
            if (getHandlers == null)
                throw new ArgumentNullException(nameof(getHandlers));

            var metadata = new CliCommandMetadata();
            var root = new RootCommand(
                "A lightweight, cross-platform CLI for workspace notebooks")
            {
                HelpName = "mn"
            };
            root.Options.Clear();
            root.Directives.Clear();

            var versionOption = new Option<bool>("--version")
            {
                Description = "Show version information.",
                Arity = ArgumentArity.Zero,
                Action = new CliVersionAction()
            };
            root.Options.Add(versionOption);
            AddHelp(root, metadata);

            var rootWorkspace = WorkspaceOption(metadata, recursive: false);
            root.Options.Add(rootWorkspace);
            root.SetAction((result, cancellationToken) =>
                getHandlers().Status.ExecuteAsync(
                    result.GetValue(rootWorkspace),
                    cancellationToken));

            root.Subcommands.Add(CreateCreateCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateUseCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateStatusCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateNotebooksCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateEditCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateNewCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreatePutCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateGetCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateConfigCommand(getHandlers, metadata));
            root.Subcommands.Add(CreateCompletionCommand(root, metadata));
            root.Subcommands.Add(CreateListCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateFindCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateTagsCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateCatCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateRenameCommand(
                getHandlers,
                rootWorkspace,
                metadata));
            root.Subcommands.Add(CreateDeleteCommand(
                getHandlers,
                rootWorkspace,
                metadata));

            var apiV1Registry = new ApiV1OperationRegistry();
            root.Subcommands.Add(ApiV1CommandTreeFactory.Create(
                metadata,
                apiV1Operations ?? Array.Empty<ApiV1OperationRegistration>(),
                apiV1Registry));

            var parserConfiguration = new ParserConfiguration
            {
                EnablePosixBundling = false,
                ResponseFileTokenReplacer = null
            };
            return new CliCommandTree(
                root,
                parserConfiguration,
                metadata,
                apiV1Registry);
        }

        static Command CreateCreateCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "create",
                "Create a live notebook without overwriting an existing file",
                metadata);
            var notebook = StringArgument(
                "notebook",
                NotebookArgumentDescription,
                ArgumentArity.ZeroOrOne);
            var workspace = AddWorkspace(command, metadata);
            command.Arguments.Add(notebook);
            metadata.SetCompletion(
                notebook,
                new CliCompletionHint(CliCompletionKind.None));
            AddValidator(command, result =>
            {
                if (result.GetValue(notebook) == null)
                    result.AddError("A notebook is required.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().CreateNotebook.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    cancellationToken));
            return command;
        }

        static Command CreateUseCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "use",
                "Select a notebook or return to the workspace root",
                metadata);
            var notebook = StringArgument(
                "notebook",
                NotebookArgumentDescription,
                ArgumentArity.ZeroOrOne);
            metadata.SetCompletion(
                notebook,
                new CliCompletionHint(
                    CliCompletionKind.Notebook,
                    CliCompletionContextRole.Notebook));
            var root = BoolOption(
                "--root",
                "Select the virtual workspace root");
            metadata.SetCompletion(
                root,
                new CliCompletionHint(
                    CliCompletionKind.None,
                    CliCompletionContextRole.RootSelection));
            command.Arguments.Add(notebook);
            command.Options.Add(root);
            var workspace = AddWorkspace(command, metadata);
            metadata.SetUsage(
                command,
                "Usage: mn use [options] (<notebook> | --root)");
            AddValidator(command, result =>
            {
                if ((result.GetValue(notebook) != null) == result.GetValue(root))
                {
                    result.AddError(
                        "Specify exactly one of <notebook> or --root.");
                }
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().UseNotebook.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(root),
                    cancellationToken));
            return command;
        }

        static Command CreateStatusCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "status",
                "Show the workspace location and selected notebook state",
                metadata);
            var workspace = AddWorkspace(command, metadata);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Status.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "notebooks",
                "Inspect and maintain notebooks",
                metadata);
            var workspace = WorkspaceOption(metadata, recursive: true);
            command.Options.Add(workspace);
            SetHelpAction(command, metadata);

            command.Subcommands.Add(CreateNotebooksListCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateNotebooksBenchmarkCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateNotebooksCheckCommand(
                getHandlers,
                metadata));
            command.Subcommands.Add(CreateNotebooksRepairCommand(
                getHandlers,
                metadata));
            command.Subcommands.Add(CreateNotebooksBackupCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateNotebooksRestoreCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateNotebooksMigrateCommand(
                getHandlers,
                metadata));
            command.Subcommands.Add(CreateNotebooksImportCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateNotebooksExportCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateNotebooksMetadataCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            return command;
        }

        static Command CreateNotebooksListCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "list",
                "List notebooks in stable file-name order",
                metadata);
            var @long = BoolOption(
                "--long",
                "Show validation and file details",
                "-l");
            command.Options.Add(@long);
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookList.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(@long),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksBenchmarkCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "benchmark",
                "Measure notebook storage and completion query latency",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Creates and removes an owned deterministic notebook in the " +
                "effective workspace. Existing notebooks and workspace " +
                "selection are not changed. Press Ctrl+C to cancel.");
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookBenchmark.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksCheckCommand(
            Func<CliCommandHandlers> getHandlers,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "check",
                "Check a schema v2 notebook without changing it",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Checks format identity, schema, triggers, SQLite integrity, " +
                "authoritative values, and derived data. The source path is " +
                "resolved from the current directory and workspace selection " +
                "is not changed.");
            metadata.SetUsage(
                command,
                "Usage: mn notebooks check [options] <source>");
            var source = StringArgument(
                "source",
                "Existing schema v2 notebook file",
                ArgumentArity.ZeroOrOne);
            command.Arguments.Add(source);
            metadata.SetCompletion(
                source,
                new CliCompletionHint(CliCompletionKind.ExistingFile));
            AddValidator(command, result =>
            {
                if (string.IsNullOrWhiteSpace(result.GetValue(source)))
                    result.AddError("Specify a notebook source file.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookCheck.ExecuteAsync(
                    result.GetValue(source),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksRepairCommand(
            Func<CliCommandHandlers> getHandlers,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "repair",
                "Rebuild a schema v2 notebook into a validated new output",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Copies safely readable authoritative data without transforming it, " +
                "rebuilds derived data, and publishes only a completely validated new " +
                "notebook. The source, existing files, and workspace selection are not " +
                "changed.");
            metadata.SetUsage(
                command,
                "Usage: mn notebooks repair <source> --output <notebook> [options]");
            var source = StringArgument(
                "source",
                "Existing schema v2 notebook file",
                ArgumentArity.ZeroOrOne);
            var output = StringOption(
                "--output",
                "notebook",
                "New repaired schema v2 notebook file");
            command.Arguments.Add(source);
            command.Options.Add(output);
            metadata.SetCompletion(
                source,
                new CliCompletionHint(CliCompletionKind.ExistingFile));
            metadata.SetCompletion(
                output,
                new CliCompletionHint(CliCompletionKind.NewFilePath));
            AddValidator(command, result =>
            {
                if (string.IsNullOrWhiteSpace(result.GetValue(source)))
                    result.AddError("Specify a notebook source file.");
                else if (string.IsNullOrWhiteSpace(result.GetValue(output)))
                    result.AddError("Specify --output <notebook>.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookRepair.ExecuteAsync(
                    result.GetValue(source),
                    result.GetValue(output),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksBackupCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "backup",
                "Create a validated archive v1/CM2 backup",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Backs up a schema v2 notebook as archive v1 content model 2. " +
                "Omit <archive> or use - to write the archive to redirected " +
                "standard output.");
            metadata.SetUsage(
                command,
                "Usage: mn notebooks backup [<archive>] [options]");
            var archive = StringArgument(
                "archive",
                "New archive file; omit or use - for standard output",
                ArgumentArity.ZeroOrOne);
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(archive);
            command.Options.Add(notebook);
            metadata.SetCompletion(
                archive,
                new CliCompletionHint(CliCompletionKind.NewFilePath, "-"));
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookBackup.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(archive),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksRestoreCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "restore",
                "Restore a validated archive v1/CM2 to schema v2",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Restores archive v1 content model 2 to a new schema v2 notebook. " +
                "Use 'mn notebooks migrate' for content model 1 archives. " +
                "Omit <archive> or use - to read the archive from redirected " +
                "standard input.");
            metadata.SetUsage(
                command,
                "Usage: mn notebooks restore [<archive>] --target <notebook> [options]");
            var archive = StringArgument(
                "archive",
                "Archive file; omit or use - for standard input",
                ArgumentArity.ZeroOrOne);
            var target = StringOption(
                "--target",
                "notebook",
                "New notebook file name in the workspace root; .mnote is optional");
            var dryRun = BoolOption(
                "--dry-run",
                "Fully validate the restore without creating a notebook");
            command.Arguments.Add(archive);
            command.Options.Add(target);
            command.Options.Add(dryRun);
            metadata.SetCompletion(
                archive,
                new CliCompletionHint(CliCompletionKind.ExistingFile, "-"));
            metadata.SetCompletion(
                target,
                new CliCompletionHint(CliCompletionKind.None));
            AddValidator(command, result =>
            {
                if (string.IsNullOrWhiteSpace(result.GetValue(target)))
                    result.AddError("Specify --target <notebook>.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookRestore.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(target),
                    result.GetValue(archive),
                    result.GetValue(dryRun),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksMigrateCommand(
            Func<CliCommandHandlers> getHandlers,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "migrate",
                "Migrate a schema v1 notebook or CM1 archive to schema v2",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Creates a new schema v2 notebook without modifying the source, " +
                "an existing destination, or workspace selection. To select the " +
                "result, keep it in the workspace root and run 'mn use <notebook>'.");
            metadata.SetUsage(
                command,
                "Usage: mn notebooks migrate <source> --output <notebook> [options]");
            var source = StringArgument(
                "source",
                "Schema v1 notebook or CM1 archive file",
                ArgumentArity.ZeroOrOne);
            var output = StringOption(
                "--output",
                "notebook",
                "New schema v2 notebook file");
            var resolution = StringOption(
                "--resolution",
                "file",
                "Optional versioned page resolution JSON file");
            var dryRun = BoolOption(
                "--dry-run",
                "Validate and transform without creating the output");
            var reportLevel = StringOption(
                "--report-level",
                "level",
                "Report detail: error, warning (default), or info");
            command.Arguments.Add(source);
            command.Options.Add(output);
            command.Options.Add(resolution);
            command.Options.Add(dryRun);
            command.Options.Add(reportLevel);
            metadata.SetCompletion(
                source,
                new CliCompletionHint(CliCompletionKind.ExistingFile));
            metadata.SetCompletion(
                output,
                new CliCompletionHint(CliCompletionKind.NewFilePath));
            metadata.SetCompletion(
                resolution,
                new CliCompletionHint(CliCompletionKind.ExistingFile));
            metadata.SetCompletion(
                reportLevel,
                new CliCompletionHint(
                    CliCompletionKind.Values,
                    "error",
                    "warning",
                    "info"));
            AddValidator(command, result =>
            {
                if (string.IsNullOrWhiteSpace(result.GetValue(source)))
                    result.AddError("Specify a migration source file.");
                else if (string.IsNullOrWhiteSpace(result.GetValue(output)))
                    result.AddError("Specify --output <notebook>.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookMigration.ExecuteAsync(
                    result.GetValue(source),
                    result.GetValue(output),
                    result.GetValue(resolution),
                    result.GetValue(dryRun),
                    result.GetValue(reportLevel),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksImportCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "import",
                "Import flat strict-UTF-8 text files into a notebook",
                metadata);
            var directory = StringArgument(
                "directory",
                "Existing directory containing flat lowercase .txt files",
                ArgumentArity.ZeroOrOne);
            var notebook = NotebookOption(metadata);
            var extensions = StringArrayOption(
                "--extension",
                "extension",
                "Select this literal file suffix; may be repeated");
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
            command.Options.Add(notebook);
            command.Options.Add(extensions);
            command.Options.Add(stripExtension);
            command.Options.Add(conflict);
            command.Options.Add(dryRun);
            metadata.SetCompletion(
                directory,
                new CliCompletionHint(CliCompletionKind.ExistingDirectory));
            metadata.SetCompletion(
                conflict,
                new CliCompletionHint(
                    CliCompletionKind.Values,
                    "fail",
                    "skip",
                    "replace"));
            AddValidator(command, result =>
            {
                var path = result.GetValue(directory);
                var policy = result.GetValue(conflict);
                if (path == null)
                    result.AddError("Specify an import directory.");
                else if (policy != null &&
                    policy != "fail" &&
                    policy != "skip" &&
                    policy != "replace")
                {
                    result.AddError(
                        "The conflict policy must be fail, skip, or replace.");
                }
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookImport.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(directory),
                    result.GetValue(extensions),
                    result.GetValue(stripExtension),
                    result.GetValue(conflict),
                    result.GetValue(dryRun),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksExportCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "export",
                "Export notebook pages as flat UTF-8 text files",
                metadata);
            var directory = StringArgument(
                "directory",
                "New destination directory for flat UTF-8 text files",
                ArgumentArity.ZeroOrOne);
            var notebook = NotebookOption(metadata);
            var appendTextExtension = BoolOption(
                "--append-txt",
                "Append .txt after every encoded complete page name");
            var conflict = StringOption(
                "--name-conflict",
                "policy",
                "Output-name policy: fail (default) or id-suffix");
            command.Arguments.Add(directory);
            command.Options.Add(notebook);
            command.Options.Add(appendTextExtension);
            command.Options.Add(conflict);
            metadata.SetCompletion(
                directory,
                new CliCompletionHint(CliCompletionKind.NewDirectoryPath));
            metadata.SetCompletion(
                conflict,
                new CliCompletionHint(
                    CliCompletionKind.Values,
                    "fail",
                    "id-suffix"));
            AddValidator(command, result =>
            {
                var path = result.GetValue(directory);
                var policy = result.GetValue(conflict);
                if (path == null)
                    result.AddError("Specify an export directory.");
                else if (policy != null &&
                    policy != "fail" &&
                    policy != "id-suffix")
                {
                    result.AddError(
                        "The name conflict policy must be fail or id-suffix.");
                }
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookExport.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(directory),
                    result.GetValue(appendTextExtension),
                    result.GetValue(conflict),
                    cancellationToken));
            return command;
        }

        static Command CreateNotebooksMetadataCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "metadata",
                "Show or update one notebook metadata field",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Specify at most one metadata update option. Use - as a text " +
                "value to read it from redirected standard input.");
            var notebook = NotebookOption(metadata);
            var title = StringOption(
                "--title",
                "value",
                "Set the notebook display title; use - for standard input");
            var description = StringOption(
                "--description",
                "value",
                "Set the notebook description; use - for standard input");
            var author = StringOption(
                "--author",
                "value",
                "Set the notebook author; use - for standard input");
            var tag = StringOption(
                "--tag",
                "value",
                "Set the notebook tag; use - for standard input");
            var readOnly = StringOption(
                "--read-only",
                "value",
                "Set logical page-write protection: true or false");
            command.Options.Add(notebook);
            command.Options.Add(title);
            command.Options.Add(description);
            command.Options.Add(author);
            command.Options.Add(tag);
            command.Options.Add(readOnly);
            metadata.SetCompletion(
                readOnly,
                new CliCompletionHint(
                    CliCompletionKind.Values,
                    "true",
                    "false"));
            AddValidator(command, result =>
            {
                var updateCount = 0;
                if (result.GetValue(title) != null) updateCount++;
                if (result.GetValue(description) != null) updateCount++;
                if (result.GetValue(author) != null) updateCount++;
                if (result.GetValue(tag) != null) updateCount++;
                if (result.GetValue(readOnly) != null) updateCount++;

                if (updateCount > 1)
                {
                    result.AddError(
                        "Specify only one metadata update option at a time.");
                }
                else if (result.GetValue(readOnly) != null &&
                    result.GetValue(readOnly) != "true" &&
                    result.GetValue(readOnly) != "false")
                {
                    result.AddError("Read-only must be true or false.");
                }
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().NotebookMetadata.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(title),
                    result.GetValue(description),
                    result.GetValue(author),
                    result.GetValue(tag),
                    result.GetValue(readOnly),
                    cancellationToken));
            return command;
        }

        static Command CreateEditCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "edit",
                "Edit one page with an external editor",
                metadata);
            var pageName = PageNameArgument(metadata);
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            var editor = StringOption(
                "--editor",
                "executable",
                "Use this editor for this invocation");
            metadata.SetCompletion(
                editor,
                new CliCompletionHint(CliCompletionKind.Executable));
            var editorArguments = StringArrayOption(
                "--editor-arg",
                "argument",
                "Pass an argument to --editor; may be repeated");
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            command.Arguments.Add(pageName);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            command.Options.Add(editor);
            command.Options.Add(editorArguments);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            var workspace = AddWorkspace(command, metadata);
            metadata.SetUsage(
                command,
                "Usage: mn edit [options] (<page-name> | --id <uuid-or-prefix>)");
            AddPageTargetValidator(command, pageName, pageId);
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Edit.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(pageId),
                    result.GetValue(editor),
                    result.GetValue(editorArguments),
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    cancellationToken));
            return command;
        }

        static Command CreateNewCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "new",
                "Create one page with an external editor",
                metadata);
            var name = StringArgument(
                "page-name",
                "New page name",
                ArgumentArity.ZeroOrOne);
            var notebook = NotebookOption(metadata);
            var editor = StringOption(
                "--editor",
                "executable",
                "Use this editor for this invocation");
            metadata.SetCompletion(
                editor,
                new CliCompletionHint(CliCompletionKind.Executable));
            var editorArguments = StringArrayOption(
                "--editor-arg",
                "argument",
                "Pass an argument to --editor; may be repeated");
            var tags = TagLabelOption(metadata);
            command.Arguments.Add(name);
            command.Options.Add(notebook);
            command.Options.Add(editor);
            command.Options.Add(editorArguments);
            command.Options.Add(tags);
            var workspace = AddWorkspace(command, metadata);
            AddValidator(command, result =>
            {
                if (result.GetValue(name) == null)
                    result.AddError("A page name is required.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().CreatePage.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(name),
                    result.GetValue(editor),
                    result.GetValue(editorArguments),
                    result.GetValue(tags),
                    cancellationToken));
            return command;
        }

        static Command CreatePutCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "put",
                "Create one page from a strict-UTF-8 text file",
                metadata);
            metadata.SetUsage(command, "Usage: mn put <file> [options]");
            var file = StringArgument(
                "file",
                "Existing regular strict-UTF-8 text file",
                ArgumentArity.ZeroOrOne);
            var name = StringOption(
                "--name",
                "page-name",
                "Use this exact page name instead of the input leaf name");
            var tags = TagLabelOption(metadata);
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(file);
            command.Options.Add(name);
            command.Options.Add(tags);
            command.Options.Add(notebook);
            metadata.SetCompletion(
                file,
                new CliCompletionHint(CliCompletionKind.ExistingFile));
            var workspace = AddWorkspace(command, metadata);
            AddValidator(command, result =>
            {
                if (result.GetValue(file) == null)
                    result.AddError("An input file is required.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().Put.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(file),
                    result.GetValue(name),
                    result.GetValue(tags),
                    cancellationToken));
            return command;
        }

        static Command CreateGetCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "get",
                "Publish one page body as a new UTF-8 text file",
                metadata);
            metadata.SetUsage(
                command,
                "Usage: mn get [--tag <tag-pattern>]... [--untagged] " +
                "<page-name> <file> [options]");
            var pageName = StringArgument(
                "page-name",
                "Exact page name",
                ArgumentArity.ZeroOrOne);
            var file = StringArgument(
                "file",
                "New output file",
                ArgumentArity.ZeroOrOne);
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(pageName);
            command.Arguments.Add(file);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            command.Options.Add(notebook);
            metadata.SetCompletion(
                pageName,
                new CliCompletionHint(
                    CliCompletionKind.PageName,
                    CliCompletionContextRole.PageName));
            metadata.SetCompletion(
                file,
                new CliCompletionHint(CliCompletionKind.NewFilePathFromPageName));
            var workspace = AddWorkspace(command, metadata);
            AddValidator(command, result =>
            {
                if (result.GetValue(pageName) == null)
                    result.AddError("A page name is required.");
                if (result.GetValue(file) == null)
                    result.AddError("An output file is required.");
            });
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Get.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(file),
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    cancellationToken));
            return command;
        }

        static Command CreateConfigCommand(
            Func<CliCommandHandlers> getHandlers,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "config",
                "Inspect and configure user settings",
                metadata);
            SetHelpAction(command, metadata);

            var path = Command(
                "path",
                "Show the user configuration path",
                metadata);
            path.SetAction((_, cancellationToken) =>
                getHandlers().UserConfigPath.ExecuteAsync(cancellationToken));

            var show = Command(
                "show",
                "Show the user configuration",
                metadata);
            show.SetAction((_, cancellationToken) =>
                getHandlers().UserConfigShow.ExecuteAsync(cancellationToken));

            var validate = Command(
                "validate",
                "Validate the user configuration",
                metadata);
            validate.SetAction((_, cancellationToken) =>
                getHandlers().UserConfigValidate.ExecuteAsync(cancellationToken));

            var editor = Command(
                "editor",
                "Inspect and configure the external editor",
                metadata);
            SetHelpAction(editor, metadata);

            var setup = Command(
                "setup",
                "Configure the external editor interactively",
                metadata);
            setup.SetAction((_, cancellationToken) =>
                getHandlers().UserConfigEditorSetup.ExecuteAsync(cancellationToken));

            var editorShow = Command(
                "show",
                "Show the external editor configuration",
                metadata);
            editorShow.SetAction((_, cancellationToken) =>
                getHandlers().UserConfigEditorShow.ExecuteAsync(cancellationToken));

            var unset = Command(
                "unset",
                "Leave the external editor unconfigured",
                metadata);
            unset.SetAction((_, cancellationToken) =>
                getHandlers().UserConfigEditorUnset.ExecuteAsync(cancellationToken));

            editor.Subcommands.Add(setup);
            editor.Subcommands.Add(editorShow);
            editor.Subcommands.Add(unset);
            command.Subcommands.Add(path);
            command.Subcommands.Add(show);
            command.Subcommands.Add(validate);
            command.Subcommands.Add(editor);
            return command;
        }

        static Command CreateCompletionCommand(
            RootCommand root,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "completion",
                "Generate shell completion scripts",
                metadata);
            SetHelpAction(command, metadata);
            var zsh = Command(
                "zsh",
                "Generate a zsh completion script",
                metadata);
            var queryDeadline = NullableIntOption(
                "--query-deadline-ms",
                "milliseconds",
                "Set the read-only candidate query deadline; does not include " +
                "process startup or zsh presentation (1-5000)");
            zsh.Options.Add(queryDeadline);
            AddValidator(zsh, result =>
            {
                var value = result.GetValue(queryDeadline);
                if (value is <= 0 or >
                    CompletionCandidateCommandFactory.MaximumQueryDeadlineMilliseconds)
                {
                    result.AddError(
                        "The completion query deadline must be between 1 and " +
                        $"{CompletionCandidateCommandFactory.MaximumQueryDeadlineMilliseconds} " +
                        "milliseconds.");
                }
            });
            zsh.SetAction(result =>
            {
                try
                {
                    result.InvocationConfiguration.Output.Write(
                        ZshCompletionGenerator.Generate(
                            root,
                            metadata,
                            result.GetValue(queryDeadline)));
                    return (int)CliExitCode.Success;
                }
                catch (Exception)
                {
                    result.InvocationConfiguration.Error.WriteLine(
                        "Fatal: The zsh completion script could not be generated.");
                    return (int)CliExitCode.Unexpected;
                }
            });
            command.Subcommands.Add(zsh);

            var powershell = Command(
                "powershell",
                "Generate a PowerShell completion script",
                metadata);
            var powershellQueryDeadline = NullableIntOption(
                "--query-deadline-ms",
                "milliseconds",
                "Set the read-only candidate query deadline; does not include " +
                "process startup or PowerShell presentation (1-5000)");
            powershell.Options.Add(powershellQueryDeadline);
            AddValidator(powershell, result =>
            {
                var value = result.GetValue(powershellQueryDeadline);
                if (value is <= 0 or >
                    CompletionCandidateCommandFactory.MaximumQueryDeadlineMilliseconds)
                {
                    result.AddError(
                        "The completion query deadline must be between 1 and " +
                        $"{CompletionCandidateCommandFactory.MaximumQueryDeadlineMilliseconds} " +
                        "milliseconds.");
                }
            });
            powershell.SetAction(result =>
            {
                try
                {
                    result.InvocationConfiguration.Output.Write(
                        PowerShellCompletionGenerator.Generate(
                            root,
                            metadata,
                            result.GetValue(powershellQueryDeadline)));
                    return (int)CliExitCode.Success;
                }
                catch (Exception)
                {
                    result.InvocationConfiguration.Error.WriteLine(
                        "Fatal: The PowerShell completion script could not be generated.");
                    return (int)CliExitCode.Unexpected;
                }
            });
            command.Subcommands.Add(powershell);
            command.Subcommands.Add(
                CompletionCandidateCommandFactory.Create(root, metadata));
            return command;
        }

        static Command CreateListCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "ls",
                "List pages or match page names with a MemoriaNote glob",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Patterns match the complete page name case-sensitively without " +
                "Unicode normalization. Use *, ?, character classes such as " +
                "[A-Z], negated classes [!0-9] or [^0-9], and backslash to " +
                "escape a metacharacter. Quote patterns to prevent shell " +
                "expansion, for example: mn ls 'project-*'.");
            metadata.SetUsage(
                command,
                "Usage: mn ls [options] [<page-name-pattern>]");
            var pattern = StringArgument(
                "page-name-pattern",
                "Optional MemoriaNote glob matched against the complete page name",
                ArgumentArity.ZeroOrOne);
            metadata.SetCompletion(
                pattern,
                new CliCompletionHint(
                    CliCompletionKind.PageNamePattern,
                    CliCompletionContextRole.PageNamePattern));
            var notebook = NotebookOption(metadata);
            var sort = StringOption(
                "--sort",
                "mode",
                "Sort by name, updated, or created; default is name");
            metadata.SetCompletion(
                sort,
                new CliCompletionHint(
                    CliCompletionKind.Values,
                    "name",
                    "updated",
                    "created"));
            var reverse = BoolOption(
                "--reverse",
                "Reverse every key of the selected sort order",
                "-r");
            var limit = NullableIntOption(
                "--limit",
                "count",
                "Return at most this many pages; must be positive");
            var @long = BoolOption(
                "--long",
                "Show all page metadata columns",
                "-l");
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            var showTags = BoolOption(
                "--show-tags",
                "Append the canonical authoritative page tag set");
            command.Arguments.Add(pattern);
            command.Options.Add(notebook);
            command.Options.Add(sort);
            command.Options.Add(reverse);
            command.Options.Add(limit);
            command.Options.Add(@long);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            command.Options.Add(showTags);
            var workspace = AddWorkspace(command, metadata);
            AddValidator(command, result =>
            {
                if (result.GetValue(limit) <= 0)
                    result.AddError("Limit must be greater than zero.");
                else if (!PageListCommandParser.TryParseSort(
                    result.GetValue(sort),
                    out _))
                {
                    result.AddError("Sort must be name, updated, or created.");
                }
            });
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
                getHandlers().List.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pattern),
                    result.GetValue(sort),
                    result.GetValue(reverse),
                    result.GetValue(limit),
                    result.GetValue(@long),
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    result.GetValue(showTags),
                    cancellationToken));
            return command;
        }

        static Command CreateFindCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "find",
                "Find pages whose bodies contain every literal keyword",
                metadata);
            metadata.SetExtendedHelp(
                command,
                "Keywords are split on Unicode whitespace and combined with literal " +
                "AND. Operator-looking text such as AND, OR, *, and quotes is searched " +
                "literally; shell quoting does not create a phrase. Searches are " +
                "case-insensitive by default using ordinal comparison; use " +
                "--case-sensitive for ordinal case-sensitive matching. One- and " +
                "two-scalar keywords are accepted. Unicode normalization, diacritic " +
                "removal, full-width or half-width conversion, kana conversion, and " +
                "word boundaries are not applied. Matches in snippets are marked with " +
                "[[ and ]]. Each result includes a complete Page ID that can be passed " +
                "to commands such as 'mn cat --id <page-id>' or " +
                "'mn edit --id <page-id>'.");
            metadata.SetUsage(command, "Usage: mn find <keyword>... [options]");
            var keywords = new Argument<string[]>("keyword")
            {
                Description = "One or more literal body-search keywords",
                Arity = ArgumentArity.ZeroOrMore
            };
            var notebook = NotebookOption(metadata);
            var sort = StringOption(
                "--sort",
                "mode",
                "Sort by name or updated; default is name");
            metadata.SetCompletion(
                sort,
                new CliCompletionHint(
                    CliCompletionKind.Values,
                    "name",
                    "updated"));
            var limit = NullableIntOption(
                "--limit",
                "count",
                "Return at most this many results; default 20, maximum 1000");
            var caseSensitive = BoolOption(
                "--case-sensitive",
                "Use ordinal case-sensitive literal matching");
            var noSnippet = BoolOption(
                "--no-snippet",
                "Omit the matched body snippet from each result");
            var name = StringOption(
                "--name",
                "page-name-pattern",
                "Match the complete page name with a MemoriaNote glob");
            metadata.SetCompletion(
                name,
                new CliCompletionHint(
                    CliCompletionKind.PageNamePattern,
                    CliCompletionContextRole.PageNamePattern));
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            command.Arguments.Add(keywords);
            command.Options.Add(notebook);
            command.Options.Add(sort);
            command.Options.Add(limit);
            command.Options.Add(caseSensitive);
            command.Options.Add(noSnippet);
            command.Options.Add(name);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            var workspace = AddWorkspace(command, metadata);
            AddValidator(command, result =>
            {
                var values = result.GetValue(keywords);
                var count = result.GetValue(limit);
                if (values == null || values.Length == 0)
                {
                    result.AddError(
                        "At least one keyword is required. Use 'mn ls' to list pages " +
                        "or match page names.");
                }
                else if (count is <= 0 or > NotebookBodySearchRequest.MaximumLimit)
                {
                    result.AddError(
                        $"Limit must be between 1 and " +
                        $"{NotebookBodySearchRequest.MaximumLimit}.");
                }
                else if (!BodySearchCommandParser.TryParseSort(
                    result.GetValue(sort),
                    out _))
                {
                    result.AddError("Sort must be name or updated.");
                }
            });
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Find.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(keywords),
                    result.GetValue(sort),
                    result.GetValue(limit),
                    result.GetValue(caseSensitive),
                    result.GetValue(noSnippet),
                    result.GetValue(name),
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    cancellationToken));
            return command;
        }

        static Command CreateTagsCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "tags",
                "List and update page tags",
                metadata);
            var workspace = WorkspaceOption(metadata, recursive: true);
            command.Options.Add(workspace);
            SetHelpAction(command, metadata);
            command.Subcommands.Add(CreateTagsListCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateTagsShowCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateTagsMutationCommand(
                "add",
                "Add literal tags to one page",
                NotebookPageTagMutationKind.Add,
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateTagsMutationCommand(
                "remove",
                "Remove literal tags from one page",
                NotebookPageTagMutationKind.Remove,
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateTagsMutationCommand(
                "replace",
                "Replace all tags of one page",
                NotebookPageTagMutationKind.Replace,
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            command.Subcommands.Add(CreateTagsClearCommand(
                getHandlers,
                rootWorkspace,
                workspace,
                metadata));
            return command;
        }

        static Command CreateTagsListCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "list",
                "List distinct tags currently used by pages",
                metadata);
            var pattern = StringArgument(
                "tag-pattern",
                "Optional MemoriaNote glob matched against complete tag labels",
                ArgumentArity.ZeroOrOne);
            var @long = BoolOption(
                "--long",
                "Show the distinct page usage count for each tag",
                "-l");
            var limit = NullableIntOption(
                "--limit",
                "positive-count",
                "Limit the number of tags after filtering and sorting");
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(pattern);
            command.Options.Add(@long);
            command.Options.Add(limit);
            command.Options.Add(notebook);
            metadata.SetCompletion(
                pattern,
                new CliCompletionHint(
                    CliCompletionKind.TagPattern,
                    CliCompletionContextRole.TagPattern));
            metadata.SetUsage(
                command,
                "Usage: mn tags list [options] [<tag-pattern>]");
            AddValidator(command, result =>
            {
                var patternValue = result.GetValue(pattern);
                if (patternValue != null)
                {
                    var validated = NotebookPageTagValidator.ValidatePattern(patternValue);
                    if (!validated.IsSuccess)
                        result.AddError(validated.Failure.Message);
                }
                if (result.GetValue(limit) <= 0)
                    result.AddError("Tag limit must be greater than zero.");
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().Tags.ListAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pattern),
                    result.GetValue(@long),
                    result.GetValue(limit),
                    cancellationToken));
            return command;
        }

        static Command CreateTagsShowCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "show",
                "Show the canonical tags of one page",
                metadata);
            var pageName = PageNameArgument(metadata);
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(pageName);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            metadata.SetUsage(
                command,
                "Usage: mn tags show [options] " +
                "(<page-name> | --id <uuid-or-prefix>)");
            AddPageTargetValidator(command, pageName, pageId);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Tags.ShowAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(pageId),
                    cancellationToken));
            return command;
        }

        static Command CreateTagsMutationCommand(
            string name,
            string description,
            NotebookPageTagMutationKind kind,
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(name, description, metadata);
            var pageName = PageNameArgument(metadata);
            var tags = StringArrayOption(
                "--tag",
                "label",
                "Use a literal tag label; may be repeated");
            metadata.SetCompletion(
                tags,
                new CliCompletionHint(
                    CliCompletionKind.TagLabel,
                    CliCompletionContextRole.TagLabel));
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(pageName);
            command.Options.Add(tags);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            metadata.SetUsage(
                command,
                $"Usage: mn tags {name} [options] --tag <label>... " +
                "(<page-name> | --id <uuid-or-prefix>)");
            AddPageTargetValidator(command, pageName, pageId);
            AddValidator(command, result =>
            {
                var values = result.GetValue(tags);
                if (values == null || values.Length == 0)
                {
                    result.AddError("Specify at least one --tag <label> option.");
                    return;
                }
                if (!PageTagCommandParser.TryValidateLabels(
                    values,
                    out _,
                    out var failure))
                {
                    result.AddError(failure.Message);
                }
            });
            command.SetAction((result, cancellationToken) =>
                getHandlers().Tags.MutateAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(pageId),
                    kind,
                    result.GetValue(tags),
                    cancellationToken));
            return command;
        }

        static Command CreateTagsClearCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            Option<string> workspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "clear",
                "Remove all tags from one page",
                metadata);
            var pageName = PageNameArgument(metadata);
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            command.Arguments.Add(pageName);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            metadata.SetUsage(
                command,
                "Usage: mn tags clear [options] " +
                "(<page-name> | --id <uuid-or-prefix>)");
            AddPageTargetValidator(command, pageName, pageId);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Tags.ClearAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(pageId),
                    cancellationToken));
            return command;
        }

        static Command CreateCatCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "cat",
                "Write one page body to standard output",
                metadata);
            var pageName = PageNameArgument(metadata);
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            command.Arguments.Add(pageName);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            var workspace = AddWorkspace(command, metadata);
            metadata.SetUsage(
                command,
                "Usage: mn cat [options] (<page-name> | --id <uuid-or-prefix>)");
            AddPageTargetValidator(command, pageName, pageId);
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
                getHandlers().Cat.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(pageId),
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    cancellationToken));
            return command;
        }

        static Command CreateRenameCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "rename",
                "Rename one page without changing its Page ID",
                metadata);
            var pageName = StringArgument(
                "page-name",
                "Exact current page name; with --id, the replacement name",
                ArgumentArity.ZeroOrOne);
            var newName = StringArgument(
                "new-name",
                "Replacement page name; omit when using --id",
                ArgumentArity.ZeroOrOne);
            metadata.SetCompletion(
                pageName,
                new CliCompletionHint(
                    CliCompletionKind.PageName,
                    CliCompletionContextRole.RenamePageName));
            metadata.SetCompletion(
                newName,
                new CliCompletionHint(
                    CliCompletionKind.None,
                    CliCompletionContextRole.RenameReplacementName));
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            command.Arguments.Add(pageName);
            command.Arguments.Add(newName);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            var workspace = AddWorkspace(command, metadata);
            metadata.SetUsage(
                command,
                "Usage: mn rename [options] <page-name> <new-name>" +
                "\n       mn rename [options] --id <uuid-or-prefix> <new-name>");
            AddValidator(command, result =>
            {
                var id = result.GetValue(pageId);
                var currentName = result.GetValue(pageName);
                var replacement = result.GetValue(newName);
                if (id == null && currentName != null && replacement != null)
                    return;
                if (id != null && currentName != null && replacement == null)
                    return;
                result.AddError(
                    "Specify either <page-name> <new-name> or " +
                    "--id <uuid-or-prefix> <new-name>.");
            });
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
            {
                var id = result.GetValue(pageId);
                var currentName = result.GetValue(pageName);
                var replacement = result.GetValue(newName);
                var selectingById = id != null;
                return getHandlers().RenamePage.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    selectingById && replacement == null ? null : currentName,
                    id,
                    selectingById && replacement == null ? currentName : replacement,
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    cancellationToken);
            });
            return command;
        }

        static Command CreateDeleteCommand(
            Func<CliCommandHandlers> getHandlers,
            Option<string> rootWorkspace,
            CliCommandMetadata metadata)
        {
            var command = Command(
                "delete",
                "Delete one page after confirmation",
                metadata);
            var pageName = PageNameArgument(metadata);
            var pageId = PageIdOption(metadata);
            var notebook = NotebookOption(metadata);
            var force = BoolOption(
                "--force",
                "Delete without an interactive confirmation");
            var dryRun = BoolOption(
                "--dry-run",
                "Validate and show the target without deleting");
            var tags = TagPatternOption(metadata);
            var untagged = UntaggedOption(metadata);
            command.Arguments.Add(pageName);
            command.Options.Add(pageId);
            command.Options.Add(notebook);
            command.Options.Add(force);
            command.Options.Add(dryRun);
            command.Options.Add(tags);
            command.Options.Add(untagged);
            var workspace = AddWorkspace(command, metadata);
            metadata.SetUsage(
                command,
                "Usage: mn delete [options] (<page-name> | --id <uuid-or-prefix>)");
            AddPageTargetValidator(command, pageName, pageId);
            AddTagFilterValidator(command, tags, untagged);
            command.SetAction((result, cancellationToken) =>
                getHandlers().DeletePage.ExecuteAsync(
                    Workspace(result, workspace, rootWorkspace),
                    result.GetValue(notebook),
                    result.GetValue(pageName),
                    result.GetValue(pageId),
                    result.GetValue(force),
                    result.GetValue(dryRun),
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    cancellationToken));
            return command;
        }

        static Command Command(
            string name,
            string description,
            CliCommandMetadata metadata)
        {
            var command = new Command(name, description);
            AddHelp(command, metadata);
            return command;
        }

        static void AddHelp(Command command, CliCommandMetadata metadata)
        {
            var help = new HelpOption("--help")
            {
                Description = "Show help information.",
                Recursive = false,
                Action = new CliHelpAction(metadata)
            };
            command.Options.Add(help);
        }

        static void SetHelpAction(
            Command command,
            CliCommandMetadata metadata)
        {
            command.SetAction(result =>
            {
                CliHelpTextGenerator.Generate(
                    command,
                    metadata,
                    result.InvocationConfiguration.Output);
                return (int)CliExitCode.Success;
            });
        }

        static Option<string> AddWorkspace(
            Command command,
            CliCommandMetadata metadata)
        {
            var workspace = WorkspaceOption(metadata, recursive: false);
            command.Options.Add(workspace);
            return workspace;
        }

        static Option<string> WorkspaceOption(
            CliCommandMetadata metadata,
            bool recursive)
        {
            var option = StringOption(
                "--workspace",
                "directory",
                WorkspaceDescription);
            option.Recursive = recursive;
            metadata.SetCompletion(
                option,
                new CliCompletionHint(
                    CliCompletionKind.ExistingDirectory,
                    CliCompletionContextRole.Workspace));
            return option;
        }

        static string Workspace(
            ParseResult result,
            Option<string> workspace,
            Option<string> rootWorkspace)
        {
            return result.GetValue(workspace) ?? result.GetValue(rootWorkspace);
        }

        static Option<string> NotebookOption(CliCommandMetadata metadata)
        {
            var option = StringOption(
                "--notebook",
                "notebook",
                NotebookOptionDescription);
            metadata.SetCompletion(
                option,
                new CliCompletionHint(
                    CliCompletionKind.Notebook,
                    CliCompletionContextRole.Notebook));
            return option;
        }

        static Argument<string> PageNameArgument(CliCommandMetadata metadata)
        {
            var argument = StringArgument(
                "page-name",
                "Exact page name; omit when using --id",
                ArgumentArity.ZeroOrOne);
            metadata.SetCompletion(
                argument,
                new CliCompletionHint(
                    CliCompletionKind.PageName,
                    CliCompletionContextRole.PageName));
            return argument;
        }

        static Option<string> PageIdOption(CliCommandMetadata metadata)
        {
            var option = StringOption(
                "--id",
                "uuid-or-prefix",
                "Select by a complete Page ID or a hexadecimal prefix");
            metadata.SetCompletion(
                option,
                new CliCompletionHint(
                    CliCompletionKind.PageId,
                    CliCompletionContextRole.PageId));
            return option;
        }

        static Option<string[]> TagPatternOption(CliCommandMetadata metadata)
        {
            var option = StringArrayOption(
                "--tag",
                "tag-pattern",
                "Require a tag-label MemoriaNote glob match; quote shell " +
                "metacharacters; may be repeated");
            metadata.SetCompletion(
                option,
                new CliCompletionHint(
                    CliCompletionKind.TagPattern,
                    CliCompletionContextRole.TagPattern));
            return option;
        }

        static Option<string[]> TagLabelOption(CliCommandMetadata metadata)
        {
            var option = StringArrayOption(
                "--tag",
                "label",
                "Set a literal initial tag label; may be repeated");
            metadata.SetCompletion(
                option,
                new CliCompletionHint(
                    CliCompletionKind.TagLabel,
                    CliCompletionContextRole.TagLabel));
            return option;
        }

        static Option<bool> UntaggedOption(CliCommandMetadata metadata)
        {
            var option = BoolOption(
                "--untagged",
                "Match only pages without tags");
            metadata.SetCompletion(
                option,
                new CliCompletionHint(
                    CliCompletionKind.None,
                    CliCompletionContextRole.Untagged));
            return option;
        }

        static void AddValidator(
            Command command,
            Action<CommandResult> validator)
        {
            command.Validators.Add(result =>
            {
                if (HasParseErrors(result))
                    return;

                validator(result);
            });
        }

        static bool HasParseErrors(CommandResult result)
        {
            for (SymbolResult current = result;
                current != null;
                current = current.Parent)
            {
                if (current.Errors.Any())
                    return true;

                if (current is CommandResult commandResult &&
                    commandResult.Children.Any(HasParseErrors))
                {
                    return true;
                }
            }

            return false;
        }

        static bool HasParseErrors(SymbolResult result)
        {
            if (result.Errors.Any())
                return true;

            if (result is not OptionResult optionResult ||
                optionResult.IdentifierTokenCount == 0)
            {
                return false;
            }

            if (optionResult.Tokens.Count() <
                optionResult.Option.Arity.MinimumNumberOfValues)
            {
                return true;
            }

            return optionResult.Option.ValueType == typeof(int?) &&
                optionResult.Tokens.Any(token =>
                    !int.TryParse(token.Value, out _));
        }

        static void AddTagFilterValidator(
            Command command,
            Option<string[]> tags,
            Option<bool> untagged)
        {
            AddValidator(command, result =>
            {
                if (!PageTagCommandParser.TryCreateFilter(
                    result.GetValue(tags),
                    result.GetValue(untagged),
                    out _,
                    out var failure))
                {
                    result.AddError(failure.Message);
                }
            });
        }

        static void AddPageTargetValidator(
            Command command,
            Argument<string> pageName,
            Option<string> pageId)
        {
            AddValidator(command, result =>
            {
                if ((result.GetValue(pageName) == null) ==
                    (result.GetValue(pageId) == null))
                {
                    result.AddError(
                        "Specify exactly one of <page-name> or " +
                        "--id <uuid-or-prefix>.");
                }
            });
        }

        static Argument<string> StringArgument(
            string name,
            string description,
            ArgumentArity arity)
        {
            return new Argument<string>(name)
            {
                Description = description,
                Arity = arity
            };
        }

        static Option<string> StringOption(
            string name,
            string helpName,
            string description,
            params string[] aliases)
        {
            return new Option<string>(name, aliases)
            {
                Description = description,
                HelpName = helpName,
                Arity = ArgumentArity.ExactlyOne
            };
        }

        static Option<string[]> StringArrayOption(
            string name,
            string helpName,
            string description)
        {
            return new Option<string[]>(name)
            {
                Description = description,
                HelpName = helpName,
                Arity = ArgumentArity.OneOrMore,
                AllowMultipleArgumentsPerToken = false,
                CustomParser = result => result.Tokens
                    .Select(token => token.Value)
                    .ToArray()
            };
        }

        static Option<int?> NullableIntOption(
            string name,
            string helpName,
            string description)
        {
            return new Option<int?>(name)
            {
                Description = description,
                HelpName = helpName,
                Arity = ArgumentArity.ExactlyOne
            };
        }

        static Option<bool> BoolOption(
            string name,
            string description,
            params string[] aliases)
        {
            return new Option<bool>(name, aliases)
            {
                Description = description,
                Arity = ArgumentArity.Zero
            };
        }
    }
}
