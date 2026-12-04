#nullable enable

using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Domain.Queries;
using MemoriaNote.Domain.Repositories;
using MemoriaNote.Persistence.Repositories;
using Microsoft.Data.Sqlite;

namespace MemoriaNote.Persistence.SchemaV2;

/// <summary>Searches authoritative Schema V2 page bodies with literal SQLite scans.</summary>
internal sealed class SchemaV2BodySearchRepository : INotebookBodySearchReader
{
    private const string OrdinalIgnoreCaseContainsFunction =
        "mn_contains_ordinal_ignore_case";

    public async Task<INotebookBodySearchCursor> StartAsync(
        NotebookId notebookId,
        RepositoryBodySearchQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        SqliteConnection? connection = null;
        SqliteCommand? command = null;
        SqliteDataReader? reader = null;
        try
        {
            connection = await SqliteConnectionFactory.OpenAsync(
                    notebookId.Locator,
                    SqliteOpenMode.ReadOnly,
                    cancellationToken)
                .ConfigureAwait(false);
            if (query.CaseSensitivity == RepositoryBodySearchCaseSensitivity.Insensitive)
            {
                connection.CreateFunction<string, string, bool>(
                    OrdinalIgnoreCaseContainsFunction,
                    static (text, keyword) => text.Contains(
                        keyword,
                        StringComparison.OrdinalIgnoreCase),
                    isDeterministic: true);
            }
            command = connection.CreateCommand();
            var statement = new StringBuilder(query.IncludeSnippet
                ? "SELECT p.PageId, p.Name, p.UpdateTime, p.Text FROM Pages AS p"
                : "SELECT p.PageId, p.Name, p.UpdateTime FROM Pages AS p");
            var hasPredicate = false;
            for (var index = 0; index < query.Query.Keywords.Count; index++)
            {
                statement.Append(hasPredicate ? " AND " : " WHERE ");
                hasPredicate = true;
                var parameterName = $"$keyword{index}";
                if (query.CaseSensitivity == RepositoryBodySearchCaseSensitivity.Insensitive)
                {
                    statement.Append(OrdinalIgnoreCaseContainsFunction)
                        .Append("(p.Text, ")
                        .Append(parameterName)
                        .Append(')');
                }
                else
                {
                    statement.Append("instr(p.Text, ")
                        .Append(parameterName)
                        .Append(") > 0");
                }
                command.Parameters.AddWithValue(parameterName, query.Query.Keywords[index]);
            }
            SchemaV2PageFilterSql.Append(
                statement,
                command,
                "p",
                query.NamePattern,
                query.TagFilter,
                ref hasPredicate);
            statement.Append(" ORDER BY ").Append(OrderBy(query.Sort));
            statement.Append(" LIMIT $fetchCount;");
            command.Parameters.AddWithValue("$fetchCount", query.Limit + 1);
            command.CommandText = statement.ToString();

            reader = await command
                .ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            return new SchemaV2BodySearchCursor(
                query.Limit,
                connection,
                command,
                reader,
                activeReader => new RepositoryBodySearchHit(
                    notebookId,
                    PageId.FromUuid(activeReader.GetString(0)),
                    activeReader.GetString(1),
                    SchemaV2PageValueCodec.ParseTimestamp(activeReader.GetString(2)),
                    query.IncludeSnippet
                        ? BodySearchSnippetBuilder.Build(
                            activeReader.GetString(3),
                            query.Query.Keywords,
                            query.CaseSensitivity)
                        : null));
        }
        catch
        {
            if (reader is not null)
                await reader.DisposeAsync().ConfigureAwait(false);
            if (command is not null)
                await command.DisposeAsync().ConfigureAwait(false);
            if (connection is not null)
                await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static string OrderBy(RepositoryBodySearchSort sort) => sort switch
    {
        RepositoryBodySearchSort.Name =>
            "Name COLLATE BINARY ASC, PageId COLLATE BINARY ASC",
        RepositoryBodySearchSort.Updated =>
            "UpdateTime DESC, PageId COLLATE BINARY ASC",
        _ => throw new ArgumentOutOfRangeException(nameof(sort))
    };
}
