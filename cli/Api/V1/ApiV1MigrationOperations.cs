#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.NotebookMigration;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Runs the API v1 notebook migration operation.</summary>
internal sealed class ApiV1MigrationOperations
{
    private const string PageErrorsCauseCode = "migration.page_errors";

    private readonly ApiV1CommandExecutor _executor;
    private readonly INotebookMigrationService _migrationService;

    internal ApiV1MigrationOperations(
        ApiV1CommandExecutor executor,
        INotebookMigrationService migrationService)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _migrationService = migrationService ??
            throw new ArgumentNullException(nameof(migrationService));
    }

    internal Task<int> MigrateAsync(
        string source,
        string outputPath,
        string? resolution,
        bool dryRun,
        string? reportLevel,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksMigrate,
            output,
            ApiV1JsonSerializerContext.Default.NotebookMigrationResponse,
            token => GetResponseAsync(
                source,
                outputPath,
                resolution,
                dryRun,
                reportLevel,
                token),
            cancellationToken);

    private async Task<ApiV1Response<ApiV1NotebookMigrationData>> GetResponseAsync(
        string source,
        string output,
        string? resolution,
        bool dryRun,
        string? reportLevel,
        CancellationToken cancellationToken)
    {
        if (!TryReportLevel(reportLevel, out var level))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookMigrationData>(
                ApiV1OperationCatalog.NotebooksMigrate,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(option: "--report-level"));
        }
        if (!TryNormalizePath(source, out var sourcePath))
            return InvalidPath("source");
        if (!TryNormalizePath(output, out var destinationPath))
            return InvalidPath("--output", option: true);

        string? resolutionPath = null;
        if (resolution is not null && !TryNormalizePath(resolution, out resolutionPath))
            return InvalidPath("--resolution", option: true);

        var result = await _migrationService.MigrateAsync(
                new NotebookMigrationRequest(
                    sourcePath,
                    destinationPath,
                    resolutionPath,
                    dryRun),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return MapFailure(
                result.Error!.Value,
                sourcePath,
                destinationPath,
                resolutionPath);
        }

        var data = MapData(result.Report, resolutionPath, level);
        return result.Report.HasPageErrors
            ? ApiV1ResponseFactory.Partial(
                ApiV1OperationCatalog.NotebooksMigrate,
                data,
                new ApiV1PartialOperationDetails(
                    result.Report.Counts.MigratedPages,
                    PageErrorsCauseCode))
            : ApiV1ResponseFactory.Success(
                ApiV1OperationCatalog.NotebooksMigrate,
                data);
    }

    private static ApiV1Response<ApiV1NotebookMigrationData> InvalidPath(
        string name,
        bool option = false) =>
        ApiV1ResponseFactory.Failure<ApiV1NotebookMigrationData>(
            ApiV1OperationCatalog.NotebooksMigrate,
            ApiV1ErrorRegistry.RequestInvalid,
            option
                ? new ApiV1RequestInvalidDetails(option: name)
                : new ApiV1RequestInvalidDetails(argument: name));

    private static ApiV1Response<ApiV1NotebookMigrationData> MapFailure(
        NotebookMigrationErrorCode error,
        string sourcePath,
        string destinationPath,
        string? resolutionPath)
    {
        var (definition, details) = error switch
        {
            NotebookMigrationErrorCode.InputNotFound =>
                (ApiV1ErrorRegistry.SourceNotFound,
                    (ApiV1Details)new ApiV1PathDetails(
                        resolutionPath is not null && !File.Exists(resolutionPath)
                            ? resolutionPath
                            : sourcePath)),
            NotebookMigrationErrorCode.UnsupportedSource =>
                (ApiV1ErrorRegistry.MigrationUnsupportedSource,
                    new ApiV1MigrationSourceDetails(sourcePath)),
            NotebookMigrationErrorCode.CurrentSource =>
                (ApiV1ErrorRegistry.MigrationCurrentSource,
                    new ApiV1MigrationCurrentSourceDetails(sourcePath, 2)),
            NotebookMigrationErrorCode.InvalidSource =>
                (ApiV1ErrorRegistry.MigrationInvalidSource,
                    new ApiV1MigrationSourceDetails(sourcePath)),
            NotebookMigrationErrorCode.InvalidResolution =>
                (ApiV1ErrorRegistry.MigrationInvalidResolution,
                    new ApiV1MigrationResolutionDetails(resolutionPath!)),
            NotebookMigrationErrorCode.DestinationConflict =>
                (ApiV1ErrorRegistry.NotebookDestinationConflict,
                    new ApiV1NotebookPathDetails(destinationPath)),
            NotebookMigrationErrorCode.SourceBusy =>
                (ApiV1ErrorRegistry.MigrationSourceBusy,
                    new ApiV1MigrationSourceDetails(sourcePath)),
            NotebookMigrationErrorCode.IoFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails()),
            NotebookMigrationErrorCode.IntegrityFailure =>
                (ApiV1ErrorRegistry.MigrationIntegrityFailure,
                    new ApiV1MigrationDestinationDetails(destinationPath)),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookMigrationData>(
            ApiV1OperationCatalog.NotebooksMigrate,
            definition,
            details);
    }

    private static ApiV1NotebookMigrationData MapData(
        NotebookMigrationReport report,
        string? resolutionPath,
        ApiV1MigrationReportLevel level)
    {
        var errorCount = report.Issues.Count(issue =>
            issue.Severity == NotebookMigrationIssueSeverity.Error);
        var warningCount = report.Issues.Count(issue =>
            issue.Severity == NotebookMigrationIssueSeverity.Warning);
        var infoCount = report.Issues.Count(issue =>
            issue.Severity == NotebookMigrationIssueSeverity.Info);
        return new ApiV1NotebookMigrationData(
            report.SourceKind switch
            {
                NotebookMigrationSourceKind.SchemaV1Notebook =>
                    ApiV1MigrationSourceKind.SchemaV1Notebook,
                NotebookMigrationSourceKind.ContentModel1Archive =>
                    ApiV1MigrationSourceKind.ContentModel1Archive,
                _ => throw new ArgumentOutOfRangeException(nameof(report))
            },
            report.SourcePath,
            report.DestinationPath,
            resolutionPath,
            level,
            report.DryRun,
            MapCounts(report.Counts),
            errorCount,
            warningCount,
            infoCount,
            report.Issues
                .Where(issue => Included(issue.Severity, level))
                .Select(MapIssue)
                .ToArray(),
            report.LogicalFingerprint,
            report.HasPageErrors,
            sourceModified: false,
            outputPublished: !report.DryRun);
    }

    private static ApiV1MigrationCounts MapCounts(NotebookMigrationCounts counts) =>
        new(
            counts.SourceMetadata,
            counts.MigratedMetadata,
            counts.SourcePages,
            counts.MigratedPages,
            counts.SkippedPages,
            counts.RenamedPages,
            counts.TagOverrides,
            counts.NullTexts,
            counts.CanonicalizedPageIds,
            counts.CanonicalizedTimestamps,
            counts.DroppedIndexes,
            new ApiV1MigrationContentTypeCounts(
                counts.DroppedContentTypes.Null,
                counts.DroppedContentTypes.Empty,
                counts.DroppedContentTypes.Text,
                counts.DroppedContentTypes.Other));

    private static ApiV1MigrationIssueData MapIssue(NotebookMigrationIssue issue) =>
        new(
            issue.Code,
            issue.Severity switch
            {
                NotebookMigrationIssueSeverity.Error => ApiV1MigrationIssueSeverity.Error,
                NotebookMigrationIssueSeverity.Warning =>
                    ApiV1MigrationIssueSeverity.Warning,
                NotebookMigrationIssueSeverity.Info => ApiV1MigrationIssueSeverity.Info,
                _ => throw new ArgumentOutOfRangeException(nameof(issue))
            },
            issue.ChangeKind switch
            {
                NotebookMigrationChangeKind.Preserved =>
                    ApiV1MigrationChangeKind.Preserved,
                NotebookMigrationChangeKind.Canonicalized =>
                    ApiV1MigrationChangeKind.Canonicalized,
                NotebookMigrationChangeKind.Transformed =>
                    ApiV1MigrationChangeKind.Transformed,
                NotebookMigrationChangeKind.Dropped => ApiV1MigrationChangeKind.Dropped,
                NotebookMigrationChangeKind.Excluded => ApiV1MigrationChangeKind.Excluded,
                _ => throw new ArgumentOutOfRangeException(nameof(issue))
            },
            issue.PageId,
            issue.SourceRowId,
            issue.SourceIndex,
            issue.Field,
            issue.FinalName,
            issue.Count,
            issue.Reason,
            issue.Actual,
            issue.Limit,
            issue.MetadataKeys);

    private static bool Included(
        NotebookMigrationIssueSeverity severity,
        ApiV1MigrationReportLevel level) =>
        (int)severity <= (int)level;

    private static bool TryReportLevel(
        string? value,
        out ApiV1MigrationReportLevel level)
    {
        switch (value ?? "warning")
        {
            case "error":
                level = ApiV1MigrationReportLevel.Error;
                return true;
            case "warning":
                level = ApiV1MigrationReportLevel.Warning;
                return true;
            case "info":
                level = ApiV1MigrationReportLevel.Info;
                return true;
            default:
                level = default;
                return false;
        }
    }

    private static bool TryNormalizePath(string path, out string normalizedPath)
    {
        try
        {
            normalizedPath = Path.GetFullPath(path);
            return !string.IsNullOrWhiteSpace(path);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            normalizedPath = string.Empty;
            return false;
        }
    }
}
