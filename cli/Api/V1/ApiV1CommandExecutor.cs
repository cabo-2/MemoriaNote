#nullable enable

using System;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Maps unhandled operation failures and publishes one complete API response.</summary>
internal sealed class ApiV1CommandExecutor
{
    private readonly ApiV1DocumentWriter _writer;
    private readonly ILogger<ApiV1CommandExecutor> _logger;

    internal ApiV1CommandExecutor(
        ApiV1DocumentWriter writer,
        ILogger<ApiV1CommandExecutor> logger)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    internal async Task<int> ExecuteAsync<TData>(
        string operation,
        TextWriter output,
        JsonTypeInfo<ApiV1Response<TData>> typeInfo,
        Func<CancellationToken, Task<ApiV1Response<TData>>> body,
        CancellationToken cancellationToken)
        where TData : class
    {
        if (!ApiV1OperationCatalog.IsCovered(operation))
        {
            throw new ArgumentOutOfRangeException(
                nameof(operation),
                operation,
                "The operation is not part of API v1 coverage.");
        }
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(typeInfo);
        ArgumentNullException.ThrowIfNull(body);

        ApiV1Response<TData> response;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            response = await body(cancellationToken).ConfigureAwait(false) ??
                throw new InvalidOperationException(
                    "The API operation returned no response.");
            if (!string.Equals(
                response.Operation,
                operation,
                StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The API response operation does not match the registered leaf.");
            }
        }
        catch (Exception exception)
        {
            response = MapFailure<TData>(
                operation,
                exception,
                cancellationToken.IsCancellationRequested);
        }

        try
        {
            await _writer.WriteAsync(
                    output,
                    response,
                    typeInfo,
                    response.Outcome == ApiV1Outcome.Canceled
                        ? CancellationToken.None
                        : cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            response = MapFailure<TData>(
                operation,
                new OperationCanceledException(cancellationToken),
                cancellationRequested: true);
            await _writer.WriteAsync(
                    output,
                    response,
                    typeInfo,
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        return response.ExitStatus;
    }

    private ApiV1Response<TData> MapFailure<TData>(
        string operation,
        Exception exception,
        bool cancellationRequested)
        where TData : class
    {
        ApiV1ErrorDefinition definition;
        ApiV1Details details;
        ApiV1Outcome outcome;
        if (exception is OperationCanceledException && cancellationRequested)
        {
            definition = ApiV1ErrorRegistry.OperationCanceled;
            details = new ApiV1EmptyDetails();
            outcome = ApiV1Outcome.Canceled;
            _logger.LogInformation("API v1 operation {Operation} was canceled.", operation);
        }
        else if (exception is TimeoutException)
        {
            definition = ApiV1ErrorRegistry.OperationTimeout;
            details = new ApiV1TimeoutDetails();
            outcome = ApiV1Outcome.Failure;
            _logger.LogError(exception, "API v1 operation {Operation} timed out.", operation);
        }
        else if (IsStorageException(exception))
        {
            definition = ApiV1ErrorRegistry.StorageFailure;
            details = new ApiV1StorageFailureDetails();
            outcome = ApiV1Outcome.Failure;
            _logger.LogError(
                exception,
                "API v1 operation {Operation} failed due to storage.",
                operation);
        }
        else
        {
            definition = ApiV1ErrorRegistry.InternalUnexpected;
            details = new ApiV1EmptyDetails();
            outcome = ApiV1Outcome.Failure;
            _logger.LogCritical(
                exception,
                "API v1 operation {Operation} failed unexpectedly.",
                operation);
        }

        return new ApiV1Response<TData>(
            operation,
            outcome,
            definition.ExitStatus,
            data: null,
            error: new ApiV1Error(definition, details));
    }

    private static bool IsStorageException(Exception exception)
    {
        if (exception is DbException or IOException or UnauthorizedAccessException)
            return true;

        return exception is AggregateException aggregate &&
            aggregate.InnerExceptions.Count > 0 &&
            aggregate.InnerExceptions.All(IsStorageException);
    }
}
