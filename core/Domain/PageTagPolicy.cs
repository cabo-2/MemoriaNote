#nullable enable

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MemoriaNote.Domain;

internal enum PageTagLabelValidationError
{
    None,
    Null,
    InvalidWhitespace,
    InvalidUnicode,
    ControlCharacter,
    TooLong
}

/// <summary>Owns provider-independent page-tag value semantics.</summary>
internal static class PageTagPolicy
{
    internal const int MaximumLabelScalarCount = 64;

    internal static bool TryCanonicalize(
        IReadOnlyList<string> labels,
        out IReadOnlyList<string> canonical,
        out PageTagLabelValidationError error)
    {
        ArgumentNullException.ThrowIfNull(labels);

        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var label in labels)
        {
            if (!TryValidateLabel(label, out error))
            {
                canonical = Array.Empty<string>();
                return false;
            }

            unique.Add(label);
        }

        var result = unique.ToArray();
        Array.Sort(result, Utf8ByteComparer.Instance);
        canonical = new ReadOnlyCollection<string>(result);
        error = PageTagLabelValidationError.None;
        return true;
    }

    internal static IReadOnlyList<string> Canonicalize(IReadOnlyList<string> labels)
    {
        if (TryCanonicalize(labels, out var canonical, out var error))
            return canonical;

        throw new ArgumentException(Message(error), nameof(labels));
    }

    internal static bool TryValidateLabel(
        string? label,
        out PageTagLabelValidationError error)
    {
        if (label is null)
        {
            error = PageTagLabelValidationError.Null;
            return false;
        }
        if (string.IsNullOrWhiteSpace(label) ||
            !string.Equals(label, label.Trim(), StringComparison.Ordinal))
        {
            error = PageTagLabelValidationError.InvalidWhitespace;
            return false;
        }

        var scalarCount = 0;
        var remaining = label.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(remaining, out var rune, out var consumed);
            if (status != OperationStatus.Done)
            {
                error = PageTagLabelValidationError.InvalidUnicode;
                return false;
            }
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.Control)
            {
                error = PageTagLabelValidationError.ControlCharacter;
                return false;
            }

            scalarCount++;
            if (scalarCount > MaximumLabelScalarCount)
            {
                error = PageTagLabelValidationError.TooLong;
                return false;
            }
            remaining = remaining[consumed..];
        }

        error = PageTagLabelValidationError.None;
        return true;
    }

    private static string Message(PageTagLabelValidationError error) => error switch
    {
        PageTagLabelValidationError.Null => "A tag label must not be null.",
        PageTagLabelValidationError.InvalidWhitespace =>
            "A tag label must not be empty or have leading or trailing whitespace.",
        PageTagLabelValidationError.InvalidUnicode =>
            "A tag label must contain valid Unicode scalar values.",
        PageTagLabelValidationError.ControlCharacter =>
            "A tag label must not contain control characters.",
        PageTagLabelValidationError.TooLong =>
            $"A tag label must contain at most {MaximumLabelScalarCount} Unicode scalars.",
        _ => "A tag label is invalid."
    };

    private sealed class Utf8ByteComparer : IComparer<string>
    {
        internal static Utf8ByteComparer Instance { get; } = new();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
                return 0;
            if (x is null)
                return -1;
            if (y is null)
                return 1;
            return Encoding.UTF8.GetBytes(x).AsSpan().SequenceCompareTo(
                Encoding.UTF8.GetBytes(y));
        }
    }
}
