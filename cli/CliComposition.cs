using System;
using System.IO;
using System.Globalization;
using MemoriaNote.Archive;
using MemoriaNote.NotebookMigration;
using MemoriaNote.NotebookMaintenance;
using MemoriaNote.Application;
using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.UserConfig;
using MemoriaNote.Cli.Transfer;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Cli.Benchmarking;
using MemoriaNote.Persistence;
using MemoriaNote.Persistence.SchemaV2;
using MemoriaNote.Transfer;
using Microsoft.Extensions.Logging;
using Serilog;

namespace MemoriaNote.Cli
{
    /// <summary>Owns process-scoped services composed by the CLI entry point.</summary>
    internal sealed class CliComposition : IDisposable
    {
        readonly Serilog.ILogger _serilogLogger;
        readonly ILoggerFactory _loggerFactory;
        readonly ITemporaryFileStore _temporaryFileStore;
        bool _disposed;

        CliComposition(
            CliCommandHandlers commandHandlers,
            Serilog.ILogger serilogLogger,
            ILoggerFactory loggerFactory,
            ITemporaryFileStore temporaryFileStore)
        {
            CommandHandlers = commandHandlers;
            _serilogLogger = serilogLogger;
            _loggerFactory = loggerFactory;
            _temporaryFileStore = temporaryFileStore;
        }

        /// <summary>Gets the composed CLI command handlers.</summary>
        internal CliCommandHandlers CommandHandlers { get; }

        /// <summary>Creates the default process-scoped CLI services.</summary>
        /// <returns>The composed CLI runtime.</returns>
        internal static CliComposition CreateDefault()
        {
            var clock = SystemClock.Instance;
            var applicationPaths = ApplicationPaths.CreateDefault();
            var temporaryDirectory = Path.Combine(
                Path.GetTempPath(),
                ApplicationPaths.ApplicationName);
            Directory.CreateDirectory(temporaryDirectory);

            var temporaryFileStore = new TemporaryFileStore(temporaryDirectory);
            var logPath = Path.Combine(
                temporaryDirectory,
                "Log-" + clock.UtcNow.ToString(
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture) + ".txt");
            var serilogLogger = new LoggerConfiguration()
                .MinimumLevel.Debug()
                .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
                .MinimumLevel.Override("MemoriaNote", Serilog.Events.LogEventLevel.Debug)
                .Enrich.FromLogContext()
                .WriteTo.File(logPath)
                .CreateLogger();
            var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder
                    .AddFilter("Microsoft", LogLevel.Warning)
                    .AddFilter("System", LogLevel.Warning)
                    .AddFilter("MemoriaNote", LogLevel.Debug)
                    .AddSerilog(serilogLogger, dispose: false);
            });

            var transferRepository = new SchemaV2NotebookTransferRepository(clock);
            var notebookFormatValidator = new SchemaV2NotebookFormatValidator();
            var workspaceConfigurationStore = new WorkspaceConfigurationStore();
            var workspaceTargetResolver = new WorkspaceTargetResolver();
            var sharedNotebookTargetResolver = new NotebookTargetResolver(
                workspaceTargetResolver,
                workspaceConfigurationStore,
                new NotebookApplicationOpener());
            var workspaceSelection = new WorkspaceSelectionUseCase(
                notebookFormatValidator,
                workspaceConfigurationStore);
            var workspaceStatus = new WorkspaceStatusUseCase(
                workspaceConfigurationStore,
                notebookFormatValidator);
            var workspaceNotebookList = new WorkspaceNotebookListUseCase(
                workspaceConfigurationStore,
                notebookFormatValidator);
            var readOnlyOperations = ReadOnlyOperationComposition.CreateDefault();
            var environmentVariables =
                new Editors.ProcessEnvironmentVariableSource();
            var editorExecutableResolver = new Editors.EditorExecutableResolver(
                environmentVariables);
            var editorFileExchange = new Editors.EditorFileExchange(temporaryFileStore);
            var editorProcessRunner = new Editors.ExternalEditorProcessRunner(
                loggerFactory.CreateLogger<Editors.ExternalEditorProcessRunner>());
            var externalEditor = new Editors.ExternalEditor(
                editorExecutableResolver,
                editorFileExchange,
                editorProcessRunner);
            var output = new ConsoleCommandOutput(Console.Out, Console.Error);
            var binaryStandardOutput = new ConsoleBinaryStandardOutput(
                Console.OpenStandardOutput(),
                !Console.IsOutputRedirected);
            var binaryStandardInput = new ConsoleBinaryStandardInput(
                Console.OpenStandardInput(),
                !Console.IsInputRedirected);
            var input = new ConsoleCommandInput(Console.In, !Console.IsInputRedirected);
            var prompt = new CommandPrompt(
                input,
                output,
                !Console.IsErrorRedirected);
            var errorMapper = new CliErrorMapper();
            var executor = new CliCommandExecutor(
                output,
                errorMapper,
                loggerFactory.CreateLogger<CliCommandExecutor>());
            var userConfigurationStore = new UserConfigurationStore(applicationPaths);
            var userConfigurationWorkflow = new UserConfigurationWorkflow(
                applicationPaths,
                userConfigurationStore,
                new UserEditorConfigurationResolver(environmentVariables));
            var editorOptionsProvider = new UserConfigurationEditorOptionsProvider(
                userConfigurationWorkflow);
            var textPageImporter = new TextPageImporter(transferRepository);
            var textPageExporter = new TextPageExporter(transferRepository);
            var singleFileTextTransferFileSystem =
                new SingleFileTextTransferFileSystem();
            var archiveV1BackupService = new ArchiveV1ContentModel2BackupService(
                temporaryFileStore,
                clock,
                new ArchiveV1Creator(
                    ApplicationPaths.ApplicationName,
                    CliProductVersion.InformationalVersion));
            var archiveV1RestoreService = new ArchiveV1ContentModel2RestoreService(
                temporaryFileStore);

            var commandHandlers = new CliCommandHandlers(
                new CreateNotebookCommandHandler(
                    executor,
                    workspaceTargetResolver,
                    new CurrentNotebookCreationService(),
                    output),
                new UseNotebookCommandHandler(
                    executor,
                    workspaceTargetResolver,
                    workspaceSelection,
                    output),
                new StatusCommandHandler(
                    executor,
                    workspaceTargetResolver,
                    workspaceStatus,
                    output),
                new NotebookListCommandHandler(
                    executor,
                    workspaceTargetResolver,
                    workspaceNotebookList,
                    output),
                new NotebookBenchmarkCommandHandler(
                    executor,
                    workspaceTargetResolver,
                    new ProductionNotebookBenchmarkRunner(
                        new NotebookBenchmarkCompletionProbe(
                            new ProductionNotebookBenchmarkCompletionQuery(
                                readOnlyOperations.NotebookReads)),
                        output)),
                new NotebookCheckCommandHandler(
                    executor,
                    new NotebookCheckService(),
                    output),
                new NotebookRepairCommandHandler(
                    executor,
                    new NotebookRepairService(),
                    output),
                new NotebookBackupCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    archiveV1BackupService,
                    binaryStandardOutput,
                    output),
                new NotebookRestoreCommandHandler(
                    executor,
                    workspaceTargetResolver,
                    archiveV1RestoreService,
                    binaryStandardInput,
                    output),
                new NotebookMigrationCommandHandler(
                    executor,
                    new NotebookMigrationService(),
                    output),
                new NotebookImportCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    textPageImporter,
                    output),
                new NotebookExportCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    textPageExporter,
                    output),
                new NotebookMetadataCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    input,
                    output),
                new EditCommandHandler(
                    executor,
                    editorOptionsProvider,
                    sharedNotebookTargetResolver,
                    externalEditor,
                    output),
                new NewCommandHandler(
                    executor,
                    editorOptionsProvider,
                    sharedNotebookTargetResolver,
                    externalEditor,
                    output),
                new PutCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    singleFileTextTransferFileSystem,
                    output),
                new GetCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    singleFileTextTransferFileSystem,
                    output),
                new UserConfigPathCommandHandler(
                    executor,
                    userConfigurationWorkflow,
                    output),
                new UserConfigShowCommandHandler(
                    executor,
                    userConfigurationWorkflow,
                    output),
                new UserConfigValidateCommandHandler(
                    executor,
                    userConfigurationWorkflow,
                    output),
                new UserConfigEditorSetupCommandHandler(
                    executor,
                    userConfigurationWorkflow,
                    input,
                    output),
                new UserConfigEditorShowCommandHandler(
                    executor,
                    userConfigurationWorkflow,
                    output),
                new UserConfigEditorUnsetCommandHandler(
                    executor,
                    userConfigurationWorkflow,
                    output),
                new ListCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    output),
                new FindCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    output),
                new TagsCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    output),
                new CatCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    output),
                new RenamePageCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    output),
                new DeletePageCommandHandler(
                    executor,
                    sharedNotebookTargetResolver,
                    prompt,
                    output));

            return new CliComposition(
                commandHandlers,
                serilogLogger,
                loggerFactory,
                temporaryFileStore);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_disposed)
                return;

            _loggerFactory.Dispose();
            (_serilogLogger as IDisposable)?.Dispose();
            _temporaryFileStore.Dispose();
            _disposed = true;
        }
    }
}
