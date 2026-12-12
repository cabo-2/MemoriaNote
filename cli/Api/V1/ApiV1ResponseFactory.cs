#nullable enable

using System;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Creates operation responses from the public API v1 error registry.</summary>
internal static class ApiV1ResponseFactory
{
    internal static ApiV1Response<TData> Success<TData>(
        string operation,
        TData data)
        where TData : class =>
        new(
            operation,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            data ?? throw new ArgumentNullException(nameof(data)));

    internal static ApiV1Response<TData> Failure<TData>(
        string operation,
        ApiV1ErrorDefinition definition,
        ApiV1Details details,
        TData? data = null)
        where TData : class
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(details);
        return new ApiV1Response<TData>(
            operation,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data,
            error: new ApiV1Error(definition, details));
    }

    internal static ApiV1Response<TData> Partial<TData>(
        string operation,
        TData data,
        ApiV1Details details)
        where TData : class =>
        new(
            operation,
            ApiV1Outcome.Partial,
            ApiV1ExitStatus.Partial,
            data ?? throw new ArgumentNullException(nameof(data)),
            error: new ApiV1Error(ApiV1ErrorRegistry.OperationPartial, details));
}
