using System;
using MemoriaNote.Domain;

namespace MemoriaNote.Transfer
{
    /// <summary>Controls how page-name extensions are projected during text export.</summary>
    public enum TextPageExportNameMode
    {
        /// <summary>Preserve a portable page-name extension or add a text fallback.</summary>
        PreservePortableExtension,

        /// <summary>Encode the complete page name and append a text extension.</summary>
        AppendTextExtension
    }

    /// <summary>Contains the page values required by flat text export.</summary>
    public sealed class TextPageExportItem
    {
        /// <summary>Initializes a text export page.</summary>
        public TextPageExportItem(PageId pageId, string name, string text)
        {
            PageId = pageId ?? throw new ArgumentNullException(nameof(pageId));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Text = text ?? throw new ArgumentNullException(nameof(text));
        }

        /// <summary>Gets the stable page identifier.</summary>
        public PageId PageId { get; }

        /// <summary>Gets the page name.</summary>
        public string Name { get; }

        /// <summary>Gets the page body.</summary>
        public string Text { get; }
    }

    /// <summary>Controls how text export handles page names that share an output path.</summary>
    public enum TextPageExportNameConflictPolicy
    {
        /// <summary>Reject the complete export when any output path conflicts.</summary>
        Fail,

        /// <summary>Add a stable Page ID suffix to every member of a conflicting group.</summary>
        IdSuffix
    }

    /// <summary>Identifies a stable text export failure.</summary>
    public enum TextPageExportErrorCode
    {
        /// <summary>The destination path already exists.</summary>
        DestinationConflict,

        /// <summary>One or more page names cannot produce unique, safe output paths.</summary>
        NameConflict,

        /// <summary>A destination file operation failed.</summary>
        IoFailure
    }

    /// <summary>Requests a flat text export from one notebook.</summary>
    public sealed class TextPageExportRequest
    {
        /// <summary>Initializes a text export request.</summary>
        public TextPageExportRequest(
            NotebookId notebookId,
            string destinationDirectory,
            TextPageExportNameConflictPolicy nameConflictPolicy)
            : this(
                notebookId,
                destinationDirectory,
                nameConflictPolicy,
                TextPageExportNameMode.AppendTextExtension)
        {
        }

        /// <summary>Initializes a text export request with an explicit name mapping.</summary>
        public TextPageExportRequest(
            NotebookId notebookId,
            string destinationDirectory,
            TextPageExportNameConflictPolicy nameConflictPolicy,
            TextPageExportNameMode nameMode)
        {
            NotebookId = notebookId ?? throw new ArgumentNullException(nameof(notebookId));
            if (destinationDirectory == null)
                throw new ArgumentNullException(nameof(destinationDirectory));
            if (string.IsNullOrWhiteSpace(destinationDirectory))
            {
                throw new ArgumentException(
                    "A destination directory is required.",
                    nameof(destinationDirectory));
            }
            if (!Enum.IsDefined(nameConflictPolicy))
            {
                throw new ArgumentOutOfRangeException(nameof(nameConflictPolicy));
            }
            if (!Enum.IsDefined(nameMode))
                throw new ArgumentOutOfRangeException(nameof(nameMode));

            DestinationDirectory = destinationDirectory;
            NameConflictPolicy = nameConflictPolicy;
            NameMode = nameMode;
        }

        /// <summary>Gets the source notebook.</summary>
        public NotebookId NotebookId { get; }

        /// <summary>Gets the new destination directory.</summary>
        public string DestinationDirectory { get; }

        /// <summary>Gets the output-path conflict policy.</summary>
        public TextPageExportNameConflictPolicy NameConflictPolicy { get; }

        /// <summary>Gets the page-name projection mode.</summary>
        public TextPageExportNameMode NameMode { get; }
    }

    /// <summary>Contains the classified outcome of a text export.</summary>
    public sealed class TextPageExportResult
    {
        TextPageExportResult(int exportedCount, TextPageExportErrorCode? errorCode)
        {
            ExportedCount = exportedCount;
            ErrorCode = errorCode;
        }

        /// <summary>Gets whether every page was published successfully.</summary>
        public bool IsSuccess => ErrorCode == null;

        /// <summary>Gets the number of exported pages.</summary>
        public int ExportedCount { get; }

        /// <summary>Gets the stable error code after failure.</summary>
        public TextPageExportErrorCode? ErrorCode { get; }

        internal static TextPageExportResult Succeeded(int exportedCount)
        {
            return new TextPageExportResult(exportedCount, null);
        }

        internal static TextPageExportResult Failed(TextPageExportErrorCode errorCode)
        {
            return new TextPageExportResult(0, errorCode);
        }
    }
}
