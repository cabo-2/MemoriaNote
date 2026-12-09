#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Domain.Repositories;
using MemoriaNote.Persistence.Repositories;
using Microsoft.Data.Sqlite;

namespace MemoriaNote.Persistence.SchemaV2;

/// <summary>Reads and mutates Schema V2 page tags without materializing page bodies.</summary>
internal sealed class SchemaV2PageTagRepository :
    INotebookPageTagReader,
    INotebookPageTagWriter
{
    private readonly IClock _clock;

    internal SchemaV2PageTagRepository(IClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<RepositoryPageTagSnapshot?> FindTagSnapshotByIdAsync(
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

    public async Task<RepositoryPageTagSnapshot?> FindTagSnapshotByNameAsync(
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
        await using var command = CreateSnapshotSelect(connection, transaction: null);
        command.CommandText += " WHERE Name = $name COLLATE BINARY LIMIT 1;";
        command.Parameters.AddWithValue("$name", name);
        return await ReadSingleAsync(notebookId, command, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<RepositoryPageTagSnapshot>>
        ListTagSnapshotsByIdPrefixAsync(
            NotebookId notebookId,
            string normalizedPageIdPrefix,
            int maximumCount,
            CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        if (maximumCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumCount));
        cancellationToken.ThrowIfCancellationRequested();

        var lowerBound = SchemaV2PageValueCodec
            .ToStoragePageIdPrefix(normalizedPageIdPrefix);
        var upperBound = SchemaV2PageValueCodec.NextBinaryPrefix(lowerBound);
        await using var connection = await SqliteConnectionFactory.OpenAsync(
                notebookId.Locator,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = CreateSnapshotSelect(connection, transaction: null);
        command.CommandText += upperBound is null
            ? " WHERE PageId >= $lower COLLATE BINARY"
            : " WHERE PageId >= $lower COLLATE BINARY AND PageId < $upper COLLATE BINARY";
        command.CommandText += " ORDER BY PageId COLLATE BINARY LIMIT $limit;";
        command.Parameters.AddWithValue("$lower", lowerBound);
        if (upperBound is not null)
            command.Parameters.AddWithValue("$upper", upperBound);
        command.Parameters.AddWithValue("$limit", maximumCount);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var snapshots = new List<RepositoryPageTagSnapshot>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            snapshots.Add(Map(notebookId, reader));
        return snapshots.AsReadOnly();
    }

    public async Task<IReadOnlyList<RepositoryTagCatalogEntry>> QueryTagCatalogAsync(
        NotebookId notebookId,
        RepositoryTagCatalogQuery query,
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
        var includeCount = query.Projection ==
            RepositoryTagCatalogProjection.LabelWithUsageCount;
        var statement = new StringBuilder("SELECT Label");
        if (includeCount)
            statement.Append(", COUNT(DISTINCT PageInternalId)");
        statement.Append(" FROM PageTags");
        if (query.Pattern is not null)
        {
            statement.Append(" WHERE Label GLOB $pattern");
            command.Parameters.AddWithValue(
                "$pattern",
                SqliteGlobPatternCompiler.Compile(query.Pattern));
        }
        statement.Append(" GROUP BY Label COLLATE BINARY ORDER BY Label COLLATE BINARY");
        if (query.Limit is not null)
        {
            statement.Append(" LIMIT $limit");
            command.Parameters.AddWithValue("$limit", query.Limit.Value);
        }
        statement.Append(';');
        command.CommandText = statement.ToString();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var entries = new List<RepositoryTagCatalogEntry>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            entries.Add(new RepositoryTagCatalogEntry(
                reader.GetString(0),
                includeCount ? reader.GetInt32(1) : null));
        }
        return entries.AsReadOnly();
    }

    public async Task<IReadOnlyList<RepositoryTagCatalogEntry>> QueryTagCandidatesAsync(
        NotebookId notebookId,
        RepositoryTagCandidateQuery query,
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
        var statement = new StringBuilder("SELECT Label FROM PageTags");
        if (query.Prefix.Length > 0)
        {
            var upperBound = SchemaV2BinaryPrefix.Next(query.Prefix);
            statement.Append(" WHERE Label >= $candidateLower COLLATE BINARY");
            command.Parameters.AddWithValue("$candidateLower", query.Prefix);
            if (upperBound is not null)
            {
                statement.Append(" AND Label < $candidateUpper COLLATE BINARY");
                command.Parameters.AddWithValue("$candidateUpper", upperBound);
            }
        }
        statement.Append(
            " GROUP BY Label COLLATE BINARY ORDER BY Label COLLATE BINARY " +
            "LIMIT $candidateLimit;");
        command.Parameters.AddWithValue("$candidateLimit", query.Limit);
        command.CommandText = statement.ToString();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var entries = new List<RepositoryTagCatalogEntry>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            entries.Add(new RepositoryTagCatalogEntry(reader.GetString(0), UsageCount: null));
        return entries.AsReadOnly();
    }

    public async Task<RepositoryPageTagMutationState> ReadTagMutationStateAsync(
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
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        var snapshot = await ReadByIdAsync(
                notebookId,
                connection,
                transaction,
                pageId.ToUuid(),
                cancellationToken)
            .ConfigureAwait(false);
        var isReadOnly = await IsReadOnlyAsync(connection, transaction, cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new RepositoryPageTagMutationState(snapshot, isReadOnly);
    }

    public async Task<RepositoryPageTagWriteResult> UpdateTagsAsync(
        NotebookId notebookId,
        PageId pageId,
        long expectedRevision,
        IReadOnlyList<string> tags,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notebookId);
        ArgumentNullException.ThrowIfNull(pageId);
        ArgumentNullException.ThrowIfNull(tags);
        if (expectedRevision <= 0)
            throw new ArgumentOutOfRangeException(nameof(expectedRevision));
        var encoded = SchemaV2TagCodec.Encode(tags);
        cancellationToken.ThrowIfCancellationRequested();

        await using var connection = await OpenWriteConnectionAsync(
                notebookId,
                cancellationToken)
            .ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        if (await IsReadOnlyAsync(connection, transaction, cancellationToken)
            .ConfigureAwait(false))
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return RepositoryPageTagWriteResult.Failed(
                RepositoryPageTagWriteStatus.ReadOnly);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE Pages
            SET Tags = $tags,
                UpdateTime = $updateTime,
                Revision = Revision + 1
            WHERE PageId = $pageId COLLATE BINARY
              AND Revision = $expectedRevision;
            """;
        command.Parameters.AddWithValue("$tags", encoded);
        command.Parameters.AddWithValue(
            "$updateTime",
            SchemaV2PageValueCodec.FormatTimestamp(_clock.UtcNow));
        command.Parameters.AddWithValue("$pageId", pageId.ToUuid());
        command.Parameters.AddWithValue("$expectedRevision", expectedRevision);
        var changed = await command.ExecuteNonQueryAsync(cancellationToken)
            .ConfigureAwait(false);
        if (changed == 0)
        {
            var exists = await PageExistsAsync(
                    connection,
                    transaction,
                    pageId.ToUuid(),
                    cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return RepositoryPageTagWriteResult.Failed(
                exists
                    ? RepositoryPageTagWriteStatus.RevisionConflict
                    : RepositoryPageTagWriteStatus.NotFound);
        }

        var snapshot = await ReadByIdAsync(
                notebookId,
                connection,
                transaction,
                pageId.ToUuid(),
                cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return RepositoryPageTagWriteResult.Succeeded(snapshot!);
    }

    private static SqliteCommand CreateSnapshotSelect(
        SqliteConnection connection,
        SqliteTransaction? transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT PageId, Name, Revision, Tags FROM Pages";
        return command;
    }

    private static async Task<RepositoryPageTagSnapshot?> ReadByIdAsync(
        NotebookId notebookId,
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string pageId,
        CancellationToken cancellationToken)
    {
        await using var command = CreateSnapshotSelect(connection, transaction);
        command.CommandText += " WHERE PageId = $pageId COLLATE BINARY LIMIT 1;";
        command.Parameters.AddWithValue("$pageId", pageId);
        return await ReadSingleAsync(notebookId, command, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<RepositoryPageTagSnapshot?> ReadSingleAsync(
        NotebookId notebookId,
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? Map(notebookId, reader)
            : null;
    }

    private static RepositoryPageTagSnapshot Map(
        NotebookId notebookId,
        SqliteDataReader reader) =>
        new(
            notebookId,
            PageId.FromUuid(reader.GetString(0)),
            reader.GetString(1),
            reader.GetInt64(2),
            SchemaV2TagCodec.Decode(reader.GetString(3)));

    private static async Task<bool> IsReadOnlyAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Value FROM Metadata WHERE Key = 'ReadOnly';";
        return string.Equals(
            (string?)await command.ExecuteScalarAsync(cancellationToken)
                .ConfigureAwait(false),
            bool.TrueString,
            StringComparison.Ordinal);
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
            SELECT 1 FROM Pages
            WHERE PageId = $pageId COLLATE BINARY
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$pageId", pageId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)
            is not null;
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
}
