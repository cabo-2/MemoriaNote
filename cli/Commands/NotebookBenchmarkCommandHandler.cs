#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Cli.Benchmarking;
using MemoriaNote.Cli.Completion;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Diagnostics;

namespace MemoriaNote.Cli.Commands;

internal interface INotebookBenchmarkRunner
{
    Task<CliCommandResult> RunAsync(
        string workspacePath,
        CancellationToken cancellationToken);
}

internal sealed class NotebookBenchmarkCommandHandler
{
    private readonly CliCommandExecutor _executor;
    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly INotebookBenchmarkRunner _runner;

    internal NotebookBenchmarkCommandHandler(
        CliCommandExecutor executor,
        WorkspaceTargetResolver workspaceResolver,
        INotebookBenchmarkRunner runner)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    internal Task<int> ExecuteAsync(
        string? workspaceOption,
        CancellationToken cancellationToken)
    {
        return _executor.ExecuteAsync(async token =>
        {
            var workspace = _workspaceResolver.Resolve(
                HumanInvocationTargetRequestFactory.Create(workspaceOption));
            if (!workspace.IsSuccess)
            {
                return HumanOperationFailureMapper.ToWorkspaceTargetResult(
                    workspace.Failure!);
            }

            return await _runner.RunAsync(workspace.Value!, token)
                .ConfigureAwait(false);
        }, cancellationToken);
    }
}

internal sealed class ProductionNotebookBenchmarkRunner : INotebookBenchmarkRunner
{
    private const int OwnedPathAttempts = 16;
    private readonly NotebookBenchmarkCompletionProbe _completionProbe;
    private readonly ICommandOutput _output;

    internal ProductionNotebookBenchmarkRunner(
        NotebookBenchmarkCompletionProbe completionProbe,
        ICommandOutput output)
    {
        _completionProbe = completionProbe ??
            throw new ArgumentNullException(nameof(completionProbe));
        _output = output ?? throw new ArgumentNullException(nameof(output));
    }

    public async Task<CliCommandResult> RunAsync(
        string workspacePath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        cancellationToken.ThrowIfCancellationRequested();
        var databasePath = CreateOwnedPath(workspacePath);
        var totalStarted = Stopwatch.GetTimestamp();
        NotebookBenchmarkStorageSession? session = null;
        NotebookBenchmarkStorageResult? storage = null;
        NotebookBenchmarkCompletionMeasurement[]? completion = null;
        Exception? operationFailure = null;
        Exception? cleanupFailure = null;

        try
        {
            _output.WriteErrorLine("[1/7] Preparing deterministic notebook...");
            _output.WriteErrorLine("[2/7] Measuring sequential write...");
            session = await NotebookBenchmarkStorageSession.CreateAsync(
                    databasePath,
                    cancellationToken)
                .ConfigureAwait(false);

            _output.WriteErrorLine("[3/7] Measuring sequential read...");
            await session.MeasureSequentialReadAsync(cancellationToken)
                .ConfigureAwait(false);

            _output.WriteErrorLine("[4/7] Measuring random write...");
            await session.MeasureRandomWriteAsync(cancellationToken)
                .ConfigureAwait(false);

            _output.WriteErrorLine("[5/7] Measuring random read...");
            await session.MeasureRandomReadAsync(cancellationToken)
                .ConfigureAwait(false);

            _output.WriteErrorLine("[6/7] Measuring completion queries...");
            var target = new InvocationTargetRequest(
                workspacePath,
                workspacePath,
                Path.GetFileName(databasePath),
                allowSavedSelection: false);
            completion = [.. await _completionProbe.MeasureAsync(
                target,
                cancellationToken).ConfigureAwait(false)];

            _output.WriteErrorLine("[7/7] Validating and cleaning up...");
            await session.ValidateAsync(cancellationToken).ConfigureAwait(false);
            storage = session.GetResult();
        }
        catch (Exception exception)
        {
            operationFailure = exception;
        }
        finally
        {
            if (session is not null)
            {
                try
                {
                    await session.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    cleanupFailure = exception;
                }
            }
        }

        var totalElapsed = Stopwatch.GetElapsedTime(totalStarted);
        if (operationFailure is not null)
        {
            WriteCleanupOutcome(databasePath, cleanupFailure);
            ExceptionDispatchInfo.Capture(operationFailure).Throw();
        }

        WriteReport(
            workspacePath,
            storage!,
            completion!,
            totalElapsed,
            cleanupFailure is null);
        if (cleanupFailure is not null)
        {
            _output.WriteErrorLine(
                "Warning: The temporary notebook could not be removed completely: " +
                databasePath);
            return CliCommandResult.Failure(
                CliErrorKind.Partial,
                "The benchmark completed, but cleanup was incomplete.",
                cleanupFailure,
                alreadyReported: true);
        }

        return CliCommandResult.Success();
    }

    internal static string CompletionGenerationCommand(
        string shell,
        int recommendationMilliseconds)
    {
        if (recommendationMilliseconds ==
            CompletionCandidateProvider.DefaultDeadlineMilliseconds)
        {
            return $"  mn completion {shell}";
        }

        return FormattableString.Invariant(
            $"  mn completion {shell} --query-deadline-ms {recommendationMilliseconds}");
    }

    private void WriteReport(
        string workspacePath,
        NotebookBenchmarkStorageResult storage,
        NotebookBenchmarkCompletionMeasurement[] completion,
        TimeSpan totalElapsed,
        bool cleanupSucceeded)
    {
        var recommendation = NotebookBenchmarkRecommendation.Select(
            completion.Select(result => result.Latency),
            out var observedMilliseconds);
        var fixture = storage.Fixture;
        _output.WriteLine("MemoriaNote notebook benchmark");
        _output.WriteLine($"Version: {CliProductVersion.InformationalVersion}");
        _output.WriteLine(
            $"Platform: {RuntimeInformation.OSDescription.Trim()} / " +
            $"{RuntimeInformation.ProcessArchitecture}");
        _output.WriteLine(
            $"Deployment: {(RuntimeFeature.IsDynamicCodeSupported ? "framework-dependent" : "native-aot")}");
        _output.WriteLine($"Workspace: {workspacePath}");
        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "Fixture: {0} ({1} pages, {2} bytes/page)",
            fixture.Identity,
            fixture.PageCount,
            fixture.BodySizeBytes));
        _output.WriteLine(string.Empty);
        _output.WriteLine("Storage");
        WriteThroughput("Sequential write", storage.SequentialWrite);
        WriteThroughput("Sequential read", storage.SequentialRead);
        WritePointMeasurement("Random write", storage.RandomWrite);
        WritePointMeasurement("Random read", storage.RandomRead);
        _output.WriteLine(string.Empty);
        _output.WriteLine("Completion query");
        foreach (var result in completion)
        {
            _output.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "  {0,-10} {1,3} candidates   first {2,8} ms   " +
                "p50 {3,8} ms   p95 {4,8} ms   max {5,8} ms",
                result.Name,
                result.CandidateCount,
                Milliseconds(result.Latency.First),
                Milliseconds(result.Latency.P50),
                Milliseconds(result.Latency.P95),
                Milliseconds(result.Latency.Maximum)));
        }

        _output.WriteLine(string.Empty);
        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "Observed completion latency: {0} ms " +
            "(maximum first sample or measured p95; 2x safety margin)",
            observedMilliseconds));
        if (recommendation.HasValue)
        {
            _output.WriteLine(FormattableString.Invariant(
                $"Recommended completion query deadline: {recommendation.Value} ms"));
            _output.WriteLine(string.Empty);
            _output.WriteLine("Regenerate each installed completion script with:");
            _output.WriteLine(CompletionGenerationCommand(
                "zsh",
                recommendation.Value));
            _output.WriteLine(CompletionGenerationCommand(
                "powershell",
                recommendation.Value));
        }
        else
        {
            _output.WriteLine(
                "No safe query deadline recommendation is available from this run.");
            _output.WriteLine(
                "The completion probe exceeded the supported 5,000 ms maximum.");
        }

        _output.WriteLine(string.Empty);
        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "Completed in {0:F2} s. {1}",
            totalElapsed.TotalSeconds,
            cleanupSucceeded
                ? "The temporary notebook was removed."
                : "The temporary notebook cleanup was incomplete."));
    }

    private void WriteThroughput(
        string name,
        NotebookBenchmarkStorageMeasurement measurement)
    {
        var seconds = measurement.Elapsed.TotalSeconds;
        var operationsPerSecond = seconds <= 0
            ? 0
            : measurement.OperationCount / seconds;
        var mebibytes = measurement.LogicalByteCount / (1024d * 1024d);
        var mebibytesPerSecond = seconds <= 0 ? 0 : mebibytes / seconds;
        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "  {0,-18} {1,5} ops   {2,7:F2} MiB   {3,8:F3} s   " +
            "{4,9:F1} ops/s   {5,8:F2} MiB/s",
            name,
            measurement.OperationCount,
            mebibytes,
            seconds,
            operationsPerSecond,
            mebibytesPerSecond));
    }

    private void WritePointMeasurement(
        string name,
        NotebookBenchmarkStorageMeasurement measurement)
    {
        var summary = NotebookBenchmarkStatistics.Calculate(
            measurement.OperationDurations);
        var operationsPerSecond = measurement.Elapsed.TotalSeconds <= 0
            ? 0
            : measurement.OperationCount / measurement.Elapsed.TotalSeconds;
        _output.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "  {0,-18} {1,5} ops   {2,8:F3} s   {3,9:F1} ops/s   " +
            "first {4,8} ms   p50 {5,8} ms   p95 {6,8} ms   max {7,8} ms",
            name,
            measurement.OperationCount,
            measurement.Elapsed.TotalSeconds,
            operationsPerSecond,
            Milliseconds(summary.First),
            Milliseconds(summary.P50),
            Milliseconds(summary.P95),
            Milliseconds(summary.Maximum)));
    }

    private static string Milliseconds(TimeSpan value) =>
        value.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture);

    private void WriteCleanupOutcome(string databasePath, Exception? cleanupFailure)
    {
        if (cleanupFailure is null)
        {
            _output.WriteErrorLine("Cleanup: The temporary notebook was removed.");
            return;
        }

        _output.WriteErrorLine("Cleanup warning: Some owned paths remain:");
        foreach (var path in OwnedFileSet(databasePath).Where(PathEntryExists))
            _output.WriteErrorLine("  " + path);
    }

    private static string CreateOwnedPath(string workspacePath)
    {
        for (var attempt = 0; attempt < OwnedPathAttempts; attempt++)
        {
            var path = Path.Combine(
                workspacePath,
                $"mn-benchmark-{Guid.NewGuid():N}.mnote");
            if (!OwnedFileSetExists(path))
                return path;
        }

        throw new IOException(
            "A unique temporary benchmark notebook path could not be allocated.");
    }

    private static bool OwnedFileSetExists(string databasePath)
    {
        foreach (var path in OwnedFileSet(databasePath))
        {
            if (PathEntryExists(path))
                return true;
        }

        return false;
    }

    private static string[] OwnedFileSet(string databasePath) =>
    [
        databasePath,
        databasePath + "-journal",
        databasePath + "-shm",
        databasePath + "-wal"
    ];

    private static bool PathEntryExists(string path)
    {
        var information = new FileInfo(path);
        information.Refresh();
        return information.Exists || information.LinkTarget is not null ||
            Directory.Exists(path);
    }
}
