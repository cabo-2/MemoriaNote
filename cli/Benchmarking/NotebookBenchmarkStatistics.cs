#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace MemoriaNote.Cli.Benchmarking;

internal sealed record NotebookBenchmarkLatencySummary(
    TimeSpan First,
    TimeSpan P50,
    TimeSpan P95,
    TimeSpan Maximum);

internal static class NotebookBenchmarkStatistics
{
    internal static NotebookBenchmarkLatencySummary Calculate(
        IReadOnlyList<TimeSpan> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0)
            throw new ArgumentException("At least one sample is required.", nameof(samples));
        if (samples.Any(sample => sample < TimeSpan.Zero))
            throw new ArgumentException("Samples cannot be negative.", nameof(samples));

        var ordered = samples.OrderBy(sample => sample).ToArray();
        return new NotebookBenchmarkLatencySummary(
            samples[0],
            NearestRank(ordered, 0.50m),
            NearestRank(ordered, 0.95m),
            ordered[^1]);
    }

    internal static TimeSpan NearestRank(
        IReadOnlyList<TimeSpan> ordered,
        decimal percentile)
    {
        var rank = (int)Math.Ceiling(percentile * ordered.Count);
        return ordered[rank - 1];
    }
}

internal static class NotebookBenchmarkRecommendation
{
    internal static readonly int[] Buckets = [200, 300, 500, 1000, 2000, 5000];

    internal static int? Select(
        IEnumerable<NotebookBenchmarkLatencySummary> scenarios,
        out long observedMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(scenarios);
        var values = scenarios.ToArray();
        if (values.Length == 0)
            throw new ArgumentException("At least one scenario is required.", nameof(scenarios));

        observedMilliseconds = values
            .SelectMany(value => new[] { value.First, value.P95 })
            .Select(CeilingMilliseconds)
            .Max();
        var required = checked(observedMilliseconds * 2);
        return Buckets.Cast<int?>().FirstOrDefault(bucket => bucket >= required);
    }

    internal static long CeilingMilliseconds(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (long)Math.Ceiling(value.TotalMilliseconds);
    }
}
