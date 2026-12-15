using MemoriaNote.Cli.Completion;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Completion;

/// <summary>Verifies completion-owned MemoriaNote glob projection.</summary>
[TestFixture]
public sealed class CompletionPatternTests
{
    /// <summary>Verifies literal-only patterns become semantic query prefixes.</summary>
    [TestCase("", "")]
    [TestCase("project", "project")]
    [TestCase(@"project\-\*", "project-*")]
    [TestCase(@"draft\[1\]", "draft[1]")]
    [TestCase(@"path\\name", @"path\name")]
    [TestCase("right]", "right]")]
    public void TryGetLiteralPrefix_WithLiteralPattern_DecodesEscapes(
        string source,
        string expected)
    {
        var result = CompletionPattern.TryGetLiteralPrefix(source, out var prefix);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.True);
            Assert.That(prefix, Is.EqualTo(expected));
        }
    }

    /// <summary>Verifies explicit or malformed glob input suppresses candidates.</summary>
    [TestCase("project-*")]
    [TestCase("question?")]
    [TestCase("draft[1]")]
    [TestCase("draft[")]
    [TestCase("trailing\\")]
    public void TryGetLiteralPrefix_WithGlobOrMalformedPattern_ReturnsFalse(
        string source)
    {
        Assert.That(
            CompletionPattern.TryGetLiteralPrefix(source, out _),
            Is.False);
    }

    /// <summary>Verifies exact patterns escape all MemoriaNote glob syntax.</summary>
    [Test]
    public void EscapeExact_EscapesMetacharactersAndBackslash()
    {
        Assert.That(
            CompletionPattern.EscapeExact(@"project-*?[1]\draft"),
            Is.EqualTo(@"project-\*\?\[1\]\\draft"));
    }
}
