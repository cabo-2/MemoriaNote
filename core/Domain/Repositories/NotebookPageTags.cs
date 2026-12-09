#nullable enable

using System;
using System.Collections.Generic;
using MemoriaNote.Domain.Queries;

namespace MemoriaNote.Domain.Repositories;

/// <summary>Represents the body-free tag state of one persisted page.</summary>
internal sealed class RepositoryPageTagSnapshot
{
    private readonly IReadOnlyList<string> _tags;

    internal RepositoryPageTagSnapshot(
        NotebookId notebookId,
        PageId pageId,
        string name,
        long revision,
        IReadOnlyList<string> tags)
    {
        NotebookId = notebookId ?? throw new ArgumentNullException(nameof(notebookId));
        PageId = pageId ?? throw new ArgumentNullException(nameof(pageId));
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Revision = revision;
        ArgumentNullException.ThrowIfNull(tags);
        _tags = Array.AsReadOnly([.. tags]);
    }

    internal NotebookId NotebookId { get; }

    internal PageId PageId { get; }

    internal string Name { get; }

    internal long Revision { get; }

    internal IReadOnlyList<string> Tags => _tags;
}

/// <summary>Identifies one repository tag catalog projection.</summary>
internal enum RepositoryTagCatalogProjection
{
    Label,
    LabelWithUsageCount
}

/// <summary>Describes one provider-independent tag catalog query.</summary>
internal sealed class RepositoryTagCatalogQuery
{
    internal RepositoryTagCatalogQuery(
        MemoriaNoteGlob? pattern,
        RepositoryTagCatalogProjection projection,
        int? limit)
    {
        Pattern = pattern;
        Projection = projection;
        Limit = limit;
    }

    internal MemoriaNoteGlob? Pattern { get; }

    internal RepositoryTagCatalogProjection Projection { get; }

    internal int? Limit { get; }
}

/// <summary>Represents one repository tag catalog entry.</summary>
internal sealed record RepositoryTagCatalogEntry(string Label, int? UsageCount);

/// <summary>Describes one bounded literal-prefix tag candidate query.</summary>
internal sealed class RepositoryTagCandidateQuery
{
    internal RepositoryTagCandidateQuery(string prefix, int limit)
    {
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit));

        Limit = limit;
    }

    internal string Prefix { get; }

    internal int Limit { get; }
}

/// <summary>Contains one consistent mutation preflight snapshot.</summary>
internal sealed record RepositoryPageTagMutationState(
    RepositoryPageTagSnapshot? Snapshot,
    bool IsReadOnly);

/// <summary>Classifies the outcome of one tag-only repository mutation.</summary>
internal enum RepositoryPageTagWriteStatus
{
    Success,
    NotFound,
    RevisionConflict,
    ReadOnly
}

/// <summary>Reports one tag-only repository mutation.</summary>
internal sealed class RepositoryPageTagWriteResult
{
    private RepositoryPageTagWriteResult(
        RepositoryPageTagWriteStatus status,
        RepositoryPageTagSnapshot? snapshot)
    {
        Status = status;
        Snapshot = snapshot;
    }

    internal RepositoryPageTagWriteStatus Status { get; }

    internal RepositoryPageTagSnapshot? Snapshot { get; }

    internal static RepositoryPageTagWriteResult Succeeded(
        RepositoryPageTagSnapshot snapshot) =>
        new(RepositoryPageTagWriteStatus.Success, snapshot);

    internal static RepositoryPageTagWriteResult Failed(
        RepositoryPageTagWriteStatus status)
    {
        if (status == RepositoryPageTagWriteStatus.Success)
            throw new ArgumentOutOfRangeException(nameof(status));

        return new RepositoryPageTagWriteResult(status, snapshot: null);
    }
}
