using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MemoriaNote.Application;
using MemoriaNote.Archive;
using MemoriaNote.DatasetPreparation.Contracts;
using MemoriaNote.DatasetPreparation.IO;
using MemoriaNote.Domain;
using MemoriaNote.Integration.Validation;

namespace MemoriaNote.DatasetPreparation.TaggedArchive;

internal sealed class TaggedArchiveMaterializer
{
    static readonly Guid PageIdNamespace =
        Guid.Parse("6ba7b811-9dad-11d1-80b4-00c04fd430c8");
    static readonly DateTimeOffset FixedPageTime =
        new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);
    static readonly JsonSerializerOptions CatalogJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal async Task<TaggedFixtureDescriptor> MaterializeAsync(
        DatasetManifest manifest,
        string datasetRoot,
        string scaleId,
        string outputPath,
        string descriptorPath,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(datasetRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(descriptorPath);

        datasetRoot = Path.GetFullPath(datasetRoot);
        outputPath = Path.GetFullPath(outputPath);
        descriptorPath = Path.GetFullPath(descriptorPath);
        if (PathsEqual(outputPath, descriptorPath))
            throw new InvalidDataException("Archive and descriptor outputs must be different paths.");
        EnsureNewOutput(outputPath, "Archive");
        EnsureNewOutput(descriptorPath, "Descriptor");

        var scale = manifest.Selection.Scales.SingleOrDefault(candidate =>
            candidate.ScaleId == scaleId) ?? throw new InvalidDataException(
                $"Scale '{scaleId}' is not declared by the dataset manifest.");
        await VerifyPreparedTreeAsync(manifest, datasetRoot, token);
        var pages = await ReadCatalogAsync(manifest, datasetRoot, scale, token);
        ValidateScaleFiles(datasetRoot, scale, pages);
        await ValidateBodiesAsync(datasetRoot, scale, pages, token);

        var logicalId = CreateLogicalId(manifest, scaleId);
        var taggedPageCount = pages.Count(page => page.Tags.Count > 0);
        var distinctTagCount = pages
            .SelectMany(page => page.Tags)
            .ToHashSet(StringComparer.Ordinal)
            .Count;
        var outputDirectory = RequireParent(outputPath);
        var descriptorDirectory = RequireParent(descriptorPath);
        Directory.CreateDirectory(outputDirectory);
        Directory.CreateDirectory(descriptorDirectory);
        var nonce = Guid.NewGuid().ToString("N");
        var archiveStaging = Path.Combine(
            outputDirectory,
            $".{Path.GetFileName(outputPath)}.{nonce}.staging");
        var descriptorStaging = Path.Combine(
            descriptorDirectory,
            $".{Path.GetFileName(descriptorPath)}.{nonce}.staging");
        var workRoot = Path.Combine(
            Path.GetTempPath(),
            "memorianote-tagged-fixture",
            nonce);
        Directory.CreateDirectory(workRoot);
        var notebookPath = Path.Combine(workRoot, "fixture.mnote");
        var archivePublished = false;

        try
        {
            var publication = await DeterministicNotebookPublisher.PublishAsync(
                new DeterministicNotebookPublicationRequest(
                    notebookPath,
                    CreateMetadata(manifest, scaleId),
                    ReadPagesAsync(manifest, datasetRoot, scale, pages, token)),
                token);
            if (!publication.IsSuccess)
            {
                throw new InvalidDataException(
                    $"Tagged notebook publication failed: {publication.Failure!.Code}.");
            }

            using var temporaryFiles = new TemporaryFileStore(
                Path.Combine(workRoot, "archive-temporary"));
            var backup = new ArchiveV1ContentModel2BackupService(
                temporaryFiles,
                new FixedClock(FixedPageTime),
                new ArchiveV1Creator(
                    "MemoriaNote.DatasetPreparation",
                    TaggedFixtureDescriptor.CurrentFixtureVersion));
            var backupResult = await backup.BackupAsync(
                new ArchiveV1FileBackupRequest(notebookPath, archiveStaging),
                token);
            if (!backupResult.IsSuccess || backupResult.PageCount != scale.PageCount)
            {
                var code = backupResult.Error?.Code.ToString() ?? "page-count-mismatch";
                throw new InvalidDataException($"Tagged archive generation failed: {code}.");
            }

            var descriptor = new TaggedFixtureDescriptor
            {
                LogicalId = logicalId,
                DatasetId = manifest.DatasetId,
                DatasetVersion = manifest.DatasetVersion,
                PreparedSha256 = manifest.Prepared.Sha256,
                ScaleId = scaleId,
                PageCount = scale.PageCount,
                TaggedPageCount = taggedPageCount,
                UntaggedPageCount = scale.PageCount - taggedPageCount,
                DistinctTagCount = distinctTagCount,
                Archive = new TaggedFixtureArchive
                {
                    FileName = Path.GetFileName(outputPath),
                    Sha256 = await HashFileAsync(archiveStaging, token)
                }
            };
            await WriteDescriptorAsync(descriptorStaging, descriptor, token);

            token.ThrowIfCancellationRequested();
            File.Move(archiveStaging, outputPath, overwrite: false);
            archivePublished = true;
            File.Move(descriptorStaging, descriptorPath, overwrite: false);
            archivePublished = false;
            return descriptor;
        }
        finally
        {
            if (archivePublished && File.Exists(outputPath))
                File.Delete(outputPath);
            if (File.Exists(archiveStaging))
                File.Delete(archiveStaging);
            if (File.Exists(descriptorStaging))
                File.Delete(descriptorStaging);
            if (Directory.Exists(workRoot))
                Directory.Delete(workRoot, recursive: true);
        }
    }

    static async Task VerifyPreparedTreeAsync(
        DatasetManifest manifest,
        string datasetRoot,
        CancellationToken token)
    {
        if (!Directory.Exists(datasetRoot))
            throw new DirectoryNotFoundException("The prepared dataset root was not found.");
        var actual = await TreeHasher.HashDirectoryAsync(datasetRoot, token);
        if (actual.Sha256 != manifest.Prepared.Sha256)
        {
            throw new InvalidDataException(
                $"Prepared checksum mismatch: expected {manifest.Prepared.Sha256}, " +
                $"actual {actual.Sha256}.");
        }
        if (actual.TotalBytes != manifest.Prepared.TotalBytes)
        {
            throw new InvalidDataException(
                $"Prepared byte count mismatch: expected {manifest.Prepared.TotalBytes}, " +
                $"actual {actual.TotalBytes}.");
        }
    }

    static async Task<IReadOnlyList<FixturePage>> ReadCatalogAsync(
        DatasetManifest manifest,
        string datasetRoot,
        DatasetScale scale,
        CancellationToken token)
    {
        var catalogPath = Path.Combine(datasetRoot, "catalog.ndjson");
        await using var stream = new FileStream(
            catalogPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new StreamReader(
            stream,
            StrictUtf8,
            detectEncodingFromByteOrderMarks: false,
            leaveOpen: false);
        var catalog = new List<PreparedCatalogPage>();
        while (await reader.ReadLineAsync(token) is { } line)
        {
            if (line.Length == 0)
                throw new InvalidDataException("The prepared catalog contains an empty line.");
            try
            {
                catalog.Add(JsonSerializer.Deserialize<PreparedCatalogPage>(line, CatalogJson) ??
                    throw new InvalidDataException("The prepared catalog contains JSON null."));
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException("The prepared catalog is invalid.", exception);
            }
        }

        if (catalog.Count != manifest.Prepared.PageCount)
        {
            throw new InvalidDataException(
                $"The prepared catalog contains {catalog.Count} pages; expected " +
                $"{manifest.Prepared.PageCount}.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var pageIds = new HashSet<Guid>();
        var fileNames = new HashSet<string>(StringComparer.Ordinal);
        var pages = new List<FixturePage>(scale.PageCount);
        for (var index = 0; index < catalog.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var record = catalog[index];
            if (record.Rank != index)
                throw new InvalidDataException("Prepared catalog ranks must be contiguous and ordered.");
            ValidateCatalogRecord(record);
            if (index >= scale.PageCount)
                continue;

            var validatedTags = NotebookPageTagValidator.ValidateLabels(record.Tags);
            if (!validatedTags.IsSuccess)
            {
                throw new InvalidDataException(
                    $"Catalog rank {index} contains an invalid tag: " +
                    $"{validatedTags.Failure!.Code}.");
            }
            var pageId = UuidV5.Create(
                PageIdNamespace,
                $"urn:memoria-note:performance:{manifest.DatasetId}:" +
                $"{manifest.DatasetVersion}:{record.SourcePath}");
            if (!names.Add(record.Name))
                throw new InvalidDataException($"Page name '{record.Name}' is duplicated.");
            if (!pageIds.Add(pageId))
                throw new InvalidDataException($"Page ID '{pageId:D}' is duplicated.");
            if (!fileNames.Add(record.FileName))
                throw new InvalidDataException($"Body file '{record.FileName}' is duplicated.");
            pages.Add(new FixturePage(
                record.Rank,
                record.SourcePath,
                record.Name,
                record.FileName,
                record.BodyBytes,
                pageId,
                validatedTags.Value!));
        }
        return pages;
    }

    static void ValidateCatalogRecord(PreparedCatalogPage record)
    {
        if (record.Rank < 0 || string.IsNullOrEmpty(record.SourcePath) ||
            string.IsNullOrEmpty(record.SourceSha256) || string.IsNullOrEmpty(record.Name) ||
            string.IsNullOrEmpty(record.FileName) || record.Tags == null || record.BodyBytes < 0)
        {
            throw new InvalidDataException("The prepared catalog contains an incomplete record.");
        }
        if (Path.GetFileName(record.FileName) != record.FileName ||
            record.FileName is "." or "..")
        {
            throw new InvalidDataException("The prepared catalog contains an unsafe body file name.");
        }
    }

    static void ValidateScaleFiles(
        string datasetRoot,
        DatasetScale scale,
        IReadOnlyCollection<FixturePage> pages)
    {
        var scalePath = Path.Combine(datasetRoot, "scales", scale.ScaleId);
        if (!Directory.Exists(scalePath))
            throw new DirectoryNotFoundException($"Scale directory '{scale.ScaleId}' was not found.");
        var expected = pages.Select(page => page.FileName).ToHashSet(StringComparer.Ordinal);
        var entries = Directory.EnumerateFileSystemEntries(scalePath)
            .Select(path => (Path: path, Name: Path.GetFileName(path)))
            .ToArray();
        if (entries.Length != expected.Count ||
            entries.Any(entry => !expected.Contains(entry.Name) || !File.Exists(entry.Path)))
        {
            throw new InvalidDataException(
                $"Scale '{scale.ScaleId}' contains missing or extra body files.");
        }
    }

    static async IAsyncEnumerable<DeterministicNotebookPage> ReadPagesAsync(
        DatasetManifest manifest,
        string datasetRoot,
        DatasetScale scale,
        IReadOnlyList<FixturePage> pages,
        [EnumeratorCancellation] CancellationToken token)
    {
        var scalePath = Path.Combine(datasetRoot, "scales", scale.ScaleId);
        foreach (var page in pages)
        {
            var path = Path.Combine(scalePath, page.FileName);
            var bytes = await File.ReadAllBytesAsync(path, token);
            if (bytes.Length != page.BodyBytes)
            {
                throw new InvalidDataException(
                    $"Body byte count mismatch for catalog rank {page.Rank}: expected " +
                    $"{page.BodyBytes}, actual {bytes.Length}.");
            }
            string text;
            try
            {
                text = StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException(
                    $"Body file for catalog rank {page.Rank} is not strict UTF-8.",
                    exception);
            }
            yield return new DeterministicNotebookPage(
                PageId.FromGuid(page.PageId),
                page.Name,
                FixedPageTime,
                FixedPageTime,
                revision: 1,
                page.Tags,
                text);
        }
    }

    static async Task ValidateBodiesAsync(
        string datasetRoot,
        DatasetScale scale,
        IReadOnlyList<FixturePage> pages,
        CancellationToken token)
    {
        var scalePath = Path.Combine(datasetRoot, "scales", scale.ScaleId);
        foreach (var page in pages)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(scalePath, page.FileName), token);
            if (bytes.Length != page.BodyBytes)
            {
                throw new InvalidDataException(
                    $"Body byte count mismatch for catalog rank {page.Rank}: expected " +
                    $"{page.BodyBytes}, actual {bytes.Length}.");
            }
            try
            {
                _ = StrictUtf8.GetCharCount(bytes);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException(
                    $"Body file for catalog rank {page.Rank} is not strict UTF-8.",
                    exception);
            }
        }
    }

    static IReadOnlyDictionary<string, string?> CreateMetadata(
        DatasetManifest manifest,
        string scaleId) => new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Author"] = string.Empty,
            ["CreateTime"] = null,
            ["Description"] = string.Empty,
            ["Extension"] = null,
            ["ReadOnly"] = "False",
            ["Tag"] = string.Empty,
            ["Title"] = $"Performance {manifest.DatasetId} {manifest.DatasetVersion} {scaleId}"
        };

    static string CreateLogicalId(DatasetManifest manifest, string scaleId)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var value in new[]
        {
            TaggedFixtureDescriptor.CurrentFixtureVersion,
            manifest.DatasetId,
            manifest.DatasetVersion,
            manifest.Prepared.Sha256,
            scaleId
        })
        {
            hash.AppendData(Encoding.UTF8.GetBytes(value));
            hash.AppendData([0]);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    static async Task<string> HashFileAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).ToLowerInvariant();
    }

    static async Task WriteDescriptorAsync(
        string path,
        TaggedFixtureDescriptor descriptor,
        CancellationToken token)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous);
        await JsonSerializer.SerializeAsync(stream, descriptor, ManifestJson.Options, token);
        await stream.WriteAsync("\n"u8.ToArray(), token);
        await stream.FlushAsync(token);
        stream.Flush(flushToDisk: true);
    }

    static string RequireParent(string path) => Path.GetDirectoryName(path) ??
        throw new InvalidDataException("An output path must have a parent directory.");

    static void EnsureNewOutput(string path, string description)
    {
        if (File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget != null)
            throw new IOException($"{description} output already exists: {path}");
    }

    static bool PathsEqual(string left, string right) => string.Equals(
        left,
        right,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    sealed class PreparedCatalogPage
    {
        public int Rank { get; set; }
        public string SourcePath { get; set; } = string.Empty;
        public string SourceSha256 { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string TitleSource { get; set; } = string.Empty;
        public List<string> Tags { get; set; } = [];
        public int BodyBytes { get; set; }
    }

    sealed record FixturePage(
        int Rank,
        string SourcePath,
        string Name,
        string FileName,
        int BodyBytes,
        Guid PageId,
        IReadOnlyList<string> Tags);

    sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
