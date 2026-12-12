#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1CheckLayerKind>))]
internal enum ApiV1CheckLayerKind
{
    [JsonStringEnumMemberName("identity")]
    Identity,

    [JsonStringEnumMemberName("schema")]
    Schema,

    [JsonStringEnumMemberName("triggers")]
    Triggers,

    [JsonStringEnumMemberName("integrity")]
    Integrity,

    [JsonStringEnumMemberName("authoritative-values")]
    AuthoritativeValues,

    [JsonStringEnumMemberName("derived-data")]
    DerivedData
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1CheckLayerStatus>))]
internal enum ApiV1CheckLayerStatus
{
    [JsonStringEnumMemberName("passed")]
    Passed,

    [JsonStringEnumMemberName("failed")]
    Failed,

    [JsonStringEnumMemberName("not-evaluated")]
    NotEvaluated
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1RepairPreflightStatus>))]
internal enum ApiV1RepairPreflightStatus
{
    [JsonStringEnumMemberName("repairable")]
    Repairable,

    [JsonStringEnumMemberName("refused")]
    Refused
}

internal sealed class ApiV1CheckIssueData
{
    internal ApiV1CheckIssueData(
        string code,
        string location,
        string? expected,
        string? actual)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        Code = code;
        Location = location;
        Expected = expected;
        Actual = actual;
    }

    public string Code { get; }

    public string Location { get; }

    public string? Expected { get; }

    public string? Actual { get; }
}

internal sealed class ApiV1CheckLayerData
{
    internal ApiV1CheckLayerData(
        ApiV1CheckLayerKind layer,
        ApiV1CheckLayerStatus status,
        IReadOnlyList<ApiV1CheckIssueData> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        Layer = layer;
        Status = status;
        Issues = Array.AsReadOnly([.. issues]);
    }

    public ApiV1CheckLayerKind Layer { get; }

    public ApiV1CheckLayerStatus Status { get; }

    public IReadOnlyList<ApiV1CheckIssueData> Issues { get; }
}

internal sealed class ApiV1NotebookCheckData
{
    internal ApiV1NotebookCheckData(
        string sourcePath,
        int formatVersion,
        bool valid,
        bool sourceModified,
        int issueCount,
        IReadOnlyList<ApiV1CheckLayerData> layers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (formatVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));
        if (issueCount < 0)
            throw new ArgumentOutOfRangeException(nameof(issueCount));
        ArgumentNullException.ThrowIfNull(layers);

        SourcePath = sourcePath;
        FormatVersion = formatVersion;
        Valid = valid;
        SourceModified = sourceModified;
        IssueCount = issueCount;
        Layers = Array.AsReadOnly([.. layers]);
    }

    public string SourcePath { get; }

    public int FormatVersion { get; }

    public bool Valid { get; }

    public bool SourceModified { get; }

    public int IssueCount { get; }

    public IReadOnlyList<ApiV1CheckLayerData> Layers { get; }
}

internal sealed class ApiV1RepairIssueData
{
    internal ApiV1RepairIssueData(string code, string location, int occurrenceCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        if (occurrenceCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(occurrenceCount));

        Code = code;
        Location = location;
        OccurrenceCount = occurrenceCount;
    }

    public string Code { get; }

    public string Location { get; }

    public int OccurrenceCount { get; }
}

internal sealed class ApiV1NotebookRepairData
{
    internal ApiV1NotebookRepairData(
        string sourcePath,
        string outputPath,
        int formatVersion,
        ApiV1RepairPreflightStatus preflightStatus,
        IReadOnlyList<ApiV1RepairIssueData> issues,
        long? metadataCount,
        long? pageCount,
        string? logicalFingerprint,
        bool outputValidationPassed,
        bool outputPublished,
        bool sourceModified,
        IReadOnlyList<string> copiedAuthoritativeData,
        IReadOnlyList<string> rebuiltDerivedData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (formatVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));
        if (metadataCount < 0)
            throw new ArgumentOutOfRangeException(nameof(metadataCount));
        if (pageCount < 0)
            throw new ArgumentOutOfRangeException(nameof(pageCount));
        ArgumentNullException.ThrowIfNull(issues);
        ArgumentNullException.ThrowIfNull(copiedAuthoritativeData);
        ArgumentNullException.ThrowIfNull(rebuiltDerivedData);

        SourcePath = sourcePath;
        OutputPath = outputPath;
        FormatVersion = formatVersion;
        PreflightStatus = preflightStatus;
        Issues = Array.AsReadOnly([.. issues]);
        MetadataCount = metadataCount;
        PageCount = pageCount;
        LogicalFingerprint = logicalFingerprint;
        OutputValidationPassed = outputValidationPassed;
        OutputPublished = outputPublished;
        SourceModified = sourceModified;
        Changed = outputPublished;
        CopiedAuthoritativeData = Array.AsReadOnly([.. copiedAuthoritativeData]);
        RebuiltDerivedData = Array.AsReadOnly([.. rebuiltDerivedData]);
    }

    public string SourcePath { get; }

    public string OutputPath { get; }

    public int FormatVersion { get; }

    public ApiV1RepairPreflightStatus PreflightStatus { get; }

    public IReadOnlyList<ApiV1RepairIssueData> Issues { get; }

    public long? MetadataCount { get; }

    public long? PageCount { get; }

    public string? LogicalFingerprint { get; }

    public bool OutputValidationPassed { get; }

    public bool OutputPublished { get; }

    public bool SourceModified { get; }

    public bool Changed { get; }

    public IReadOnlyList<string> CopiedAuthoritativeData { get; }

    public IReadOnlyList<string> RebuiltDerivedData { get; }
}

internal sealed class ApiV1IssueCountDetails : ApiV1Details
{
    internal ApiV1IssueCountDetails(int issueCount)
    {
        if (issueCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(issueCount));
        IssueCount = issueCount;
    }

    public int IssueCount { get; }
}
