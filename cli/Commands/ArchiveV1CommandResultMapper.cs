using System;
using System.Linq;
using MemoriaNote.Archive;

namespace MemoriaNote.Cli.Commands
{
    internal static class ArchiveV1CommandResultMapper
    {
        internal static CliCommandResult ToCliResult(ArchiveV1OperationError error)
        {
            if (error == null)
                throw new ArgumentNullException(nameof(error));

            return error.Code switch
            {
                ArchiveV1OperationErrorCode.InputNotFound => Failure(
                    CliErrorKind.NotFound,
                    "The archive input or source notebook does not exist."),
                ArchiveV1OperationErrorCode.SourceNotebookInvalid => Failure(
                    CliErrorKind.Validation,
                    "The source notebook is not a valid current-format notebook."),
                ArchiveV1OperationErrorCode.DestinationConflict => Failure(
                    CliErrorKind.Conflict,
                    "The destination already exists."),
                ArchiveV1OperationErrorCode.ArchiveValidationFailed =>
                    MapValidationFailure(error),
                ArchiveV1OperationErrorCode.IoFailure => Failure(
                    CliErrorKind.Storage,
                    "The archive operation failed due to an I/O error."),
                ArchiveV1OperationErrorCode.IntegrityFailure => Failure(
                    CliErrorKind.Storage,
                    "The archive failed integrity verification."),
                _ => throw new ArgumentOutOfRangeException(nameof(error))
            };
        }

        static CliCommandResult Failure(CliErrorKind kind, string message)
        {
            return CliCommandResult.Failure(kind, message);
        }

        static CliCommandResult MapValidationFailure(ArchiveV1OperationError error)
        {
            if (error.ValidationReport?.Issues.Any(issue =>
                    issue.Code == ArchiveV1IssueCode.LegacyContentModelUnsupported) == true)
            {
                return Failure(
                    CliErrorKind.Validation,
                    "Archive v1 content model 1 (CM1) cannot be restored directly. " +
                    "Run 'mn notebooks migrate <archive> --output <notebook>' to " +
                    "create a schema v2 notebook.");
            }

            if (error.ValidationReport?.Classification ==
                ArchiveV1Classification.LegacyArchiveCandidate)
            {
                return Failure(
                    CliErrorKind.Validation,
                    "Legacy archives are not supported by this command. " +
                    "Use a compatible older Memoria Note CLI release for manual recovery.");
            }

            return Failure(
                CliErrorKind.Validation,
                "The input is not a valid supported archive.");
        }
    }
}
