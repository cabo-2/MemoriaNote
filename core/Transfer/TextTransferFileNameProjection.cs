using System;

namespace MemoriaNote.Transfer;

/// <summary>Composes extension-aware text transfer names with the component codec.</summary>
internal sealed class TextTransferFileNameProjection
{
    const string TextExtension = ".txt";
    const string InvalidPortableSuffixCharacters = "<>:\"/\\|*?";

    readonly PageFileNameCodec _componentCodec;

    internal TextTransferFileNameProjection(PageFileNameCodec componentCodec)
    {
        _componentCodec = componentCodec ??
            throw new ArgumentNullException(nameof(componentCodec));
    }

    internal string ImportName(
        string physicalFileName,
        string selectedExtension,
        TextPageImportNameMode mode)
    {
        ArgumentNullException.ThrowIfNull(physicalFileName);
        ArgumentNullException.ThrowIfNull(selectedExtension);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (!physicalFileName.EndsWith(selectedExtension, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The file name must end with the selected extension.",
                nameof(selectedExtension));
        }

        var component = physicalFileName.Substring(
            0,
            physicalFileName.Length - selectedExtension.Length);
        var decoded = _componentCodec.Decode(component);
        return mode == TextPageImportNameMode.PreserveSelectedExtension
            ? decoded + selectedExtension
            : decoded;
    }

    internal TextTransferExportName ExportName(
        string pageName,
        TextPageExportNameMode mode)
    {
        ArgumentNullException.ThrowIfNull(pageName);
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode));

        if (mode == TextPageExportNameMode.AppendTextExtension)
        {
            return new TextTransferExportName(
                _componentCodec.Encode(pageName),
                TextExtension);
        }

        if (TrySplitPortableSuffix(pageName, out var component, out var suffix))
        {
            return new TextTransferExportName(
                _componentCodec.Encode(component),
                suffix);
        }

        return new TextTransferExportName(
            _componentCodec.Encode(pageName),
            TextExtension);
    }

    static bool TrySplitPortableSuffix(
        string pageName,
        out string component,
        out string suffix)
    {
        var separator = pageName.LastIndexOf('.');
        if (separator < 0 || separator == pageName.Length - 1)
        {
            component = null;
            suffix = null;
            return false;
        }

        var candidate = pageName.Substring(separator);
        if (candidate[^1] == ' ' || candidate[^1] == '.')
        {
            component = null;
            suffix = null;
            return false;
        }
        foreach (var character in candidate)
        {
            if (char.IsControl(character) ||
                InvalidPortableSuffixCharacters.IndexOf(character) >= 0)
            {
                component = null;
                suffix = null;
                return false;
            }
        }

        component = pageName.Substring(0, separator);
        suffix = candidate;
        return true;
    }
}

internal sealed class TextTransferExportName
{
    internal TextTransferExportName(string stem, string extension)
    {
        Stem = stem ?? throw new ArgumentNullException(nameof(stem));
        Extension = extension ?? throw new ArgumentNullException(nameof(extension));
    }

    internal string Stem { get; }

    internal string Extension { get; }

    internal string FileName => Stem + Extension;

    internal string InsertBeforeExtension(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Stem + value + Extension;
    }
}
