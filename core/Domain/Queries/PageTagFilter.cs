#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace MemoriaNote.Domain.Queries;

/// <summary>Contains validated provider-independent page-tag query conditions.</summary>
internal sealed class PageTagFilter
{
    private readonly IReadOnlyList<MemoriaNoteGlob> _patterns;

    internal PageTagFilter(
        IReadOnlyList<MemoriaNoteGlob> patterns,
        bool untagged)
    {
        ArgumentNullException.ThrowIfNull(patterns);
        if (untagged && patterns.Count > 0)
            throw new ArgumentException("Tag patterns conflict with untagged.", nameof(patterns));
        if (!untagged && patterns.Count == 0)
            throw new ArgumentException("A tag filter requires one condition.", nameof(patterns));

        _patterns = new ReadOnlyCollection<MemoriaNoteGlob>([.. patterns]);
        Untagged = untagged;
    }

    internal IReadOnlyList<MemoriaNoteGlob> Patterns => _patterns;

    internal bool Untagged { get; }

    internal bool Matches(IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        if (Untagged)
            return labels.Count == 0;

        return _patterns.All(pattern => labels.Any(label =>
            MemoriaNoteGlobMatcher.IsMatch(pattern, label)));
    }
}

/// <summary>Evaluates validated MemoriaNote globs without provider syntax.</summary>
internal static class MemoriaNoteGlobMatcher
{
    internal static bool IsMatch(MemoriaNoteGlob pattern, string value)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(value);

        var scalars = value.EnumerateRunes().ToArray();
        var memo = new Dictionary<(int Pattern, int Value), bool>();
        return Match(0, 0);

        bool Match(int patternIndex, int valueIndex)
        {
            var key = (patternIndex, valueIndex);
            if (memo.TryGetValue(key, out var cached))
                return cached;

            bool result;
            if (patternIndex == pattern.Tokens.Count)
            {
                result = valueIndex == scalars.Length;
            }
            else
            {
                result = pattern.Tokens[patternIndex] switch
                {
                    MemoriaNoteGlobManyToken =>
                        Match(patternIndex + 1, valueIndex) ||
                        (valueIndex < scalars.Length && Match(patternIndex, valueIndex + 1)),
                    MemoriaNoteGlobAnyToken =>
                        valueIndex < scalars.Length &&
                        Match(patternIndex + 1, valueIndex + 1),
                    MemoriaNoteGlobLiteralToken literal =>
                        valueIndex < scalars.Length &&
                        literal.Value == scalars[valueIndex] &&
                        Match(patternIndex + 1, valueIndex + 1),
                    MemoriaNoteGlobCharacterClassToken characterClass =>
                        valueIndex < scalars.Length &&
                        IsInClass(characterClass, scalars[valueIndex]) &&
                        Match(patternIndex + 1, valueIndex + 1),
                    _ => throw new ArgumentOutOfRangeException(nameof(pattern))
                };
            }

            memo[key] = result;
            return result;
        }
    }

    private static bool IsInClass(
        MemoriaNoteGlobCharacterClassToken characterClass,
        Rune value)
    {
        var contains = characterClass.Ranges.Any(range =>
            value.Value >= range.Start.Value && value.Value <= range.End.Value);
        return characterClass.IsNegated ? !contains : contains;
    }
}
