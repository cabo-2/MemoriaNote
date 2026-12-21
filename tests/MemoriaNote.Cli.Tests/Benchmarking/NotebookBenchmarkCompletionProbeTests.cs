using MemoriaNote.Cli.Benchmarking;
using MemoriaNote.Cli.Operations;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Benchmarking;

/// <summary>Verifies completion benchmark sampling and candidate validation.</summary>
[TestFixture]
public sealed class NotebookBenchmarkCompletionProbeTests
{
    /// <summary>Verifies first, warm-up, and measured samples all use fixed queries.</summary>
    [Test]
    public async Task MeasureAsync_ValidCandidates_CollectsRequiredSamples()
    {
        var query = new RecordingQuery();
        var probe = new NotebookBenchmarkCompletionProbe(query);

        var result = await probe.MeasureAsync(
            new InvocationTargetRequest(
                Directory.GetCurrentDirectory(),
                Directory.GetCurrentDirectory(),
                "fixture.mnote",
                allowSavedSelection: false),
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Has.Count.EqualTo(3));
            Assert.That(query.PageNameCalls, Is.EqualTo(13));
            Assert.That(query.PageIdCalls, Is.EqualTo(13));
            Assert.That(query.TagCalls, Is.EqualTo(13));
            Assert.That(result.Select(value => value.CandidateCount),
                Is.EqualTo(new[] { 100, 100, 16 }));
        }
    }

    /// <summary>Verifies an unexpected candidate invalidates the probe.</summary>
    [Test]
    public void MeasureAsync_CandidateMismatch_RejectsRun()
    {
        var query = new RecordingQuery { ReturnInvalidPageName = true };
        var probe = new NotebookBenchmarkCompletionProbe(query);

        Assert.That(
            async () => await probe.MeasureAsync(
                new InvocationTargetRequest(
                    Directory.GetCurrentDirectory(),
                    Directory.GetCurrentDirectory(),
                    "fixture.mnote",
                    allowSavedSelection: false),
                CancellationToken.None),
            Throws.InstanceOf<InvalidOperationException>());
    }

    private sealed class RecordingQuery : INotebookBenchmarkCompletionQuery
    {
        internal int PageNameCalls { get; private set; }

        internal int PageIdCalls { get; private set; }

        internal int TagCalls { get; private set; }

        internal bool ReturnInvalidPageName { get; init; }

        public Task<IReadOnlyList<string>> QueryPageNamesAsync(
            InvocationTargetRequest target,
            CancellationToken cancellationToken)
        {
            PageNameCalls++;
            IReadOnlyList<string> values = ReturnInvalidPageName
                ? ["unexpected"]
                : Enumerable.Range(0, 100)
                    .Select(index => $"benchmark-page-{index:D6}")
                    .ToArray();
            return Task.FromResult(values);
        }

        public Task<IReadOnlyList<string>> QueryPageIdsAsync(
            InvocationTargetRequest target,
            CancellationToken cancellationToken)
        {
            PageIdCalls++;
            return Task.FromResult<IReadOnlyList<string>>(
                Enumerable.Range(0, 100)
                    .Select(index =>
                        "00000000-0000-4000-8000-" +
                        (index + 1).ToString("x12"))
                    .ToArray());
        }

        public Task<IReadOnlyList<string>> QueryTagsAsync(
            InvocationTargetRequest target,
            CancellationToken cancellationToken)
        {
            TagCalls++;
            return Task.FromResult<IReadOnlyList<string>>(
                Enumerable.Range(0, 16)
                    .Select(index => $"benchmark-tag-{index:D2}")
                    .ToArray());
        }
    }
}
