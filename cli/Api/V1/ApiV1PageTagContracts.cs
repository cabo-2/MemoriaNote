#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

internal static class ApiV1PageValue
{
    internal static string Id(Guid value) => value.ToString("D");

    internal static string Timestamp(DateTimeOffset value) =>
        value.UtcDateTime.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
            System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class ApiV1PageData
{
    internal ApiV1PageData(
        string pageId,
        string name,
        string createTimeUtc,
        string updateTimeUtc,
        long revision,
        IReadOnlyList<string> tags,
        string body)
    {
        PageId = pageId;
        Name = name;
        CreateTimeUtc = createTimeUtc;
        UpdateTimeUtc = updateTimeUtc;
        Revision = revision;
        Tags = tags;
        Body = body;
    }

    public string PageId { get; }

    public string Name { get; }

    public string CreateTimeUtc { get; }

    public string UpdateTimeUtc { get; }

    public long Revision { get; }

    public IReadOnlyList<string> Tags { get; }

    public string Body { get; }
}

internal sealed class ApiV1PageSummaryData
{
    internal ApiV1PageSummaryData(
        string pageId,
        string name,
        string createTimeUtc,
        string updateTimeUtc,
        long revision,
        IReadOnlyList<string>? tags)
    {
        PageId = pageId;
        Name = name;
        CreateTimeUtc = createTimeUtc;
        UpdateTimeUtc = updateTimeUtc;
        Revision = revision;
        Tags = tags;
    }

    public string PageId { get; }

    public string Name { get; }

    public string CreateTimeUtc { get; }

    public string UpdateTimeUtc { get; }

    public long Revision { get; }

    public IReadOnlyList<string>? Tags { get; }
}

internal sealed class ApiV1PageListData
{
    internal ApiV1PageListData(
        IReadOnlyList<ApiV1PageSummaryData> pages,
        bool hasMore)
    {
        Pages = pages;
        HasMore = hasMore;
    }

    public IReadOnlyList<ApiV1PageSummaryData> Pages { get; }

    public bool HasMore { get; }
}

internal sealed class ApiV1SearchMatchData
{
    internal ApiV1SearchMatchData(int start, int length)
    {
        Start = start;
        Length = length;
    }

    public int Start { get; }

    public int Length { get; }
}

internal sealed class ApiV1SearchSnippetData
{
    internal ApiV1SearchSnippetData(
        string text,
        IReadOnlyList<ApiV1SearchMatchData> matches)
    {
        Text = text;
        Matches = matches;
    }

    public string Text { get; }

    public string OffsetUnit => "utf16-code-unit";

    public IReadOnlyList<ApiV1SearchMatchData> Matches { get; }
}

internal sealed class ApiV1PageFindItemData
{
    internal ApiV1PageFindItemData(
        string pageId,
        string name,
        string updateTimeUtc,
        ApiV1SearchSnippetData? snippet)
    {
        PageId = pageId;
        Name = name;
        UpdateTimeUtc = updateTimeUtc;
        Snippet = snippet;
    }

    public string PageId { get; }

    public string Name { get; }

    public string UpdateTimeUtc { get; }

    public ApiV1SearchSnippetData? Snippet { get; }
}

internal sealed class ApiV1PageFindData
{
    internal ApiV1PageFindData(
        IReadOnlyList<ApiV1PageFindItemData> pages,
        bool hasMore)
    {
        Pages = pages;
        HasMore = hasMore;
    }

    public IReadOnlyList<ApiV1PageFindItemData> Pages { get; }

    public bool HasMore { get; }
}

internal sealed class ApiV1PageMutationData
{
    internal ApiV1PageMutationData(
        string pageId,
        string name,
        long previousRevision,
        long revision,
        bool changed,
        string updateTimeUtc)
    {
        PageId = pageId;
        Name = name;
        PreviousRevision = previousRevision;
        Revision = revision;
        Changed = changed;
        UpdateTimeUtc = updateTimeUtc;
    }

    public string PageId { get; }

    public string Name { get; }

    public long PreviousRevision { get; }

    public long Revision { get; }

    public bool Changed { get; }

    public string UpdateTimeUtc { get; }
}

internal sealed class ApiV1PageDeleteData
{
    internal ApiV1PageDeleteData(
        string pageId,
        string name,
        long previousRevision,
        long revision,
        bool changed,
        bool dryRun,
        bool deleted,
        string updateTimeUtc)
    {
        PageId = pageId;
        Name = name;
        PreviousRevision = previousRevision;
        Revision = revision;
        Changed = changed;
        DryRun = dryRun;
        Deleted = deleted;
        UpdateTimeUtc = updateTimeUtc;
    }

    public string PageId { get; }

    public string Name { get; }

    public long PreviousRevision { get; }

    public long Revision { get; }

    public bool Changed { get; }

    public bool DryRun { get; }

    public bool Deleted { get; }

    public string UpdateTimeUtc { get; }
}

internal sealed class ApiV1TagCatalogEntryData
{
    internal ApiV1TagCatalogEntryData(string label, int usageCount)
    {
        Label = label;
        UsageCount = usageCount;
    }

    public string Label { get; }

    public int UsageCount { get; }
}

internal sealed class ApiV1TagCatalogData
{
    internal ApiV1TagCatalogData(IReadOnlyList<ApiV1TagCatalogEntryData> tags)
    {
        Tags = tags;
    }

    public IReadOnlyList<ApiV1TagCatalogEntryData> Tags { get; }
}

internal sealed class ApiV1PageTagsData
{
    internal ApiV1PageTagsData(
        string pageId,
        string name,
        long revision,
        IReadOnlyList<string> tags)
    {
        PageId = pageId;
        Name = name;
        Revision = revision;
        Tags = tags;
    }

    public string PageId { get; }

    public string Name { get; }

    public long Revision { get; }

    public IReadOnlyList<string> Tags { get; }
}

internal sealed class ApiV1TagMutationData
{
    internal ApiV1TagMutationData(
        string pageId,
        string name,
        long previousRevision,
        long revision,
        bool changed,
        IReadOnlyList<string> tags)
    {
        PageId = pageId;
        Name = name;
        PreviousRevision = previousRevision;
        Revision = revision;
        Changed = changed;
        Tags = tags;
    }

    public string PageId { get; }

    public string Name { get; }

    public long PreviousRevision { get; }

    public long Revision { get; }

    public bool Changed { get; }

    public IReadOnlyList<string> Tags { get; }
}

internal sealed class ApiV1PageSelectorDetails : ApiV1Details
{
    internal ApiV1PageSelectorDetails(
        string? pageId = null,
        string? pageIdPrefix = null,
        string? pageName = null)
    {
        PageId = pageId;
        PageIdPrefix = pageIdPrefix;
        PageName = pageName;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PageId { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PageIdPrefix { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PageName { get; }
}

internal sealed class ApiV1PageQueryFilterDetails : ApiV1Details
{
    internal ApiV1PageQueryFilterDetails(string? field = null)
    {
        Field = field;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Field { get; }
}

internal sealed class ApiV1PageQueryLimitDetails : ApiV1Details
{
    internal ApiV1PageQueryLimitDetails(int minimum, int? maximum, int? actual)
    {
        Minimum = minimum;
        Maximum = maximum;
        Actual = actual;
    }

    public int Minimum { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Maximum { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Actual { get; }
}

internal sealed class ApiV1PageQuerySortDetails : ApiV1Details
{
    internal ApiV1PageQuerySortDetails(string? actual, IReadOnlyList<string> allowed)
    {
        Actual = actual;
        Allowed = allowed;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Actual { get; }

    public IReadOnlyList<string> Allowed { get; }
}

internal sealed class ApiV1TagIndexDetails : ApiV1Details
{
    internal ApiV1TagIndexDetails(int index)
    {
        Index = index;
    }

    public int Index { get; }
}

internal sealed class ApiV1PageIdDetails : ApiV1Details
{
    internal ApiV1PageIdDetails(string pageId)
    {
        PageId = pageId;
    }

    public string PageId { get; }
}

internal sealed class ApiV1PageRevisionDetails : ApiV1Details
{
    internal ApiV1PageRevisionDetails(long? expectedRevision)
    {
        ExpectedRevision = expectedRevision;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ExpectedRevision { get; }
}

internal sealed class ApiV1PageRevisionConflictDetails : ApiV1Details
{
    internal ApiV1PageRevisionConflictDetails(string pageId, long expectedRevision)
    {
        PageId = pageId;
        ExpectedRevision = expectedRevision;
    }

    public string PageId { get; }

    public long ExpectedRevision { get; }
}
