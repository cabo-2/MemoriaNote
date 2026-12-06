using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Persistence;

namespace MemoriaNote.Transfer
{
    /// <summary>Imports flat strict-UTF-8 text files as one atomic notebook operation.</summary>
    public sealed class TextPageImporter
    {
        static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true);

        readonly ITextPageImportRepository _repository;
        readonly TextTransferFileNameProjection _fileNameProjection;

        /// <summary>Initializes a text page importer.</summary>
        public TextPageImporter(ITextPageImportRepository repository)
            : this(repository, new PageFileNameCodec())
        {
        }

        /// <summary>Initializes a text page importer with explicit validation collaborators.</summary>
        public TextPageImporter(
            ITextPageImportRepository repository,
            PageFileNameCodec fileNameCodec)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _fileNameProjection = new TextTransferFileNameProjection(
                fileNameCodec ?? throw new ArgumentNullException(nameof(fileNameCodec)));
        }

        /// <summary>Preflights and atomically imports text files from a directory.</summary>
        public async Task<TextPageImportResult> ImportAsync(
            TextPageImportRequest request,
            CancellationToken token)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(request.SourceDirectory))
            {
                return TextPageImportResult.Failed(
                    TextPageImportErrorCode.InputNotFound);
            }

            try
            {
                var sources = EnumerateSources(
                    request.SourceDirectory,
                    request.FileSelection.Extensions);
                var items = new List<TextPageImportItem>(sources.Count);
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var source in sources)
                {
                    token.ThrowIfCancellationRequested();
                    var name = _fileNameProjection.ImportName(
                        source.File.Name,
                        source.SelectedExtension,
                        request.FileSelection.NameMode);
                    if (!IsValidPageName(name))
                    {
                        return TextPageImportResult.Failed(
                            TextPageImportErrorCode.InvalidPageName);
                    }
                    if (!names.Add(name))
                    {
                        return TextPageImportResult.Failed(
                            TextPageImportErrorCode.DuplicateInputName);
                    }

                    var bytes = await File.ReadAllBytesAsync(source.File.FullName, token)
                        .ConfigureAwait(false);
                    var content = bytes.AsSpan();
                    if (content.StartsWith(Encoding.UTF8.Preamble))
                        content = content.Slice(Encoding.UTF8.Preamble.Length);
                    var text = StrictUtf8.GetString(content);
                    items.Add(new TextPageImportItem(name, text));
                }

                return await _repository.ImportAsync(
                        request.NotebookId,
                        items,
                        request.ConflictPolicy,
                        request.DryRun,
                        token)
                    .ConfigureAwait(false);
            }
            catch (DecoderFallbackException)
            {
                return TextPageImportResult.Failed(
                    TextPageImportErrorCode.InvalidEncoding);
            }
            catch (FileNotFoundException)
            {
                return TextPageImportResult.Failed(
                    TextPageImportErrorCode.InputNotFound);
            }
            catch (DirectoryNotFoundException)
            {
                return TextPageImportResult.Failed(
                    TextPageImportErrorCode.InputNotFound);
            }
            catch (UnauthorizedAccessException)
            {
                return TextPageImportResult.Failed(
                    TextPageImportErrorCode.IoFailure);
            }
            catch (IOException)
            {
                return TextPageImportResult.Failed(
                    TextPageImportErrorCode.IoFailure);
            }
        }

        static IReadOnlyList<ImportSource> EnumerateSources(
            string sourceDirectory,
            IReadOnlyList<string> extensions)
        {
            return new DirectoryInfo(sourceDirectory)
                .EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                .Select(file => new ImportSource(
                    file,
                    SelectExtension(file.Name, extensions)))
                .Where(source =>
                    source.SelectedExtension != null &&
                    (source.File.Attributes & (FileAttributes.Directory |
                        FileAttributes.ReparsePoint | FileAttributes.Device)) == 0)
                .OrderBy(source => source.File.Name, StringComparer.Ordinal)
                .ToList()
                .AsReadOnly();
        }

        static string SelectExtension(
            string fileName,
            IReadOnlyList<string> extensions)
        {
            string selected = null;
            foreach (var extension in extensions)
            {
                if (fileName.EndsWith(extension, StringComparison.Ordinal) &&
                    (selected == null || extension.Length > selected.Length))
                {
                    selected = extension;
                }
            }

            return selected;
        }

        static bool IsValidPageName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) ||
                !string.Equals(name, name.Trim(), StringComparison.Ordinal))
            {
                return false;
            }

            var scalarCount = 0;
            var remaining = name.AsSpan();
            while (!remaining.IsEmpty)
            {
                var status = Rune.DecodeFromUtf16(
                    remaining,
                    out var rune,
                    out var consumed);
                if (status != OperationStatus.Done || Rune.IsControl(rune))
                    return false;

                scalarCount++;
                remaining = remaining[consumed..];
            }

            return scalarCount <= 255;
        }

        sealed class ImportSource
        {
            internal ImportSource(FileInfo file, string selectedExtension)
            {
                File = file ?? throw new ArgumentNullException(nameof(file));
                SelectedExtension = selectedExtension;
            }

            internal FileInfo File { get; }

            internal string SelectedExtension { get; }
        }
    }
}
