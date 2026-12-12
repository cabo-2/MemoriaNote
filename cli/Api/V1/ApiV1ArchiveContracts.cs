#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1ArchiveClassification>))]
internal enum ApiV1ArchiveClassification
{
    [JsonStringEnumMemberName("archive-v1")]
    ArchiveV1,

    [JsonStringEnumMemberName("legacy-archive-candidate")]
    LegacyArchiveCandidate,

    [JsonStringEnumMemberName("unrecognized-zip")]
    UnrecognizedZip,

    [JsonStringEnumMemberName("malformed-zip")]
    MalformedZip
}

internal sealed class ApiV1ArchiveValidationIssueData
{
    internal ApiV1ArchiveValidationIssueData(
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

internal sealed class ApiV1ArchiveValidationData
{
    internal ApiV1ArchiveValidationData(
        ApiV1ArchiveClassification classification,
        IReadOnlyList<ApiV1ArchiveValidationIssueData> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        Classification = classification;
        Issues = Array.AsReadOnly([.. issues]);
    }

    public ApiV1ArchiveClassification Classification { get; }

    public IReadOnlyList<ApiV1ArchiveValidationIssueData> Issues { get; }

    public int IssueCount => Issues.Count;
}

internal sealed class ApiV1NotebookBackupData
{
    internal ApiV1NotebookBackupData(
        ApiV1NotebookReference source,
        string archivePath,
        int? metadataCount,
        int? pageCount,
        bool archivePublished,
        ApiV1ArchiveValidationData? validation)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        if (metadataCount < 0)
            throw new ArgumentOutOfRangeException(nameof(metadataCount));
        if (pageCount < 0)
            throw new ArgumentOutOfRangeException(nameof(pageCount));

        ArchivePath = archivePath;
        MetadataCount = metadataCount;
        PageCount = pageCount;
        ArchivePublished = archivePublished;
        Changed = archivePublished;
        Validation = validation;
    }

    public ApiV1NotebookReference Source { get; }

    public string ArchivePath { get; }

    public int? MetadataCount { get; }

    public int? PageCount { get; }

    public bool ArchivePublished { get; }

    public bool Changed { get; }

    public ApiV1ArchiveValidationData? Validation { get; }
}

internal sealed class ApiV1NotebookRestoreData
{
    internal ApiV1NotebookRestoreData(
        string archivePath,
        ApiV1NotebookReference destination,
        bool dryRun,
        int? metadataCount,
        int? pageCount,
        bool outputPublished,
        ApiV1ArchiveValidationData? validation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        Destination = destination ?? throw new ArgumentNullException(nameof(destination));
        if (metadataCount < 0)
            throw new ArgumentOutOfRangeException(nameof(metadataCount));
        if (pageCount < 0)
            throw new ArgumentOutOfRangeException(nameof(pageCount));
        if (dryRun && outputPublished)
            throw new ArgumentException("A dry-run cannot publish output.", nameof(outputPublished));

        ArchivePath = archivePath;
        DryRun = dryRun;
        MetadataCount = metadataCount;
        PageCount = pageCount;
        OutputPublished = outputPublished;
        Changed = outputPublished;
        Validation = validation;
    }

    public string ArchivePath { get; }

    public ApiV1NotebookReference Destination { get; }

    public bool DryRun { get; }

    public int? MetadataCount { get; }

    public int? PageCount { get; }

    public bool OutputPublished { get; }

    public bool Changed { get; }

    public ApiV1ArchiveValidationData? Validation { get; }
}

internal sealed class ApiV1ArchiveSourceInvalidDetails : ApiV1Details
{
    internal ApiV1ArchiveSourceInvalidDetails(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        SourcePath = sourcePath;
    }

    public string SourcePath { get; }
}

internal sealed class ApiV1ArchiveValidationDetails : ApiV1Details
{
    internal ApiV1ArchiveValidationDetails(
        string archivePath,
        ApiV1ArchiveClassification classification,
        int issueCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        if (issueCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(issueCount));
        ArchivePath = archivePath;
        Classification = classification;
        IssueCount = issueCount;
    }

    public string ArchivePath { get; }

    public ApiV1ArchiveClassification Classification { get; }

    public int IssueCount { get; }
}

internal sealed class ApiV1PathRoleDetails : ApiV1Details
{
    internal ApiV1PathRoleDetails(string pathRole)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pathRole);
        PathRole = pathRole;
    }

    public string PathRole { get; }
}
