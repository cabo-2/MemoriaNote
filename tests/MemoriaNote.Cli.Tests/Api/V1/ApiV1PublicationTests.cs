using System.Text;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies complete-document and NDJSON publication behavior.</summary>
[TestFixture]
public sealed class ApiV1PublicationTests
{
    /// <summary>Verifies a single response has exact UTF-8 framing.</summary>
    [Test]
    public async Task DocumentWriter_WritesCompactUtf8WithOneLineFeed()
    {
        using var temporaryFiles = CreateTemporaryFileStore(out var temporaryDirectory);
        try
        {
            var writer = new ApiV1DocumentWriter(temporaryFiles);
            using var output = new MemoryStream();
            var response = SuccessResponse();

            await writer.WriteAsync(
                output,
                response,
                ApiV1JsonSerializerContext.Default.EmptyDataResponse);

            var bytes = output.ToArray();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(bytes, Is.Not.Empty);
                Assert.That(bytes[0], Is.EqualTo((byte)'{'));
                Assert.That(bytes.Take(3), Is.Not.EqualTo(new byte[] { 0xef, 0xbb, 0xbf }));
                Assert.That(bytes[^1], Is.EqualTo((byte)'\n'));
                Assert.That(bytes[^2], Is.EqualTo((byte)'}'));
                Assert.That(Encoding.UTF8.GetString(bytes), Does.Not.Contain("\r"));
                Assert.That(Directory.EnumerateFiles(temporaryDirectory), Is.Empty);
            }
        }
        finally
        {
            DeleteDirectory(temporaryDirectory);
        }
    }

    /// <summary>Verifies large documents spill to a leased file and clean it up.</summary>
    [Test]
    public async Task DocumentWriter_OverThreshold_UsesAndReleasesTemporaryFile()
    {
        using var temporaryFiles = CreateTemporaryFileStore(out var temporaryDirectory);
        try
        {
            var writer = new ApiV1DocumentWriter(temporaryFiles, memoryThreshold: 1);
            using var output = new MemoryStream();

            await writer.WriteAsync(
                output,
                SuccessResponse(),
                ApiV1JsonSerializerContext.Default.EmptyDataResponse);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(output.Length, Is.GreaterThan(1));
                Assert.That(Directory.EnumerateFiles(temporaryDirectory), Is.Empty);
            }
        }
        finally
        {
            DeleteDirectory(temporaryDirectory);
        }
    }

    /// <summary>Verifies serialization failure does not publish an incomplete document.</summary>
    [Test]
    public void DocumentWriter_SerializationFailure_LeavesOutputEmpty()
    {
        using var temporaryFiles = CreateTemporaryFileStore(out var temporaryDirectory);
        try
        {
            var writer = new ApiV1DocumentWriter(temporaryFiles, memoryThreshold: 1);
            using var output = new MemoryStream();
            var response = new ApiV1Response<ApiV1EmptyData>(
                ApiV1OperationCatalog.WorkspaceStatus,
                ApiV1Outcome.Failure,
                ApiV1ExitStatus.Validation,
                data: null,
                error: new ApiV1Error(
                    ApiV1ErrorRegistry.RequestInvalid,
                    new UnsupportedTestDetails()));

            Assert.That(
                async () => await writer.WriteAsync(
                    output,
                    response,
                    ApiV1JsonSerializerContext.Default.EmptyDataResponse),
                Throws.InstanceOf<NotSupportedException>());
            using (Assert.EnterMultipleScope())
            {
                Assert.That(output.Length, Is.Zero);
                Assert.That(Directory.EnumerateFiles(temporaryDirectory), Is.Empty);
            }
        }
        finally
        {
            DeleteDirectory(temporaryDirectory);
        }
    }

    /// <summary>Verifies cancellation before serialization publishes no document.</summary>
    [Test]
    public void DocumentWriter_PreCanceled_LeavesOutputEmptyAndCleansSpool()
    {
        using var temporaryFiles = CreateTemporaryFileStore(out var temporaryDirectory);
        try
        {
            var writer = new ApiV1DocumentWriter(temporaryFiles, memoryThreshold: 1);
            using var output = new MemoryStream();
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Assert.That(
                async () => await writer.WriteAsync(
                    output,
                    SuccessResponse(),
                    ApiV1JsonSerializerContext.Default.EmptyDataResponse,
                    cancellation.Token),
                Throws.InstanceOf<OperationCanceledException>());
            using (Assert.EnterMultipleScope())
            {
                Assert.That(output.Length, Is.Zero);
                Assert.That(Directory.EnumerateFiles(temporaryDirectory), Is.Empty);
            }
        }
        finally
        {
            DeleteDirectory(temporaryDirectory);
        }
    }

    /// <summary>Verifies items are sequenced and flushed before the terminal result.</summary>
    [Test]
    public async Task StreamWriter_WritesSequencedItemsAndOneTerminalResult()
    {
        using var output = new FlushTrackingStream();
        var writer = CreateStreamWriter(output);

        await writer.WriteItemAsync(new ApiV1EmptyData());
        await writer.WriteItemAsync(new ApiV1EmptyData());
        await writer.WriteResultAsync(
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            hasMore: false);

        var lines = Encoding.UTF8.GetString(output.ToArray()).Split('\n');
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(4));
            Assert.That(lines[^1], Is.Empty);
            Assert.That(lines[0], Does.Contain("\"sequence\":1"));
            Assert.That(lines[1], Does.Contain("\"sequence\":2"));
            Assert.That(lines[2], Does.Contain("\"record\":\"result\""));
            Assert.That(lines[2], Does.Contain("\"emittedCount\":2"));
            Assert.That(output.FlushCount, Is.EqualTo(3));
            Assert.That(writer.EmittedCount, Is.EqualTo(2));
            Assert.That(writer.TerminalWritten, Is.True);
        }
    }

    /// <summary>Verifies an empty stream still emits one terminal result.</summary>
    [Test]
    public async Task StreamWriter_ZeroItems_WritesTerminalResult()
    {
        using var output = new FlushTrackingStream();
        var writer = CreateStreamWriter(output);

        await writer.WriteResultAsync(
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            hasMore: false);

        var text = Encoding.UTF8.GetString(output.ToArray());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text.Count(character => character == '\n'), Is.EqualTo(1));
            Assert.That(text, Does.Contain("\"emittedCount\":0"));
            Assert.That(output.FlushCount, Is.EqualTo(1));
        }
    }

    /// <summary>Verifies failures after publication require a matching partial terminal.</summary>
    [Test]
    public async Task StreamWriter_AfterItem_RequiresMatchingPartialResult()
    {
        using var output = new FlushTrackingStream();
        var writer = CreateStreamWriter(output);
        await writer.WriteItemAsync(new ApiV1EmptyData());

        Assert.That(
            async () => await writer.WriteResultAsync(
                ApiV1Outcome.Failure,
                ApiV1ExitStatus.Storage,
                hasMore: false,
                new ApiV1Error(
                    ApiV1ErrorRegistry.StorageFailure,
                    new ApiV1StorageFailureDetails())),
            Throws.InvalidOperationException);

        await writer.WriteResultAsync(
            ApiV1Outcome.Partial,
            ApiV1ExitStatus.Partial,
            hasMore: true,
            new ApiV1Error(
                ApiV1ErrorRegistry.OperationPartial,
                new ApiV1PartialStreamDetails(1, "storage.failure")));

        Assert.That(writer.TerminalWritten, Is.True);
    }

    /// <summary>Verifies a partial terminal count must match published items.</summary>
    [Test]
    public async Task StreamWriter_PartialCountMismatch_IsRejectedWithoutTerminal()
    {
        using var output = new FlushTrackingStream();
        var writer = CreateStreamWriter(output);
        await writer.WriteItemAsync(new ApiV1EmptyData());

        Assert.That(
            async () => await writer.WriteResultAsync(
                ApiV1Outcome.Partial,
                ApiV1ExitStatus.Partial,
                hasMore: true,
                new ApiV1Error(
                    ApiV1ErrorRegistry.OperationPartial,
                    new ApiV1PartialStreamDetails(0, "storage.failure"))),
            Throws.ArgumentException);
        Assert.That(writer.TerminalWritten, Is.False);
    }

    /// <summary>Verifies cancellation before an item leaves the stream untouched.</summary>
    [Test]
    public void StreamWriter_PreCanceledItem_WritesNothing()
    {
        using var output = new FlushTrackingStream();
        var writer = CreateStreamWriter(output);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await writer.WriteItemAsync(
                new ApiV1EmptyData(),
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(output.Length, Is.Zero);
            Assert.That(writer.EmittedCount, Is.Zero);
            Assert.That(writer.TerminalWritten, Is.False);
        }
    }

    /// <summary>Verifies records cannot be written after terminal completion.</summary>
    [Test]
    public async Task StreamWriter_AfterTerminal_RejectsFurtherRecords()
    {
        using var output = new FlushTrackingStream();
        var writer = CreateStreamWriter(output);
        await writer.WriteResultAsync(
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            hasMore: false);

        Assert.That(
            async () => await writer.WriteItemAsync(new ApiV1EmptyData()),
            Throws.InvalidOperationException);
        Assert.That(
            async () => await writer.WriteResultAsync(
                ApiV1Outcome.Success,
                ApiV1ExitStatus.Success,
                hasMore: false),
            Throws.InvalidOperationException);
    }

    private static ApiV1Response<ApiV1EmptyData> SuccessResponse() => new(
        ApiV1OperationCatalog.WorkspaceStatus,
        ApiV1Outcome.Success,
        ApiV1ExitStatus.Success,
        new ApiV1EmptyData());

    private static ApiV1StreamWriter<ApiV1EmptyData> CreateStreamWriter(Stream output) =>
        new(
            output,
            ApiV1OperationCatalog.PagesList,
            ApiV1JsonSerializerContext.Default.EmptyDataStreamItem,
            ApiV1JsonSerializerContext.Default.ApiV1StreamResult);

    private static TemporaryFileStore CreateTemporaryFileStore(out string directory)
    {
        directory = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.ApiV1PublicationTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return new TemporaryFileStore(directory);
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    private sealed class UnsupportedTestDetails : ApiV1Details;

    private sealed class FlushTrackingStream : MemoryStream
    {
        internal int FlushCount { get; private set; }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            FlushCount++;
            return base.FlushAsync(cancellationToken);
        }
    }
}
