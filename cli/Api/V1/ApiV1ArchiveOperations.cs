#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Archive;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Runs API v1 notebook archive operations.</summary>
internal sealed class ApiV1ArchiveOperations
{
    private readonly ApiV1CommandExecutor _executor;
    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly NotebookTargetResolver _notebookResolver;
    private readonly IArchiveV1BackupService _backupService;
    private readonly IArchiveV1RestoreService _restoreService;

    internal ApiV1ArchiveOperations(
        ApiV1CommandExecutor executor,
        WorkspaceTargetResolver workspaceResolver,
        NotebookTargetResolver notebookResolver,
        IArchiveV1BackupService backupService,
        IArchiveV1RestoreService restoreService)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _notebookResolver = notebookResolver ??
            throw new ArgumentNullException(nameof(notebookResolver));
        _backupService = backupService ?? throw new ArgumentNullException(nameof(backupService));
        _restoreService = restoreService ??
            throw new ArgumentNullException(nameof(restoreService));
    }

    internal Task<int> BackupAsync(
        string? workspace,
        string? notebook,
        string archive,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksBackup,
            output,
            ApiV1JsonSerializerContext.Default.NotebookBackupResponse,
            token => GetBackupResponseAsync(workspace, notebook, archive, token),
            cancellationToken);

    internal Task<int> RestoreAsync(
        string? workspace,
        string target,
        string archive,
        bool dryRun,
        TextWriter output,
        CancellationToken cancellationToken) =>
        _executor.ExecuteAsync(
            ApiV1OperationCatalog.NotebooksRestore,
            output,
            ApiV1JsonSerializerContext.Default.NotebookRestoreResponse,
            token => GetRestoreResponseAsync(workspace, target, archive, dryRun, token),
            cancellationToken);

    private async Task<ApiV1Response<ApiV1NotebookBackupData>> GetBackupResponseAsync(
        string? workspaceOption,
        string? notebookOption,
        string archive,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePath(archive, out var archivePath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookBackupData>(
                ApiV1OperationCatalog.NotebooksBackup,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(argument: "archive"));
        }

        var targetResult = await _notebookResolver.ResolveAsync(
                new InvocationTargetRequest(
                    Environment.CurrentDirectory,
                    workspaceOption,
                    notebookOption),
                cancellationToken)
            .ConfigureAwait(false);
        if (!targetResult.IsSuccess)
        {
            return ApiV1TargetFailureMapper.MapNotebook<ApiV1NotebookBackupData>(
                ApiV1OperationCatalog.NotebooksBackup,
                targetResult.Failure!,
                notebookOption);
        }

        await using var target = targetResult.Value!;
        var source = new ApiV1NotebookReference(
            target.NotebookFileName.Value,
            target.DatabasePath);
        var result = await _backupService.BackupAsync(
                new ArchiveV1FileBackupRequest(target.DatabasePath, archivePath),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
            return MapBackupFailure(result.Error, source, archivePath);

        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksBackup,
            new ApiV1NotebookBackupData(
                source,
                archivePath,
                result.MetadataCount,
                result.PageCount,
                archivePublished: true,
                validation: null));
    }

    private async Task<ApiV1Response<ApiV1NotebookRestoreData>> GetRestoreResponseAsync(
        string? workspaceOption,
        string target,
        string archive,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizePath(archive, out var archivePath))
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookRestoreData>(
                ApiV1OperationCatalog.NotebooksRestore,
                ApiV1ErrorRegistry.RequestInvalid,
                new ApiV1RequestInvalidDetails(argument: "archive"));
        }

        var workspace = _workspaceResolver.Resolve(new InvocationTargetRequest(
            Environment.CurrentDirectory,
            workspaceOption));
        if (!workspace.IsSuccess)
        {
            return ApiV1TargetFailureMapper.MapWorkspace<ApiV1NotebookRestoreData>(
                ApiV1OperationCatalog.NotebooksRestore,
                workspace.Failure!);
        }

        NotebookFileName notebook;
        try
        {
            notebook = NotebookFileName.FromInput(target);
        }
        catch (ArgumentException)
        {
            return ApiV1ResponseFactory.Failure<ApiV1NotebookRestoreData>(
                ApiV1OperationCatalog.NotebooksRestore,
                ApiV1ErrorRegistry.NotebookNameInvalid,
                new ApiV1NotebookNameDetails(target));
        }

        var destinationPath = Path.Combine(workspace.Value!, notebook.Value);
        var destination = new ApiV1NotebookReference(notebook.Value, destinationPath);
        var result = await _restoreService.RestoreAsync(
                new ArchiveV1FileRestoreRequest(
                    archivePath,
                    destinationPath,
                    dryRun),
                cancellationToken)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return MapRestoreFailure(
                result.Error,
                archivePath,
                destination,
                dryRun);
        }

        return ApiV1ResponseFactory.Success(
            ApiV1OperationCatalog.NotebooksRestore,
            new ApiV1NotebookRestoreData(
                archivePath,
                destination,
                dryRun,
                result.MetadataCount,
                result.PageCount,
                outputPublished: !dryRun,
                validation: null));
    }

    private static ApiV1Response<ApiV1NotebookBackupData> MapBackupFailure(
        ArchiveV1OperationError error,
        ApiV1NotebookReference source,
        string archivePath)
    {
        if (error.Code == ArchiveV1OperationErrorCode.ArchiveValidationFailed &&
            error.ValidationReport is not null)
        {
            var validation = MapValidation(error.ValidationReport);
            var data = new ApiV1NotebookBackupData(
                source,
                archivePath,
                null,
                null,
                archivePublished: false,
                validation);
            return ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.NotebooksBackup,
                ApiV1ErrorRegistry.ArchiveValidationFailed,
                new ApiV1ArchiveValidationDetails(
                    archivePath,
                    validation.Classification,
                    validation.IssueCount),
                data);
        }

        var (definition, details) = error.Code switch
        {
            ArchiveV1OperationErrorCode.InputNotFound =>
                (ApiV1ErrorRegistry.SourceNotFound,
                    (ApiV1Details)new ApiV1PathDetails(source.Path)),
            ArchiveV1OperationErrorCode.SourceNotebookInvalid =>
                (ApiV1ErrorRegistry.ArchiveSourceInvalid,
                    new ApiV1ArchiveSourceInvalidDetails(source.Path)),
            ArchiveV1OperationErrorCode.DestinationConflict =>
                (ApiV1ErrorRegistry.DestinationConflict,
                    new ApiV1PathDetails(archivePath)),
            ArchiveV1OperationErrorCode.IoFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails()),
            ArchiveV1OperationErrorCode.IntegrityFailure =>
                (ApiV1ErrorRegistry.ArchiveIntegrityFailure,
                    new ApiV1PathRoleDetails("archive")),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookBackupData>(
            ApiV1OperationCatalog.NotebooksBackup,
            definition,
            details);
    }

    private static ApiV1Response<ApiV1NotebookRestoreData> MapRestoreFailure(
        ArchiveV1OperationError error,
        string archivePath,
        ApiV1NotebookReference destination,
        bool dryRun)
    {
        if (error.Code == ArchiveV1OperationErrorCode.ArchiveValidationFailed &&
            error.ValidationReport is not null)
        {
            var validation = MapValidation(error.ValidationReport);
            var data = new ApiV1NotebookRestoreData(
                archivePath,
                destination,
                dryRun,
                null,
                null,
                outputPublished: false,
                validation);
            return ApiV1ResponseFactory.Failure(
                ApiV1OperationCatalog.NotebooksRestore,
                ApiV1ErrorRegistry.ArchiveValidationFailed,
                new ApiV1ArchiveValidationDetails(
                    archivePath,
                    validation.Classification,
                    validation.IssueCount),
                data);
        }

        var (definition, details) = error.Code switch
        {
            ArchiveV1OperationErrorCode.InputNotFound =>
                (ApiV1ErrorRegistry.SourceNotFound,
                    (ApiV1Details)new ApiV1PathDetails(archivePath)),
            ArchiveV1OperationErrorCode.DestinationConflict =>
                (ApiV1ErrorRegistry.NotebookDestinationConflict,
                    new ApiV1NotebookPathDetails(destination.Path)),
            ArchiveV1OperationErrorCode.IoFailure =>
                (ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails()),
            ArchiveV1OperationErrorCode.IntegrityFailure =>
                (ApiV1ErrorRegistry.ArchiveIntegrityFailure,
                    new ApiV1PathRoleDetails("destination")),
            ArchiveV1OperationErrorCode.SourceNotebookInvalid =>
                (ApiV1ErrorRegistry.ArchiveSourceInvalid,
                    new ApiV1ArchiveSourceInvalidDetails(archivePath)),
            _ => throw new ArgumentOutOfRangeException(nameof(error))
        };
        return ApiV1ResponseFactory.Failure<ApiV1NotebookRestoreData>(
            ApiV1OperationCatalog.NotebooksRestore,
            definition,
            details);
    }

    private static ApiV1ArchiveValidationData MapValidation(
        ArchiveV1ValidationReport report) =>
        new(
            report.Classification switch
            {
                ArchiveV1Classification.ArchiveV1 => ApiV1ArchiveClassification.ArchiveV1,
                ArchiveV1Classification.LegacyArchiveCandidate =>
                    ApiV1ArchiveClassification.LegacyArchiveCandidate,
                ArchiveV1Classification.UnrecognizedZip =>
                    ApiV1ArchiveClassification.UnrecognizedZip,
                ArchiveV1Classification.MalformedZip =>
                    ApiV1ArchiveClassification.MalformedZip,
                _ => throw new ArgumentOutOfRangeException(nameof(report))
            },
            report.Issues.Select(issue => new ApiV1ArchiveValidationIssueData(
                ToToken(issue.Code),
                issue.Location,
                issue.Expected,
                issue.Actual)).ToArray());

    private static string ToToken(ArchiveV1IssueCode code)
    {
        var name = code.ToString();
        return string.Concat(name.SelectMany((character, index) =>
            char.IsUpper(character) && index > 0
                ? new[] { '-', char.ToLowerInvariant(character) }
                : new[] { char.ToLowerInvariant(character) }));
    }

    private static bool TryNormalizePath(string path, out string normalizedPath)
    {
        try
        {
            normalizedPath = Path.GetFullPath(path);
            return !string.IsNullOrWhiteSpace(path) && path != "-";
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            normalizedPath = string.Empty;
            return false;
        }
    }
}
