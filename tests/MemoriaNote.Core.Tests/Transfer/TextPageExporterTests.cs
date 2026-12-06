using MemoriaNote.Domain;
using MemoriaNote.Persistence;
using MemoriaNote.Transfer;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Transfer;

/// <summary>Verifies text export naming modes and external request compatibility.</summary>
[TestFixture]
public sealed class TextPageExporterTests
{
    /// <summary>Verifies the existing request constructor retains v0.5 complete-name encoding.</summary>
    [Test]
    public async Task ExportAsync_ExistingRequestConstructor_RetainsV05NameMapping()
    {
        using var directory = new TemporaryDirectory();
        var destination = Path.Combine(directory.Path, "export");
        var exporter = new TextPageExporter(new StubRepository(
            new TextPageExportItem(
                PageId.FromGuid(Guid.NewGuid()),
                "A/B.md",
                "body")));
        var request = new TextPageExportRequest(
            NotebookId.FromDatabasePath("notebook.mnote"),
            destination,
            TextPageExportNameConflictPolicy.Fail);

        var result = await exporter.ExportAsync(request, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(
                await File.ReadAllTextAsync(
                    Path.Combine(destination, "A%2FB.md~mn~2~.txt")),
                Is.EqualTo("body"));
        }
    }

    sealed class StubRepository : INotebookTransferRepository
    {
        readonly IReadOnlyList<TextPageExportItem> _items;

        internal StubRepository(params TextPageExportItem[] items)
        {
            _items = items;
        }

        public Task<IReadOnlyList<TextPageExportItem>> ListPagesAsync(
            NotebookId notebookId,
            CancellationToken token)
        {
            return Task.FromResult(_items);
        }
    }

    sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "memorianote-export-tests-" + Guid.NewGuid().ToString("N"));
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
