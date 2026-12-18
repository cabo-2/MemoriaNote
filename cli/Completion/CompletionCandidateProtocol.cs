#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MemoriaNote.Cli.Completion;

internal static class CompletionCandidateProtocol
{
    internal const int Version = 1;
    internal const int MaximumCandidateCount = 100;
    internal const int MaximumEncodedSize = 256 * 1024;

    private const string Header = "mn-completion-candidates\t1\n";
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    internal static string Serialize(IReadOnlyList<CompletionCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var output = new StringBuilder(Header, MaximumEncodedSize);
        var seen = new HashSet<CandidateIdentity>();
        var count = 0;
        foreach (var candidate in candidates)
        {
            ArgumentNullException.ThrowIfNull(candidate);
            if (count >= MaximumCandidateCount)
                break;
            if (!seen.Add(new CandidateIdentity(candidate.Kind, candidate.Value)))
                continue;

            var record = SerializeCandidate(candidate);
            var terminalLength = Terminal(count + 1).Length;
            if (output.Length + record.Length + terminalLength > MaximumEncodedSize)
                continue;

            output.Append(record);
            count++;
        }

        output.Append(Terminal(count));
        return output.ToString();
    }

    internal static string EncodeField(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var bytes = StrictUtf8.GetBytes(value);
        var output = new StringBuilder(bytes.Length);
        foreach (var valueByte in bytes)
        {
            if (IsUnreserved(valueByte))
            {
                output.Append((char)valueByte);
                continue;
            }

            output.Append('%');
            output.Append(valueByte.ToString("X2", CultureInfo.InvariantCulture));
        }
        return output.ToString();
    }

    private static string SerializeCandidate(CompletionCandidate candidate)
    {
        return "candidate\t" + KindToken(candidate.Kind) + "\t" +
            EncodeField(candidate.Value) + "\t" +
            EncodeField(candidate.Display) + "\t" +
            EncodeField(candidate.Description) + "\n";
    }

    private static string Terminal(int count) =>
        "end\t" + count.ToString(CultureInfo.InvariantCulture) + "\n";

    private static string KindToken(CompletionCandidateKind kind) => kind switch
    {
        CompletionCandidateKind.Notebook => "notebook",
        CompletionCandidateKind.PageName => "page-name",
        CompletionCandidateKind.PageNamePattern => "page-name-pattern",
        CompletionCandidateKind.PageId => "page-id",
        CompletionCandidateKind.TagLabel => "tag-label",
        CompletionCandidateKind.TagPattern => "tag-pattern",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static bool IsUnreserved(byte value) =>
        value is >= (byte)'A' and <= (byte)'Z' or
            >= (byte)'a' and <= (byte)'z' or
            >= (byte)'0' and <= (byte)'9' or
            (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~';

    private readonly record struct CandidateIdentity(
        CompletionCandidateKind Kind,
        string Value);
}
