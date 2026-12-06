using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MemoriaNote.Cli.Transfer
{
    internal enum TextFileReadError
    {
        NotFound,
        UnsupportedEntryType,
        InvalidUtf8,
        IoFailure
    }

    internal sealed class TextFileReadResult
    {
        TextFileReadResult(string text, TextFileReadError? error)
        {
            Text = text;
            Error = error;
        }

        internal bool IsSuccess => Error == null;

        internal string Text { get; }

        internal TextFileReadError? Error { get; }

        internal static TextFileReadResult Succeeded(string text) =>
            new(text, null);

        internal static TextFileReadResult Failed(TextFileReadError error) =>
            new(null, error);
    }

    internal enum TextFilePublicationError
    {
        ParentNotFound,
        DestinationConflict,
        IoFailure
    }

    internal sealed class TextFilePublicationResult
    {
        TextFilePublicationResult(TextFilePublicationError? error)
        {
            Error = error;
        }

        internal bool IsSuccess => Error == null;

        internal TextFilePublicationError? Error { get; }

        internal static TextFilePublicationResult Succeeded() => new(null);

        internal static TextFilePublicationResult Failed(
            TextFilePublicationError error) => new(error);
    }

    internal interface ISingleFileTextTransferFileSystem
    {
        Task<TextFileReadResult> ReadStrictUtf8Async(
            string path,
            CancellationToken cancellationToken);

        Task<TextFilePublicationResult> PublishUtf8Async(
            string path,
            string text,
            CancellationToken cancellationToken);
    }

    internal sealed class SingleFileTextTransferFileSystem :
        ISingleFileTextTransferFileSystem
    {
        const string TemporaryFilePrefix = ".mn-get-";
        const int CurrentWorkingDirectoryFileDescriptor = -100;
        const uint RenameNoReplace = 1;
        const int NoSuchFileOrDirectoryError = 2;
        const int EntryExistsError = 17;

        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

        public async Task<TextFileReadResult> ReadStrictUtf8Async(
            string path,
            CancellationToken cancellationToken)
        {
            if (path == null)
                throw new ArgumentNullException(nameof(path));

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var classification = ClassifyInput(path);
                if (classification != null)
                    return TextFileReadResult.Failed(classification.Value);

                await using var stream = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 4096,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (!stream.CanSeek)
                {
                    return TextFileReadResult.Failed(
                        TextFileReadError.UnsupportedEntryType);
                }

                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, cancellationToken)
                    .ConfigureAwait(false);
                var content = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
                if (content.StartsWith(Encoding.UTF8.Preamble))
                    content = content[Encoding.UTF8.Preamble.Length..];

                return TextFileReadResult.Succeeded(StrictUtf8.GetString(content));
            }
            catch (DecoderFallbackException)
            {
                return TextFileReadResult.Failed(TextFileReadError.InvalidUtf8);
            }
            catch (FileNotFoundException)
            {
                return TextFileReadResult.Failed(TextFileReadError.NotFound);
            }
            catch (DirectoryNotFoundException)
            {
                return TextFileReadResult.Failed(TextFileReadError.NotFound);
            }
            catch (UnauthorizedAccessException)
            {
                return TextFileReadResult.Failed(TextFileReadError.IoFailure);
            }
            catch (IOException)
            {
                return TextFileReadResult.Failed(TextFileReadError.IoFailure);
            }
        }

        public async Task<TextFilePublicationResult> PublishUtf8Async(
            string path,
            string text,
            CancellationToken cancellationToken)
        {
            if (path == null)
                throw new ArgumentNullException(nameof(path));
            if (text == null)
                throw new ArgumentNullException(nameof(text));

            cancellationToken.ThrowIfCancellationRequested();
            var parent = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(parent))
                throw new ArgumentException("A destination parent is required.", nameof(path));

            string temporaryPath = null;
            try
            {
                var parentError = ValidateParent(parent);
                if (parentError != null)
                    return TextFilePublicationResult.Failed(parentError.Value);
                if (EntryExists(path))
                {
                    return TextFilePublicationResult.Failed(
                        TextFilePublicationError.DestinationConflict);
                }

                temporaryPath = CreateTemporaryPath(parent);
                var bytes = StrictUtf8.GetBytes(text);
                var options = new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    BufferSize = 4096,
                    Options = FileOptions.Asynchronous | FileOptions.SequentialScan
                };
                if (!OperatingSystem.IsWindows())
                {
                    options.UnixCreateMode = UnixFileMode.UserRead |
                        UnixFileMode.UserWrite;
                }

                await using (var stream = new FileStream(temporaryPath, options))
                {
                    await stream.WriteAsync(bytes, cancellationToken)
                        .ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    stream.Flush(flushToDisk: true);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var publicationError = PublishTemporaryFile(temporaryPath, path);
                if (publicationError != null)
                {
                    return TextFilePublicationResult.Failed(
                        publicationError.Value);
                }
                temporaryPath = null;

                return TextFilePublicationResult.Succeeded();
            }
            catch (DirectoryNotFoundException)
            {
                return TextFilePublicationResult.Failed(
                    TextFilePublicationError.ParentNotFound);
            }
            catch (UnauthorizedAccessException)
            {
                return TextFilePublicationResult.Failed(
                    TextFilePublicationError.IoFailure);
            }
            catch (IOException)
            {
                return TextFilePublicationResult.Failed(
                    TextFilePublicationError.IoFailure);
            }
            finally
            {
                if (temporaryPath != null)
                    TryDelete(temporaryPath);
            }
        }

        static TextFileReadError? ClassifyInput(string path)
        {
            if (EntryIsLink(path))
                return TextFileReadError.UnsupportedEntryType;
            if (Directory.Exists(path))
                return TextFileReadError.UnsupportedEntryType;
            if (!File.Exists(path))
                return TextFileReadError.NotFound;

            var attributes = File.GetAttributes(path);
            return (attributes & (FileAttributes.Directory |
                FileAttributes.ReparsePoint | FileAttributes.Device)) != 0
                    ? TextFileReadError.UnsupportedEntryType
                    : null;
        }

        static TextFilePublicationError? ValidateParent(string parent)
        {
            try
            {
                var attributes = File.GetAttributes(parent);
                return (attributes & FileAttributes.Directory) != 0
                    ? null
                    : TextFilePublicationError.ParentNotFound;
            }
            catch (FileNotFoundException)
            {
                return TextFilePublicationError.ParentNotFound;
            }
            catch (DirectoryNotFoundException)
            {
                return TextFilePublicationError.ParentNotFound;
            }
        }

        static bool EntryExists(string path)
        {
            if (File.Exists(path) || Directory.Exists(path))
                return true;
            return EntryIsLink(path);
        }

        static bool EntryIsLink(string path)
        {
            var file = new FileInfo(path);
            file.Refresh();
            if (file.LinkTarget != null)
                return true;

            var directory = new DirectoryInfo(path);
            directory.Refresh();
            return directory.LinkTarget != null;
        }

        static string CreateTemporaryPath(string parent)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var path = Path.Combine(
                    parent,
                    TemporaryFilePrefix + Guid.NewGuid().ToString("N"));
                if (!EntryExists(path))
                    return path;
            }

            throw new IOException("Could not allocate a private output path.");
        }

        static TextFilePublicationError? PublishTemporaryFile(
            string temporaryPath,
            string destinationPath)
        {
            if (OperatingSystem.IsLinux())
            {
                if (RenameAt2(
                    CurrentWorkingDirectoryFileDescriptor,
                    temporaryPath,
                    CurrentWorkingDirectoryFileDescriptor,
                    destinationPath,
                    RenameNoReplace) == 0)
                {
                    return null;
                }

                return Marshal.GetLastPInvokeError() switch
                {
                    EntryExistsError =>
                        TextFilePublicationError.DestinationConflict,
                    NoSuchFileOrDirectoryError =>
                        TextFilePublicationError.ParentNotFound,
                    _ => TextFilePublicationError.IoFailure
                };
            }

            try
            {
                File.Move(temporaryPath, destinationPath, overwrite: false);
                return null;
            }
            catch (IOException) when (EntryExists(destinationPath))
            {
                return TextFilePublicationError.DestinationConflict;
            }
        }

        [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)]
        static extern int RenameAt2(
            int oldDirectoryFileDescriptor,
            string oldPath,
            int newDirectoryFileDescriptor,
            string newPath,
            uint flags);

        static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
