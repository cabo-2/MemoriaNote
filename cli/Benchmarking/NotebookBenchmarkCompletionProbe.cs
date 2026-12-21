#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;

namespace MemoriaNote.Cli.Benchmarking;

internal sealed record NotebookBenchmarkCompletionMeasurement(
    string Name,
    int CandidateCount,
    NotebookBenchmarkLatencySummary Latency);

internal interface INotebookBenchmarkCompletionQuery
{
    Task<IReadOnlyList<string>> QueryPageNamesAsync(
        InvocationTargetRequest target,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> QueryPageIdsAsync(
        InvocationTargetRequest target,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> QueryTagsAsync(
        InvocationTargetRequest target,
        CancellationToken cancellationToken);
}

internal sealed class ProductionNotebookBenchmarkCompletionQuery :
    INotebookBenchmarkCompletionQuery
{
    private static readonly TimeSpan MeasurementDeadline = TimeSpan.FromSeconds(5);
    private readonly SharedReadOperationFacade _reads;

    internal ProductionNotebookBenchmarkCompletionQuery(
        SharedReadOperationFacade reads)
    {
        _reads = reads ?? throw new ArgumentNullException(nameof(reads));
    }

    public async Task<IReadOnlyList<string>> QueryPageNamesAsync(
        InvocationTargetRequest target,
        CancellationToken cancellationToken)
    {
        var result = await _reads.QueryPageCandidatesAsync(
                target,
                new NotebookPageCandidateQueryRequest(
                    "benchmark-page-",
                    NotebookPageCandidatePrefixKind.Name,
                    tagFilter: null,
                    NotebookPageCandidateQueryRequest.MaximumLimit,
                    MeasurementDeadline),
                cancellationToken)
            .ConfigureAwait(false);
        return RequireSuccess(result)
            .Select(candidate => candidate.Name)
            .ToArray();
    }

    public async Task<IReadOnlyList<string>> QueryPageIdsAsync(
        InvocationTargetRequest target,
        CancellationToken cancellationToken)
    {
        var result = await _reads.QueryPageCandidatesAsync(
                target,
                new NotebookPageCandidateQueryRequest(
                    "00000000000040008000",
                    NotebookPageCandidatePrefixKind.PageId,
                    tagFilter: null,
                    NotebookPageCandidateQueryRequest.MaximumLimit,
                    MeasurementDeadline),
                cancellationToken)
            .ConfigureAwait(false);
        return RequireSuccess(result)
            .Select(candidate => candidate.PageId.ToString())
            .ToArray();
    }

    public async Task<IReadOnlyList<string>> QueryTagsAsync(
        InvocationTargetRequest target,
        CancellationToken cancellationToken)
    {
        var result = await _reads.QueryTagCandidatesAsync(
                target,
                new NotebookTagCandidateQueryRequest(
                    "benchmark-tag-",
                    NotebookTagCandidateQueryRequest.MaximumLimit,
                    MeasurementDeadline),
                cancellationToken)
            .ConfigureAwait(false);
        return RequireSuccess(result)
            .Select(candidate => candidate.Label)
            .ToArray();
    }

    private static T RequireSuccess<T>(InvocationResult<T> result)
    {
        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(
                "The production completion query did not return a valid result.");
        }

        return result.Value!;
    }
}

internal sealed class NotebookBenchmarkCompletionProbe
{
    internal const int WarmupCount = 2;
    internal const int MeasuredSampleCount = 10;

    private readonly INotebookBenchmarkCompletionQuery _query;

    internal NotebookBenchmarkCompletionProbe(
        INotebookBenchmarkCompletionQuery query)
    {
        _query = query ?? throw new ArgumentNullException(nameof(query));
    }

    internal async Task<IReadOnlyList<NotebookBenchmarkCompletionMeasurement>>
        MeasureAsync(
            InvocationTargetRequest target,
            CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var measurements = new[]
        {
            await MeasureScenarioAsync(
                "Page name",
                request => _query.QueryPageNamesAsync(request, cancellationToken),
                ExpectedPageNames(),
                target,
                cancellationToken).ConfigureAwait(false),
            await MeasureScenarioAsync(
                "Page ID",
                request => _query.QueryPageIdsAsync(request, cancellationToken),
                ExpectedPageIds(),
                target,
                cancellationToken).ConfigureAwait(false),
            await MeasureScenarioAsync(
                "Tag",
                request => _query.QueryTagsAsync(request, cancellationToken),
                ExpectedTags(),
                target,
                cancellationToken).ConfigureAwait(false)
        };
        return Array.AsReadOnly(measurements);
    }

    private static async Task<NotebookBenchmarkCompletionMeasurement>
        MeasureScenarioAsync(
            string name,
            Func<InvocationTargetRequest, Task<IReadOnlyList<string>>> query,
            IReadOnlyList<string> expected,
            InvocationTargetRequest target,
            CancellationToken cancellationToken)
    {
        var first = await MeasureOnceAsync(
            query,
            expected,
            target,
            cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < WarmupCount; index++)
        {
            await MeasureOnceAsync(
                query,
                expected,
                target,
                cancellationToken).ConfigureAwait(false);
        }

        var measured = new TimeSpan[MeasuredSampleCount];
        for (var index = 0; index < measured.Length; index++)
        {
            measured[index] = await MeasureOnceAsync(
                query,
                expected,
                target,
                cancellationToken).ConfigureAwait(false);
        }

        var ordered = measured.OrderBy(value => value).ToArray();
        return new NotebookBenchmarkCompletionMeasurement(
            name,
            expected.Count,
            new NotebookBenchmarkLatencySummary(
                first,
                NotebookBenchmarkStatistics.NearestRank(ordered, 0.50m),
                NotebookBenchmarkStatistics.NearestRank(ordered, 0.95m),
                ordered[^1]));
    }

    private static async Task<TimeSpan> MeasureOnceAsync(
        Func<InvocationTargetRequest, Task<IReadOnlyList<string>>> query,
        IReadOnlyList<string> expected,
        InvocationTargetRequest target,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var started = Stopwatch.GetTimestamp();
        var actual = await query(target).ConfigureAwait(false);
        var elapsed = Stopwatch.GetElapsedTime(started);
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                "The completion probe returned unexpected candidates.");
        }

        return elapsed;
    }

    private static IReadOnlyList<string> ExpectedPageNames() =>
        Enumerable.Range(0, 100)
            .Select(index => $"benchmark-page-{index:D6}")
            .ToArray();

    private static IReadOnlyList<string> ExpectedPageIds() =>
        Enumerable.Range(0, 100)
            .Select(index =>
                "00000000-0000-4000-8000-" + (index + 1).ToString("x12"))
            .ToArray();

    private static IReadOnlyList<string> ExpectedTags() =>
        Enumerable.Range(0, 16)
            .Select(index => $"benchmark-tag-{index:D2}")
            .ToArray();
}
