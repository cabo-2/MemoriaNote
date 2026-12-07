namespace MemoriaNote.Performance.Contracts;

internal sealed class TaggedFixtureDescriptor
{
    internal const string CurrentSchemaVersion = "1";
    internal const string CurrentFixtureVersion = "tagged-cm2-v1";
    internal const string FixtureKind = "tagged-cm2";

    public string SchemaVersion { get; set; } = string.Empty;

    public string FixtureVersion { get; set; } = string.Empty;

    public string LogicalId { get; set; } = string.Empty;

    public string DatasetId { get; set; } = string.Empty;

    public string DatasetVersion { get; set; } = string.Empty;

    public string PreparedSha256 { get; set; } = string.Empty;

    public string ScaleId { get; set; } = string.Empty;

    public int PageCount { get; set; }

    public int TaggedPageCount { get; set; }

    public int UntaggedPageCount { get; set; }

    public int DistinctTagCount { get; set; }

    public TaggedFixtureArchive Archive { get; set; } = new();
}

internal sealed class TaggedFixtureArchive
{
    public string FileName { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;
}
