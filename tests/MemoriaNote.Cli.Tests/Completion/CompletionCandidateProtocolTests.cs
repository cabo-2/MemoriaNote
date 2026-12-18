using System.Text;
using MemoriaNote.Cli.Completion;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Completion;

/// <summary>Verifies the bounded versioned completion candidate protocol.</summary>
[TestFixture]
public sealed class CompletionCandidateProtocolTests
{
    /// <summary>Verifies an empty complete result has a header and terminal record.</summary>
    [Test]
    public void Serialize_EmptyCandidates_ReturnsCompleteZeroResponse()
    {
        var response = CompletionCandidateProtocol.Serialize([]);

        Assert.That(
            response,
            Is.EqualTo("mn-completion-candidates\t1\nend\t0\n"));
    }

    /// <summary>Verifies every variable field uses strict UTF-8 percent encoding.</summary>
    [Test]
    public void Serialize_Candidate_EncodesFieldsAndPreservesEmptyDescription()
    {
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageName,
                "meeting notes/%日本語",
                "meeting notes/%日本語")
        ]);

        Assert.That(
            response,
            Is.EqualTo(
                "mn-completion-candidates\t1\n" +
                "candidate\tpage-name\t" +
                "meeting%20notes%2F%25%E6%97%A5%E6%9C%AC%E8%AA%9E\t" +
                "meeting%20notes%2F%25%E6%97%A5%E6%9C%AC%E8%AA%9E\t\n" +
                "end\t1\n"));
    }

    /// <summary>Verifies shell and record metacharacters remain protocol data.</summary>
    [Test]
    public void EncodeField_ShellAndRecordCharacters_AreEncoded()
    {
        var encoded = CompletionCandidateProtocol.EncodeField(
            " \t\n%'`$:[x]\\");

        Assert.That(
            encoded,
            Is.EqualTo("%20%09%0A%25%27%60%24%3A%5Bx%5D%5C"));
    }

    /// <summary>Verifies terminal control text is sanitized for display only.</summary>
    [Test]
    public void Serialize_ControlDisplay_SanitizesDisplayWithoutChangingValue()
    {
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.TagPattern,
                "safe\u001bvalue",
                "unsafe\u001b[31m",
                "line\nfeed")
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response, Does.Contain("safe%1Bvalue"));
            Assert.That(response, Does.Contain("unsafe%EF%BF%BD%5B31m"));
            Assert.That(response, Does.Contain("line%EF%BF%BDfeed"));
        }
    }

    /// <summary>Verifies duplicate insertion identities are emitted once.</summary>
    [Test]
    public void Serialize_DuplicateCandidate_DeduplicatesBeforeCounting()
    {
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(CompletionCandidateKind.Notebook, "work", "work"),
            new CompletionCandidate(CompletionCandidateKind.Notebook, "work", "other")
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Split("candidate\t").Length - 1, Is.EqualTo(1));
            Assert.That(response, Does.EndWith("end\t1\n"));
        }
    }

    /// <summary>Verifies candidate count is bounded without making the response invalid.</summary>
    [Test]
    public void Serialize_MoreThanMaximumCandidates_ReturnsBoundedCompleteResponse()
    {
        var candidates = Enumerable.Range(0, 120)
            .Select(index => new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                $"note-{index:D3}",
                $"note-{index:D3}"))
            .ToArray();

        var response = CompletionCandidateProtocol.Serialize(candidates);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Split("candidate\t").Length - 1, Is.EqualTo(100));
            Assert.That(response, Does.EndWith("end\t100\n"));
        }
    }

    /// <summary>Verifies oversized records are omitted while later bounded records remain.</summary>
    [Test]
    public void Serialize_OversizedCandidate_OmitsItAndKeepsCompleteResponse()
    {
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                new string(' ', CompletionCandidateProtocol.MaximumEncodedSize),
                "oversized"),
            new CompletionCandidate(CompletionCandidateKind.Notebook, "small", "small")
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Length,
                Is.LessThanOrEqualTo(CompletionCandidateProtocol.MaximumEncodedSize));
            Assert.That(response, Does.Contain("candidate\tnotebook\tsmall\tsmall\t\n"));
            Assert.That(response, Does.EndWith("end\t1\n"));
        }
    }

    /// <summary>Verifies invalid insertion values fail before response publication.</summary>
    [Test]
    public void Candidate_NulValue_Throws()
    {
        Assert.That(
            () => new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                "invalid\0value",
                "invalid"),
            Throws.ArgumentException);
    }

    /// <summary>Verifies invalid UTF-16 cannot be serialized as replacement data.</summary>
    [Test]
    public void Serialize_UnpairedSurrogate_Throws()
    {
        var candidate = new CompletionCandidate(
            CompletionCandidateKind.Notebook,
            "invalid\uD800",
            "display");

        Assert.That(
            () => CompletionCandidateProtocol.Serialize([candidate]),
            Throws.InstanceOf<EncoderFallbackException>());
    }
}
