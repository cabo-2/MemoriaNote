#nullable enable

using System;
using System.Text;
using MemoriaNote.Domain.Queries;
using Microsoft.Data.Sqlite;

namespace MemoriaNote.Persistence.SchemaV2;

internal static class SchemaV2PageFilterSql
{
    internal static void Append(
        StringBuilder statement,
        SqliteCommand command,
        string pageAlias,
        MemoriaNoteGlob namePattern,
        PageTagFilter? tagFilter,
        ref bool hasPredicate)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageAlias);
        ArgumentNullException.ThrowIfNull(namePattern);

        if (!namePattern.IsMatchAll)
        {
            AppendPrefix(statement, ref hasPredicate);
            statement.Append(pageAlias).Append(".Name GLOB $namePattern");
            command.Parameters.AddWithValue(
                "$namePattern",
                SqliteGlobPatternCompiler.Compile(namePattern));
        }

        AppendTags(statement, command, pageAlias, tagFilter, ref hasPredicate);
    }

    internal static void AppendTags(
        StringBuilder statement,
        SqliteCommand command,
        string pageAlias,
        PageTagFilter? tagFilter,
        ref bool hasPredicate)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(pageAlias);

        if (tagFilter is null)
            return;
        if (tagFilter.Untagged)
        {
            AppendPrefix(statement, ref hasPredicate);
            statement
                .Append("NOT EXISTS (SELECT 1 FROM PageTags AS pageTagUntagged WHERE ")
                .Append("pageTagUntagged.PageInternalId = ")
                .Append(pageAlias)
                .Append(".InternalId)");
            return;
        }

        for (var index = 0; index < tagFilter.Patterns.Count; index++)
        {
            AppendPrefix(statement, ref hasPredicate);
            var alias = $"pageTag{index}";
            var parameter = $"$tagPattern{index}";
            statement
                .Append("EXISTS (SELECT 1 FROM PageTags AS ")
                .Append(alias)
                .Append(" WHERE ")
                .Append(alias)
                .Append(".PageInternalId = ")
                .Append(pageAlias)
                .Append(".InternalId AND ")
                .Append(alias)
                .Append(".Label GLOB ")
                .Append(parameter)
                .Append(')');
            command.Parameters.AddWithValue(
                parameter,
                SqliteGlobPatternCompiler.Compile(tagFilter.Patterns[index]));
        }
    }

    internal static void AppendPrefix(StringBuilder statement, ref bool hasPredicate)
    {
        statement.Append(hasPredicate ? " AND " : " WHERE ");
        hasPredicate = true;
    }
}
