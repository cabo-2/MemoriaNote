using MemoriaNote.Diagnostics;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Diagnostics;

/// <summary>Verifies the bounded storage workload with a small test fixture.</summary>
[TestFixture]
public sealed class NotebookBenchmarkStorageSessionTests
{
    /// <summary>Verifies every storage phase, integrity validation, and cleanup.</summary>
    [Test]
    public async Task SmallFixture_ExecutesEveryPhaseAndRemovesOwnedNotebook()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "MemoriaNote.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "mn-benchmark-test.mnote");
        try
        {
            var settings = new NotebookBenchmarkFixtureSettings(
                "notebook-benchmark-test",
                PageCount: 12,
                BodySizeBytes: 64,
                RandomWriteCount: 4,
                RandomReadCount: 8,
                TagCount: 3);
            await using (var session = await NotebookBenchmarkStorageSession.CreateAsync(
                databasePath,
                settings))
            {
                var sequentialRead = await session.MeasureSequentialReadAsync();
                var randomWrite = await session.MeasureRandomWriteAsync();
                var randomRead = await session.MeasureRandomReadAsync();
                await session.ValidateAsync();
                var result = session.GetResult();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(File.Exists(databasePath), Is.True);
                    Assert.That(result.SequentialWrite.OperationCount, Is.EqualTo(12));
                    Assert.That(sequentialRead.LogicalByteCount, Is.EqualTo(12 * 64));
                    Assert.That(randomWrite.OperationDurations, Has.Count.EqualTo(4));
                    Assert.That(randomRead.OperationDurations, Has.Count.EqualTo(8));
                    Assert.That(result.Fixture.TagCount, Is.EqualTo(3));
                }
            }

            Assert.That(File.Exists(databasePath), Is.False);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Verifies cancellation cleans unpublished private output.</summary>
    [Test]
    public void CanceledCreation_DoesNotPublishDestination()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "MemoriaNote.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "mn-benchmark-test.mnote");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            Assert.That(
                async () => await NotebookBenchmarkStorageSession.CreateAsync(
                    databasePath,
                    new NotebookBenchmarkFixtureSettings(
                        "canceled",
                        4,
                        16,
                        1,
                        1,
                        1),
                    cancellation.Token),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(File.Exists(databasePath), Is.False);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
