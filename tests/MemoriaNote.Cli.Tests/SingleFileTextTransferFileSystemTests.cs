using System.Text;
using MemoriaNote.Cli.Transfer;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies strict single-file text input and no-replace publication.</summary>
[TestFixture]
public sealed class SingleFileTextTransferFileSystemTests
{
    private string _temporaryDirectory = null!;

    /// <summary>Creates an isolated filesystem root.</summary>
    [SetUp]
    public void SetUp()
    {
        _temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            "mn-single-transfer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_temporaryDirectory);
    }

    /// <summary>Removes the isolated filesystem root.</summary>
    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_temporaryDirectory))
            Directory.Delete(_temporaryDirectory, recursive: true);
    }

    /// <summary>Verifies a leading UTF-8 BOM is removed without changing text.</summary>
    [Test]
    public async Task ReadStrictUtf8Async_BomAndLineEndings_ReturnsExactText()
    {
        var path = Path.Combine(_temporaryDirectory, "input.md");
        const string text = "first\r\nsecond\n";
        await File.WriteAllBytesAsync(
            path,
            Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.ReadStrictUtf8Async(
            path,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Text, Is.EqualTo(text));
            Assert.That(result.Error, Is.Null);
        }
    }

    /// <summary>Verifies invalid byte sequences are not replaced during decoding.</summary>
    [Test]
    public async Task ReadStrictUtf8Async_InvalidBytes_ReturnsInvalidUtf8()
    {
        var path = Path.Combine(_temporaryDirectory, "invalid.txt");
        await File.WriteAllBytesAsync(path, [0x61, 0xc3, 0x28]);
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.ReadStrictUtf8Async(
            path,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error, Is.EqualTo(TextFileReadError.InvalidUtf8));
        }
    }

    /// <summary>Verifies absent and non-regular sources have distinct classifications.</summary>
    [Test]
    public async Task ReadStrictUtf8Async_MissingAndDirectory_ClassifiesInput()
    {
        var fileSystem = new SingleFileTextTransferFileSystem();

        var missing = await fileSystem.ReadStrictUtf8Async(
            Path.Combine(_temporaryDirectory, "missing.txt"),
            CancellationToken.None);
        var directory = await fileSystem.ReadStrictUtf8Async(
            _temporaryDirectory,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missing.Error, Is.EqualTo(TextFileReadError.NotFound));
            Assert.That(
                directory.Error,
                Is.EqualTo(TextFileReadError.UnsupportedEntryType));
        }
    }

    /// <summary>Verifies an input symbolic link is rejected instead of followed.</summary>
    [Test]
    public async Task ReadStrictUtf8Async_SymbolicLink_ReturnsUnsupportedEntryType()
    {
        var target = Path.Combine(_temporaryDirectory, "target.txt");
        var link = Path.Combine(_temporaryDirectory, "link.txt");
        await File.WriteAllTextAsync(target, "body");
        if (!TryCreateFileLink(link, target))
            Assert.Ignore("Symbolic links are not available to this test process.");
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.ReadStrictUtf8Async(
            link,
            CancellationToken.None);

        Assert.That(
            result.Error,
            Is.EqualTo(TextFileReadError.UnsupportedEntryType));
    }

    /// <summary>Verifies publication writes exact BOM-free UTF-8 and no working file remains.</summary>
    [Test]
    public async Task PublishUtf8Async_NewDestination_PublishesCompleteFile()
    {
        var path = Path.Combine(_temporaryDirectory, "output.md");
        const string text = "first\r\n日本語\n";
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.PublishUtf8Async(
            path,
            text,
            CancellationToken.None);
        var bytes = await File.ReadAllBytesAsync(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(bytes, Is.EqualTo(Encoding.UTF8.GetBytes(text)));
            Assert.That(
                Directory.EnumerateFileSystemEntries(_temporaryDirectory)
                    .Select(Path.GetFileName),
                Is.EqualTo(new[] { "output.md" }));
        }
    }

    /// <summary>Verifies Unix output starts with owner-only read and write permissions.</summary>
    [Test]
    public async Task PublishUtf8Async_OnUnix_UsesOwnerOnlyPermissions()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Unix file modes do not apply on Windows.");
            return;
        }
        var path = Path.Combine(_temporaryDirectory, "private.txt");
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.PublishUtf8Async(
            path,
            "private",
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(
                File.GetUnixFileMode(path) &
                    (UnixFileMode.UserRead | UnixFileMode.UserWrite |
                     UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
                     UnixFileMode.OtherRead | UnixFileMode.OtherWrite),
                Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite));
        }
    }

    /// <summary>Verifies every existing destination entry is preserved.</summary>
    [Test]
    public async Task PublishUtf8Async_ExistingFileAndDirectory_ReturnsConflict()
    {
        var filePath = Path.Combine(_temporaryDirectory, "existing.txt");
        var directoryPath = Path.Combine(_temporaryDirectory, "existing-directory");
        await File.WriteAllTextAsync(filePath, "original");
        Directory.CreateDirectory(directoryPath);
        var fileSystem = new SingleFileTextTransferFileSystem();

        var fileResult = await fileSystem.PublishUtf8Async(
            filePath,
            "replacement",
            CancellationToken.None);
        var directoryResult = await fileSystem.PublishUtf8Async(
            directoryPath,
            "replacement",
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                fileResult.Error,
                Is.EqualTo(TextFilePublicationError.DestinationConflict));
            Assert.That(
                directoryResult.Error,
                Is.EqualTo(TextFilePublicationError.DestinationConflict));
            Assert.That(await File.ReadAllTextAsync(filePath), Is.EqualTo("original"));
        }
    }

    /// <summary>Verifies a dangling link is an existing destination entry.</summary>
    [Test]
    public async Task PublishUtf8Async_DanglingSymbolicLink_ReturnsConflict()
    {
        var path = Path.Combine(_temporaryDirectory, "dangling.txt");
        var missingTarget = Path.Combine(_temporaryDirectory, "missing-target.txt");
        if (!TryCreateFileLink(path, missingTarget))
            Assert.Ignore("Symbolic links are not available to this test process.");
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.PublishUtf8Async(
            path,
            "replacement",
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                result.Error,
                Is.EqualTo(TextFilePublicationError.DestinationConflict));
            Assert.That(new FileInfo(path).LinkTarget, Is.Not.Null);
            Assert.That(File.Exists(missingTarget), Is.False);
        }
    }

    /// <summary>Verifies a missing parent is reported without creating directories.</summary>
    [Test]
    public async Task PublishUtf8Async_MissingParent_ReturnsParentNotFound()
    {
        var parent = Path.Combine(_temporaryDirectory, "missing");
        var path = Path.Combine(parent, "output.txt");
        var fileSystem = new SingleFileTextTransferFileSystem();

        var result = await fileSystem.PublishUtf8Async(
            path,
            "body",
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                result.Error,
                Is.EqualTo(TextFilePublicationError.ParentNotFound));
            Assert.That(Directory.Exists(parent), Is.False);
        }
    }

    /// <summary>Verifies a publication race produces one complete winner and no overwrite.</summary>
    [Test]
    public async Task PublishUtf8Async_ConcurrentDestinations_OnePublisherWins()
    {
        var path = Path.Combine(_temporaryDirectory, "race.txt");
        var fileSystem = new SingleFileTextTransferFileSystem();

        var results = await Task.WhenAll(
            fileSystem.PublishUtf8Async(path, new string('a', 100_000), CancellationToken.None),
            fileSystem.PublishUtf8Async(path, new string('b', 100_000), CancellationToken.None));
        var text = await File.ReadAllTextAsync(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(results.Count(result => result.IsSuccess), Is.EqualTo(1));
            Assert.That(
                results.Count(result =>
                    result.Error == TextFilePublicationError.DestinationConflict),
                Is.EqualTo(1));
            Assert.That(
                text,
                Is.EqualTo(new string('a', 100_000))
                    .Or.EqualTo(new string('b', 100_000)));
            Assert.That(
                Directory.EnumerateFileSystemEntries(_temporaryDirectory).Count(),
                Is.EqualTo(1));
        }
    }

    /// <summary>Verifies cancellation before work leaves no destination or temporary file.</summary>
    [Test]
    public async Task PublishUtf8Async_PreCanceled_LeavesNoEntry()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var fileSystem = new SingleFileTextTransferFileSystem();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            fileSystem.PublishUtf8Async(
                Path.Combine(_temporaryDirectory, "canceled.txt"),
                "body",
                cancellation.Token));
        Assert.That(
            Directory.EnumerateFileSystemEntries(_temporaryDirectory),
            Is.Empty);
    }

    private static bool TryCreateFileLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or IOException or
            PlatformNotSupportedException)
        {
            return false;
        }
    }
}
