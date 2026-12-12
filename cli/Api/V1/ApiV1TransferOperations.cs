#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;
using MemoriaNote.Transfer;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Runs API v1 bulk text transfer operations.</summary>
internal sealed class ApiV1TransferOperations
{
    private readonly ApiV1CommandExecutor _executor;
    private readonly NotebookTargetResolver _notebookResolver;
    private readonly TextPageImporter _importer;
    private readonly TextPageExporter _exporter;

    internal ApiV1TransferOperations(
        ApiV1CommandExecutor executor,
        NotebookTargetResolver notebookResolver,
        TextPageImporter importer,
        TextPageExporter exporter)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _notebookResolver = notebookResolver ??
            throw new ArgumentNullException(nameof(notebookResolver));
        _importer = importer ?? throw new ArgumentNullException(nameof(importer));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
    }

    internal Task<int> ImportAsync(
        string? workspace,
        string? notebook,
        string sourceDirectory,
        IReadOnlyCollection<string>? extensions,
        bool stripExtension,
        string? conflictPolicy,
        bool dryRun,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksImport,
            output,
            ApiV1JsonSerializerContext.Default.NotebookImportResponse,
            token => GetImportResponseAsync(
                workspace,
                notebook,
                sourceDirectory,
                extensions,
                stripExtension,
                conflictPolicy,
                dryRun,
                token),
            cancellationToken);

    internal Task<int> ExportAsync(
        string? workspace,
        string? notebook,
        string destinationDirectory,
        bool appendTextExtension,
        string? nameConflictPolicy,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksExport,
            output,
            ApiV1JsonSerializerContext.Default.NotebookExportResponse,
            token => GetExportResponseAsync(
                workspace,
                notebook,
                destinationDirectory,
                appendTextExtension,
                nameConflictPolicy,
                token),
            cancellationToken);

    private async Task<ApiV1Response<ApiV1NotebookImportData>> GetImportResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string sourceDirectory,
        IReadOnlyCollection<string>? extensions,
        bool stripExtension,
        string? conflictPolicy,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePath(sourceDirectory, out var sourcePath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookImportData>(
                ApiV1OperationCatalog.NotebooksImport,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(argument: "directory"));
        }
        var requestedExtensions = extensions?.ToArray() ?? [];
        if (requestedExtensions.Length == 0)
            requestedExtensions = [".txt"];
        for (var index = 0; index < requestedExtensions.Length; index++)
        {
            try
            {
                _ = new TextPageImportFileSelection(
                    [requestedExtensions[index]],
                    TextPageImportNameMode.PreserveSelectedExtension);
            }
            catch (ArgumentException)
            {
                return ApiV1ResponseFactory.Failure<ApiV1NotebookImportData>(
                    ApiV1OperationCatalog.NotebooksImport,
                    ApiV1ErrorRegistry.ImportInvalidExtension,
                    new ApiV1ExtensionIndexDetails(index));
            }
        }

        if (!TryImportPolicy(conflictPolicy, out var parsedPolicy, out var apiPolicy))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookImportData>(
                ApiV1OperationCatalog.NotebooksImport,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(option: "--on-conflict"));
        }

        var nameMode = stripExtension
            ? TextPageImportNameMode.StripSelectedExtension
            : TextPageImportNameMode.PreserveSelectedExtension;
        var selection = new TextPageImportFileSelection(requestedExtensions, nameMode);
        if (!Directory.Exists(sourcePath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookImportData>(
                ApiV1OperationCatalog.NotebooksImport,
                ApiV1ErrorRegistry.SourceNotFound,
                new ApiV1PathDetails(sourcePath));
        }

        var targetResult = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!targetResult.IsSuccess)
        {
            return ApiV1TargetFailureMapper.MapNotebook<ApiV1NotebookImportData>(
                ApiV1OperationCatalog.NotebooksImport,
                targetResult.Failure!,
                notebookOption);
        }

        await using var target = targetResult.Value!;
        var targetReference = Reference(target);
        var result = await _importer.ImportAsync(
                new TextPageImportRequest(
                    NotebookId.FromDatabasePath(target.DatabasePath),
                    sourcePath,
                    selection,
                    parsedPolicy,
                    dryRun),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return MapImportFailure(result.ErrorCode!.Value, targetReference, sourcePath);

        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksImport,
            new ApiV1NotebookImportData(
                targetReference,
                sourcePath,
                selection.Extensions,
                stripExtension
                    ? ApiV1ImportNameMode.StripSelectedExtension
                    : ApiV1ImportNameMode.PreserveSelectedExtension,
                apiPolicy,
                dryRun,
                result.CreatedCount,
                result.ReplacedCount,
                result.SkippedCount));
    }

    private async Task<ApiV1Response<ApiV1NotebookExportData>> GetExportResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string destinationDirectory,
        bool appendTextExtension,
        string? nameConflictPolicy,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePath(destinationDirectory, out var destinationPath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookExportData>(
                ApiV1OperationCatalog.NotebooksExport,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(argument: "directory"));
        }
        if (!TryExportPolicy(
            nameConflictPolicy,
            out var parsedPolicy,
            out var apiPolicy))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookExportData>(
                ApiV1OperationCatalog.NotebooksExport,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(option: "--name-conflict"));
        }

        var targetResult = await ResolveNotebookAsync(
                workspaceOption,
                notebookOption,
                cancellationToken)
            .ConfigureAwait(false);
        if (!targetResult.IsSuccess)
        {
            return ApiV1TargetFailureMapper.MapNotebook<ApiV1NotebookExportData>(
                ApiV1OperationCatalog.NotebooksExport,
                targetResult.Failure!,
                notebookOption);
        }

        await using var target = targetResult.Value!;
        var source = Reference(target);
        var result = await _exporter.ExportAsync(
                new TextPageExportRequest(
                    NotebookId.FromDatabasePath(target.DatabasePath),
                    destinationPath,
                    parsedPolicy,
                    appendTextExtension
                        ? TextPageExportNameMode.AppendTextExtension
                        : TextPageExportNameMode.PreservePortableExtension),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return MapExportFailure(result.ErrorCode!.Value, destinationPath);

        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksExport,
            new ApiV1NotebookExportData(
                source,
                destinationPath,
                appendTextExtension
                    ? ApiV1ExportNameMode.AppendTextExtension
                    : ApiV1ExportNameMode.PreservePortableExtension,
                apiPolicy,
                result.ExportedCount,
                destinationPublished: true));
    }

    private Task<InvocationResult<ResolvedNotebookTarget>> ResolveNotebookAsync(
        string? workspace,
        string? notebook,
        CancellationToken cancellationToken) =>
        _notebookResolver.ResolveAsync(
            new InvocationTargetRequest(Environment.CurrentDirectory, workspace, notebook),
            cancellationToken);

    private static ApiV1Response<ApiV1NotebookImportData> MapImportFailure(
        TextPageImportErrorCode error,
        ApiV1NotebookReference target,
        string sourcePath)
    {
        var (definition, details) = error switch
        {
            TextPageImportErrorCode.InputNotFound =>
                (ApiV1ErrorRegistry.SourceNotFound,
                    (ApiV1Details)new ApiV1PathDetails(sourcePath)),
            TextPageImportErrorCode.InvalidEncoding =>
                (ApiV1ErrorRegistry.ImportInvalidEncoding,
                    new ApiV1ImportSourceDetails(sourcePath)),
            TextPageImportErrorCode.InvalidPageName =>
                (ApiV1ErrorRegistry.ImportInvalidPageName,
                    new ApiV1ImportSourceDetails(sourcePath)),
            TextPageImportErrorCode.DuplicateInputName =>
                (ApiV1ErrorRegistry.ImportDuplicateInputName,
                    new ApiV1ImportSourceDetails(sourcePath)),
            TextPageImportErrorCode.ExistingPageConflict =>
                (ApiV1ErrorRegistry.ImportExistingPageConflict,
                    new ApiV1ImportTargetDetails(target)),
            TextPageImportErrorCode.AmbiguousPageConflict =>
                (ApiV1ErrorRegistry.ImportAmbiguousPageConflict,
                    new ApiV1ImportTargetDetails(target)),
            TextPageImportErrorCode.ReadOnly =>
                (ApiV1ErrorRegistry.NotebookReadOnly,
                    new ApiV1NotebookPathDetails(target.Path)),
            TextPageImportErrorCode.IoFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails("source")),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookImportData>(
            ApiV1OperationCatalog.NotebooksImport,
            definition,
            details);
    }

    private static ApiV1Response<ApiV1NotebookExportData> MapExportFailure(
        TextPageExportErrorCode error,
        string destinationPath)
    {
        var (definition, details) = error switch
        {
            TextPageExportErrorCode.DestinationConflict =>
                (ApiV1ErrorRegistry.DestinationConflict,
                    (ApiV1Details)new ApiV1PathDetails(destinationPath)),
            TextPageExportErrorCode.NameConflict =>
                (ApiV1ErrorRegistry.ExportNameConflict,
                    new ApiV1ExportDestinationDetails(destinationPath)),
            TextPageExportErrorCode.IoFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails("destination")),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookExportData>(
            ApiV1OperationCatalog.NotebooksExport,
            definition,
            details);
    }

    private static bool TryImportPolicy(
        string? value,
        out TextPageImportConflictPolicy policy,
        out ApiV1ImportConflictPolicy apiPolicy)
    {
        switch (value ?? "fail")
        {
            case "fail":
                policy = TextPageImportConflictPolicy.Fail;
                apiPolicy = ApiV1ImportConflictPolicy.Fail;
                return true;
            case "skip":
                policy = TextPageImportConflictPolicy.Skip;
                apiPolicy = ApiV1ImportConflictPolicy.Skip;
                return true;
            case "replace":
                policy = TextPageImportConflictPolicy.Replace;
                apiPolicy = ApiV1ImportConflictPolicy.Replace;
                return true;
            default:
                policy = default;
                apiPolicy = default;
                return false;
        }
    }

    private static bool TryExportPolicy(
        string? value,
        out TextPageExportNameConflictPolicy policy,
        out ApiV1ExportNameConflictPolicy apiPolicy)
    {
        switch (value ?? "fail")
        {
            case "fail":
                policy = TextPageExportNameConflictPolicy.Fail;
                apiPolicy = ApiV1ExportNameConflictPolicy.Fail;
                return true;
            case "id-suffix":
                policy = TextPageExportNameConflictPolicy.IdSuffix;
                apiPolicy = ApiV1ExportNameConflictPolicy.IdSuffix;
                return true;
            default:
                policy = default;
                apiPolicy = default;
                return false;
        }
    }

    private static ApiV1NotebookReference Reference(ResolvedNotebookTarget target) =>
        new(target.NotebookFileName.Value, target.DatabasePath);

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
