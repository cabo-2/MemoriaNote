using System.Text;
using System.Text.Json;
using MemoriaNote.Application;
using MemoriaNote.Archive;
using MemoriaNote.DatasetPreparation.Contracts;
using MemoriaNote.DatasetPreparation.IO;
using MemoriaNote.DatasetPreparation.TaggedArchive;
using MemoriaNote.Domain;
using MemoriaNote.Integration.Validation;

namespace MemoriaNote.DatasetPreparation.Tests;

/// <summary>Verifies deterministic tagged archive fixture generation.</summary>
[TestFixture]
[NonParallelizable]
public sealed class TaggedArchiveMaterializerTests
{
    /// <summary>Verifies catalog tags survive CM2 backup and production restore.</summary>
    [Test]
    public async Task Materialize_RestoresCanonicalTaggedNotebook()
    {
        using var directory = new TemporaryDirectory();
        var fixture = await CreatePreparedFixtureAsync(directory.Path);
        var archivePath = Path.Combine(directory.Path, "fixture.cm2.zip");
        var descriptorPath = Path.Combine(directory.Path, "fixture.json");

        var descriptor = await new TaggedArchiveMaterializer().MaterializeAsync(
            fixture.Manifest,
            fixture.PreparedRoot,
            "pages-2",
            archivePath,
            descriptorPath);

        var restoredPath = Path.Combine(directory.Path, "restored.mnote");
        using var temporaryFiles = new TemporaryFileStore(Path.Combine(directory.Path, "temp"));
        var restored = await new ArchiveV1ContentModel2RestoreService(temporaryFiles)
            .RestoreAsync(
                new ArchiveV1FileRestoreRequest(archivePath, restoredPath),
                CancellationToken.None);
        var opened = await NotebookApplication.OpenAsync(new NotebookOpenRequest(restoredPath));
        Assert.That(opened.IsSuccess, Is.True);
        await using var session = opened.Value!;
        var first = await session.Pages.GetByNameAsync("alpha");
        var second = await session.Pages.GetByNameAsync("日本語");
        var catalog = await session.PageTags.QueryCatalogAsync(
            new NotebookTagCatalogQueryRequest(
                projection: NotebookTagCatalogProjection.LabelWithUsageCount));
        var validation = await NotebookValidation.CreateSession(session)
            .CheckAsync([DerivedDataKind.PageTags]);
        var descriptorJson = await File.ReadAllTextAsync(descriptorPath);
        var loadedDescriptor = JsonSerializer.Deserialize<TaggedFixtureDescriptor>(
            descriptorJson,
            ManifestJson.Options)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(restored.IsSuccess, Is.True);
            Assert.That(restored.PageCount, Is.EqualTo(2));
            Assert.That(descriptor.FixtureVersion, Is.EqualTo("tagged-cm2-v1"));
            Assert.That(descriptor.PageCount, Is.EqualTo(2));
            Assert.That(descriptor.TaggedPageCount, Is.EqualTo(2));
            Assert.That(descriptor.UntaggedPageCount, Is.Zero);
            Assert.That(descriptor.DistinctTagCount, Is.EqualTo(3));
            Assert.That(descriptor.Archive.FileName, Is.EqualTo("fixture.cm2.zip"));
            Assert.That(descriptor.Archive.Sha256, Has.Length.EqualTo(64));
            Assert.That(loadedDescriptor.LogicalId, Is.EqualTo(descriptor.LogicalId));
            Assert.That(first.Value!.PageId.Value, Is.EqualTo(UuidV5.Create(
                Guid.Parse("6ba7b811-9dad-11d1-80b4-00c04fd430c8"),
                "urn:memoria-note:performance:dotnet-docs-en:test-1:docs/alpha.md")));
            Assert.That(first.Value.Tags, Is.EqualTo(new[] { "alpha", "shared" }));
            Assert.That(first.Value.CreateTimeUtc, Is.EqualTo(
                new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero)));
            Assert.That(first.Value.UpdateTimeUtc, Is.EqualTo(first.Value.CreateTimeUtc));
            Assert.That(first.Value.Revision, Is.EqualTo(1));
            Assert.That(second.Value!.Tags, Is.EqualTo(new[] { "shared", "日本語" }));
            Assert.That(catalog.Value!.Select(entry => (entry.Label, entry.UsageCount)),
                Is.EqualTo(new[]
                {
                    ("alpha", (int?)1),
                    ("shared", (int?)2),
                    ("日本語", (int?)1)
                }));
            Assert.That(validation.Value!.IsValid, Is.True);
        }
    }

    /// <summary>Verifies logical identity is stable even when ZIP bytes are regenerated.</summary>
    [Test]
    public async Task Materialize_SameLogicalInput_UsesSameLogicalId()
    {
        using var directory = new TemporaryDirectory();
        var fixture = await CreatePreparedFixtureAsync(directory.Path);

        var first = await new TaggedArchiveMaterializer().MaterializeAsync(
            fixture.Manifest,
            fixture.PreparedRoot,
            "pages-2",
            Path.Combine(directory.Path, "first.zip"),
            Path.Combine(directory.Path, "first.json"));
        var second = await new TaggedArchiveMaterializer().MaterializeAsync(
            fixture.Manifest,
            fixture.PreparedRoot,
            "pages-2",
            Path.Combine(directory.Path, "second.zip"),
            Path.Combine(directory.Path, "second.json"));

        Assert.That(second.LogicalId, Is.EqualTo(first.LogicalId));
    }

    /// <summary>Verifies body byte mismatches fail without publishing either output.</summary>
    [Test]
    public async Task Materialize_WithBodyByteMismatch_LeavesNoOutput()
    {
        using var directory = new TemporaryDirectory();
        var fixture = await CreatePreparedFixtureAsync(directory.Path, firstBodyBytesAdjustment: 1);
        var archivePath = Path.Combine(directory.Path, "fixture.zip");
        var descriptorPath = Path.Combine(directory.Path, "fixture.json");

        Assert.That(
            async () => await new TaggedArchiveMaterializer().MaterializeAsync(
                fixture.Manifest,
                fixture.PreparedRoot,
                "pages-2",
                archivePath,
                descriptorPath),
            Throws.TypeOf<InvalidDataException>()
                .With.Message.Contains("Body byte count mismatch"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(archivePath), Is.False);
            Assert.That(File.Exists(descriptorPath), Is.False);
        }
    }

    /// <summary>Verifies an existing destination is never replaced.</summary>
    [Test]
    public async Task Materialize_WithExistingOutput_DoesNotChangeIt()
    {
        using var directory = new TemporaryDirectory();
        var fixture = await CreatePreparedFixtureAsync(directory.Path);
        var archivePath = Path.Combine(directory.Path, "fixture.zip");
        var descriptorPath = Path.Combine(directory.Path, "fixture.json");
        await File.WriteAllTextAsync(archivePath, "existing");

        Assert.That(
            async () => await new TaggedArchiveMaterializer().MaterializeAsync(
                fixture.Manifest,
                fixture.PreparedRoot,
                "pages-2",
                archivePath,
                descriptorPath),
            Throws.TypeOf<IOException>());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await File.ReadAllTextAsync(archivePath), Is.EqualTo("existing"));
            Assert.That(File.Exists(descriptorPath), Is.False);
        }
    }

    static async Task<PreparedFixture> CreatePreparedFixtureAsync(
        string root,
        int firstBodyBytesAdjustment = 0)
    {
        var preparedRoot = Path.Combine(root, "prepared");
        var scaleRoot = Path.Combine(preparedRoot, "scales", "pages-2");
        Directory.CreateDirectory(scaleRoot);
        var firstBody = Encoding.UTF8.GetBytes("alpha body\n");
        var secondBody = Encoding.UTF8.GetBytes("日本語 body\n");
        await File.WriteAllBytesAsync(Path.Combine(scaleRoot, "alpha.txt"), firstBody);
        await File.WriteAllBytesAsync(Path.Combine(scaleRoot, "japanese.txt"), secondBody);
        var records = new[]
        {
            new
            {
                rank = 0,
                sourcePath = "docs/alpha.md",
                sourceSha256 = new string('1', 64),
                name = "alpha",
                fileName = "alpha.txt",
                title = "Alpha",
                titleSource = "front-matter:title",
                tags = new[] { "shared", "alpha", "alpha" },
                bodyBytes = firstBody.Length + firstBodyBytesAdjustment
            },
            new
            {
                rank = 1,
                sourcePath = "docs/japanese.md",
                sourceSha256 = new string('2', 64),
                name = "日本語",
                fileName = "japanese.txt",
                title = "日本語",
                titleSource = "front-matter:title",
                tags = new[] { "日本語", "shared" },
                bodyBytes = secondBody.Length
            }
        };
        await File.WriteAllLinesAsync(
            Path.Combine(preparedRoot, "catalog.ndjson"),
            records.Select(record => JsonSerializer.Serialize(record)),
            new UTF8Encoding(false));

        var tree = await TreeHasher.HashDirectoryAsync(preparedRoot, CancellationToken.None);
        var manifest = ManifestFactory.Create(2);
        manifest.Prepared.Sha256 = tree.Sha256;
        manifest.Prepared.TotalBytes = tree.TotalBytes;
        manifest.Statistics.SelectedPageCount = 2;
        manifest.Statistics.EligiblePageCount = 2;
        manifest.Statistics.SourceMarkdownCount = 2;
        manifest.Statistics.FrontMatterTitleCount = 2;
        return new PreparedFixture(manifest, preparedRoot);
    }

    sealed record PreparedFixture(DatasetManifest Manifest, string PreparedRoot);
}
