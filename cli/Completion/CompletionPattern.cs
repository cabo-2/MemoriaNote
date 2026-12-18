#nullable enable

using System;
using System.Text;
using MemoriaNote.Application;

namespace MemoriaNote.Cli.Completion;

internal static class CompletionPattern
{
    internal static bool TryGetLiteralPrefix(string source, out string prefix)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length == 0)
        {
            prefix = string.Empty;
            return true;
        }
        if (!NotebookPageTagValidator.ValidatePattern(source).IsSuccess)
        {
            prefix = string.Empty;
            return false;
        }

        var output = new StringBuilder(source.Length);
        for (var index = 0; index < source.Length; index++)
        {
            var character = source[index];
            if (character is '*' or '?' or '[')
            {
                prefix = string.Empty;
                return false;
            }
            if (character == '\\')
            {
                index++;
                output.Append(source[index]);
                continue;
            }
            output.Append(character);
        }

        prefix = output.ToString();
        return true;
    }

    internal static string EscapeExact(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var output = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character is '\\' or '*' or '?' or '[' or ']')
                output.Append('\\');
            output.Append(character);
        }
        return output.ToString();
    }
}
