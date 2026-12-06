using MemoriaNote.Domain;
using MemoriaNote.Persistence;
using MemoriaNote.Transfer;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Transfer;

/// <summary>Verifies text import selection and external request compatibility.</summary>
[TestFixture]
public sealed class TextPageImporterTests
{
    /// <summary>Verifies the existing request constructor still strips text and decodes the complete name.</summary>
    [Test]
    public async Task ImportAsync_ExistingRequestConstructor_RetainsV05NameMapping()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(directory.Path, "A%2FB.md~mn~2~.txt"),
            "body");
        var repository = new CapturingRepository();
        var importer = new TextPageImporter(repository);
        var request = new TextPageImportRequest(
            NotebookId.FromDatabasePath("notebook.mnote"),
            directory.Path,
            TextPageImportConflictPolicy.Fail);

        var result = await importer.ImportAsync(request, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(repository.Items, Has.Count.EqualTo(1));
            Assert.That(repository.Items[0].Name, Is.EqualTo("A/B.md"));
            Assert.That(repository.Items[0].Text, Is.EqualTo("body"));
        }
    }

    sealed class CapturingRepository : ITextPageImportRepository
    {
        internal IReadOnlyList<TextPageImportItem> Items { get; private set; } =
            Array.Empty<TextPageImportItem>();

        public Task<TextPageImportResult> ImportAsync(
            NotebookId notebookId,
            IReadOnlyCollection<TextPageImportItem> items,
            TextPageImportConflictPolicy conflictPolicy,
            bool dryRun,
            CancellationToken token)
        {
            Items = items.ToArray();
            return Task.FromResult(TextPageImportResult.Succeeded(
                Items.Count,
                0,
                0));
        }
    }

    sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-import-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
