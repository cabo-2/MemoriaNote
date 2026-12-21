using MemoriaNote.Cli.Benchmarking;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Benchmarking;

/// <summary>Verifies notebook benchmark statistics and recommendation policy.</summary>
[TestFixture]
public sealed class NotebookBenchmarkStatisticsTests
{
    /// <summary>Verifies nearest-rank percentile selection.</summary>
    [Test]
    public void Calculate_TenSamples_UsesNearestRank()
    {
        var samples = Enumerable.Range(1, 10)
            .Reverse()
            .Select(value => TimeSpan.FromMilliseconds(value))
            .ToArray();

        var result = NotebookBenchmarkStatistics.Calculate(samples);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.First, Is.EqualTo(TimeSpan.FromMilliseconds(10)));
            Assert.That(result.P50, Is.EqualTo(TimeSpan.FromMilliseconds(5)));
            Assert.That(result.P95, Is.EqualTo(TimeSpan.FromMilliseconds(10)));
            Assert.That(result.Maximum, Is.EqualTo(TimeSpan.FromMilliseconds(10)));
        }
    }

    /// <summary>Verifies safety margin and every recommendation bucket boundary.</summary>
    [TestCase(100.0, 200)]
    [TestCase(100.1, 300)]
    [TestCase(150.0, 300)]
    [TestCase(150.1, 500)]
    [TestCase(250.0, 500)]
    [TestCase(250.1, 1000)]
    [TestCase(500.0, 1000)]
    [TestCase(500.1, 2000)]
    [TestCase(1000.0, 2000)]
    [TestCase(1000.1, 5000)]
    [TestCase(2500.0, 5000)]
    [TestCase(2500.1, null)]
    public void Select_ObservedLatency_UsesSmallestSafeBucket(
        double observed,
        int? expected)
    {
        var summary = new NotebookBenchmarkLatencySummary(
            TimeSpan.FromMilliseconds(observed),
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(observed),
            TimeSpan.FromMilliseconds(observed));

        var result = NotebookBenchmarkRecommendation.Select([summary], out _);

        Assert.That(result, Is.EqualTo(expected));
    }
}
