using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using MemoriaNote.Domain;

namespace MemoriaNote.Persistence.SchemaV2;

/// <summary>Encodes and validates the canonical tag representation stored in Pages.Tags.</summary>
internal static class SchemaV2TagCodec
{
    /// <summary>Canonicalizes labels by SQLite BINARY order and encodes a compact JSON array.</summary>
    internal static string Encode(IEnumerable<string> labels)
    {
        var canonical = Canonicalize(labels);
        var builder = new StringBuilder();
        builder.Append('[');
        for (var index = 0; index < canonical.Count; index++)
        {
            if (index > 0)
                builder.Append(',');
            AppendJsonString(builder, canonical[index]);
        }

        return builder.Append(']').ToString();
    }

    /// <summary>Returns validated, duplicate-free labels in SQLite BINARY order.</summary>
    internal static IReadOnlyList<string> Canonicalize(IEnumerable<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return PageTagPolicy.Canonicalize(labels as IReadOnlyList<string> ?? [.. labels]);
    }

    /// <summary>Decodes canonical JSON and rejects every non-canonical representation.</summary>
    internal static IReadOnlyList<string> Decode(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Pages.Tags must be a JSON array.");

            var labels = new List<string>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.String)
                    throw new InvalidDataException("Every Pages.Tags element must be a string.");
                labels.Add(element.GetString());
            }

            IReadOnlyList<string> canonical;
            try
            {
                canonical = Canonicalize(labels);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException("Pages.Tags contains an invalid label.", exception);
            }

            if (canonical.Count != labels.Count ||
                !string.Equals(Encode(canonical), json, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Pages.Tags is not canonical JSON.");
            }

            return canonical;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Pages.Tags is not valid JSON.", exception);
        }
    }

    private static void AppendJsonString(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (var rune in value.EnumerateRunes())
        {
            switch (rune.Value)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\t': builder.Append("\\t"); break;
                case '\n': builder.Append("\\n"); break;
                case '\f': builder.Append("\\f"); break;
                case '\r': builder.Append("\\r"); break;
                default: builder.Append(rune.ToString()); break;
            }
        }

        builder.Append('"');
    }
}
