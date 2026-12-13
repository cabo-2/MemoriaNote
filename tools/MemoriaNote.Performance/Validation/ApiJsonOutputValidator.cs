using System.Text;
using System.Text.Json;
using MemoriaNote.Performance.Contracts;

namespace MemoriaNote.Performance.Validation;

internal static class ApiJsonOutputValidator
{
    const string DocumentFormat = "memorianote.cli-api";
    const string StreamFormat = "memorianote.cli-api-stream";
    static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static IReadOnlyList<string> Validate(
        ReadOnlyMemory<byte> output,
        ApiJsonExpectation expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var issues = new List<string>();
        if (!TryDecode(output.Span, issues, out var text))
            return issues;

        if (expected.Mode == "single-document")
            ValidateSingleDocument(output, text, expected, issues);
        else if (expected.Mode == "stream")
            ValidateStream(text, expected, issues);
        else
            issues.Add($"API JSON mode '{expected.Mode}' is not supported.");
        return issues;
    }

    static bool TryDecode(
        ReadOnlySpan<byte> output,
        List<string> issues,
        out string text)
    {
        text = string.Empty;
        if (output.StartsWith(Encoding.UTF8.Preamble))
            issues.Add("API stdout must not start with a UTF-8 BOM.");
        try
        {
            text = StrictUtf8.GetString(output);
        }
        catch (DecoderFallbackException)
        {
            issues.Add("API stdout is not strict UTF-8.");
            return false;
        }
        if (text.Length == 0 || text[^1] != '\n')
            issues.Add("API stdout must end with LF.");
        if (text.Contains('\r'))
            issues.Add("API stdout must use LF without carriage returns.");
        return issues.Count == 0;
    }

    static void ValidateSingleDocument(
        ReadOnlyMemory<byte> output,
        string text,
        ApiJsonExpectation expected,
        List<string> issues)
    {
        if (text.AsSpan(0, text.Length - 1).Contains('\n'))
        {
            issues.Add("Single-document API stdout must contain one physical JSON line.");
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(
                output,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow
                });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                issues.Add("Single-document API stdout root must be an object.");
                return;
            }
            ValidateString(root, "format", DocumentFormat, issues);
            ValidateInteger(root, "version", 1, issues);
            ValidateString(root, "operation", expected.Operation, issues);
            ValidateString(root, "outcome", "success", issues);
            ValidateInteger(root, "exitStatus", 0, issues);
            ValidateAbsentError(root, issues);

            if (expected.ItemCount != null && expected.ItemsPointer != null)
            {
                if (!TryResolvePointer(root, expected.ItemsPointer, out var items))
                {
                    issues.Add(
                        $"API stdout does not contain item path " +
                        $"'{expected.ItemsPointer}'.");
                }
                else if (items.ValueKind != JsonValueKind.Array)
                {
                    issues.Add(
                        $"API stdout item path '{expected.ItemsPointer}' is not an array.");
                }
                else if (items.GetArrayLength() != expected.ItemCount)
                {
                    issues.Add(
                        $"Expected {expected.ItemCount} API items at " +
                        $"'{expected.ItemsPointer}', actual {items.GetArrayLength()}.");
                }
            }
            foreach (var value in expected.ExpectedValues)
            {
                if (!TryResolvePointer(root, value.Pointer, out var actual))
                {
                    issues.Add(
                        $"API stdout does not contain expected path '{value.Pointer}'.");
                }
                else if (!JsonElement.DeepEquals(actual, value.Value))
                {
                    issues.Add(
                        $"API stdout value at '{value.Pointer}' did not match " +
                        "the expected value.");
                }
            }
        }
        catch (JsonException exception)
        {
            issues.Add($"Single-document API stdout is not valid JSON: {exception.Message}");
        }
    }

    static void ValidateStream(
        string text,
        ApiJsonExpectation expected,
        List<string> issues)
    {
        var lines = text[..^1].Split('\n');
        if (lines.Any(string.IsNullOrWhiteSpace))
        {
            issues.Add("API stream must not contain empty physical records.");
            return;
        }

        var itemCount = 0;
        var terminalCount = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            try
            {
                using var document = JsonDocument.Parse(lines[index]);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    issues.Add($"API stream record {index + 1} root must be an object.");
                    continue;
                }
                ValidateString(root, "format", StreamFormat, issues, index + 1);
                ValidateInteger(root, "version", 1, issues, index + 1);
                ValidateString(
                    root,
                    "operation",
                    expected.Operation,
                    issues,
                    index + 1);
                if (!TryGetString(root, "record", out var record))
                {
                    issues.Add($"API stream record {index + 1} lacks string 'record'.");
                    continue;
                }
                if (record == "item")
                {
                    if (terminalCount != 0)
                        issues.Add("API stream contains an item after its terminal record.");
                    itemCount++;
                    ValidateInteger(root, "sequence", itemCount, issues, index + 1);
                }
                else if (record == "result")
                {
                    terminalCount++;
                    if (index != lines.Length - 1)
                        issues.Add("API stream terminal record must be the final record.");
                    ValidateString(root, "outcome", "success", issues, index + 1);
                    ValidateInteger(root, "exitStatus", 0, issues, index + 1);
                    ValidateInteger(root, "emittedCount", itemCount, issues, index + 1);
                    ValidateAbsentError(root, issues, index + 1);
                }
                else
                {
                    issues.Add(
                        $"API stream record {index + 1} has unsupported record " +
                        $"type '{record}'.");
                }
            }
            catch (JsonException exception)
            {
                issues.Add(
                    $"API stream record {index + 1} is not valid JSON: " +
                    exception.Message);
            }
        }

        if (terminalCount != 1)
            issues.Add($"API stream must contain one terminal record, actual {terminalCount}.");
        if (itemCount != expected.ItemCount)
        {
            issues.Add(
                $"Expected {expected.ItemCount} API stream items, actual {itemCount}.");
        }
    }

    static void ValidateString(
        JsonElement root,
        string name,
        string expected,
        List<string> issues,
        int? record = null)
    {
        if (!TryGetString(root, name, out var actual) || actual != expected)
        {
            issues.Add(
                $"{Prefix(record)}property '{name}' must be string '{expected}'.");
        }
    }

    static bool TryGetString(JsonElement root, string name, out string? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        value = property.GetString();
        return true;
    }

    static void ValidateInteger(
        JsonElement root,
        string name,
        int expected,
        List<string> issues,
        int? record = null)
    {
        if (!root.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.Number ||
            !property.TryGetInt32(out var actual) ||
            actual != expected)
        {
            issues.Add($"{Prefix(record)}property '{name}' must be integer {expected}.");
        }
    }

    static void ValidateAbsentError(
        JsonElement root,
        List<string> issues,
        int? record = null)
    {
        if (root.TryGetProperty("error", out var error) &&
            error.ValueKind != JsonValueKind.Null)
        {
            issues.Add($"{Prefix(record)}property 'error' must be absent or null on success.");
        }
    }

    static string Prefix(int? record) =>
        record == null ? "API stdout " : $"API stream record {record} ";

    static bool TryResolvePointer(
        JsonElement root,
        string pointer,
        out JsonElement value)
    {
        value = root;
        foreach (var encodedSegment in pointer[1..].Split('/'))
        {
            var segment = encodedSegment.Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            if (value.ValueKind == JsonValueKind.Object)
            {
                if (!value.TryGetProperty(segment, out value))
                    return false;
            }
            else if (value.ValueKind == JsonValueKind.Array &&
                int.TryParse(
                    segment,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var index) &&
                index >= 0 &&
                index < value.GetArrayLength())
            {
                value = value[index];
            }
            else
            {
                return false;
            }
        }
        return true;
    }
}
