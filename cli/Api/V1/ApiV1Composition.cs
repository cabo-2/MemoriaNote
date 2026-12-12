#nullable enable

using System;
using System.IO;
using MemoriaNote.Application;
using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Persistence;
using MemoriaNote.Persistence.SchemaV2;
using MemoriaNote.NotebookMaintenance;
using MemoriaNote.Archive;
using MemoriaNote.NotebookMigration;
using MemoriaNote.Transfer;
using Microsoft.Extensions.Logging.Abstractions;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Composes API v1 services without human CLI configuration or presentation.</summary>
internal sealed class ApiV1Composition : IDisposable
{
    private readonly ITemporaryFileStore _temporaryFileStore;

    private ApiV1Composition(
        ITemporaryFileStore temporaryFileStore,
        ApiV1WorkspaceNotebookOperations workspaceNotebookOperations,
        ApiV1PageTagOperations pageTagOperations,
        ApiV1MaintenanceOperations maintenanceOperations,
        ApiV1ArchiveOperations archiveOperations,
        ApiV1MigrationOperations migrationOperations,
        ApiV1TransferOperations transferOperations)
    {
        _temporaryFileStore = temporaryFileStore;
        WorkspaceNotebookOperations = workspaceNotebookOperations;
        PageTagOperations = pageTagOperations;
        MaintenanceOperations = maintenanceOperations;
        ArchiveOperations = archiveOperations;
        MigrationOperations = migrationOperations;
        TransferOperations = transferOperations;
    }

    internal ApiV1WorkspaceNotebookOperations WorkspaceNotebookOperations { get; }

    internal ApiV1PageTagOperations PageTagOperations { get; }

    internal ApiV1MaintenanceOperations MaintenanceOperations { get; }

    internal ApiV1ArchiveOperations ArchiveOperations { get; }

    internal ApiV1MigrationOperations MigrationOperations { get; }

    internal ApiV1TransferOperations TransferOperations { get; }

    internal static ApiV1Composition CreateDefault()
    {
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            ApplicationPaths.ApplicationName,
            "cli-api-v1");
        var temporaryFileStore = new TemporaryFileStore(temporaryDirectory);
        var configurationStore = new WorkspaceConfigurationStore();
        var formatValidator = new SchemaV2NotebookFormatValidator();
        var executor = new ApiV1CommandExecutor(
            new ApiV1DocumentWriter(temporaryFileStore),
            NullLogger<ApiV1CommandExecutor>.Instance);
        var notebookResolver = new NotebookTargetResolver(
            new WorkspaceTargetResolver(),
            configurationStore,
            new NotebookApplicationOpener());
        var transferRepository = new SchemaV2NotebookTransferRepository(SystemClock.Instance);
        return new ApiV1Composition(
            temporaryFileStore,
            new ApiV1WorkspaceNotebookOperations(
                executor,
                new WorkspaceTargetResolver(),
                new WorkspaceStatusUseCase(configurationStore, formatValidator),
                new WorkspaceNotebookListUseCase(
                    configurationStore,
                    formatValidator),
                new WorkspaceSelectionUseCase(
                    formatValidator,
                    configurationStore),
                notebookResolver),
            new ApiV1PageTagOperations(
                executor,
                notebookResolver,
                new ApiV1BodyInputReader(new ConsoleBinaryStandardInput(
                    Console.OpenStandardInput(),
                    !Console.IsInputRedirected))),
            new ApiV1MaintenanceOperations(
                executor,
                new NotebookCheckService(),
                new NotebookRepairService()),
            new ApiV1ArchiveOperations(
                executor,
                new WorkspaceTargetResolver(),
                notebookResolver,
                new ArchiveV1ContentModel2BackupService(
                    temporaryFileStore,
                    SystemClock.Instance,
                    new ArchiveV1Creator(
                        ApplicationPaths.ApplicationName,
                        CliProductVersion.InformationalVersion)),
                new ArchiveV1ContentModel2RestoreService(temporaryFileStore)),
            new ApiV1MigrationOperations(
                executor,
                new NotebookMigrationService()),
            new ApiV1TransferOperations(
                executor,
                notebookResolver,
                new TextPageImporter(transferRepository),
                new TextPageExporter(transferRepository)));
    }

    public void Dispose() => _temporaryFileStore.Dispose();
}
