#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

internal static class ApiV1Protocol
{
    internal const string DocumentFormat = "memorianote.cli-api";
    internal const string StreamFormat = "memorianote.cli-api-stream";
    internal const int Version = 1;
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1Outcome>))]
internal enum ApiV1Outcome
{
    [JsonStringEnumMemberName("success")]
    Success,

    [JsonStringEnumMemberName("failure")]
    Failure,

    [JsonStringEnumMemberName("partial")]
    Partial,

    [JsonStringEnumMemberName("canceled")]
    Canceled
}

[JsonDerivedType(typeof(ApiV1EmptyDetails))]
[JsonDerivedType(typeof(ApiV1RequestInvalidDetails))]
[JsonDerivedType(typeof(ApiV1InvalidEncodingDetails))]
[JsonDerivedType(typeof(ApiV1StorageFailureDetails))]
[JsonDerivedType(typeof(ApiV1TimeoutDetails))]
[JsonDerivedType(typeof(ApiV1PartialStreamDetails))]
[JsonDerivedType(typeof(ApiV1PathDetails))]
[JsonDerivedType(typeof(ApiV1WorkspaceDetails))]
[JsonDerivedType(typeof(ApiV1NotebookNameDetails))]
[JsonDerivedType(typeof(ApiV1NotebookPathDetails))]
[JsonDerivedType(typeof(ApiV1NotebookNotFoundDetails))]
[JsonDerivedType(typeof(ApiV1MetadataInvalidChangeDetails))]
[JsonDerivedType(typeof(ApiV1PageSelectorDetails))]
[JsonDerivedType(typeof(ApiV1PageQueryFilterDetails))]
[JsonDerivedType(typeof(ApiV1PageQueryLimitDetails))]
[JsonDerivedType(typeof(ApiV1PageQuerySortDetails))]
[JsonDerivedType(typeof(ApiV1TagIndexDetails))]
[JsonDerivedType(typeof(ApiV1PageIdDetails))]
[JsonDerivedType(typeof(ApiV1PageRevisionDetails))]
[JsonDerivedType(typeof(ApiV1PageRevisionConflictDetails))]
[JsonDerivedType(typeof(ApiV1IssueCountDetails))]
[JsonDerivedType(typeof(ApiV1ArchiveSourceInvalidDetails))]
[JsonDerivedType(typeof(ApiV1ArchiveValidationDetails))]
[JsonDerivedType(typeof(ApiV1PathRoleDetails))]
[JsonDerivedType(typeof(ApiV1MigrationSourceDetails))]
[JsonDerivedType(typeof(ApiV1MigrationResolutionDetails))]
[JsonDerivedType(typeof(ApiV1MigrationCurrentSourceDetails))]
[JsonDerivedType(typeof(ApiV1MigrationDestinationDetails))]
[JsonDerivedType(typeof(ApiV1PartialOperationDetails))]
[JsonDerivedType(typeof(ApiV1ExtensionIndexDetails))]
[JsonDerivedType(typeof(ApiV1ImportSourceDetails))]
[JsonDerivedType(typeof(ApiV1ImportTargetDetails))]
[JsonDerivedType(typeof(ApiV1ExportDestinationDetails))]
internal abstract class ApiV1Details;

internal sealed class ApiV1EmptyDetails : ApiV1Details;

internal sealed class ApiV1RequestInvalidDetails : ApiV1Details
{
    internal ApiV1RequestInvalidDetails(string? argument = null, string? option = null)
    {
        Argument = argument;
        Option = option;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Argument { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Option { get; }
}

internal sealed class ApiV1InvalidEncodingDetails : ApiV1Details
{
    public string Expected => "utf-8-no-bom";
}

internal sealed class ApiV1StorageFailureDetails : ApiV1Details
{
    internal ApiV1StorageFailureDetails(string? pathRole = null)
    {
        PathRole = pathRole;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PathRole { get; }
}

internal sealed class ApiV1TimeoutDetails : ApiV1Details
{
    internal ApiV1TimeoutDetails(int? timeoutSeconds = null)
    {
        if (timeoutSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));

        TimeoutSeconds = timeoutSeconds;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TimeoutSeconds { get; }
}

internal sealed class ApiV1PartialStreamDetails : ApiV1Details
{
    internal ApiV1PartialStreamDetails(long emittedCount, string causeCode)
    {
        if (emittedCount < 0)
            throw new ArgumentOutOfRangeException(nameof(emittedCount));
        ArgumentException.ThrowIfNullOrWhiteSpace(causeCode);

        EmittedCount = emittedCount;
        CauseCode = causeCode;
    }

    public long EmittedCount { get; }

    public string CauseCode { get; }
}

internal sealed class ApiV1Error
{
    internal ApiV1Error(ApiV1ErrorDefinition definition, ApiV1Details details)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(details);
        var registered = ApiV1ErrorRegistry.Get(definition.Code);
        if (!ReferenceEquals(registered, definition) && registered != definition)
        {
            throw new ArgumentException(
                "The error definition does not match the API v1 registry.",
                nameof(definition));
        }

        Code = definition.Code;
        Message = definition.Message;
        Details = details;
    }

    public string Code { get; }

    public string Message { get; }

    public ApiV1Details Details { get; }
}

internal sealed class ApiV1Warning
{
    internal ApiV1Warning(string code, string message, ApiV1Details details)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(details);

        Code = code;
        Message = message;
        Details = details;
    }

    public string Code { get; }

    public string Message { get; }

    public ApiV1Details Details { get; }
}

internal sealed class ApiV1EmptyData;

internal sealed class ApiV1Response<TData>
    where TData : class
{
    internal ApiV1Response(
        string operation,
        ApiV1Outcome outcome,
        ApiV1ExitStatus exitStatus,
        TData? data,
        IReadOnlyList<ApiV1Warning>? warnings = null,
        ApiV1Error? error = null)
    {
        Validate(operation, outcome, exitStatus, error);
        Operation = operation;
        Outcome = outcome;
        ExitStatus = (int)exitStatus;
        Data = data;
        Warnings = warnings is null
            ? Array.Empty<ApiV1Warning>()
            : Array.AsReadOnly([.. warnings]);
        Error = error;
    }

    [JsonPropertyOrder(0)]
    public string Format => ApiV1Protocol.DocumentFormat;

    [JsonPropertyOrder(1)]
    public int Version => ApiV1Protocol.Version;

    [JsonPropertyOrder(2)]
    public string Operation { get; }

    [JsonPropertyOrder(3)]
    public ApiV1Outcome Outcome { get; }

    [JsonPropertyOrder(4)]
    public int ExitStatus { get; }

    [JsonPropertyOrder(5)]
    public TData? Data { get; }

    [JsonPropertyOrder(6)]
    public IReadOnlyList<ApiV1Warning> Warnings { get; }

    [JsonPropertyOrder(7)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ApiV1Error? Error { get; }

    private static void Validate(
        string operation,
        ApiV1Outcome outcome,
        ApiV1ExitStatus exitStatus,
        ApiV1Error? error)
    {
        if (!ApiV1OperationCatalog.IsCovered(operation))
            throw new ArgumentException("A covered API v1 operation is required.", nameof(operation));

        var expectedOutcome = exitStatus switch
        {
            ApiV1ExitStatus.Success => ApiV1Outcome.Success,
            ApiV1ExitStatus.Partial => ApiV1Outcome.Partial,
            ApiV1ExitStatus.Canceled => ApiV1Outcome.Canceled,
            _ => ApiV1Outcome.Failure
        };
        if (outcome != expectedOutcome)
        {
            throw new ArgumentException(
                "The outcome does not match the exit status.",
                nameof(outcome));
        }

        if ((outcome == ApiV1Outcome.Success) == (error is not null))
        {
            throw new ArgumentException(
                "Success must omit error and all other outcomes must include error.",
                nameof(error));
        }

        if (error is not null &&
            ApiV1ErrorRegistry.Get(error.Code).ExitStatus != exitStatus)
        {
            throw new ArgumentException(
                "The error code does not match the exit status.",
                nameof(error));
        }
    }
}

internal sealed class ApiV1StreamItem<TData>
    where TData : class
{
    internal ApiV1StreamItem(string operation, long sequence, TData data)
    {
        if (!ApiV1OperationCatalog.IsCovered(operation))
            throw new ArgumentException("A covered API v1 operation is required.", nameof(operation));
        if (sequence <= 0)
            throw new ArgumentOutOfRangeException(nameof(sequence));

        Operation = operation;
        Sequence = sequence;
        Data = data ?? throw new ArgumentNullException(nameof(data));
    }

    [JsonPropertyOrder(0)]
    public string Format => ApiV1Protocol.StreamFormat;

    [JsonPropertyOrder(1)]
    public int Version => ApiV1Protocol.Version;

    [JsonPropertyOrder(2)]
    public string Operation { get; }

    [JsonPropertyOrder(3)]
    public string Record => "item";

    [JsonPropertyOrder(4)]
    public long Sequence { get; }

    [JsonPropertyOrder(5)]
    public TData Data { get; }
}

internal sealed class ApiV1StreamResult
{
    internal ApiV1StreamResult(
        string operation,
        ApiV1Outcome outcome,
        ApiV1ExitStatus exitStatus,
        long emittedCount,
        bool hasMore,
        IReadOnlyList<ApiV1Warning>? warnings = null,
        ApiV1Error? error = null)
    {
        _ = new ApiV1Response<ApiV1EmptyData>(
            operation,
            outcome,
            exitStatus,
            data: null,
            warnings,
            error);
        if (emittedCount < 0)
            throw new ArgumentOutOfRangeException(nameof(emittedCount));

        Operation = operation;
        Outcome = outcome;
        ExitStatus = (int)exitStatus;
        EmittedCount = emittedCount;
        HasMore = hasMore;
        Warnings = warnings is null
            ? Array.Empty<ApiV1Warning>()
            : Array.AsReadOnly([.. warnings]);
        Error = error;
    }

    [JsonPropertyOrder(0)]
    public string Format => ApiV1Protocol.StreamFormat;

    [JsonPropertyOrder(1)]
    public int Version => ApiV1Protocol.Version;

    [JsonPropertyOrder(2)]
    public string Operation { get; }

    [JsonPropertyOrder(3)]
    public string Record => "result";

    [JsonPropertyOrder(4)]
    public ApiV1Outcome Outcome { get; }

    [JsonPropertyOrder(5)]
    public int ExitStatus { get; }

    [JsonPropertyOrder(6)]
    public long EmittedCount { get; }

    [JsonPropertyOrder(7)]
    public bool HasMore { get; }

    [JsonPropertyOrder(8)]
    public IReadOnlyList<ApiV1Warning> Warnings { get; }

    [JsonPropertyOrder(9)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ApiV1Error? Error { get; }
}
