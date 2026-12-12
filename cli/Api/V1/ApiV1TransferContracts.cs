#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1ImportNameMode>))]
internal enum ApiV1ImportNameMode
{
    [JsonStringEnumMemberName("preserve-selected-extension")]
    PreserveSelectedExtension,

    [JsonStringEnumMemberName("strip-selected-extension")]
    StripSelectedExtension
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1ImportConflictPolicy>))]
internal enum ApiV1ImportConflictPolicy
{
    [JsonStringEnumMemberName("fail")]
    Fail,

    [JsonStringEnumMemberName("skip")]
    Skip,

    [JsonStringEnumMemberName("replace")]
    Replace
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1ExportNameMode>))]
internal enum ApiV1ExportNameMode
{
    [JsonStringEnumMemberName("preserve-portable-extension")]
    PreservePortableExtension,

    [JsonStringEnumMemberName("append-text-extension")]
    AppendTextExtension
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1ExportNameConflictPolicy>))]
internal enum ApiV1ExportNameConflictPolicy
{
    [JsonStringEnumMemberName("fail")]
    Fail,

    [JsonStringEnumMemberName("id-suffix")]
    IdSuffix
}

internal sealed class ApiV1NotebookImportData
{
    internal ApiV1NotebookImportData(
        ApiV1NotebookReference target,
        string sourceDirectory,
        IReadOnlyList<string> extensions,
        ApiV1ImportNameMode nameMode,
        ApiV1ImportConflictPolicy conflictPolicy,
        bool dryRun,
        int createdCount,
        int replacedCount,
        int skippedCount)
    {
        Target = target ?? throw new ArgumentNullException(nameof(target));
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentNullException.ThrowIfNull(extensions);
        if (extensions.Count == 0)
            throw new ArgumentException("At least one extension is required.", nameof(extensions));
        if (createdCount < 0 || replacedCount < 0 || skippedCount < 0)
            throw new ArgumentOutOfRangeException(nameof(createdCount));
        SourceDirectory = sourceDirectory;
        Extensions = Array.AsReadOnly([.. extensions]);
        NameMode = nameMode;
        ConflictPolicy = conflictPolicy;
        DryRun = dryRun;
        CreatedCount = createdCount;
        ReplacedCount = replacedCount;
        SkippedCount = skippedCount;
        Changed = !dryRun && createdCount + replacedCount > 0;
    }

    public ApiV1NotebookReference Target { get; }
    public string SourceDirectory { get; }
    public IReadOnlyList<string> Extensions { get; }
    public ApiV1ImportNameMode NameMode { get; }
    public ApiV1ImportConflictPolicy ConflictPolicy { get; }
    public bool DryRun { get; }
    public int CreatedCount { get; }
    public int ReplacedCount { get; }
    public int SkippedCount { get; }
    public bool Changed { get; }
}

internal sealed class ApiV1NotebookExportData
{
    internal ApiV1NotebookExportData(
        ApiV1NotebookReference source,
        string destinationDirectory,
        ApiV1ExportNameMode nameMode,
        ApiV1ExportNameConflictPolicy nameConflictPolicy,
        int exportedCount,
        bool destinationPublished)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        if (exportedCount < 0)
            throw new ArgumentOutOfRangeException(nameof(exportedCount));
        DestinationDirectory = destinationDirectory;
        NameMode = nameMode;
        NameConflictPolicy = nameConflictPolicy;
        ExportedCount = exportedCount;
        DestinationPublished = destinationPublished;
        Changed = destinationPublished;
    }

    public ApiV1NotebookReference Source { get; }
    public string DestinationDirectory { get; }
    public ApiV1ExportNameMode NameMode { get; }
    public ApiV1ExportNameConflictPolicy NameConflictPolicy { get; }
    public int ExportedCount { get; }
    public bool DestinationPublished { get; }
    public bool Changed { get; }
}

internal sealed class ApiV1ExtensionIndexDetails : ApiV1Details
{
    internal ApiV1ExtensionIndexDetails(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index));
        Index = index;
    }

    public int Index { get; }
}

internal sealed class ApiV1ImportSourceDetails : ApiV1Details
{
    internal ApiV1ImportSourceDetails(string sourceDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        SourceDirectory = sourceDirectory;
    }

    public string SourceDirectory { get; }
}

internal sealed class ApiV1ImportTargetDetails : ApiV1Details
{
    internal ApiV1ImportTargetDetails(ApiV1NotebookReference target)
    {
        Target = target ?? throw new ArgumentNullException(nameof(target));
    }

    public ApiV1NotebookReference Target { get; }
}

internal sealed class ApiV1ExportDestinationDetails : ApiV1Details
{
    internal ApiV1ExportDestinationDetails(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        DestinationPath = destinationPath;
    }

    public string DestinationPath { get; }
}
