using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MemoriaNote.Performance.Contracts;

namespace MemoriaNote.Performance.Validation;

internal static class CompletionOutputValidator
{
    const int MaximumCandidateCount = 100;
    const int MaximumEncodedResponseBytes = 256 * 1024;
    static readonly UTF8Encoding StrictUtf8 = new(false, true);
    static readonly HashSet<string> CandidateKinds =
    [
        "notebook",
        "page-name",
        "page-name-pattern",
        "page-id",
        "tag-label",
        "tag-pattern"
    ];

    internal static CompletionValidation Validate(
        ReadOnlySpan<byte> output,
        CompletionExpectation expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return expected.Variant switch
        {
            "provider" => ValidateProvider(output, expected),
            "zsh" => ValidateZsh(output, expected),
            _ => new CompletionValidation(
                ["Completion expectation variant is not supported."],
                null,
                null)
        };
    }

    static CompletionValidation ValidateProvider(
        ReadOnlySpan<byte> output,
        CompletionExpectation expected)
    {
        var issues = new List<string>();
        if (output.Length > MaximumEncodedResponseBytes)
            issues.Add("Completion provider output exceeds 256 KiB.");
        string text;
        try
        {
            text = StrictUtf8.GetString(output);
        }
        catch (DecoderFallbackException)
        {
            return new CompletionValidation(
                ["Completion provider output is not strict UTF-8."],
                null,
                output.Length);
        }
        if (text.Length > 0 && text[0] == '\uFEFF')
            issues.Add("Completion provider output must not contain a BOM.");
        if (text.Contains('\r', StringComparison.Ordinal))
            issues.Add("Completion provider output must not contain CR bytes.");
        if (!text.EndsWith('\n'))
            issues.Add("Completion provider output must end with LF.");

        var lines = text.EndsWith('\n') ? text[..^1].Split('\n') : text.Split('\n');
        var header = $"mn-completion-candidates\t{expected.ProtocolVersion}";
        if (lines.Length == 0 || lines[0] != header)
            issues.Add("Completion provider header or protocol version is invalid.");

        var candidates = new List<Candidate>();
        var terminalCount = -1;
        var sawTerminal = false;
        for (var index = 1; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.Length == 0)
            {
                issues.Add("Completion provider output contains a blank record.");
                continue;
            }
            if (sawTerminal)
            {
                issues.Add("Completion provider output contains data after the terminal.");
                continue;
            }
            var fields = line.Split('\t');
            if (fields[0] == "candidate")
            {
                if (fields.Length != 5)
                {
                    issues.Add("Completion candidate record arity is invalid.");
                    continue;
                }
                if (!CandidateKinds.Contains(fields[1]))
                    issues.Add($"Completion candidate kind '{fields[1]}' is invalid.");
                var decoded = new string[3];
                for (var field = 0; field < decoded.Length; field++)
                {
                    if (!TryDecodeField(fields[field + 2], out decoded[field]))
                    {
                        issues.Add("Completion candidate percent encoding is invalid.");
                        decoded[field] = string.Empty;
                    }
                }
                candidates.Add(new Candidate(fields[1], decoded[0]));
                if (candidates.Count > MaximumCandidateCount)
                    issues.Add("Completion provider returned more than 100 candidates.");
            }
            else if (fields[0] == "end")
            {
                if (fields.Length != 2 || !int.TryParse(
                    fields[1],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out terminalCount) || terminalCount < 0 ||
                    terminalCount > MaximumCandidateCount)
                {
                    issues.Add("Completion terminal count is invalid.");
                }
                sawTerminal = true;
            }
            else
            {
                issues.Add("Completion provider record type is invalid.");
            }
        }
        if (!sawTerminal)
            issues.Add("Completion provider terminal record is missing.");
        if (terminalCount != candidates.Count)
            issues.Add("Completion provider terminal count does not match its records.");

        ValidateCandidates(candidates, expected, issues);
        return new CompletionValidation(issues, candidates.Count, output.Length);
    }

    static CompletionValidation ValidateZsh(
        ReadOnlySpan<byte> output,
        CompletionExpectation expected)
    {
        var issues = new List<string>();
        var fields = output.ToArray().Split((byte)0);
        if (fields.Count == 0 || fields[^1].Length != 0)
            issues.Add("zsh registration stream must end with NUL.");
        if (fields.Count > 0 && fields[^1].Length == 0)
            fields.RemoveAt(fields.Count - 1);

        var decoded = new List<string>(fields.Count);
        foreach (var field in fields)
        {
            try
            {
                decoded.Add(StrictUtf8.GetString(field));
            }
            catch (DecoderFallbackException)
            {
                issues.Add("zsh registration stream is not strict UTF-8.");
                decoded.Add(string.Empty);
            }
        }

        var candidates = new List<Candidate>();
        var index = 0;
        if (!Take(decoded, ref index, out var identity) || identity != "mn-zsh-registration" ||
            !Take(decoded, ref index, out var version) || version !=
                expected.ProtocolVersion.ToString(CultureInfo.InvariantCulture))
        {
            issues.Add("zsh registration header or protocol version is invalid.");
        }
        while (index < decoded.Count && decoded[index] == "candidate")
        {
            index++;
            if (!Take(decoded, ref index, out var value) ||
                !Take(decoded, ref index, out _))
            {
                issues.Add("zsh candidate registration record is truncated.");
                break;
            }
            candidates.Add(new Candidate(expected.CandidateKind ?? string.Empty, value));
        }
        if (!Take(decoded, ref index, out var terminal) || terminal != "end" ||
            !Take(decoded, ref index, out var countText) || !int.TryParse(
                countText,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var terminalCount) || terminalCount != candidates.Count)
        {
            issues.Add("zsh registration terminal is invalid.");
        }
        if (index != decoded.Count)
            issues.Add("zsh registration stream contains trailing fields.");
        if (candidates.Count > MaximumCandidateCount)
            issues.Add("zsh registered more than 100 candidates.");

        ValidateCandidates(candidates, expected, issues);
        return new CompletionValidation(issues, candidates.Count, null);
    }

    static void ValidateCandidates(
        IReadOnlyList<Candidate> candidates,
        CompletionExpectation expected,
        List<string> issues)
    {
        if (candidates.Count != expected.CandidateCount)
        {
            issues.Add(
                $"Expected {expected.CandidateCount} completion candidates, " +
                $"actual {candidates.Count}.");
        }
        if (expected.CandidateKind != null && candidates.Any(
            candidate => candidate.Kind != expected.CandidateKind))
        {
            issues.Add(
                $"Completion candidates did not all have kind " +
                $"'{expected.CandidateKind}'.");
        }
        var values = candidates.Select(candidate => candidate.Value)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var required in expected.RequiredValues)
        {
            if (!values.Contains(required))
                issues.Add($"Completion candidate '{required}' was not returned.");
        }
        if (values.Count != candidates.Count)
            issues.Add("Completion output contains duplicate candidate values.");
    }

    static bool TryDecodeField(string encoded, out string decoded)
    {
        var bytes = new List<byte>(encoded.Length);
        for (var index = 0; index < encoded.Length; index++)
        {
            var character = encoded[index];
            if (character == '%')
            {
                if (index + 2 >= encoded.Length ||
                    !IsUpperHex(encoded[index + 1]) ||
                    !IsUpperHex(encoded[index + 2]))
                {
                    decoded = string.Empty;
                    return false;
                }
                bytes.Add(byte.Parse(
                    encoded.AsSpan(index + 1, 2),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture));
                index += 2;
            }
            else if (character <= 0x7f && IsUnreserved((byte)character))
            {
                bytes.Add((byte)character);
            }
            else
            {
                decoded = string.Empty;
                return false;
            }
        }
        try
        {
            decoded = StrictUtf8.GetString(CollectionsMarshal.AsSpan(bytes));
            return decoded.IndexOf('\0') < 0;
        }
        catch (DecoderFallbackException)
        {
            decoded = string.Empty;
            return false;
        }
    }

    static bool Take(IReadOnlyList<string> values, ref int index, out string value)
    {
        if (index >= values.Count)
        {
            value = string.Empty;
            return false;
        }
        value = values[index++];
        return true;
    }

    static bool IsUpperHex(char value) =>
        value is >= '0' and <= '9' or >= 'A' and <= 'F';

    static bool IsUnreserved(byte value) =>
        value is >= (byte)'A' and <= (byte)'Z' or
            >= (byte)'a' and <= (byte)'z' or
            >= (byte)'0' and <= (byte)'9' or
            (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~';

    readonly record struct Candidate(string Kind, string Value);
}

internal sealed record CompletionValidation(
    IReadOnlyList<string> Issues,
    int? CandidateCount,
    long? EncodedResponseBytes);

file static class ByteArrayExtensions
{
    internal static List<byte[]> Split(this byte[] source, byte delimiter)
    {
        var result = new List<byte[]>();
        var start = 0;
        for (var index = 0; index < source.Length; index++)
        {
            if (source[index] != delimiter)
                continue;
            result.Add(source[start..index]);
            start = index + 1;
        }
        result.Add(source[start..]);
        return result;
    }
}
