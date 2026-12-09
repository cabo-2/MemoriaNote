#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MemoriaNote.Domain.Queries;

namespace MemoriaNote.Domain.Repositories;

internal enum RepositoryPageQuerySort
{
    Name,
    Updated,
    Created
}

internal enum RepositoryPageQueryProjection
{
    Summary,
    SummaryWithTags
}

internal sealed class RepositoryPageQuery
{
    internal RepositoryPageQuery(
        MemoriaNoteGlob pattern,
        RepositoryPageQuerySort sort,
        bool reverse,
        int? limit)
        : this(
            pattern,
            tagFilter: null,
            RepositoryPageQueryProjection.Summary,
            sort,
            reverse,
            limit)
    {
    }

    internal RepositoryPageQuery(
        MemoriaNoteGlob pattern,
        PageTagFilter? tagFilter,
        RepositoryPageQueryProjection projection,
        RepositoryPageQuerySort sort,
        bool reverse,
        int? limit)
    {
        Pattern = pattern ?? throw new ArgumentNullException(nameof(pattern));
        if (!Enum.IsDefined(projection))
            throw new ArgumentOutOfRangeException(nameof(projection));
        if (!Enum.IsDefined(sort))
            throw new ArgumentOutOfRangeException(nameof(sort));
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit));

        TagFilter = tagFilter;
        Projection = projection;
        Sort = sort;
        Reverse = reverse;
        Limit = limit;
    }

    internal MemoriaNoteGlob Pattern { get; }

    internal PageTagFilter? TagFilter { get; }

    internal RepositoryPageQueryProjection Projection { get; }

    internal RepositoryPageQuerySort Sort { get; }

    internal bool Reverse { get; }

    internal int? Limit { get; }
}

internal sealed class RepositoryPageQueryBatch
{
    private readonly IReadOnlyList<RepositoryPageSummary> _summaries;

    internal RepositoryPageQueryBatch(
        IReadOnlyList<RepositoryPageSummary> summaries,
        bool isCompleted)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        _summaries = new ReadOnlyCollection<RepositoryPageSummary>([.. summaries]);
        IsCompleted = isCompleted;
    }

    internal IReadOnlyList<RepositoryPageSummary> Summaries => _summaries;

    internal bool IsCompleted { get; }
}

internal enum RepositoryPageCandidatePrefixKind
{
    Name,
    PageId
}

internal sealed class RepositoryPageCandidateQuery
{
    internal RepositoryPageCandidateQuery(
        string prefix,
        RepositoryPageCandidatePrefixKind prefixKind,
        PageTagFilter? tagFilter,
        int limit)
    {
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        if (!Enum.IsDefined(prefixKind))
            throw new ArgumentOutOfRangeException(nameof(prefixKind));
        if (limit <= 0)
            throw new ArgumentOutOfRangeException(nameof(limit));

        PrefixKind = prefixKind;
        TagFilter = tagFilter;
        Limit = limit;
    }

    internal string Prefix { get; }

    internal RepositoryPageCandidatePrefixKind PrefixKind { get; }

    internal PageTagFilter? TagFilter { get; }

    internal int Limit { get; }
}

internal sealed record RepositoryPageCandidate(PageId PageId, string Name);
