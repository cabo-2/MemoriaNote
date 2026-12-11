#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1WorkspaceStatusKind>))]
internal enum ApiV1WorkspaceStatusKind
{
    [JsonStringEnumMemberName("root")]
    Root,

    [JsonStringEnumMemberName("ready")]
    Ready,

    [JsonStringEnumMemberName("missing")]
    Missing,

    [JsonStringEnumMemberName("invalid")]
    Invalid,

    [JsonStringEnumMemberName("unsupported")]
    Unsupported,

    [JsonStringEnumMemberName("read-only")]
    ReadOnly
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1WorkspaceStatusSubject>))]
internal enum ApiV1WorkspaceStatusSubject
{
    [JsonStringEnumMemberName("workspace")]
    Workspace,

    [JsonStringEnumMemberName("notebook")]
    Notebook
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1NotebookStatusKind>))]
internal enum ApiV1NotebookStatusKind
{
    [JsonStringEnumMemberName("ready")]
    Ready,

    [JsonStringEnumMemberName("read-only")]
    ReadOnly,

    [JsonStringEnumMemberName("missing")]
    Missing,

    [JsonStringEnumMemberName("invalid")]
    Invalid,

    [JsonStringEnumMemberName("unsupported")]
    Unsupported
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1NotebookEntryKind>))]
internal enum ApiV1NotebookEntryKind
{
    [JsonStringEnumMemberName("file")]
    File,

    [JsonStringEnumMemberName("symbolic-link")]
    SymbolicLink
}

[JsonConverter(typeof(JsonStringEnumConverter<ApiV1MetadataField>))]
internal enum ApiV1MetadataField
{
    [JsonStringEnumMemberName("title")]
    Title,

    [JsonStringEnumMemberName("description")]
    Description,

    [JsonStringEnumMemberName("author")]
    Author,

    [JsonStringEnumMemberName("tag")]
    Tag,

    [JsonStringEnumMemberName("read-only")]
    ReadOnly
}

internal sealed class ApiV1NotebookReference
{
    internal ApiV1NotebookReference(string name, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Name = name;
        Path = path;
    }

    public string Name { get; }

    public string Path { get; }
}

internal sealed class ApiV1NotebookDescriptor
{
    internal ApiV1NotebookDescriptor(
        string name,
        string path,
        int formatVersion,
        bool readOnly)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (formatVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));

        Name = name;
        Path = path;
        FormatVersion = formatVersion;
        ReadOnly = readOnly;
    }

    public string Name { get; }

    public string Path { get; }

    public int FormatVersion { get; }

    public bool ReadOnly { get; }
}

internal sealed class ApiV1WorkspaceStatusData
{
    internal ApiV1WorkspaceStatusData(
        string workspacePath,
        ApiV1NotebookReference? selection,
        ApiV1WorkspaceStatusKind status,
        ApiV1WorkspaceStatusSubject subject,
        long? formatVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        if (formatVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));

        WorkspacePath = workspacePath;
        Selection = selection;
        Status = status;
        Subject = subject;
        FormatVersion = formatVersion;
    }

    public string WorkspacePath { get; }

    public ApiV1NotebookReference? Selection { get; }

    public ApiV1WorkspaceStatusKind Status { get; }

    public ApiV1WorkspaceStatusSubject Subject { get; }

    public long? FormatVersion { get; }
}

internal sealed class ApiV1NotebookListEntry
{
    internal ApiV1NotebookListEntry(
        string name,
        string path,
        bool isCurrent,
        ApiV1NotebookStatusKind status,
        ApiV1NotebookEntryKind? entryKind,
        long? formatVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (formatVersion <= 0)
            throw new ArgumentOutOfRangeException(nameof(formatVersion));

        Name = name;
        Path = path;
        IsCurrent = isCurrent;
        Status = status;
        EntryKind = entryKind;
        FormatVersion = formatVersion;
    }

    public string Name { get; }

    public string Path { get; }

    public bool IsCurrent { get; }

    public ApiV1NotebookStatusKind Status { get; }

    public ApiV1NotebookEntryKind? EntryKind { get; }

    public long? FormatVersion { get; }
}

internal sealed class ApiV1NotebookListData
{
    internal ApiV1NotebookListData(
        string workspacePath,
        IReadOnlyList<ApiV1NotebookListEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        ArgumentNullException.ThrowIfNull(entries);
        WorkspacePath = workspacePath;
        Entries = Array.AsReadOnly([.. entries]);
    }

    public string WorkspacePath { get; }

    public IReadOnlyList<ApiV1NotebookListEntry> Entries { get; }
}

internal sealed class ApiV1NotebookCreateData
{
    internal ApiV1NotebookCreateData(ApiV1NotebookDescriptor notebook)
    {
        Notebook = notebook ?? throw new ArgumentNullException(nameof(notebook));
    }

    public ApiV1NotebookDescriptor Notebook { get; }
}

internal sealed class ApiV1NotebookSelectData
{
    internal ApiV1NotebookSelectData(
        string workspacePath,
        ApiV1NotebookReference? before,
        ApiV1NotebookReference? after,
        bool changed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        WorkspacePath = workspacePath;
        Before = before;
        After = after;
        Changed = changed;
    }

    public string WorkspacePath { get; }

    public ApiV1NotebookReference? Before { get; }

    public ApiV1NotebookReference? After { get; }

    public bool Changed { get; }
}

internal sealed class ApiV1ManagedMetadata
{
    internal ApiV1ManagedMetadata(
        string title,
        string description,
        string author,
        string tag,
        bool readOnly,
        string? createTime)
    {
        Title = title ?? throw new ArgumentNullException(nameof(title));
        Description = description ?? throw new ArgumentNullException(nameof(description));
        Author = author ?? throw new ArgumentNullException(nameof(author));
        Tag = tag ?? throw new ArgumentNullException(nameof(tag));
        ReadOnly = readOnly;
        CreateTime = createTime;
    }

    public string Title { get; }

    public string Description { get; }

    public string Author { get; }

    public string Tag { get; }

    public bool ReadOnly { get; }

    public string? CreateTime { get; }
}

internal sealed class ApiV1MetadataExtension
{
    internal ApiV1MetadataExtension(string key, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key;
        Value = value;
    }

    public string Key { get; }

    public string? Value { get; }
}

internal sealed class ApiV1NotebookMetadataData
{
    internal ApiV1NotebookMetadataData(
        ApiV1NotebookDescriptor notebook,
        ApiV1ManagedMetadata managed,
        IReadOnlyList<ApiV1MetadataExtension> extensions)
    {
        Notebook = notebook ?? throw new ArgumentNullException(nameof(notebook));
        Managed = managed ?? throw new ArgumentNullException(nameof(managed));
        ArgumentNullException.ThrowIfNull(extensions);
        Extensions = Array.AsReadOnly([.. extensions]);
    }

    public ApiV1NotebookDescriptor Notebook { get; }

    public ApiV1ManagedMetadata Managed { get; }

    public IReadOnlyList<ApiV1MetadataExtension> Extensions { get; }
}

internal sealed class ApiV1NotebookMetadataUpdateData
{
    internal ApiV1NotebookMetadataUpdateData(
        ApiV1NotebookDescriptor notebook,
        ApiV1MetadataField field,
        string? before,
        string? after,
        bool changed)
    {
        Notebook = notebook ?? throw new ArgumentNullException(nameof(notebook));
        Field = field;
        Before = before;
        After = after;
        Changed = changed;
    }

    public ApiV1NotebookDescriptor Notebook { get; }

    public ApiV1MetadataField Field { get; }

    public string? Before { get; }

    public string? After { get; }

    public bool Changed { get; }
}

internal sealed class ApiV1PathDetails : ApiV1Details
{
    internal ApiV1PathDetails(string? path)
    {
        Path = path;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Path { get; }
}

internal sealed class ApiV1WorkspaceDetails : ApiV1Details
{
    internal ApiV1WorkspaceDetails(string workspacePath, long? formatVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        WorkspacePath = workspacePath;
        FormatVersion = formatVersion;
    }

    public string WorkspacePath { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FormatVersion { get; }
}

internal sealed class ApiV1NotebookNameDetails : ApiV1Details
{
    internal ApiV1NotebookNameDetails(string name)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }

    public string Name { get; }
}

internal sealed class ApiV1NotebookPathDetails : ApiV1Details
{
    internal ApiV1NotebookPathDetails(string path, long? formatVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = path;
        FormatVersion = formatVersion;
    }

    public string Path { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? FormatVersion { get; }
}

internal sealed class ApiV1NotebookNotFoundDetails : ApiV1Details
{
    internal ApiV1NotebookNotFoundDetails(
        string workspacePath,
        string name,
        string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        WorkspacePath = workspacePath;
        Name = name;
        Path = path;
    }

    public string WorkspacePath { get; }

    public string Name { get; }

    public string Path { get; }
}

internal sealed class ApiV1MetadataInvalidChangeDetails : ApiV1Details
{
    internal ApiV1MetadataInvalidChangeDetails(string? field = null)
    {
        Field = field;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Field { get; }
}
