#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.NotebookMaintenance;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Runs API v1 notebook maintenance operations.</summary>
internal sealed class ApiV1MaintenanceOperations
{
    private readonly ApiV1CommandExecutor _executor;
    private readonly INotebookCheckService _checkService;
    private readonly INotebookRepairService _repairService;

    internal ApiV1MaintenanceOperations(
        ApiV1CommandExecutor executor,
        INotebookCheckService checkService,
        INotebookRepairService repairService)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _checkService = checkService ?? throw new ArgumentNullException(nameof(checkService));
        _repairService = repairService ?? throw new ArgumentNullException(nameof(repairService));
    }

    internal Task<int> CheckAsync(
        string source,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksCheck,
            output,
            ApiV1JsonSerializerContext.Default.NotebookCheckResponse,
            token => GetCheckResponseAsync(source, token),
            cancellationToken);

    internal Task<int> RepairAsync(
        string source,
        string outputPath,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksRepair,
            output,
            ApiV1JsonSerializerContext.Default.NotebookRepairResponse,
            token => GetRepairResponseAsync(source, outputPath, token),
            cancellationToken);

    private async Task<ApiV1Response<ApiV1NotebookCheckData>> GetCheckResponseAsync(
        string source,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePath(source, out var sourcePath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookCheckData>(
                ApiV1OperationCatalog.NotebooksCheck,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(argument: "source"));
        }

        var result = await _checkService
            .CheckAsync(new NotebookCheckRequest(sourcePath), cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsCompleted)
        {
            return MapCheckFailure(result, sourcePath);
        }

        var data = MapCheckData(result.Report!);
        return result.Report!.IsValid
            ? ApiV1ResponseFactory.Success(ApiV1OperationCatalog.NotebooksCheck, data)
            : ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.NotebooksCheck,
                ApiV1ErrorRegistry.NotebookCheckIssues,
                new ApiV1IssueCountDetails(data.IssueCount),
                data);
    }

    private async Task<ApiV1Response<ApiV1NotebookRepairData>> GetRepairResponseAsync(
        string source,
        string output,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePath(source, out var sourcePath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookRepairData>(
                ApiV1OperationCatalog.NotebooksRepair,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(argument: "source"));
        }
        if (!TryNormalizePath(output, out var outputPath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookRepairData>(
                ApiV1OperationCatalog.NotebooksRepair,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(option: "--output"));
        }

        var result = await _repairService
            .RepairAsync(
                new NotebookRepairRequest(sourcePath, outputPath),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsCompleted)
            return MapRepairFailure(result, sourcePath, outputPath);

        var data = MapRepairData(result.Report!);
        return result.IsSuccess
            ? ApiV1ResponseFactory.Success(ApiV1OperationCatalog.NotebooksRepair, data)
            : ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.NotebooksRepair,
                ApiV1ErrorRegistry.NotebookRepairRefused,
                new ApiV1IssueCountDetails(data.Issues.Count),
                data);
    }

    private static ApiV1Response<ApiV1NotebookCheckData> MapCheckFailure(
        NotebookCheckResult result,
        string sourcePath)
    {
        var (definition, details) = result.Error switch
        {
            NotebookCheckErrorCode.SourceNotFound =>
                (ApiV1ErrorRegistry.SourceNotFound,
                    (ApiV1Details)new ApiV1PathDetails(sourcePath)),
            NotebookCheckErrorCode.InvalidTarget or
            NotebookCheckErrorCode.UnreadableSource =>
                (ApiV1ErrorRegistry.NotebookInvalid,
                    new ApiV1NotebookPathDetails(sourcePath)),
            NotebookCheckErrorCode.LegacyFormat =>
                (ApiV1ErrorRegistry.NotebookLegacyFormat,
                    new ApiV1NotebookPathDetails(sourcePath, 1)),
            NotebookCheckErrorCode.UnsupportedFormat =>
                (ApiV1ErrorRegistry.NotebookUnsupportedFormat,
                    new ApiV1NotebookPathDetails(
                        sourcePath,
                        ParseFormatVersion(result.DetectedVersion))),
            NotebookCheckErrorCode.SourceBusy =>
                (ApiV1ErrorRegistry.NotebookBusy,
                    new ApiV1NotebookPathDetails(sourcePath)),
            NotebookCheckErrorCode.StorageFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails("source")),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookCheckData>(
            ApiV1OperationCatalog.NotebooksCheck,
            definition,
            details);
    }

    private static ApiV1Response<ApiV1NotebookRepairData> MapRepairFailure(
        NotebookRepairResult result,
        string sourcePath,
        string outputPath)
    {
        var (definition, details) = result.Error switch
        {
            NotebookRepairErrorCode.SourceNotFound =>
                (ApiV1ErrorRegistry.SourceNotFound,
                    (ApiV1Details)new ApiV1PathDetails(sourcePath)),
            NotebookRepairErrorCode.InvalidTarget or
            NotebookRepairErrorCode.UnreadableSource =>
                (ApiV1ErrorRegistry.NotebookInvalid,
                    new ApiV1NotebookPathDetails(sourcePath)),
            NotebookRepairErrorCode.LegacyFormat =>
                (ApiV1ErrorRegistry.NotebookLegacyFormat,
                    new ApiV1NotebookPathDetails(sourcePath, 1)),
            NotebookRepairErrorCode.UnsupportedFormat =>
                (ApiV1ErrorRegistry.NotebookUnsupportedFormat,
                    new ApiV1NotebookPathDetails(
                        sourcePath,
                        ParseFormatVersion(result.DetectedVersion))),
            NotebookRepairErrorCode.SourceBusy =>
                (ApiV1ErrorRegistry.NotebookBusy,
                    new ApiV1NotebookPathDetails(sourcePath)),
            NotebookRepairErrorCode.OutputConflict =>
                (ApiV1ErrorRegistry.NotebookDestinationConflict,
                    new ApiV1NotebookPathDetails(outputPath)),
            NotebookRepairErrorCode.StorageFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails()),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookRepairData>(
            ApiV1OperationCatalog.NotebooksRepair,
            definition,
            details);
    }

    private static ApiV1NotebookCheckData MapCheckData(NotebookCheckReport report) =>
        new(
            report.SourcePath,
            report.FormatVersion,
            report.IsValid,
            report.SourceWasModified,
            report.Issues.Count,
            report.Layers.Select(layer => new ApiV1CheckLayerData(
                MapLayer(layer.Layer),
                MapLayerStatus(layer.Status),
                layer.Issues.Select(issue => new ApiV1CheckIssueData(
                    issue.Code,
                    issue.Location,
                    issue.Expected,
                    issue.Actual)).ToArray())).ToArray());

    private static ApiV1NotebookRepairData MapRepairData(NotebookRepairReport report) =>
        new(
            report.SourcePath,
            report.OutputPath,
            report.FormatVersion,
            report.PreflightStatus switch
            {
                NotebookRepairPreflightStatus.Repairable =>
                    ApiV1RepairPreflightStatus.Repairable,
                NotebookRepairPreflightStatus.Refused =>
                    ApiV1RepairPreflightStatus.Refused,
                _ => throw new ArgumentOutOfRangeException(nameof(report))
            },
            report.Issues.Select(issue => new ApiV1RepairIssueData(
                issue.Code,
                issue.Location,
                issue.OccurrenceCount)).ToArray(),
            report.MetadataCount,
            report.PageCount,
            report.LogicalFingerprint,
            report.OutputValidationPassed,
            report.OutputPublished,
            report.SourceWasModified,
            report.CopiedAuthoritativeData,
            report.RebuiltDerivedData);

    private static ApiV1CheckLayerKind MapLayer(NotebookCheckLayerKind layer) => layer switch
    {
        NotebookCheckLayerKind.Identity => ApiV1CheckLayerKind.Identity,
        NotebookCheckLayerKind.Schema => ApiV1CheckLayerKind.Schema,
        NotebookCheckLayerKind.Triggers => ApiV1CheckLayerKind.Triggers,
        NotebookCheckLayerKind.Integrity => ApiV1CheckLayerKind.Integrity,
        NotebookCheckLayerKind.AuthoritativeValues =>
            ApiV1CheckLayerKind.AuthoritativeValues,
        NotebookCheckLayerKind.DerivedData => ApiV1CheckLayerKind.DerivedData,
        _ => throw new ArgumentOutOfRangeException(nameof(layer))
    };

    private static ApiV1CheckLayerStatus MapLayerStatus(
        NotebookCheckLayerStatus status) => status switch
    {
        NotebookCheckLayerStatus.Passed => ApiV1CheckLayerStatus.Passed,
        NotebookCheckLayerStatus.Failed => ApiV1CheckLayerStatus.Failed,
        NotebookCheckLayerStatus.NotEvaluated => ApiV1CheckLayerStatus.NotEvaluated,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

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

    private static long? ParseFormatVersion(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) &&
        parsed > 0
            ? parsed
            : null;
}
