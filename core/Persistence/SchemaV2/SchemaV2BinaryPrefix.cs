#nullable enable

using System;
using System.Collections.Generic;
using System.Text;

namespace MemoriaNote.Persistence.SchemaV2;

internal static class SchemaV2BinaryPrefix
{
    internal static string? Next(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix.Length == 0)
            return null;

        var runes = new List<Rune>();
        foreach (var rune in prefix.EnumerateRunes())
            runes.Add(rune);

        for (var index = runes.Count - 1; index >= 0; index--)
        {
            var value = runes[index].Value;
            if (value == 0x10ffff)
                continue;

            value = value == 0xd7ff ? 0xe000 : value + 1;
            var builder = new StringBuilder();
            for (var prefixIndex = 0; prefixIndex < index; prefixIndex++)
                builder.Append(runes[prefixIndex]);
            builder.Append(new Rune(value));
            return builder.ToString();
        }

        return null;
    }
}
