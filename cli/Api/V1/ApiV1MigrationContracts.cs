#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1MigrationReportLevel>))]
internal enum ApiV1MigrationReportLevel
{
    [JsonStringEnumMemberName("error")]
    Error,

    [JsonStringEnumMemberName("warning")]
    Warning,

    [JsonStringEnumMemberName("info")]
    Info
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1MigrationSourceKind>))]
internal enum ApiV1MigrationSourceKind
{
    [JsonStringEnumMemberName("schema-v1-notebook")]
    SchemaV1Notebook,

    [JsonStringEnumMemberName("content-model-1-archive")]
    ContentModel1Archive
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1MigrationIssueSeverity>))]
internal enum ApiV1MigrationIssueSeverity
{
    [JsonStringEnumMemberName("error")]
    Error,

    [JsonStringEnumMemberName("warning")]
    Warning,

    [JsonStringEnumMemberName("info")]
    Info
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1MigrationChangeKind>))]
internal enum ApiV1MigrationChangeKind
{
    [JsonStringEnumMemberName("preserved")]
    Preserved,

    [JsonStringEnumMemberName("canonicalized")]
    Canonicalized,

    [JsonStringEnumMemberName("transformed")]
    Transformed,

    [JsonStringEnumMemberName("dropped")]
    Dropped,

    [JsonStringEnumMemberName("excluded")]
    Excluded
}

internal sealed class ApiV1MigrationContentTypeCounts
{
    internal ApiV1MigrationContentTypeCounts(long @null, long empty, long text, long other)
    {
        if (@null < 0 || empty < 0 || text < 0 || other < 0)
            throw new ArgumentOutOfRangeException(nameof(@null));
        Null = @null;
        Empty = empty;
        Text = text;
        Other = other;
    }

    public long Null { get; }

    public long Empty { get; }

    public long Text { get; }

    public long Other { get; }

    public long Total => Null + Empty + Text + Other;
}

internal sealed class ApiV1MigrationCounts
{
    internal ApiV1MigrationCounts(
        long sourceMetadata,
        long migratedMetadata,
        long sourcePages,
        long migratedPages,
        long skippedPages,
        long renamedPages,
        long tagOverrides,
        long nullTexts,
        long canonicalizedPageIds,
        long canonicalizedTimestamps,
        long droppedIndexes,
        ApiV1MigrationContentTypeCounts droppedContentTypes)
    {
        var values = new[]
        {
            sourceMetadata,
            migratedMetadata,
            sourcePages,
            migratedPages,
            skippedPages,
            renamedPages,
            tagOverrides,
            nullTexts,
            canonicalizedPageIds,
            canonicalizedTimestamps,
            droppedIndexes
        };
        if (Array.Exists(values, value => value < 0))
            throw new ArgumentOutOfRangeException(nameof(sourceMetadata));
        SourceMetadata = sourceMetadata;
        MigratedMetadata = migratedMetadata;
        SourcePages = sourcePages;
        MigratedPages = migratedPages;
        SkippedPages = skippedPages;
        RenamedPages = renamedPages;
        TagOverrides = tagOverrides;
        NullTexts = nullTexts;
        CanonicalizedPageIds = canonicalizedPageIds;
        CanonicalizedTimestamps = canonicalizedTimestamps;
        DroppedIndexes = droppedIndexes;
        DroppedContentTypes = droppedContentTypes ??
            throw new ArgumentNullException(nameof(droppedContentTypes));
    }

    public long SourceMetadata { get; }
    public long MigratedMetadata { get; }
    public long SourcePages { get; }
    public long MigratedPages { get; }
    public long SkippedPages { get; }
    public long RenamedPages { get; }
    public long TagOverrides { get; }
    public long NullTexts { get; }
    public long CanonicalizedPageIds { get; }
    public long CanonicalizedTimestamps { get; }
    public long DroppedIndexes { get; }
    public ApiV1MigrationContentTypeCounts DroppedContentTypes { get; }
}

internal sealed class ApiV1MigrationIssueData
{
    internal ApiV1MigrationIssueData(
        string code,
        ApiV1MigrationIssueSeverity severity,
        ApiV1MigrationChangeKind changeKind,
        string? pageId,
        long? sourceRowId,
        long? sourceIndex,
        string? field,
        string? finalName,
        long? count,
        string? reason,
        long? actual,
        long? limit,
        IReadOnlyList<string>? metadataKeys)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Code = code;
        Severity = severity;
        ChangeKind = changeKind;
        PageId = pageId;
        SourceRowId = sourceRowId;
        SourceIndex = sourceIndex;
        Field = field;
        FinalName = finalName;
        Count = count;
        Reason = reason;
        Actual = actual;
        Limit = limit;
        MetadataKeys = metadataKeys is null ? null : Array.AsReadOnly([.. metadataKeys]);
    }

    public string Code { get; }
    public ApiV1MigrationIssueSeverity Severity { get; }
    public ApiV1MigrationChangeKind ChangeKind { get; }
    public string? PageId { get; }
    public long? SourceRowId { get; }
    public long? SourceIndex { get; }
    public string? Field { get; }
    public string? FinalName { get; }
    public long? Count { get; }
    public string? Reason { get; }
    public long? Actual { get; }
    public long? Limit { get; }
    public IReadOnlyList<string>? MetadataKeys { get; }
}

internal sealed class ApiV1NotebookMigrationData
{
    internal ApiV1NotebookMigrationData(
        ApiV1MigrationSourceKind sourceKind,
        string sourcePath,
        string destinationPath,
        string? resolutionPath,
        ApiV1MigrationReportLevel reportLevel,
        bool dryRun,
        ApiV1MigrationCounts counts,
        int errorCount,
        int warningCount,
        int infoCount,
        IReadOnlyList<ApiV1MigrationIssueData> issues,
        string logicalFingerprint,
        bool hasPageErrors,
        bool sourceModified,
        bool outputPublished)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        if (errorCount < 0 || warningCount < 0 || infoCount < 0)
            throw new ArgumentOutOfRangeException(nameof(errorCount));
        SourceKind = sourceKind;
        SourcePath = sourcePath;
        DestinationPath = destinationPath;
        ResolutionPath = resolutionPath;
        ReportLevel = reportLevel;
        DryRun = dryRun;
        Counts = counts ?? throw new ArgumentNullException(nameof(counts));
        ErrorCount = errorCount;
        WarningCount = warningCount;
        InfoCount = infoCount;
        ArgumentNullException.ThrowIfNull(issues);
        Issues = Array.AsReadOnly([.. issues]);
        LogicalFingerprint = logicalFingerprint ??
            throw new ArgumentNullException(nameof(logicalFingerprint));
        HasPageErrors = hasPageErrors;
        SourceModified = sourceModified;
        OutputPublished = outputPublished;
        Changed = outputPublished;
    }

    public ApiV1MigrationSourceKind SourceKind { get; }
    public string SourcePath { get; }
    public string DestinationPath { get; }
    public string? ResolutionPath { get; }
    public ApiV1MigrationReportLevel ReportLevel { get; }
    public bool DryRun { get; }
    public ApiV1MigrationCounts Counts { get; }
    public int ErrorCount { get; }
    public int WarningCount { get; }
    public int InfoCount { get; }
    public int ReportedIssueCount => Issues.Count;
    public IReadOnlyList<ApiV1MigrationIssueData> Issues { get; }
    public string LogicalFingerprint { get; }
    public bool HasPageErrors { get; }
    public bool SourceModified { get; }
    public bool OutputPublished { get; }
    public bool Changed { get; }
}

internal sealed class ApiV1MigrationSourceDetails : ApiV1Details
{
    internal ApiV1MigrationSourceDetails(string sourcePath, string? detectedFormat = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        SourcePath = sourcePath;
        DetectedFormat = detectedFormat;
    }

    public string SourcePath { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DetectedFormat { get; }
}

internal sealed class ApiV1MigrationResolutionDetails : ApiV1Details
{
    internal ApiV1MigrationResolutionDetails(string resolutionPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resolutionPath);
        ResolutionPath = resolutionPath;
    }

    public string ResolutionPath { get; }
}

internal sealed class ApiV1MigrationCurrentSourceDetails : ApiV1Details
{
    internal ApiV1MigrationCurrentSourceDetails(string sourcePath, int formatVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (formatVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));
        SourcePath = sourcePath;
        FormatVersion = formatVersion;
    }

    public string SourcePath { get; }
    public int FormatVersion { get; }
}

internal sealed class ApiV1MigrationDestinationDetails : ApiV1Details
{
    internal ApiV1MigrationDestinationDetails(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        DestinationPath = destinationPath;
    }

    public string DestinationPath { get; }
}

internal sealed class ApiV1PartialOperationDetails : ApiV1Details
{
    internal ApiV1PartialOperationDetails(long completedCount, string causeCode)
    {
        if (completedCount < 0)
            throw new ArgumentOutOfRangeException(nameof(completedCount));
        ArgumentException.ThrowIfNullOrWhiteSpace(causeCode);
        CompletedCount = completedCount;
        CauseCode = causeCode;
    }

    public long CompletedCount { get; }
    public string CauseCode { get; }
}
