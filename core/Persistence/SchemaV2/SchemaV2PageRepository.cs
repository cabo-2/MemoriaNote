using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Domain.Repositories;
using MemoriaNote.Persistence.Repositories;
using Microsoft.Data.Sqlite;

namespace MemoriaNote.Persistence.SchemaV2;

/// <summary>Implements Schema V2 operational page storage with parameterized direct SQL.</summary>
internal sealed class SchemaV2PageRepository :
    INotebookPageReader,
    INotebookPageWriter
{
    private readonly IClock _clock;

    internal SchemaV2PageRepository(IClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<RepositoryPage> FindByIdAsync(
        NotebookId notebookId,
        PageId pageId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(pageId);
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        return await ReadByIdAsync(
                notebookId,
                connection,
                transaction: null,
                pageId.ToUuid(),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<RepositoryPage> FindByNameAsync(
        NotebookId notebookId,
        string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        SchemaV2PageValueCodec.ValidateName(name, nameof(name));
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = CreatePageSelectCommand(connection, transaction: null);
        command.CommandText += " WHERE Name = $name COLLATE BINARY LIMIT 1;";
        command.Parameters.AddWithValue("$name", name);
        return await ReadSinglePageAsync(notebookId, command, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RepositoryPage>> ListByIdPrefixAsync(
        NotebookId notebookId,
        string normalizedPageIdPrefix,
        int maximumCount,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        if (maximumCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumCount));

        var lowerBound = SchemaV2PageValueCodec
            .ToStoragePageIdPrefix(normalizedPageIdPrefix);
        var upperBound = SchemaV2PageValueCodec.NextBinaryPrefix(lowerBound);
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = CreatePageSelectCommand(connection, transaction: null);
        command.CommandText += upperBound == null
            ? " WHERE PageId >= $lower COLLATE BINARY"
            : " WHERE PageId >= $lower COLLATE BINARY AND PageId < $upper COLLATE BINARY";
        command.CommandText += " ORDER BY PageId COLLATE BINARY LIMIT $limit;";
        command.Parameters.AddWithValue("$lower", lowerBound);
        if (upperBound != null)
            command.Parameters.AddWithValue("$upper", upperBound);
        command.Parameters.AddWithValue("$limit", maximumCount);

        await using var reader = await command
            .ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var pages = new List<RepositoryPage>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            pages.Add(MapPage(notebookId, reader));
        return pages.AsReadOnly();
    }

    public async Task<int> CountAsync(
        NotebookId notebookId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Pages;";
        return Convert.ToInt32(
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<RepositoryPageSummary>> ListSummariesAsync(
        NotebookId notebookId,
        int skipCount,
        int takeCount,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        if (skipCount < 0)
            throw new ArgumentOutOfRangeException(nameof(skipCount));
        if (takeCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(takeCount));
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT PageId, Name, CreateTime, UpdateTime, Revision
            FROM Pages
            ORDER BY Name COLLATE BINARY, PageId COLLATE BINARY
            LIMIT $take OFFSET $skip;
            """;
        command.Parameters.AddWithValue("$take", takeCount);
        command.Parameters.AddWithValue("$skip", skipCount);

        await using var reader = await command
            .ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var summaries = new List<RepositoryPageSummary>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            summaries.Add(new RepositoryPageSummary(
                notebookId,
                PageId.FromUuid(reader.GetString(0)),
                reader.GetString(1),
                SchemaV2PageValueCodec.ParseTimestamp(reader.GetString(2)),
                SchemaV2PageValueCodec.ParseTimestamp(reader.GetString(3)),
                reader.GetInt64(4)));
        }

        return summaries.AsReadOnly();
    }

    public async Task<IReadOnlyList<RepositoryPageSummary>> QuerySummariesAsync(
        NotebookId notebookId,
        RepositoryPageQuery query,
        CancellationToken cancellationToken)
    {
        await using var cursor = await StartQueryAsync(
                notebookId,
                query,
                cancellationToken)
            .ConfigureAwait(false);
        var summaries = new List<RepositoryPageSummary>();
        RepositoryPageQueryBatch batch;
        do
        {
            batch = await cursor.ReadAsync(128, cancellationToken).ConfigureAwait(false);
            summaries.AddRange(batch.Summaries);
        }
        while (!batch.IsCompleted);

        return summaries.AsReadOnly();
    }

    public async Task<INotebookPageQueryCursor> StartQueryAsync(
        NotebookId notebookId,
        RepositoryPageQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        SqliteConnection connection = null;
        SqliteCommand command = null;
        SqliteDataReader reader = null;
        try
        {
            connection = await SqliteConnectionFactory.OpenAsync(
                    notebookId.Locator,
                    SqliteOpenMode.ReadOnly,
                    cancellationToken)
                .ConfigureAwait(false);
            command = connection.CreateCommand();
            var includeTags = query.Projection ==
                RepositoryPageQueryProjection.SummaryWithTags;
            var statement = new StringBuilder(
                "SELECT p.PageId, p.Name, p.CreateTime, p.UpdateTime, p.Revision");
            if (includeTags)
                statement.Append(", p.Tags");
            statement.Append(" FROM Pages AS p");
            var hasPredicate = false;
            SchemaV2PageFilterSql.Append(
                statement,
                command,
                "p",
                query.Pattern,
                query.TagFilter,
                ref hasPredicate);

            statement.Append(" ORDER BY ");
            statement.Append(OrderBy(query.Sort, query.Reverse));
            if (query.Limit is not null)
            {
                statement.Append(" LIMIT $limit");
                command.Parameters.AddWithValue("$limit", query.Limit.Value);
            }
            statement.Append(';');
            command.CommandText = statement.ToString();

            reader = await command
                .ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            return new SchemaV2PageQueryCursor(
                connection,
                command,
                reader,
                activeReader => MapSummary(notebookId, activeReader, includeTags));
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

    public async Task<IReadOnlyList<RepositoryPageCandidate>> QueryCandidatesAsync(
        NotebookId notebookId,
        RepositoryPageCandidateQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        var statement = new StringBuilder("SELECT p.PageId, p.Name FROM Pages AS p");
        var hasPredicate = false;
        if (query.Prefix.Length > 0)
        {
            var storagePrefix = query.PrefixKind == RepositoryPageCandidatePrefixKind.PageId
                ? ToStoragePageIdCandidatePrefix(query.Prefix)
                : query.Prefix;
            var upperBound = SchemaV2BinaryPrefix.Next(storagePrefix);
            SchemaV2PageFilterSql.AppendPrefix(statement, ref hasPredicate);
            var column = query.PrefixKind == RepositoryPageCandidatePrefixKind.PageId
                ? "p.PageId"
                : "p.Name";
            statement.Append(column).Append(" >= $candidateLower COLLATE BINARY");
            command.Parameters.AddWithValue("$candidateLower", storagePrefix);
            if (upperBound is not null)
            {
                statement.Append(" AND ").Append(column)
                    .Append(" < $candidateUpper COLLATE BINARY");
                command.Parameters.AddWithValue("$candidateUpper", upperBound);
            }
        }

        SchemaV2PageFilterSql.AppendTags(
            statement,
            command,
            "p",
            query.TagFilter,
            ref hasPredicate);
        statement.Append(query.PrefixKind == RepositoryPageCandidatePrefixKind.PageId
            ? " ORDER BY p.PageId COLLATE BINARY"
            : " ORDER BY p.Name COLLATE BINARY, p.PageId COLLATE BINARY");
        statement.Append(" LIMIT $candidateLimit;");
        command.Parameters.AddWithValue("$candidateLimit", query.Limit);
        command.CommandText = statement.ToString();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var candidates = new List<RepositoryPageCandidate>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            candidates.Add(new RepositoryPageCandidate(
                PageId.FromUuid(reader.GetString(0)),
                reader.GetString(1)));
        }

        return candidates.AsReadOnly();
    }

    private static string ToStoragePageIdCandidatePrefix(string normalizedPrefix)
    {
        var builder = new StringBuilder(normalizedPrefix.Length + 4);
        for (var index = 0; index < normalizedPrefix.Length; index++)
        {
            if (index is 8 or 12 or 16 or 20)
                builder.Append('-');
            builder.Append(normalizedPrefix[index]);
        }

        return builder.ToString();
    }

    public async Task<RepositoryPageWriteResult> CreateAsync(
        NotebookId notebookId,
        RepositoryPageCreateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(request);
        var tags = ValidateAndEncode(request.Name, request.Text, request.Tags, nameof(request));
        cancellationToken.ThrowIfCancellationRequested();

        var pageId = PageId.FromGuid(Guid.NewGuid());
        var timestamp = SchemaV2PageValueCodec.FormatTimestamp(_clock.UtcNow);
        await using var connection = await OpenWriteConnectionAsync(
                notebookId,
                cancellationToken)
            .ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO Pages(
                    PageId, Name, CreateTime, UpdateTime, Revision, Tags, Text)
                VALUES (
                    $pageId, $name, $createTime, $updateTime, 1, $tags, $text);
                """;
            command.Parameters.AddWithValue("$pageId", pageId.ToUuid());
            command.Parameters.AddWithValue("$name", request.Name);
            command.Parameters.AddWithValue("$createTime", timestamp);
            command.Parameters.AddWithValue("$updateTime", timestamp);
            command.Parameters.AddWithValue("$tags", tags);
            command.Parameters.AddWithValue("$text", request.Text);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException exception) when (IsConstraintFailure(exception))
        {
            if (await NameExistsAsync(
                    connection,
                    transaction,
                    request.Name,
                    excludedPageId: null,
                    cancellationToken)
                .ConfigureAwait(false))
            {
                return RepositoryPageWriteResult.Failed(
                    RepositoryPageWriteStatus.NameConflict);
            }

            throw;
        }

        var page = await ReadByIdAsync(
                notebookId,
                connection,
                transaction,
                pageId.ToUuid(),
                cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RepositoryPageWriteResult.Succeeded(page);
    }

    private static string OrderBy(RepositoryPageQuerySort sort, bool reverse) =>
        (sort, reverse) switch
        {
            (RepositoryPageQuerySort.Name, false) =>
                "Name COLLATE BINARY ASC, PageId COLLATE BINARY ASC",
            (RepositoryPageQuerySort.Name, true) =>
                "Name COLLATE BINARY DESC, PageId COLLATE BINARY DESC",
            (RepositoryPageQuerySort.Updated, false) =>
                "UpdateTime DESC, Name COLLATE BINARY ASC, PageId COLLATE BINARY ASC",
            (RepositoryPageQuerySort.Updated, true) =>
                "UpdateTime ASC, Name COLLATE BINARY DESC, PageId COLLATE BINARY DESC",
            (RepositoryPageQuerySort.Created, false) =>
                "CreateTime DESC, Name COLLATE BINARY ASC, PageId COLLATE BINARY ASC",
            (RepositoryPageQuerySort.Created, true) =>
                "CreateTime ASC, Name COLLATE BINARY DESC, PageId COLLATE BINARY DESC",
            _ => throw new ArgumentOutOfRangeException(nameof(sort))
        };

    public async Task<RepositoryPageWriteResult> UpdateAsync(
        NotebookId notebookId,
        PageId pageId,
        long expectedRevision,
        RepositoryPageUpdateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(pageId);
        ArgumentNullException.ThrowIfNull(request);
        if (expectedRevision <= 0)
            throw new ArgumentOutOfRangeException(nameof(expectedRevision));
        var tags = ValidateAndEncode(request.Name, request.Text, request.Tags, nameof(request));
        cancellationToken.ThrowIfCancellationRequested();

        var pageIdText = pageId.ToUuid();
        var timestamp = SchemaV2PageValueCodec.FormatTimestamp(_clock.UtcNow);
        await using var connection = await OpenWriteConnectionAsync(
                notebookId,
                cancellationToken)
            .ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        int changed;
        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE Pages
                SET Name = $name,
                    UpdateTime = $updateTime,
                    Revision = Revision + 1,
                    Tags = $tags,
                    Text = $text
                WHERE PageId = $pageId COLLATE BINARY
                  AND Revision = $expectedRevision
                  AND (
                      Name <> $name COLLATE BINARY
                      OR Tags <> $tags COLLATE BINARY
                      OR Text <> $text COLLATE BINARY
                  );
                """;
            command.Parameters.AddWithValue("$name", request.Name);
            command.Parameters.AddWithValue("$updateTime", timestamp);
            command.Parameters.AddWithValue("$tags", tags);
            command.Parameters.AddWithValue("$text", request.Text);
            command.Parameters.AddWithValue("$pageId", pageIdText);
            command.Parameters.AddWithValue("$expectedRevision", expectedRevision);
            changed = await command.ExecuteNonQueryAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SqliteException exception) when (IsConstraintFailure(exception))
        {
            if (await NameExistsAsync(
                    connection,
                    transaction,
                    request.Name,
                    pageIdText,
                    cancellationToken)
                .ConfigureAwait(false))
            {
                return RepositoryPageWriteResult.Failed(
                    RepositoryPageWriteStatus.NameConflict);
            }

            throw;
        }

        if (changed == 0)
        {
            var current = await ReadByIdAsync(
                    notebookId,
                    connection,
                    transaction,
                    pageIdText,
                    cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (current == null)
            {
                return RepositoryPageWriteResult.Failed(
                    RepositoryPageWriteStatus.NotFound);
            }

            return current.Revision == expectedRevision
                ? RepositoryPageWriteResult.Succeeded(current)
                : RepositoryPageWriteResult.Failed(
                    RepositoryPageWriteStatus.RevisionConflict);
        }

        var page = await ReadByIdAsync(
                notebookId,
                connection,
                transaction,
                pageIdText,
                cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RepositoryPageWriteResult.Succeeded(page);
    }

    public async Task<RepositoryPageWriteResult> DeleteAsync(
        NotebookId notebookId,
        PageId pageId,
        long expectedRevision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(pageId);
        if (expectedRevision <= 0)
            throw new ArgumentOutOfRangeException(nameof(expectedRevision));
        cancellationToken.ThrowIfCancellationRequested();

        var pageIdText = pageId.ToUuid();
        await using var connection = await OpenWriteConnectionAsync(
                notebookId,
                cancellationToken)
            .ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM Pages
            WHERE PageId = $pageId COLLATE BINARY
              AND Revision = $expectedRevision;
            """;
        command.Parameters.AddWithValue("$pageId", pageIdText);
        command.Parameters.AddWithValue("$expectedRevision", expectedRevision);
        var changed = await command.ExecuteNonQueryAsync(cancellationToken)
            .ConfigureAwait(false);
        if (changed == 0)
        {
            var exists = await PageExistsAsync(
                    connection,
                    transaction,
                    pageIdText,
                    cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return RepositoryPageWriteResult.Failed(
                exists
                    ? RepositoryPageWriteStatus.RevisionConflict
                    : RepositoryPageWriteStatus.NotFound);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RepositoryPageWriteResult.Succeeded();
    }

    private static string ValidateAndEncode(
        string name,
        string text,
        IReadOnlyList<string> tags,
        string parameterName)
    {
        SchemaV2PageValueCodec.ValidateName(name, parameterName);
        if (text == null)
            throw new ArgumentException("Page text cannot be null.", parameterName);
        if (tags == null)
            throw new ArgumentException("Page tags cannot be null.", parameterName);
        return SchemaV2TagCodec.Encode(tags);
    }

    private static async Task<SqliteConnection> OpenWriteConnectionAsync(
        NotebookId notebookId,
        CancellationToken cancellationToken)
    {
        var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadWrite,
                cancellationToken)
            .ConfigureAwait(false);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA foreign_keys = ON;";
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static SqliteCommand CreatePageSelectCommand(
        SqliteConnection connection,
        SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT PageId, Name, CreateTime, UpdateTime, Revision, Tags, Text
            FROM Pages
            """;
        return command;
    }

    private static async Task<RepositoryPage> ReadByIdAsync(
        NotebookId notebookId,
        SqliteConnection connection,
        SqliteTransaction transaction,
        string pageId,
        CancellationToken cancellationToken)
    {
        await using var command = CreatePageSelectCommand(connection, transaction);
        command.CommandText += " WHERE PageId = $pageId COLLATE BINARY LIMIT 1;";
        command.Parameters.AddWithValue("$pageId", pageId);
        return await ReadSinglePageAsync(notebookId, command, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<RepositoryPage> ReadSinglePageAsync(
        NotebookId notebookId,
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        await using var reader = await command
            .ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? MapPage(notebookId, reader)
            : null;
    }

    private static RepositoryPage MapPage(
        NotebookId notebookId,
        SqliteDataReader reader)
    {
        return new RepositoryPage(
            notebookId,
            PageId.FromUuid(reader.GetString(0)),
            reader.GetString(1),
            SchemaV2PageValueCodec.ParseTimestamp(reader.GetString(2)),
            SchemaV2PageValueCodec.ParseTimestamp(reader.GetString(3)),
            reader.GetInt64(4),
            SchemaV2TagCodec.Decode(reader.GetString(5)),
            reader.GetString(6));
    }

    private static RepositoryPageSummary MapSummary(
        NotebookId notebookId,
        SqliteDataReader reader,
        bool includeTags = false)
    {
        return new RepositoryPageSummary(
            notebookId,
            PageId.FromUuid(reader.GetString(0)),
            reader.GetString(1),
            SchemaV2PageValueCodec.ParseTimestamp(reader.GetString(2)),
            SchemaV2PageValueCodec.ParseTimestamp(reader.GetString(3)),
            reader.GetInt64(4),
            includeTags ? SchemaV2TagCodec.Decode(reader.GetString(5)) : null);
    }

    private static async Task<bool> PageExistsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string pageId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT 1
            FROM Pages
            WHERE PageId = $pageId COLLATE BINARY
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$pageId", pageId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) != null;
    }

    private static async Task<bool> NameExistsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string name,
        string excludedPageId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = excludedPageId == null
            ? """
                SELECT 1 FROM Pages
                WHERE Name = $name COLLATE BINARY
                LIMIT 1;
                """
            : """
                SELECT 1 FROM Pages
                WHERE Name = $name COLLATE BINARY
                  AND PageId <> $pageId COLLATE BINARY
                LIMIT 1;
                """;
        command.Parameters.AddWithValue("$name", name);
        if (excludedPageId != null)
            command.Parameters.AddWithValue("$pageId", excludedPageId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) != null;
    }

    private static bool IsConstraintFailure(SqliteException exception)
    {
        return exception.SqliteErrorCode == 19;
    }
}
