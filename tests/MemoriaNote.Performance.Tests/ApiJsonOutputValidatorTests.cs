using System.Text;
using System.Text.Json;
using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.Validation;

namespace MemoriaNote.Performance.Tests;

/// <summary>Verifies measured API JSON and NDJSON semantic validation.</summary>
[TestFixture]
public sealed class ApiJsonOutputValidatorTests
{
    /// <summary>Accepts a complete compact single-document response.</summary>
    [Test]
    public void Validate_SingleDocumentWithExpectedItems_IsValid()
    {
        var expectation = SingleExpectation(2);
        expectation.ExpectedValues =
        [
            new ExpectedJsonValue
            {
                Pointer = "/data/hasMore",
                Value = JsonDocument.Parse("false").RootElement.Clone()
            }
        ];
        var output = Bytes(
            """
            {"format":"memorianote.cli-api","version":1,"operation":"pages.list","outcome":"success","exitStatus":0,"data":{"pages":[{},{}],"hasMore":false},"warnings":[]}
            """);

        var issues = ApiJsonOutputValidator.Validate(output, expectation);

        Assert.That(issues, Is.Empty);
    }

    /// <summary>Rejects malformed JSON, a wrong operation, and a wrong logical count.</summary>
    [TestCase("{not-json}\n", "not valid JSON")]
    [TestCase("{\"format\":\"memorianote.cli-api\",\"version\":1,\"operation\":\"pages.find\",\"outcome\":\"success\",\"exitStatus\":0,\"data\":{\"pages\":[{},{}]}}\n", "operation")]
    [TestCase("{\"format\":\"memorianote.cli-api\",\"version\":1,\"operation\":\"pages.list\",\"outcome\":\"success\",\"exitStatus\":0,\"data\":{\"pages\":[]}}\n", "Expected 2 API items")]
    public void Validate_InvalidSingleDocument_ReportsIssue(
        string output,
        string expectedIssue)
    {
        var issues = ApiJsonOutputValidator.Validate(
            Encoding.UTF8.GetBytes(output),
            SingleExpectation(2));

        Assert.That(issues, Has.Some.Contains(expectedIssue));
    }

    /// <summary>Rejects a BOM and bytes following the single JSON document.</summary>
    [Test]
    public void Validate_SingleDocumentWithBomOrTrailingBytes_IsInvalid()
    {
        var valid = Bytes(
            """
            {"format":"memorianote.cli-api","version":1,"operation":"pages.list","outcome":"success","exitStatus":0,"data":{"pages":[{},{}]}}
            """);
        var bom = Encoding.UTF8.Preamble.ToArray().Concat(valid).ToArray();
        var trailing = valid.Concat("x"u8.ToArray()).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                ApiJsonOutputValidator.Validate(bom, SingleExpectation(2)),
                Has.Some.Contains("BOM"));
            Assert.That(
                ApiJsonOutputValidator.Validate(trailing, SingleExpectation(2)),
                Has.Some.Contains("end with LF"));
        }
    }

    /// <summary>Accepts a gap-free stream and its terminal result.</summary>
    [Test]
    public void Validate_StreamWithItemsAndTerminal_IsValid()
    {
        var output = Bytes(
            """
            {"format":"memorianote.cli-api-stream","version":1,"operation":"pages.list","record":"item","sequence":1,"data":{}}
            {"format":"memorianote.cli-api-stream","version":1,"operation":"pages.list","record":"item","sequence":2,"data":{}}
            {"format":"memorianote.cli-api-stream","version":1,"operation":"pages.list","record":"result","outcome":"success","exitStatus":0,"emittedCount":2,"hasMore":false,"warnings":[]}
            """);

        var issues = ApiJsonOutputValidator.Validate(output, StreamExpectation(2));

        Assert.That(issues, Is.Empty);
    }

    /// <summary>Accepts a zero-item stream only when it contains a terminal result.</summary>
    [Test]
    public void Validate_ZeroItemStreamWithTerminal_IsValid()
    {
        var output = Bytes(
            """
            {"format":"memorianote.cli-api-stream","version":1,"operation":"pages.list","record":"result","outcome":"success","exitStatus":0,"emittedCount":0,"hasMore":false,"warnings":[]}
            """);

        var issues = ApiJsonOutputValidator.Validate(output, StreamExpectation(0));

        Assert.That(issues, Is.Empty);
    }

    /// <summary>Rejects sequence gaps and terminal count mismatches.</summary>
    [Test]
    public void Validate_StreamGapAndWrongEmittedCount_IsInvalid()
    {
        var output = Bytes(
            """
            {"format":"memorianote.cli-api-stream","version":1,"operation":"pages.list","record":"item","sequence":2,"data":{}}
            {"format":"memorianote.cli-api-stream","version":1,"operation":"pages.list","record":"result","outcome":"success","exitStatus":0,"emittedCount":2,"hasMore":false,"warnings":[]}
            """);

        var issues = ApiJsonOutputValidator.Validate(output, StreamExpectation(1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(issues, Has.Some.Contains("sequence"));
            Assert.That(issues, Has.Some.Contains("emittedCount"));
        }
    }

    /// <summary>Rejects missing, duplicate, and non-final stream terminals.</summary>
    [TestCase(
        "{\"format\":\"memorianote.cli-api-stream\",\"version\":1,\"operation\":\"pages.list\",\"record\":\"item\",\"sequence\":1,\"data\":{}}\n",
        "one terminal")]
    [TestCase(
        "{\"format\":\"memorianote.cli-api-stream\",\"version\":1,\"operation\":\"pages.list\",\"record\":\"result\",\"outcome\":\"success\",\"exitStatus\":0,\"emittedCount\":0}\n{\"format\":\"memorianote.cli-api-stream\",\"version\":1,\"operation\":\"pages.list\",\"record\":\"result\",\"outcome\":\"success\",\"exitStatus\":0,\"emittedCount\":0}\n",
        "one terminal")]
    [TestCase(
        "{\"format\":\"memorianote.cli-api-stream\",\"version\":1,\"operation\":\"pages.list\",\"record\":\"result\",\"outcome\":\"success\",\"exitStatus\":0,\"emittedCount\":0}\n{\"format\":\"memorianote.cli-api-stream\",\"version\":1,\"operation\":\"pages.list\",\"record\":\"item\",\"sequence\":1,\"data\":{}}\n",
        "after its terminal")]
    public void Validate_InvalidStreamTerminal_ReportsIssue(
        string output,
        string expectedIssue)
    {
        var issues = ApiJsonOutputValidator.Validate(
            Encoding.UTF8.GetBytes(output),
            StreamExpectation(output.Contains("\"record\":\"item\"", StringComparison.Ordinal) ? 1 : 0));

        Assert.That(issues, Has.Some.Contains(expectedIssue));
    }

    static ApiJsonExpectation SingleExpectation(int count) => new()
    {
        Mode = "single-document",
        Operation = "pages.list",
        ItemCount = count,
        ItemsPointer = "/data/pages"
    };

    static ApiJsonExpectation StreamExpectation(int count) => new()
    {
        Mode = "stream",
        Operation = "pages.list",
        ItemCount = count
    };

    static byte[] Bytes(string value) =>
        Encoding.UTF8.GetBytes(
            value.ReplaceLineEndings("\n").TrimEnd('\n') + "\n");
}
