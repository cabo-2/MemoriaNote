using MemoriaNote.Transfer;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Transfer;

/// <summary>Verifies extension-aware text transfer file-name projection.</summary>
[TestFixture]
public sealed class TextTransferFileNameProjectionTests
{
    readonly TextTransferFileNameProjection _projection =
        new(new PageFileNameCodec());

    /// <summary>Verifies default export encodes only the component before a portable suffix.</summary>
    [TestCase("memo", "memo.txt")]
    [TestCase("memo.txt", "memo.txt")]
    [TestCase("README.md", "README.md")]
    [TestCase("archive.tar.gz", "archive.tar.gz")]
    [TestCase(".gitignore", ".gitignore")]
    [TestCase("A/B.md", "A%2FB~mn~2~.md")]
    [TestCase("CON.md", "CON~mn~2~.md")]
    [TestCase("memo.", "memo%2E~mn~2~.txt")]
    public void ExportName_PreservePortableExtension_UsesExpectedProjection(
        string pageName,
        string expected)
    {
        var result = _projection.ExportName(
            pageName,
            TextPageExportNameMode.PreservePortableExtension);

        Assert.That(result.FileName, Is.EqualTo(expected));
    }

    /// <summary>Verifies compatibility export encodes the complete page name before adding text.</summary>
    [TestCase("memo", "memo.txt")]
    [TestCase("memo.txt", "memo.txt.txt")]
    [TestCase("README.md", "README.md.txt")]
    [TestCase("A/B.md", "A%2FB.md~mn~2~.txt")]
    public void ExportName_AppendTextExtension_UsesCompleteComponent(
        string pageName,
        string expected)
    {
        var result = _projection.ExportName(
            pageName,
            TextPageExportNameMode.AppendTextExtension);

        Assert.That(result.FileName, Is.EqualTo(expected));
    }

    /// <summary>Verifies default import decodes the stem before restoring the selected extension.</summary>
    [Test]
    public void ImportName_PreserveSelectedExtension_RestoresLogicalSuffix()
    {
        var result = _projection.ImportName(
            "A%2FB~mn~2~.md",
            ".md",
            TextPageImportNameMode.PreserveSelectedExtension);

        Assert.That(result, Is.EqualTo("A/B.md"));
    }

    /// <summary>Verifies compatibility import removes the wrapper before decoding the complete name.</summary>
    [Test]
    public void ImportName_StripSelectedExtension_DecodesCompleteComponent()
    {
        var result = _projection.ImportName(
            "A%2FB.md~mn~2~.txt",
            ".txt",
            TextPageImportNameMode.StripSelectedExtension);

        Assert.That(result, Is.EqualTo("A/B.md"));
    }

    /// <summary>Verifies Page ID material is inserted before the projected extension.</summary>
    [Test]
    public void ExportName_InsertBeforeExtension_PreservesSuffixBoundary()
    {
        var projected = _projection.ExportName(
            "A/B.md",
            TextPageExportNameMode.PreservePortableExtension);

        var result = projected.InsertBeforeExtension("~id~123");

        Assert.That(result, Is.EqualTo("A%2FB~mn~2~~id~123.md"));
    }
}
