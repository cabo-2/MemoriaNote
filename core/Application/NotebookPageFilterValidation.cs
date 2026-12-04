#nullable enable

using System;
using System.Linq;
using MemoriaNote.Domain.Queries;

namespace MemoriaNote.Application;

internal static class NotebookPageFilterValidation
{
    internal static NotebookFailure? ValidateNamePattern(
        string? source,
        string codePrefix,
        out MemoriaNoteGlob pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codePrefix);
        if (source is null)
        {
            pattern = MemoriaNoteGlob.MatchAll;
            return null;
        }
        if (MemoriaNoteGlobParser.TryParse(source, out var parsed, out var error))
        {
            pattern = parsed!;
            return null;
        }

        pattern = MemoriaNoteGlob.MatchAll;
        return error switch
        {
            MemoriaNoteGlobParseError.Empty => NotebookFailureFactory.Validation(
                $"{codePrefix}.empty_pattern",
                "A page-name pattern must not be empty."),
            MemoriaNoteGlobParseError.SourceTooLong => NotebookFailureFactory.Validation(
                $"{codePrefix}.pattern_too_long",
                $"A page-name pattern must contain at most " +
                $"{MemoriaNoteGlob.MaximumSourceScalarCount} Unicode scalars."),
            _ => NotebookFailureFactory.Validation(
                $"{codePrefix}.invalid_pattern",
                "The page-name pattern is not valid MemoriaNote glob syntax.")
        };
    }

    internal static NotebookFailure? ValidateTagFilter(
        NotebookPageTagFilter? source,
        out PageTagFilter? filter)
    {
        filter = null;
        if (source is null)
            return null;

        var validated = NotebookPageTagValidator.ValidateFilter(source);
        if (!validated.IsSuccess)
            return validated.Failure;

        var patterns = validated.Value!.Patterns.Select(pattern =>
        {
            if (!MemoriaNoteGlobParser.TryParse(pattern, out var parsed, out _))
                throw new InvalidOperationException("A validated tag pattern could not be parsed.");
            return parsed!;
        }).ToArray();
        filter = new PageTagFilter(patterns, validated.Value.Untagged);
        return null;
    }
}
