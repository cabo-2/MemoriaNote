#nullable enable

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Publishes only complete API v1 JSON documents to standard output.</summary>
internal sealed class ApiV1DocumentWriter
{
    internal const int DefaultMemoryThreshold = 1024 * 1024;
    private static readonly byte[] LineFeed = [(byte)'\n'];

    private readonly ITemporaryFileStore _temporaryFileStore;
    private readonly long _memoryThreshold;

    internal ApiV1DocumentWriter(
        ITemporaryFileStore temporaryFileStore,
        long memoryThreshold = DefaultMemoryThreshold)
    {
        _temporaryFileStore = temporaryFileStore ??
            throw new ArgumentNullException(nameof(temporaryFileStore));
        if (memoryThreshold < 0)
            throw new ArgumentOutOfRangeException(nameof(memoryThreshold));

        _memoryThreshold = memoryThreshold;
    }

    internal async Task WriteAsync<TData>(
        Stream output,
        ApiV1Response<TData> response,
        JsonTypeInfo<ApiV1Response<TData>> typeInfo,
        CancellationToken cancellationToken = default)
        where TData : class
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(typeInfo);
        if (!output.CanWrite)
            throw new ArgumentException("The API output stream must be writable.", nameof(output));

        using var spool = new ApiV1DocumentSpool(
            _temporaryFileStore,
            _memoryThreshold);
        await JsonSerializer.SerializeAsync(
                spool,
                response,
                typeInfo,
                cancellationToken)
            .ConfigureAwait(false);
        await spool.WriteAsync(LineFeed, cancellationToken).ConfigureAwait(false);
        await spool.FlushAsync(cancellationToken).ConfigureAwait(false);
        spool.Position = 0;
        await spool.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
