using MemoriaNote.Domain;
using MemoriaNote.Transfer;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Transfer;

/// <summary>Verifies additive text transfer naming contracts and legacy constructor behavior.</summary>
[TestFixture]
public sealed class TextPageTransferContractTests
{
    static readonly NotebookId Notebook = NotebookId.FromDatabasePath("notebook.mnote");

    /// <summary>Verifies extension selection deduplicates values without folding case.</summary>
    [Test]
    public void ImportFileSelection_Duplicates_CanonicalizesOrdinally()
    {
        var selection = new TextPageImportFileSelection(
            new[] { ".txt", ".md", ".txt", ".TXT" },
            TextPageImportNameMode.PreserveSelectedExtension);

        Assert.That(selection.Extensions, Is.EqualTo(new[] { ".txt", ".md", ".TXT" }));
    }

    /// <summary>Verifies invalid portable and glob-like extension values are rejected.</summary>
    [TestCase("")]
    [TestCase("txt")]
    [TestCase(".")]
    [TestCase(".txt.")]
    [TestCase(".tar gz ")]
    [TestCase(".m*")]
    [TestCase(".[ch]")]
    [TestCase(".a/b")]
    [TestCase(".line\nbreak")]
    public void ImportFileSelection_InvalidExtension_Throws(string extension)
    {
        Assert.That(
            () => new TextPageImportFileSelection(
                new[] { extension },
                TextPageImportNameMode.PreserveSelectedExtension),
            Throws.ArgumentException);
    }

    /// <summary>Verifies the existing import constructor retains v0.5 strip semantics.</summary>
    [Test]
    public void ImportRequest_ExistingConstructor_UsesLegacySelection()
    {
        var request = new TextPageImportRequest(
            Notebook,
            "source",
            TextPageImportConflictPolicy.Fail);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(request.FileSelection.Extensions, Is.EqualTo(new[] { ".txt" }));
            Assert.That(
                request.FileSelection.NameMode,
                Is.EqualTo(TextPageImportNameMode.StripSelectedExtension));
        }
    }

    /// <summary>Verifies the existing export constructor retains v0.5 append semantics.</summary>
    [Test]
    public void ExportRequest_ExistingConstructor_UsesLegacyNameMode()
    {
        var request = new TextPageExportRequest(
            Notebook,
            "destination",
            TextPageExportNameConflictPolicy.Fail);

        Assert.That(
            request.NameMode,
            Is.EqualTo(TextPageExportNameMode.AppendTextExtension));
    }
}
