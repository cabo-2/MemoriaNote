#nullable enable

using System;
using System.IO;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Persistence;
using MemoriaNote.Persistence.SchemaV2;
using Microsoft.Extensions.Logging.Abstractions;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Composes API v1 services without human CLI configuration or presentation.</summary>
internal sealed class ApiV1Composition : IDisposable
{
    private readonly ITemporaryFileStore _temporaryFileStore;

    private ApiV1Composition(
        ITemporaryFileStore temporaryFileStore,
        ApiV1WorkspaceNotebookOperations workspaceNotebookOperations)
    {
        _temporaryFileStore = temporaryFileStore;
        WorkspaceNotebookOperations = workspaceNotebookOperations;
    }

    internal ApiV1WorkspaceNotebookOperations WorkspaceNotebookOperations { get; }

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
                new NotebookTargetResolver(
                    new WorkspaceTargetResolver(),
                    configurationStore,
                    new NotebookApplicationOpener())));
    }

    public void Dispose() => _temporaryFileStore.Dispose();
}
