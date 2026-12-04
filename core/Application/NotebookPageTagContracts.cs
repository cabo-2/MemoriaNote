#nullable enable

using System;
using System.Collections.Generic;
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
