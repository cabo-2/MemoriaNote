#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Persistence.Repositories;

namespace MemoriaNote.Application;

/// <summary>Identifies the value matched by a page candidate prefix.</summary>
public enum NotebookPageCandidatePrefixKind
{
    /// <summary>Matches the page name using ordinal prefix semantics.</summary>
    Name,

    /// <summary>Matches a lowercase, hyphen-free Page ID prefix.</summary>
    PageId
}

/// <summary>Describes one bounded body-free page candidate query.</summary>
public sealed class NotebookPageCandidateQueryRequest
{
    /// <summary>The largest accepted page candidate result limit.</summary>
    public const int MaximumLimit = 100;

    /// <summary>Initializes a bounded page candidate query.</summary>
    /// <param name="prefix">The semantic name or Page ID prefix, which may be empty.</param>
    /// <param name="prefixKind">The candidate value matched by the prefix.</param>
    /// <param name="tagFilter">The optional existing page-tag filter.</param>
    /// <param name="limit">The positive maximum number of candidates to return.</param>
    /// <param name="deadline">The positive total query execution time limit.</param>
    public NotebookPageCandidateQueryRequest(
        string prefix,
        NotebookPageCandidatePrefixKind prefixKind,
        NotebookPageTagFilter? tagFilter,
        int limit,
        TimeSpan deadline)
    {
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        PrefixKind = prefixKind;
        TagFilter = tagFilter;
        Limit = limit;
        Deadline = deadline;
    }

    /// <summary>Gets the semantic name or Page ID prefix.</summary>
    public string Prefix { get; }

    /// <summary>Gets the candidate value matched by the prefix.</summary>
    public NotebookPageCandidatePrefixKind PrefixKind { get; }

    /// <summary>Gets the optional existing page-tag filter.</summary>
    public NotebookPageTagFilter? TagFilter { get; }

    /// <summary>Gets the maximum number of candidates to return.</summary>
    public int Limit { get; }

    /// <summary>Gets the total query execution time limit.</summary>
    public TimeSpan Deadline { get; }
}

/// <summary>Represents one minimal body-free page candidate identity.</summary>
public sealed class NotebookPageCandidate
{
    internal NotebookPageCandidate(PageId pageId, string name)
    {
        PageId = pageId ?? throw new ArgumentNullException(nameof(pageId));
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }

    /// <summary>Gets the stable complete page identifier.</summary>
    public PageId PageId { get; }

    /// <summary>Gets the authoritative page name.</summary>
    public string Name { get; }
}

/// <summary>Provides bounded body-free page candidate queries.</summary>
public interface INotebookPageCandidateApplication
{
    /// <summary>Returns one complete bounded page candidate result.</summary>
    Task<NotebookOperationResult<IReadOnlyList<NotebookPageCandidate>>> QueryAsync(
        NotebookPageCandidateQueryRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Describes one bounded tag candidate query.</summary>
public sealed class NotebookTagCandidateQueryRequest
{
    /// <summary>The largest accepted tag candidate result limit.</summary>
    public const int MaximumLimit = 100;

    /// <summary>Initializes a bounded tag candidate query.</summary>
    /// <param name="prefix">The ordinal literal tag-label prefix, which may be empty.</param>
    /// <param name="limit">The positive maximum number of candidates to return.</param>
    /// <param name="deadline">The positive total query execution time limit.</param>
    public NotebookTagCandidateQueryRequest(
        string prefix,
        int limit,
        TimeSpan deadline)
    {
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        Limit = limit;
        Deadline = deadline;
    }

    /// <summary>Gets the ordinal literal tag-label prefix.</summary>
    public string Prefix { get; }

    /// <summary>Gets the maximum number of candidates to return.</summary>
    public int Limit { get; }

    /// <summary>Gets the total query execution time limit.</summary>
    public TimeSpan Deadline { get; }
}

/// <summary>Describes one bounded target-specific tag mutation candidate query.</summary>
public sealed class NotebookTagMutationCandidateQueryRequest
{
    /// <summary>Initializes a target-specific tag mutation candidate query.</summary>
    /// <param name="selector">The exact page target.</param>
    /// <param name="mutationKind">The add or remove operation being completed.</param>
    /// <param name="prefix">The ordinal literal tag-label prefix, which may be empty.</param>
    /// <param name="limit">The positive maximum number of candidates to return.</param>
    /// <param name="deadline">The positive total query execution time limit.</param>
    public NotebookTagMutationCandidateQueryRequest(
        PageSelector selector,
        NotebookPageTagMutationKind mutationKind,
        string prefix,
        int limit,
        TimeSpan deadline)
    {
        Selector = selector ?? throw new ArgumentNullException(nameof(selector));
        MutationKind = mutationKind;
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        Limit = limit;
        Deadline = deadline;
    }

    /// <summary>Gets the exact page target.</summary>
    public PageSelector Selector { get; }

    /// <summary>Gets the add or remove operation being completed.</summary>
    public NotebookPageTagMutationKind MutationKind { get; }

    /// <summary>Gets the ordinal literal tag-label prefix.</summary>
    public string Prefix { get; }

    /// <summary>Gets the maximum number of candidates to return.</summary>
    public int Limit { get; }

    /// <summary>Gets the total query execution time limit.</summary>
    public TimeSpan Deadline { get; }
}

/// <summary>Provides read-only page-tag snapshots and bounded tag queries.</summary>
public interface INotebookPageTagReadApplication
{
    /// <summary>Resolves one exact page target without reading its body.</summary>
    Task<NotebookOperationResult<NotebookPageTagSnapshot>> ResolveAsync(
        PageSelector selector,
        CancellationToken cancellationToken = default);

    /// <summary>Queries the distinct labels currently used by notebook pages.</summary>
    Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>> QueryCatalogAsync(
        NotebookTagCatalogQueryRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Returns one complete bounded literal-prefix tag candidate result.</summary>
    Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryCandidatesAsync(
            NotebookTagCandidateQueryRequest request,
            CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns target-specific add or remove candidates from one tag snapshot.
    /// </summary>
    Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>>
        QueryMutationCandidatesAsync(
            NotebookTagMutationCandidateQueryRequest request,
            CancellationToken cancellationToken = default);
}

/// <summary>Owns read-only candidate operations for one validated notebook.</summary>
public sealed class NotebookReadApplicationSession : IAsyncDisposable
{
    private readonly NotebookSessionLifetime _lifetime = new();

    internal NotebookReadApplicationSession(
        NotebookDescriptor notebook,
        INotebookRepositoryProvider provider)
    {
        Notebook = notebook ?? throw new ArgumentNullException(nameof(notebook));
        ArgumentNullException.ThrowIfNull(provider);
        PageCandidates = new NotebookPageCandidateApplicationAdapter(
            notebook.NotebookId,
            provider.PageReader,
            _lifetime);
        PageTags = new NotebookPageTagReadApplicationAdapter(
            notebook.NotebookId,
            provider.PageTagReader,
            _lifetime);
    }

    /// <summary>Gets the validated notebook descriptor.</summary>
    public NotebookDescriptor Notebook { get; }

    /// <summary>Gets bounded body-free page candidate operations.</summary>
    public INotebookPageCandidateApplication PageCandidates { get; }

    /// <summary>Gets read-only page-tag operations.</summary>
    public INotebookPageTagReadApplication PageTags { get; }

    internal NotebookSessionLifetime Lifetime => _lifetime;

    /// <summary>Ends the logical read-only session and prevents further operations.</summary>
    public ValueTask DisposeAsync() => _lifetime.DisposeAsync();
}
