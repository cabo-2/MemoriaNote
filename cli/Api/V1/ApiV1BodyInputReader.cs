#nullable enable

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Cli.Commands;

namespace MemoriaNote.Cli.Api.V1;

internal sealed class ApiV1BodyInputReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    private readonly IBinaryStandardInput _input;

    internal ApiV1BodyInputReader(IBinaryStandardInput input)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
    }

    internal async Task<ApiV1BodyInputResult> ReadAsync(
        CancellationToken cancellationToken)
    {
        if (_input.IsTerminal)
            return ApiV1BodyInputResult.Terminal();

        using var buffer = new MemoryStream();
        await _input.Stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
        if (bytes.StartsWith(Encoding.UTF8.Preamble))
            return ApiV1BodyInputResult.InvalidEncoding();

        try
        {
            return ApiV1BodyInputResult.Succeeded(StrictUtf8.GetString(bytes));
        }
        catch (DecoderFallbackException)
        {
            return ApiV1BodyInputResult.InvalidEncoding();
        }
    }
}

internal sealed record ApiV1BodyInputResult(
    string? Body,
    ApiV1ErrorDefinition? Error)
{
    internal static ApiV1BodyInputResult Succeeded(string body) => new(body, null);

    internal static ApiV1BodyInputResult Terminal() =>
        new(null, ApiV1ErrorRegistry.RequestStdinTerminal);

    internal static ApiV1BodyInputResult InvalidEncoding() =>
        new(null, ApiV1ErrorRegistry.RequestInvalidEncoding);
}
