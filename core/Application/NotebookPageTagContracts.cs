#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Domain.Queries;

namespace MemoriaNote.Application;

/// <summary>Describes page-tag conditions joined by logical AND.</summary>
public sealed class NotebookPageTagFilter
{
    private readonly IReadOnlyList<string> _patterns;

    /// <summary>Initializes a page-tag filter.</summary>
    /// <param name="patterns">
    /// MemoriaNote glob patterns that must each match at least one tag label.
    /// </param>
    /// <param name="untagged">Whether only pages without tag labels match.</param>
    public NotebookPageTagFilter(
        IReadOnlyList<string> patterns,
        bool untagged = false)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        _patterns = Array.AsReadOnly([.. patterns]);
        Untagged = untagged;
    }

    /// <summary>Gets the tag-label glob patterns joined by logical AND.</summary>
    public IReadOnlyList<string> Patterns => _patterns;

    /// <summary>Gets whether only pages without tag labels match.</summary>
    public bool Untagged { get; }
}

/// <summary>Combines an optional page-name glob with optional page-tag conditions.</summary>
public sealed class NotebookPageQueryFilter
{
    /// <summary>Initializes a page-query filter.</summary>
    /// <param name="namePattern">
    /// The optional MemoriaNote glob matched against the complete page name.
    /// </param>
    /// <param name="tags">The optional page-tag conditions.</param>
    public NotebookPageQueryFilter(
        string? namePattern = null,
        NotebookPageTagFilter? tags = null)
    {
        NamePattern = namePattern;
        Tags = tags;
    }

    /// <summary>Gets the optional complete page-name glob.</summary>
    public string? NamePattern { get; }

    /// <summary>Gets the optional page-tag conditions.</summary>
    public NotebookPageTagFilter? Tags { get; }
}

/// <summary>Combines an optional page-name glob with body-search tag conditions.</summary>
public sealed class NotebookBodySearchFilter
{
    /// <summary>Initializes a body-search filter.</summary>
    /// <param name="namePattern">
    /// The optional MemoriaNote glob matched against the complete page name.
    /// </param>
    /// <param name="tags">The optional page-tag conditions.</param>
    public NotebookBodySearchFilter(
        string? namePattern = null,
        NotebookPageTagFilter? tags = null)
    {
        NamePattern = namePattern;
        Tags = tags;
    }

    /// <summary>Gets the optional complete page-name glob.</summary>
    public string? NamePattern { get; }

    /// <summary>Gets the optional page-tag conditions.</summary>
    public NotebookPageTagFilter? Tags { get; }
}

/// <summary>Identifies the fields materialized by a page-summary query.</summary>
public enum NotebookPageQueryProjection
{
    /// <summary>Returns the existing body-free summary fields.</summary>
    Summary,

    /// <summary>Also returns the authoritative canonical page-tag collection.</summary>
    SummaryWithTags
}

/// <summary>Represents the body-free tag state of one notebook page.</summary>
public sealed class NotebookPageTagSnapshot
{
    private readonly IReadOnlyList<string> _tags;

    internal NotebookPageTagSnapshot(
        NotebookId notebookId,
        PageId pageId,
        string name,
        long revision,
        IReadOnlyList<string> tags)
    {
        NotebookId = notebookId;
        PageId = pageId;
        Name = name;
        Revision = revision;
        _tags = Array.AsReadOnly([.. tags]);
    }

    /// <summary>Gets the owning notebook identifier.</summary>
    public NotebookId NotebookId { get; }

    /// <summary>Gets the stable page identifier.</summary>
    public PageId PageId { get; }

    /// <summary>Gets the page name.</summary>
    public string Name { get; }

    /// <summary>Gets the optimistic-concurrency revision.</summary>
    public long Revision { get; }

    /// <summary>Gets the canonical, duplicate-free tag collection.</summary>
    public IReadOnlyList<string> Tags => _tags;
}

/// <summary>Identifies one page-tag set operation.</summary>
public enum NotebookPageTagMutationKind
{
    /// <summary>Adds the requested labels to the current collection.</summary>
    Add,

    /// <summary>Removes the requested labels from the current collection.</summary>
    Remove,

    /// <summary>Replaces the complete current collection.</summary>
    Replace
}

/// <summary>Describes one page-tag set operation.</summary>
public sealed class NotebookPageTagMutationRequest
{
    private readonly IReadOnlyList<string> _labels;

    /// <summary>Initializes a page-tag mutation request.</summary>
    /// <param name="kind">The set operation to perform.</param>
    /// <param name="labels">The complete literal label input for the operation.</param>
    public NotebookPageTagMutationRequest(
        NotebookPageTagMutationKind kind,
        IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        Kind = kind;
        _labels = Array.AsReadOnly([.. labels]);
    }

    /// <summary>Gets the requested set operation.</summary>
    public NotebookPageTagMutationKind Kind { get; }

    /// <summary>Gets a copy of the literal input labels.</summary>
    public IReadOnlyList<string> Labels => _labels;
}

/// <summary>Reports one completed page-tag mutation.</summary>
public sealed class NotebookPageTagMutationResult
{
    internal NotebookPageTagMutationResult(
        bool changed,
        NotebookPageTagSnapshot snapshot)
    {
        Changed = changed;
        Snapshot = snapshot;
    }

    /// <summary>Gets whether the authoritative collection changed.</summary>
    public bool Changed { get; }

    /// <summary>Gets the authoritative result snapshot.</summary>
    public NotebookPageTagSnapshot Snapshot { get; }
}

/// <summary>Identifies the fields returned by a tag catalog query.</summary>
public enum NotebookTagCatalogProjection
{
    /// <summary>Returns tag labels only.</summary>
    Label,

    /// <summary>Returns tag labels and distinct page usage counts.</summary>
    LabelWithUsageCount
}

/// <summary>Describes one bounded tag catalog query.</summary>
public sealed class NotebookTagCatalogQueryRequest
{
    /// <summary>Initializes a tag catalog query.</summary>
    /// <param name="pattern">
    /// The optional MemoriaNote glob matched against complete tag labels.
    /// </param>
    /// <param name="projection">The catalog fields to materialize.</param>
    /// <param name="limit">The optional positive maximum result count.</param>
    public NotebookTagCatalogQueryRequest(
        string? pattern = null,
        NotebookTagCatalogProjection projection = NotebookTagCatalogProjection.Label,
        int? limit = null)
    {
        Pattern = pattern;
        Projection = projection;
        Limit = limit;
    }

    /// <summary>Gets the optional complete tag-label glob.</summary>
    public string? Pattern { get; }

    /// <summary>Gets the catalog projection.</summary>
    public NotebookTagCatalogProjection Projection { get; }

    /// <summary>Gets the optional maximum result count.</summary>
    public int? Limit { get; }
}

/// <summary>Represents one tag catalog entry.</summary>
public sealed class NotebookTagCatalogEntry
{
    internal NotebookTagCatalogEntry(string label, int? usageCount)
    {
        Label = label;
        UsageCount = usageCount;
    }

    /// <summary>Gets the canonical tag label.</summary>
    public string Label { get; }

    /// <summary>
    /// Gets the distinct page usage count when requested, or null otherwise.
    /// </summary>
    public int? UsageCount { get; }
}

/// <summary>Provides storage-independent page-tag operations.</summary>
public interface INotebookPageTagApplication
{
    /// <summary>Resolves one exact page target without reading its body.</summary>
    Task<NotebookOperationResult<NotebookPageTagSnapshot>> ResolveAsync(
        PageSelector selector,
        CancellationToken cancellationToken = default);

    /// <summary>Applies a tag-only mutation when the expected revision is current.</summary>
    Task<NotebookOperationResult<NotebookPageTagMutationResult>> MutateAsync(
        PageId pageId,
        long expectedRevision,
        NotebookPageTagMutationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Queries the distinct labels currently used by notebook pages.</summary>
    Task<NotebookOperationResult<IReadOnlyList<NotebookTagCatalogEntry>>> QueryCatalogAsync(
        NotebookTagCatalogQueryRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Validates page-tag input without performing I/O.</summary>
public static class NotebookPageTagValidator
{
    /// <summary>Validates, deduplicates, and canonically orders literal tag labels.</summary>
    public static NotebookOperationResult<IReadOnlyList<string>> ValidateLabels(
        IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return PageTagPolicy.TryCanonicalize(labels, out var canonical, out _)
            ? NotebookOperationResult<IReadOnlyList<string>>.Succeeded(canonical)
            : NotebookOperationResult<IReadOnlyList<string>>.Failed(
                NotebookFailureFactory.Validation(
                    "tag.invalid_label",
                    "A tag label is invalid. Labels must contain 1 to 64 Unicode " +
                    "scalars, have no leading or trailing whitespace, and contain " +
                    "no control characters."));
    }

    /// <summary>Validates one MemoriaNote glob used against complete tag labels.</summary>
    public static NotebookOperationResult<string> ValidatePattern(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        return MemoriaNoteGlobParser.TryParse(pattern, out _, out var error)
            ? NotebookOperationResult<string>.Succeeded(pattern)
            : NotebookOperationResult<string>.Failed(PatternFailure(error));
    }

    /// <summary>Validates and defensively copies a complete page-tag filter.</summary>
    public static NotebookOperationResult<NotebookPageTagFilter> ValidateFilter(
        NotebookPageTagFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Untagged && filter.Patterns.Count > 0)
        {
            return NotebookOperationResult<NotebookPageTagFilter>.Failed(
                NotebookFailureFactory.Validation(
                    "tag.filter.conflict",
                    "Tag patterns and the untagged condition cannot be used together."));
        }
        if (!filter.Untagged && filter.Patterns.Count == 0)
        {
            return NotebookOperationResult<NotebookPageTagFilter>.Failed(
                NotebookFailureFactory.Validation(
                    "tag.filter.empty",
                    "A tag filter must contain a pattern or select untagged pages."));
        }

        var unique = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pattern in filter.Patterns)
        {
            var validated = ValidatePattern(pattern);
            if (!validated.IsSuccess)
            {
                return NotebookOperationResult<NotebookPageTagFilter>.Failed(
                    validated.Failure!);
            }
            if (seen.Add(pattern))
                unique.Add(pattern);
        }

        return NotebookOperationResult<NotebookPageTagFilter>.Succeeded(
            new NotebookPageTagFilter(unique.AsReadOnly(), filter.Untagged));
    }

    internal static NotebookFailure PatternFailure(MemoriaNoteGlobParseError error) =>
        error switch
        {
            MemoriaNoteGlobParseError.Empty => NotebookFailureFactory.Validation(
                "tag.pattern.empty",
                "A tag pattern must not be empty."),
            MemoriaNoteGlobParseError.SourceTooLong => NotebookFailureFactory.Validation(
                "tag.pattern.too_long",
                $"A tag pattern must contain at most " +
                $"{MemoriaNoteGlob.MaximumSourceScalarCount} Unicode scalars."),
            _ => NotebookFailureFactory.Validation(
                "tag.pattern.invalid",
                "The tag pattern is not valid MemoriaNote glob syntax.")
        };
}
