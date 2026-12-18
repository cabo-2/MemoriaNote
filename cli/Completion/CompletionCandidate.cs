#nullable enable

using System;
using System.Globalization;
using System.Text;

namespace MemoriaNote.Cli.Completion;

internal enum CompletionCandidateKind
{
    Notebook,
    PageName,
    PageNamePattern,
    PageId,
    TagLabel,
    TagPattern
}

internal sealed class CompletionCandidate
{
    internal CompletionCandidate(
        CompletionCandidateKind kind,
        string value,
        string display,
        string? description = null)
    {
        if (!Enum.IsDefined(kind))
            throw new ArgumentOutOfRangeException(nameof(kind));
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(display);
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Completion candidate values cannot contain NUL.",
                nameof(value));
        }

        Kind = kind;
        Value = value;
        Display = SanitizeDisplay(display);
        Description = SanitizeDisplay(description ?? string.Empty);
    }

    internal CompletionCandidateKind Kind { get; }

    internal string Value { get; }

    internal string Display { get; }

    internal string Description { get; }

    private static string SanitizeDisplay(string value)
    {
        var output = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or
                UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or
                UnicodeCategory.ParagraphSeparator)
            {
                output.Append('\uFFFD');
                continue;
            }
            output.Append(rune.ToString());
        }
        return output.ToString();
    }
}
