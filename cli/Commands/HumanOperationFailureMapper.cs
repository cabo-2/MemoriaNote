#nullable enable

using System;
using System.IO;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli
{
    internal static class HumanOperationFailureMapper
    {
        internal static CliCommandResult ToNotebookTargetResult(
            InvocationFailure failure)
        {
            if (failure is null)
                throw new ArgumentNullException(nameof(failure));

            var notebookName = failure.Target?.Notebook?.Value;
            return failure.Code switch
            {
                InvocationFailureCodes.WorkspacePathInvalid or
                InvocationFailureCodes.WorkspacePathNotDirectory or
                InvocationFailureCodes.WorkspaceDirectoryMissing =>
                    ToWorkspaceTargetResult(failure),
                InvocationFailureCodes.WorkspaceConfigurationUnsupported =>
                    CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "The workspace configuration uses an unsupported format " +
                        "version. Run 'mn status' for details."),
                InvocationFailureCodes.WorkspaceConfigurationInvalid =>
                    CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "The workspace configuration is invalid. " +
                        "Run 'mn status' for details."),
                InvocationFailureCodes.NotebookNameInvalid =>
                    CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        CliMessage.AsSentence(failure.Detail!)),
                InvocationFailureCodes.NotebookSelectionMissing =>
                    CliCommandResult.Failure(
                        CliErrorKind.Conflict,
                        $"No notebook is selected in workspace " +
                        $"'{failure.Target!.WorkspacePath}'. Select one with " +
                        "'mn use <notebook>' or specify '--notebook <notebook>' " +
                        "for this invocation."),
                "notebook.missing" => CliCommandResult.Failure(
                    CliErrorKind.NotFound,
                    failure.Target?.NotebookSource ==
                        InvocationNotebookSource.SavedSelection
                        ? "The selected notebook file does not exist: " +
                            $"{CliMessage.Quote(notebookName)}."
                        : "The notebook file does not exist: " +
                            $"{CliMessage.Quote(notebookName)}."),
                "format.legacy" => CliCommandResult.Failure(
                    CliErrorKind.Validation,
                    $"Notebook {CliMessage.Quote(notebookName)} uses schema v1. " +
                    "Run 'mn notebooks migrate' to create a schema v2 notebook."),
                _ => ToNotebookCategoryResult(failure, notebookName)
            };
        }

        internal static CliCommandResult ToWorkspaceTargetResult(
            InvocationFailure failure)
        {
            if (failure is null)
                throw new ArgumentNullException(nameof(failure));

            return failure.Code switch
            {
                InvocationFailureCodes.WorkspacePathInvalid =>
                    CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "The workspace path is invalid."),
                InvocationFailureCodes.WorkspacePathNotDirectory =>
                    CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "The workspace path is not a directory: " +
                        $"{CliMessage.Quote(failure.Detail)}."),
                InvocationFailureCodes.WorkspaceDirectoryMissing =>
                    CliCommandResult.Failure(
                        CliErrorKind.NotFound,
                        "The workspace directory does not exist: " +
                        $"{CliMessage.Quote(failure.Detail)}."),
                _ => ToCliResult(failure)
            };
        }

        internal static Exception ToNotebookTargetException(
            InvocationFailure failure)
        {
            if (failure is null)
                throw new ArgumentNullException(nameof(failure));

            var notebookName = failure.Target?.Notebook?.Value;
            return failure.Code switch
            {
                InvocationFailureCodes.WorkspacePathInvalid =>
                    new CliValidationException("The workspace path is invalid."),
                InvocationFailureCodes.WorkspacePathNotDirectory =>
                    new CliValidationException(
                        "The workspace path is not a directory: " +
                        $"{CliMessage.Quote(failure.Detail)}."),
                InvocationFailureCodes.WorkspaceDirectoryMissing =>
                    new DirectoryNotFoundException(
                        "The workspace directory does not exist: " +
                        $"{CliMessage.Quote(failure.Detail)}."),
                InvocationFailureCodes.WorkspaceConfigurationUnsupported =>
                    new NotebookTargetValidationException(
                        "The workspace configuration uses an unsupported format version. " +
                        "Run 'mn status' for details."),
                InvocationFailureCodes.WorkspaceConfigurationInvalid =>
                    new NotebookTargetValidationException(
                        "The workspace configuration is invalid. " +
                        "Run 'mn status' for details."),
                InvocationFailureCodes.NotebookNameInvalid =>
                    new NotebookTargetValidationException(
                        CliMessage.AsSentence(failure.Detail!)),
                InvocationFailureCodes.NotebookSelectionMissing =>
                    new NotebookTargetConflictException(
                        $"No notebook is selected in workspace " +
                        $"'{failure.Target!.WorkspacePath}'. Select one with " +
                        "'mn use <notebook>' or specify '--notebook <notebook>' " +
                        "for this invocation."),
                "notebook.missing" => new NotebookTargetNotFoundException(
                    failure.Target?.NotebookSource ==
                        InvocationNotebookSource.SavedSelection
                        ? "The selected notebook file does not exist: " +
                            $"{CliMessage.Quote(notebookName)}."
                        : "The notebook file does not exist: " +
                            $"{CliMessage.Quote(notebookName)}."),
                "format.legacy" => new NotebookTargetValidationException(
                    $"Notebook {CliMessage.Quote(notebookName)} uses schema v1. " +
                    "Run 'mn notebooks migrate' to create a schema v2 notebook."),
                _ => ToNotebookCategoryException(failure, notebookName)
            };
        }

        internal static CliCommandResult ToPageTargetResult(
            InvocationFailure failure,
            PageSelector selector)
        {
            if (failure is null)
                throw new ArgumentNullException(nameof(failure));
            if (selector is null)
                throw new ArgumentNullException(nameof(selector));

            return failure.Code switch
            {
                "page.not_found" => CliCommandResult.Failure(
                    CliErrorKind.NotFound,
                    selector.IsName
                        ? "No page matched the supplied name."
                        : "No page matched the supplied Page ID."),
                "page.ambiguous_id_prefix" => CliCommandResult.Failure(
                    CliErrorKind.Conflict,
                    "The Page ID prefix matched more than one page. " +
                    "Specify more characters."),
                "page.tag_mismatch" => CliCommandResult.Failure(
                    CliErrorKind.Conflict,
                    "The page does not satisfy the requested tag conditions."),
                _ => ToCliResult(failure)
            };
        }

        internal static CliCommandResult ToCliResult(InvocationFailure failure)
        {
            if (failure is null)
                throw new ArgumentNullException(nameof(failure));

            var kind = failure.Category switch
            {
                InvocationFailureCategory.Validation => CliErrorKind.Validation,
                InvocationFailureCategory.NotFound => CliErrorKind.NotFound,
                InvocationFailureCategory.Conflict => CliErrorKind.Conflict,
                InvocationFailureCategory.Format => CliErrorKind.Validation,
                InvocationFailureCategory.DerivedData => CliErrorKind.Validation,
                InvocationFailureCategory.AccessOrBusy => CliErrorKind.Storage,
                InvocationFailureCategory.UnexpectedStorage => CliErrorKind.Storage,
                InvocationFailureCategory.Timeout => CliErrorKind.Storage,
                _ => CliErrorKind.Unexpected
            };
            return CliCommandResult.Failure(kind, failure.Detail!);
        }

        private static Exception ToNotebookCategoryException(
            InvocationFailure failure,
            string? notebookName)
        {
            return failure.Category switch
            {
                InvocationFailureCategory.Format =>
                    new NotebookTargetValidationException(
                        $"Notebook {CliMessage.Quote(notebookName)} is not a valid " +
                        $"current-format notebook. {failure.Detail}"),
                InvocationFailureCategory.Validation =>
                    new NotebookTargetValidationException(failure.Detail!),
                InvocationFailureCategory.AccessOrBusy or
                    InvocationFailureCategory.UnexpectedStorage or
                    InvocationFailureCategory.Timeout =>
                    new IOException(failure.Detail),
                _ => new InvalidOperationException(failure.Detail)
            };
        }

        private static CliCommandResult ToNotebookCategoryResult(
            InvocationFailure failure,
            string? notebookName)
        {
            return failure.Category switch
            {
                InvocationFailureCategory.Format => CliCommandResult.Failure(
                    CliErrorKind.Validation,
                    $"Notebook {CliMessage.Quote(notebookName)} is not a valid " +
                    $"current-format notebook. {failure.Detail}"),
                InvocationFailureCategory.Validation => CliCommandResult.Failure(
                    CliErrorKind.Validation,
                    failure.Detail!),
                InvocationFailureCategory.AccessOrBusy or
                    InvocationFailureCategory.UnexpectedStorage or
                    InvocationFailureCategory.Timeout => CliCommandResult.Failure(
                        CliErrorKind.Storage,
                        "The command could not complete because of a storage error."),
                _ => CliCommandResult.Failure(
                    CliErrorKind.Unexpected,
                    "An unexpected error occurred.")
            };
        }
    }
}
