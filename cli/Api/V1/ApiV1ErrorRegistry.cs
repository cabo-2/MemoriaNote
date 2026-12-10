#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace MemoriaNote.Cli.Api.V1;

internal enum ApiV1ExitStatus
{
    Success = 0,
    Unexpected = 1,
    Validation = 2,
    NotFound = 3,
    Conflict = 4,
    Storage = 5,
    Partial = 6,
    Canceled = 130
}

internal sealed record ApiV1ErrorDefinition(
    string Code,
    ApiV1ExitStatus ExitStatus,
    string Message);

/// <summary>Owns public common API v1 error codes and their exit classification.</summary>
internal static class ApiV1ErrorRegistry
{
    internal static readonly ApiV1ErrorDefinition InternalUnexpected = new(
        "internal.unexpected",
        ApiV1ExitStatus.Unexpected,
        "An unexpected error occurred.");

    internal static readonly ApiV1ErrorDefinition RequestInvalid = new(
        "request.invalid",
        ApiV1ExitStatus.Validation,
        "The request is invalid.");

    internal static readonly ApiV1ErrorDefinition RequestStdinRequired = new(
        "request.stdin_required",
        ApiV1ExitStatus.Validation,
        "Standard input is required.");

    internal static readonly ApiV1ErrorDefinition RequestStdinTerminal = new(
        "request.stdin_terminal",
        ApiV1ExitStatus.Validation,
        "Standard input must be redirected or piped.");

    internal static readonly ApiV1ErrorDefinition RequestInvalidEncoding = new(
        "request.invalid_encoding",
        ApiV1ExitStatus.Validation,
        "Standard input is not valid UTF-8 without a byte-order mark.");

    internal static readonly ApiV1ErrorDefinition StorageFailure = new(
        "storage.failure",
        ApiV1ExitStatus.Storage,
        "The operation could not complete because of a storage failure.");

    internal static readonly ApiV1ErrorDefinition OperationTimeout = new(
        "operation.timeout",
        ApiV1ExitStatus.Storage,
        "The operation exceeded its execution time limit.");

    internal static readonly ApiV1ErrorDefinition OperationPartial = new(
        "operation.partial",
        ApiV1ExitStatus.Partial,
        "The operation published a validated partial result.");

    internal static readonly ApiV1ErrorDefinition OperationCanceled = new(
        "operation.canceled",
        ApiV1ExitStatus.Canceled,
        "The operation was canceled.");

    private static readonly IReadOnlyDictionary<string, ApiV1ErrorDefinition>
        DefinitionsValue = CreateDefinitions(
        [
            InternalUnexpected,
            RequestInvalid,
            RequestStdinRequired,
            RequestStdinTerminal,
            RequestInvalidEncoding,
            StorageFailure,
            OperationTimeout,
            OperationPartial,
            OperationCanceled
        ]);

    internal static IReadOnlyDictionary<string, ApiV1ErrorDefinition> Definitions =>
        DefinitionsValue;

    internal static ApiV1ErrorDefinition Get(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return DefinitionsValue.TryGetValue(code, out var definition)
            ? definition
            : throw new ArgumentOutOfRangeException(
                nameof(code),
                code,
                "The error code is not registered for API v1.");
    }

    private static IReadOnlyDictionary<string, ApiV1ErrorDefinition> CreateDefinitions(
        IEnumerable<ApiV1ErrorDefinition> definitions)
    {
        var result = new Dictionary<string, ApiV1ErrorDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Code) ||
                !result.TryAdd(definition.Code, definition))
            {
                throw new InvalidOperationException(
                    $"API v1 error code '{definition.Code}' is invalid or duplicated.");
            }

            if (definition.ExitStatus == ApiV1ExitStatus.Success)
            {
                throw new InvalidOperationException(
                    $"API v1 error code '{definition.Code}' cannot map to success.");
            }
        }

        return new ReadOnlyDictionary<string, ApiV1ErrorDefinition>(result);
    }
}
