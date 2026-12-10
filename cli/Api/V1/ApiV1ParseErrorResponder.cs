#nullable enable

using System;
using System.CommandLine;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Publishes request validation failures after an API leaf is identified.</summary>
internal sealed class ApiV1ParseErrorResponder
{
    private readonly ApiV1DocumentWriter _writer;

    internal ApiV1ParseErrorResponder(ApiV1DocumentWriter writer)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    internal async Task<int?> TryWriteAsync(
        ParseResult parseResult,
        ApiV1OperationRegistry registry,
        TextWriter output,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parseResult);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(output);
        if (parseResult.Errors.Count == 0 ||
            !registry.TryGetOperation(
                parseResult.CommandResult.Command,
                out var operation))
        {
            return null;
        }

        var definition = ApiV1ErrorRegistry.RequestInvalid;
        var response = new ApiV1Response<ApiV1EmptyData>(
            operation!,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data: null,
            error: new ApiV1Error(definition, new ApiV1RequestInvalidDetails()));
        await _writer.WriteAsync(
                output,
                response,
                ApiV1JsonSerializerContext.Default.EmptyDataResponse,
                cancellationToken)
            .ConfigureAwait(false);
        return (int)definition.ExitStatus;
    }
}
