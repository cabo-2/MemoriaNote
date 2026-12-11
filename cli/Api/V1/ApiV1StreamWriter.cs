#nullable enable

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Writes one flushed NDJSON item sequence followed by one terminal result.</summary>
internal sealed class ApiV1StreamWriter<TData>
    where TData : class
{
    private static readonly byte[] LineFeed = [(byte)'\n'];

    private readonly Stream? _output;
    private readonly TextWriter? _textOutput;
    private readonly string _operation;
    private readonly JsonTypeInfo<ApiV1StreamItem<TData>> _itemTypeInfo;
    private readonly JsonTypeInfo<ApiV1StreamResult> _resultTypeInfo;
    private long _emittedCount;
    private bool _terminalWritten;

    internal ApiV1StreamWriter(
        Stream output,
        string operation,
        JsonTypeInfo<ApiV1StreamItem<TData>> itemTypeInfo,
        JsonTypeInfo<ApiV1StreamResult> resultTypeInfo)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        if (!output.CanWrite)
            throw new ArgumentException("The API output stream must be writable.", nameof(output));
        if (!ApiV1OperationCatalog.IsCovered(operation))
            throw new ArgumentException("A covered API v1 operation is required.", nameof(operation));

        _operation = operation;
        _itemTypeInfo = itemTypeInfo ?? throw new ArgumentNullException(nameof(itemTypeInfo));
        _resultTypeInfo = resultTypeInfo ?? throw new ArgumentNullException(nameof(resultTypeInfo));
    }

    internal ApiV1StreamWriter(
        TextWriter output,
        string operation,
        JsonTypeInfo<ApiV1StreamItem<TData>> itemTypeInfo,
        JsonTypeInfo<ApiV1StreamResult> resultTypeInfo)
    {
        _textOutput = output ?? throw new ArgumentNullException(nameof(output));
        if (!ApiV1OperationCatalog.IsCovered(operation))
            throw new ArgumentException("A covered API v1 operation is required.", nameof(operation));

        _operation = operation;
        _itemTypeInfo = itemTypeInfo ?? throw new ArgumentNullException(nameof(itemTypeInfo));
        _resultTypeInfo = resultTypeInfo ?? throw new ArgumentNullException(nameof(resultTypeInfo));
    }

    internal long EmittedCount => _emittedCount;

    internal bool TerminalWritten => _terminalWritten;

    internal async Task WriteItemAsync(
        TData data,
        CancellationToken cancellationToken = default)
    {
        ThrowIfTerminalWritten();
        var item = new ApiV1StreamItem<TData>(
            _operation,
            checked(_emittedCount + 1),
            data);
        await WriteRecordAsync(item, _itemTypeInfo, cancellationToken)
            .ConfigureAwait(false);
        _emittedCount++;
    }

    internal async Task WriteResultAsync(
        ApiV1Outcome outcome,
        ApiV1ExitStatus exitStatus,
        bool hasMore,
        ApiV1Error? error = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfTerminalWritten();
        if (_emittedCount > 0 &&
            outcome is ApiV1Outcome.Failure or ApiV1Outcome.Canceled)
        {
            throw new InvalidOperationException(
                "A stream that published items must terminate with success or partial.");
        }

        if (outcome == ApiV1Outcome.Partial)
        {
            if (error?.Details is not ApiV1PartialStreamDetails partial ||
                partial.EmittedCount != _emittedCount)
            {
                throw new ArgumentException(
                    "A partial stream error must contain the emitted item count.",
                    nameof(error));
            }
        }

        var result = new ApiV1StreamResult(
            _operation,
            outcome,
            exitStatus,
            _emittedCount,
            hasMore,
            error: error);
        await WriteRecordAsync(result, _resultTypeInfo, cancellationToken)
            .ConfigureAwait(false);
        _terminalWritten = true;
    }

    private async Task WriteRecordAsync<TRecord>(
        TRecord record,
        JsonTypeInfo<TRecord> typeInfo,
        CancellationToken cancellationToken)
        where TRecord : class
    {
        if (_textOutput is not null)
        {
            var json = JsonSerializer.Serialize(record, typeInfo);
            await _textOutput.WriteAsync(json.AsMemory(), cancellationToken)
                .ConfigureAwait(false);
            await _textOutput.WriteAsync("\n".AsMemory(), cancellationToken)
                .ConfigureAwait(false);
            await _textOutput.FlushAsync(CancellationToken.None).ConfigureAwait(false);
            return;
        }

        using var line = new MemoryStream();
        await JsonSerializer.SerializeAsync(
                line,
                record,
                typeInfo,
                cancellationToken)
            .ConfigureAwait(false);
        await line.WriteAsync(LineFeed, cancellationToken).ConfigureAwait(false);
        line.Position = 0;
        await line.CopyToAsync(_output!, CancellationToken.None).ConfigureAwait(false);
        await _output!.FlushAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private void ThrowIfTerminalWritten()
    {
        if (_terminalWritten)
            throw new InvalidOperationException("The stream terminal result was already written.");
    }
}
