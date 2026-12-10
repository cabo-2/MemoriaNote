#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Defines the complete planned API v1 operation coverage.</summary>
internal static class ApiV1OperationCatalog
{
    internal const string WorkspaceStatus = "workspace.status";
    internal const string NotebooksCreate = "notebooks.create";
    internal const string NotebooksSelect = "notebooks.select";
    internal const string NotebooksList = "notebooks.list";
    internal const string NotebooksCheck = "notebooks.check";
    internal const string NotebooksRepair = "notebooks.repair";
    internal const string NotebooksBackup = "notebooks.backup";
    internal const string NotebooksRestore = "notebooks.restore";
    internal const string NotebooksMigrate = "notebooks.migrate";
    internal const string NotebooksImport = "notebooks.import";
    internal const string NotebooksExport = "notebooks.export";
    internal const string NotebooksMetadataGet = "notebooks.metadata.get";
    internal const string NotebooksMetadataUpdate = "notebooks.metadata.update";
    internal const string PagesCreate = "pages.create";
    internal const string PagesUpdate = "pages.update";
    internal const string PagesGet = "pages.get";
    internal const string PagesList = "pages.list";
    internal const string PagesFind = "pages.find";
    internal const string PagesRename = "pages.rename";
    internal const string PagesDelete = "pages.delete";
    internal const string TagsList = "tags.list";
    internal const string TagsGet = "tags.get";
    internal const string TagsAdd = "tags.add";
    internal const string TagsRemove = "tags.remove";
    internal const string TagsReplace = "tags.replace";
    internal const string TagsClear = "tags.clear";

    private static readonly IReadOnlyList<string> CoverageValue = Array.AsReadOnly(
    [
        WorkspaceStatus,
        NotebooksCreate,
        NotebooksSelect,
        NotebooksList,
        NotebooksCheck,
        NotebooksRepair,
        NotebooksBackup,
        NotebooksRestore,
        NotebooksMigrate,
        NotebooksImport,
        NotebooksExport,
        NotebooksMetadataGet,
        NotebooksMetadataUpdate,
        PagesCreate,
        PagesUpdate,
        PagesGet,
        PagesList,
        PagesFind,
        PagesRename,
        PagesDelete,
        TagsList,
        TagsGet,
        TagsAdd,
        TagsRemove,
        TagsReplace,
        TagsClear
    ]);

    internal static IReadOnlyList<string> Coverage => CoverageValue;

    internal static bool IsCovered(string operation) =>
        operation is not null && CoverageValue.Contains(operation, StringComparer.Ordinal);

    internal static bool IsValidToken(string operation)
    {
        if (string.IsNullOrWhiteSpace(operation) ||
            operation[0] == '.' ||
            operation[^1] == '.')
        {
            return false;
        }

        var segmentLength = 0;
        foreach (var character in operation)
        {
            if (character == '.')
            {
                if (segmentLength == 0)
                    return false;

                segmentLength = 0;
                continue;
            }

            if (character is not (>= 'a' and <= 'z') &&
                character is not (>= '0' and <= '9') &&
                character is not '-' and not '_')
            {
                return false;
            }

            segmentLength++;
        }

        return segmentLength > 0 && operation.Contains('.', StringComparison.Ordinal);
    }
}
