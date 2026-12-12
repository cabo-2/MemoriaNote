#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace MemoriaNote.Cli.Api.V1;

internal enum ApiV1ExitStatus
{
    Success = 0,
    Unexpected = 1,
    Validation = 2,
    NotFound = 3,
    Conflict = 4,
    Storage = 5,
    Partial = 6,
    Canceled = 130
}

internal sealed record ApiV1ErrorDefinition(
    string Code,
    ApiV1ExitStatus ExitStatus,
    string Message);

/// <summary>Owns public common API v1 error codes and their exit classification.</summary>
internal static class ApiV1ErrorRegistry
{
    internal static readonly ApiV1ErrorDefinition InternalUnexpected = new(
        "internal.unexpected",
        ApiV1ExitStatus.Unexpected,
        "An unexpected error occurred.");

    internal static readonly ApiV1ErrorDefinition RequestInvalid = new(
        "request.invalid",
        ApiV1ExitStatus.Validation,
        "The request is invalid.");

    internal static readonly ApiV1ErrorDefinition RequestStdinRequired = new(
        "request.stdin_required",
        ApiV1ExitStatus.Validation,
        "Standard input is required.");

    internal static readonly ApiV1ErrorDefinition RequestStdinTerminal = new(
        "request.stdin_terminal",
        ApiV1ExitStatus.Validation,
        "Standard input must be redirected or piped.");

    internal static readonly ApiV1ErrorDefinition RequestInvalidEncoding = new(
        "request.invalid_encoding",
        ApiV1ExitStatus.Validation,
        "Standard input is not valid UTF-8 without a byte-order mark.");

    internal static readonly ApiV1ErrorDefinition StorageFailure = new(
        "storage.failure",
        ApiV1ExitStatus.Storage,
        "The operation could not complete because of a storage failure.");

    internal static readonly ApiV1ErrorDefinition OperationTimeout = new(
        "operation.timeout",
        ApiV1ExitStatus.Storage,
        "The operation exceeded its execution time limit.");

    internal static readonly ApiV1ErrorDefinition OperationPartial = new(
        "operation.partial",
        ApiV1ExitStatus.Partial,
        "The operation published a validated partial result.");

    internal static readonly ApiV1ErrorDefinition OperationCanceled = new(
        "operation.canceled",
        ApiV1ExitStatus.Canceled,
        "The operation was canceled.");

    internal static readonly ApiV1ErrorDefinition WorkspacePathInvalid = new(
        "workspace.path_invalid",
        ApiV1ExitStatus.Validation,
        "The workspace path is invalid.");

    internal static readonly ApiV1ErrorDefinition WorkspacePathNotDirectory = new(
        "workspace.path_not_directory",
        ApiV1ExitStatus.Validation,
        "The workspace path is not a directory.");

    internal static readonly ApiV1ErrorDefinition WorkspaceConfigurationInvalid = new(
        "workspace.configuration_invalid",
        ApiV1ExitStatus.Validation,
        "The workspace configuration is invalid.");

    internal static readonly ApiV1ErrorDefinition WorkspaceConfigurationUnsupported = new(
        "workspace.configuration_unsupported",
        ApiV1ExitStatus.Validation,
        "The workspace configuration format is not supported.");

    internal static readonly ApiV1ErrorDefinition NotebookNameInvalid = new(
        "notebook.name_invalid",
        ApiV1ExitStatus.Validation,
        "The notebook name is invalid.");

    internal static readonly ApiV1ErrorDefinition NotebookInvalid = new(
        "notebook.invalid",
        ApiV1ExitStatus.Validation,
        "The notebook is not a valid current-format notebook.");

    internal static readonly ApiV1ErrorDefinition NotebookLegacyFormat = new(
        "notebook.legacy_format",
        ApiV1ExitStatus.Validation,
        "The notebook uses a legacy format.");

    internal static readonly ApiV1ErrorDefinition NotebookUnsupportedFormat = new(
        "notebook.unsupported_format",
        ApiV1ExitStatus.Validation,
        "The notebook format is not supported.");

    internal static readonly ApiV1ErrorDefinition NotebookCheckIssues = new(
        "notebook.check_issues",
        ApiV1ExitStatus.Validation,
        "Notebook check found one or more issues.");

    internal static readonly ApiV1ErrorDefinition NotebookRepairRefused = new(
        "notebook.repair_refused",
        ApiV1ExitStatus.Validation,
        "Notebook repair was refused.");

    internal static readonly ApiV1ErrorDefinition ArchiveSourceInvalid = new(
        "archive.source_invalid",
        ApiV1ExitStatus.Validation,
        "The archive source notebook is invalid.");

    internal static readonly ApiV1ErrorDefinition ArchiveValidationFailed = new(
        "archive.validation_failed",
        ApiV1ExitStatus.Validation,
        "The archive failed validation.");

    internal static readonly ApiV1ErrorDefinition MigrationInvalidSource = new(
        "migration.invalid_source",
        ApiV1ExitStatus.Validation,
        "The migration source is invalid.");

    internal static readonly ApiV1ErrorDefinition MigrationInvalidResolution = new(
        "migration.invalid_resolution",
        ApiV1ExitStatus.Validation,
        "The migration resolution document is invalid.");

    internal static readonly ApiV1ErrorDefinition MigrationUnsupportedSource = new(
        "migration.unsupported_source",
        ApiV1ExitStatus.Validation,
        "The migration source format is not supported.");

    internal static readonly ApiV1ErrorDefinition MigrationCurrentSource = new(
        "migration.current_source",
        ApiV1ExitStatus.Validation,
        "The migration source is already in the current notebook format.");

    internal static readonly ApiV1ErrorDefinition ImportInvalidExtension = new(
        "import.invalid_extension",
        ApiV1ExitStatus.Validation,
        "An import extension is invalid.");

    internal static readonly ApiV1ErrorDefinition ImportInvalidEncoding = new(
        "import.invalid_encoding",
        ApiV1ExitStatus.Validation,
        "An import source is not valid UTF-8.");

    internal static readonly ApiV1ErrorDefinition ImportInvalidPageName = new(
        "import.invalid_page_name",
        ApiV1ExitStatus.Validation,
        "An import file name maps to an invalid page name.");

    internal static readonly ApiV1ErrorDefinition MetadataInvalidChange = new(
        "metadata.invalid_change",
        ApiV1ExitStatus.Validation,
        "The metadata change is invalid.");

    internal static readonly ApiV1ErrorDefinition PageInvalidId = new(
        "page.invalid_id",
        ApiV1ExitStatus.Validation,
        "The Page ID is invalid.");

    internal static readonly ApiV1ErrorDefinition PageInvalidName = new(
        "page.invalid_name",
        ApiV1ExitStatus.Validation,
        "The page name is invalid.");

    internal static readonly ApiV1ErrorDefinition PageInvalidRevision = new(
        "page.invalid_revision",
        ApiV1ExitStatus.Validation,
        "The expected page revision is invalid.");

    internal static readonly ApiV1ErrorDefinition TagInvalidLabel = new(
        "tag.invalid_label",
        ApiV1ExitStatus.Validation,
        "A tag label is invalid.");

    internal static readonly ApiV1ErrorDefinition PageQueryInvalidFilter = new(
        "page.query.invalid_filter",
        ApiV1ExitStatus.Validation,
        "The page query filter is invalid.");

    internal static readonly ApiV1ErrorDefinition PageQueryInvalidLimit = new(
        "page.query.invalid_limit",
        ApiV1ExitStatus.Validation,
        "The page query limit is invalid.");

    internal static readonly ApiV1ErrorDefinition PageQueryInvalidSort = new(
        "page.query.invalid_sort",
        ApiV1ExitStatus.Validation,
        "The page query sort is invalid.");

    internal static readonly ApiV1ErrorDefinition PageSearchInvalidQuery = new(
        "page.search.invalid_query",
        ApiV1ExitStatus.Validation,
        "The page search query is invalid.");

    internal static readonly ApiV1ErrorDefinition TagInvalidPattern = new(
        "tag.invalid_pattern",
        ApiV1ExitStatus.Validation,
        "A tag pattern is invalid.");

    internal static readonly ApiV1ErrorDefinition TagFilterConflict = new(
        "tag.filter_conflict",
        ApiV1ExitStatus.Validation,
        "Tag patterns and the untagged condition cannot be combined.");

    internal static readonly ApiV1ErrorDefinition WorkspaceNotFound = new(
        "workspace.not_found",
        ApiV1ExitStatus.NotFound,
        "The workspace directory was not found.");

    internal static readonly ApiV1ErrorDefinition SourceNotFound = new(
        "source.not_found",
        ApiV1ExitStatus.NotFound,
        "The operation source was not found.");

    internal static readonly ApiV1ErrorDefinition NotebookNotFound = new(
        "notebook.not_found",
        ApiV1ExitStatus.NotFound,
        "The notebook was not found.");

    internal static readonly ApiV1ErrorDefinition PageNotFound = new(
        "page.not_found",
        ApiV1ExitStatus.NotFound,
        "The requested page was not found.");

    internal static readonly ApiV1ErrorDefinition WorkspaceSelectionMissing = new(
        "workspace.selection_missing",
        ApiV1ExitStatus.Conflict,
        "The workspace has no selected notebook.");

    internal static readonly ApiV1ErrorDefinition NotebookDestinationConflict = new(
        "notebook.destination_conflict",
        ApiV1ExitStatus.Conflict,
        "The notebook destination already exists.");

    internal static readonly ApiV1ErrorDefinition NotebookReadOnly = new(
        "notebook.read_only",
        ApiV1ExitStatus.Conflict,
        "The notebook is read-only.");

    internal static readonly ApiV1ErrorDefinition NotebookBusy = new(
        "notebook.busy",
        ApiV1ExitStatus.Conflict,
        "The notebook is busy or changed concurrently.");

    internal static readonly ApiV1ErrorDefinition DestinationConflict = new(
        "destination.conflict",
        ApiV1ExitStatus.Conflict,
        "The destination already exists or conflicts with an input.");

    internal static readonly ApiV1ErrorDefinition MigrationSourceBusy = new(
        "migration.source_busy",
        ApiV1ExitStatus.Conflict,
        "The migration source is busy.");

    internal static readonly ApiV1ErrorDefinition ImportDuplicateInputName = new(
        "import.duplicate_input_name",
        ApiV1ExitStatus.Conflict,
        "Multiple import files map to the same page name.");

    internal static readonly ApiV1ErrorDefinition ImportExistingPageConflict = new(
        "import.existing_page_conflict",
        ApiV1ExitStatus.Conflict,
        "An imported page name already exists.");

    internal static readonly ApiV1ErrorDefinition ImportAmbiguousPageConflict = new(
        "import.ambiguous_page_conflict",
        ApiV1ExitStatus.Conflict,
        "An imported page name matches more than one existing page.");

    internal static readonly ApiV1ErrorDefinition ExportNameConflict = new(
        "export.name_conflict",
        ApiV1ExitStatus.Conflict,
        "Page names cannot be exported to unique safe paths.");

    internal static readonly ApiV1ErrorDefinition PageAmbiguousIdPrefix = new(
        "page.ambiguous_id_prefix",
        ApiV1ExitStatus.Conflict,
        "The Page ID prefix matches more than one page.");

    internal static readonly ApiV1ErrorDefinition PageNameConflict = new(
        "page.name_conflict",
        ApiV1ExitStatus.Conflict,
        "Another page has the same name.");

    internal static readonly ApiV1ErrorDefinition PageRevisionConflict = new(
        "page.revision_conflict",
        ApiV1ExitStatus.Conflict,
        "The page revision has changed.");

    internal static readonly ApiV1ErrorDefinition PageTagMismatch = new(
        "page.tag_mismatch",
        ApiV1ExitStatus.Conflict,
        "The page does not satisfy the requested tag conditions.");

    internal static readonly ApiV1ErrorDefinition ArchiveIntegrityFailure = new(
        "archive.integrity_failure",
        ApiV1ExitStatus.Storage,
        "Archive integrity verification failed.");

    internal static readonly ApiV1ErrorDefinition MigrationIntegrityFailure = new(
        "migration.integrity_failure",
        ApiV1ExitStatus.Storage,
        "The migrated notebook failed integrity verification.");

    private static readonly IReadOnlyDictionary<string, ApiV1ErrorDefinition>
        DefinitionsValue = CreateDefinitions(
        [
            InternalUnexpected,
            RequestInvalid,
            RequestStdinRequired,
            RequestStdinTerminal,
            RequestInvalidEncoding,
            StorageFailure,
            OperationTimeout,
            OperationPartial,
            OperationCanceled,
            WorkspacePathInvalid,
            WorkspacePathNotDirectory,
            WorkspaceConfigurationInvalid,
            WorkspaceConfigurationUnsupported,
            NotebookNameInvalid,
            NotebookInvalid,
            NotebookLegacyFormat,
            NotebookUnsupportedFormat,
            NotebookCheckIssues,
            NotebookRepairRefused,
            ArchiveSourceInvalid,
            ArchiveValidationFailed,
            MigrationInvalidSource,
            MigrationInvalidResolution,
            MigrationUnsupportedSource,
            MigrationCurrentSource,
            ImportInvalidExtension,
            ImportInvalidEncoding,
            ImportInvalidPageName,
            MetadataInvalidChange,
            PageInvalidId,
            PageInvalidName,
            PageInvalidRevision,
            TagInvalidLabel,
            PageQueryInvalidFilter,
            PageQueryInvalidLimit,
            PageQueryInvalidSort,
            PageSearchInvalidQuery,
            TagInvalidPattern,
            TagFilterConflict,
            WorkspaceNotFound,
            SourceNotFound,
            NotebookNotFound,
            PageNotFound,
            WorkspaceSelectionMissing,
            NotebookDestinationConflict,
            NotebookReadOnly,
            NotebookBusy,
            DestinationConflict,
            MigrationSourceBusy,
            ImportDuplicateInputName,
            ImportExistingPageConflict,
            ImportAmbiguousPageConflict,
            ExportNameConflict,
            PageAmbiguousIdPrefix,
            PageNameConflict,
            PageRevisionConflict,
            PageTagMismatch,
            ArchiveIntegrityFailure,
            MigrationIntegrityFailure
        ]);

    internal static IReadOnlyDictionary<string, ApiV1ErrorDefinition> Definitions =>
        DefinitionsValue;

    internal static ApiV1ErrorDefinition Get(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return DefinitionsValue.TryGetValue(code, out var definition)
            ? definition
            : throw new ArgumentOutOfRangeException(
                nameof(code),
                code,
                "The error code is not registered for API v1.");
    }

    private static IReadOnlyDictionary<string, ApiV1ErrorDefinition> CreateDefinitions(
        IEnumerable<ApiV1ErrorDefinition> definitions)
    {
        var result = new Dictionary<string, ApiV1ErrorDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Code) ||
                !result.TryAdd(definition.Code, definition))
            {
                throw new InvalidOperationException(
                    $"API v1 error code '{definition.Code}' is invalid or duplicated.");
            }

            if (definition.ExitStatus == ApiV1ExitStatus.Success)
            {
                throw new InvalidOperationException(
                    $"API v1 error code '{definition.Code}' cannot map to success.");
            }
        }

        return new ReadOnlyDictionary<string, ApiV1ErrorDefinition>(result);
    }
}
