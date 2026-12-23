using System.Text;
using MemoriaNote.Performance.Contracts;
using MemoriaNote.Performance.Validation;

namespace MemoriaNote.Performance.Tests;

public sealed class CompletionOutputValidatorTests
{
    [Test]
    public void Provider_ValidProtocol_ReturnsCandidateMetrics()
    {
        var output = Encoding.UTF8.GetBytes(
            "mn-completion-candidates\t1\n" +
            "candidate\tpage-name\tPage%20%E6%97%A5%E6%9C%AC\tPage%20%E6%97%A5%E6%9C%AC\t\n" +
            "end\t1\n");

        var result = CompletionOutputValidator.Validate(
            output,
            Expectation("provider", "page-name", 1, "Page 日本"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Issues, Is.Empty);
            Assert.That(result.CandidateCount, Is.EqualTo(1));
            Assert.That(result.EncodedResponseBytes, Is.EqualTo(output.Length));
        }
    }

    [TestCase("candidate\tpage-name\tbad%2fvalue\tbad\t")]
    [TestCase("candidate\tunknown\tvalue\tvalue\t")]
    [TestCase("candidate\tpage-name\tvalue\tvalue\t\nend\t0")]
    public void Provider_InvalidProtocol_IsRejected(string record)
    {
        var output = Encoding.UTF8.GetBytes(
            "mn-completion-candidates\t1\n" + record + "\nend\t1\n");

        var result = CompletionOutputValidator.Validate(
            output,
            Expectation("provider", "page-name", 1));

        Assert.That(result.Issues, Is.Not.Empty);
    }

    [Test]
    public void Zsh_ValidRegistration_PreservesUnsafeText()
    {
        const string value = "Page $x 'quote' [draft]* 日本";
        var output = NulFields(
            "mn-zsh-registration",
            "1",
            "candidate",
            value,
            value + " -- description",
            "end",
            "1");

        var result = CompletionOutputValidator.Validate(
            output,
            Expectation("zsh", "page-name", 1, value));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Issues, Is.Empty);
            Assert.That(result.CandidateCount, Is.EqualTo(1));
            Assert.That(result.EncodedResponseBytes, Is.Null);
        }
    }

    [Test]
    public void Provider_MissingRequiredValue_IsRejected()
    {
        var output = Encoding.UTF8.GetBytes(
            "mn-completion-candidates\t1\n" +
            "candidate\ttag-label\tactual\tactual\t\n" +
            "end\t1\n");

        var result = CompletionOutputValidator.Validate(
            output,
            Expectation("provider", "tag-label", 1, "required"));

        Assert.That(result.Issues, Has.Some.Contains("required"));
    }

    static CompletionExpectation Expectation(
        string variant,
        string? kind,
        int count,
        params string[] requiredValues)
    {
        return new CompletionExpectation
        {
            Variant = variant,
            ProtocolVersion = 1,
            SemanticInput = "mn cat prefix",
            PrefixClass = "selective",
            CandidateKind = kind,
            CandidateCount = count,
            RequiredValues = [.. requiredValues]
        };
    }

    static byte[] NulFields(params string[] fields) =>
        Encoding.UTF8.GetBytes(string.Join('\0', fields) + '\0');
}
