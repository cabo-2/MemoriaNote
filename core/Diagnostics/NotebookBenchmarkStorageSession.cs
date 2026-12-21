#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;
using MemoriaNote.Persistence.SchemaV2;
using MemoriaNote.Persistence.SchemaV2.Validation;
using Microsoft.Data.Sqlite;

namespace MemoriaNote.Diagnostics;

/// <summary>
/// Owns one deterministic temporary notebook while its storage workload is measured.
/// </summary>
public sealed class NotebookBenchmarkStorageSession : IAsyncDisposable
{
    private readonly NotebookBenchmarkFixture _fixture;
    private readonly string _databasePath;
    private NotebookBenchmarkStorageMeasurement? _sequentialRead;
    private NotebookBenchmarkStorageMeasurement? _randomWrite;
    private NotebookBenchmarkStorageMeasurement? _randomRead;
    private bool _validated;
    private bool _disposed;

    private NotebookBenchmarkStorageSession(
        string databasePath,
        NotebookBenchmarkFixture fixture,
        NotebookBenchmarkStorageMeasurement sequentialWrite)
    {
        _databasePath = databasePath;
        _fixture = fixture;
        SequentialWrite = sequentialWrite;
    }

    /// <summary>Gets the complete path of the owned temporary notebook.</summary>
    public string DatabasePath => _databasePath;

    /// <summary>Gets the fixed fixture descriptor.</summary>
    public NotebookBenchmarkFixtureDescriptor Fixture => _fixture.Descriptor;

    /// <summary>Gets the sequential write measurement captured during creation.</summary>
    public NotebookBenchmarkStorageMeasurement SequentialWrite { get; }

    /// <summary>Creates and safely publishes a fixed benchmark notebook.</summary>
    /// <param name="databasePath">The unique new notebook path owned by this run.</param>
    /// <param name="cancellationToken">The user cancellation token.</param>
    /// <returns>A session that owns the published notebook until disposal.</returns>
    public static Task<NotebookBenchmarkStorageSession> CreateAsync(
        string databasePath,
        CancellationToken cancellationToken = default) =>
        CreateAsync(
            databasePath,
            NotebookBenchmarkFixtureSettings.Default,
            cancellationToken);

    internal static async Task<NotebookBenchmarkStorageSession> CreateAsync(
        string databasePath,
        NotebookBenchmarkFixtureSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();

        var fixture = NotebookBenchmarkFixture.Create(settings);
        using var output = PendingSqliteOutput.Create(databasePath);
        await SchemaV2DatabaseFactory.CreatePrivateDatabaseAsync(
                output.StagingPath,
                SchemaV2Resources.ReadCanonicalDdl(),
                "MemoriaNote notebook benchmark",
                SchemaV2MetadataContract.FormatCreateTime(
                    NotebookBenchmarkFixture.CreateTimeOrigin),
                cancellationToken)
            .ConfigureAwait(false);

        var write = await MeasureSequentialWriteAsync(
                output.StagingPath,
                fixture,
                cancellationToken)
            .ConfigureAwait(false);
        var validation = await SchemaV2DatabaseValidator
            .ValidateAsync(output.StagingPath, cancellationToken)
            .ConfigureAwait(false);
        if (!validation.IsValid)
        {
            throw new InvalidDataException(
                "The benchmark notebook failed Schema V2 validation.");
        }

        FlushToDisk(output.StagingPath);
        cancellationToken.ThrowIfCancellationRequested();
        output.Commit();
        return new NotebookBenchmarkStorageSession(
            Path.GetFullPath(databasePath),
            fixture,
            write);
    }

    /// <summary>Measures one complete authoritative sequential read.</summary>
    public async Task<NotebookBenchmarkStorageMeasurement> MeasureSequentialReadAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_sequentialRead is not null)
            throw new InvalidOperationException("The sequential read was already measured.");
        cancellationToken.ThrowIfCancellationRequested();

        var started = Stopwatch.GetTimestamp();
        await using var connection = await SqliteConnectionFactory.OpenAsync(
                _databasePath,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT PageId, Name, CreateTime, UpdateTime, Revision, Tags, Text
            FROM Pages
            ORDER BY InternalId;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var index = 0;
        long bytes = 0;
        var fingerprint = new NotebookLogicalFingerprintBuilder();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (index >= _fixture.Pages.Count)
                throw IntegrityFailure();
            ValidateRow(reader, _fixture.Pages[index], updateOrdinal: null);
            fingerprint.Add(ReadCurrentRecord(reader));
            bytes += reader.GetString(6).Length;
            index++;
        }

        if (index != _fixture.Pages.Count ||
            !ChecksumEquals(fingerprint, _fixture.InitialLogicalChecksum))
        {
            throw IntegrityFailure();
        }
        _sequentialRead = new NotebookBenchmarkStorageMeasurement(
            Stopwatch.GetElapsedTime(started),
            index,
            bytes);
        return _sequentialRead;
    }

    /// <summary>Measures deterministic point updates through the production repository.</summary>
    public async Task<NotebookBenchmarkStorageMeasurement> MeasureRandomWriteAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_sequentialRead is null)
            throw new InvalidOperationException("The sequential read must run first.");
        if (_randomWrite is not null)
            throw new InvalidOperationException("The random write was already measured.");
        cancellationToken.ThrowIfCancellationRequested();

        var clock = new MutableBenchmarkClock();
        var provider = new SchemaV2RepositoryProvider(clock);
        await using var session = new NotebookApplicationSession(
            new NotebookDescriptor(
                NotebookId.FromDatabasePath(_databasePath),
                SchemaV2Format.UserVersion),
            provider);
        var durations = new List<TimeSpan>(_fixture.Settings.RandomWriteCount);
        var phaseStarted = Stopwatch.GetTimestamp();
        for (var ordinal = 0; ordinal < _fixture.Settings.RandomWriteCount; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = _fixture.Pages[_fixture.Permutation[ordinal]];
            clock.UtcNow = NotebookBenchmarkFixture.UpdateTimeOrigin.AddSeconds(ordinal);
            var started = Stopwatch.GetTimestamp();
            var result = await session.Pages.ReplaceAsync(
                    page.PageId,
                    expectedRevision: 1,
                    new NotebookPageReplaceRequest(
                        page.Name,
                        page.UpdatedBody,
                        [page.Tag]),
                    cancellationToken)
                .ConfigureAwait(false);
            durations.Add(Stopwatch.GetElapsedTime(started));
            if (!result.IsSuccess || result.Value!.Revision != 2)
                throw IntegrityFailure();
        }

        _randomWrite = new NotebookBenchmarkStorageMeasurement(
            Stopwatch.GetElapsedTime(phaseStarted),
            durations.Count,
            (long)durations.Count * _fixture.Settings.BodySizeBytes,
            durations);
        return _randomWrite;
    }

    /// <summary>Measures deterministic point reads through one read-only connection.</summary>
    public async Task<NotebookBenchmarkStorageMeasurement> MeasureRandomReadAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_randomWrite is null)
            throw new InvalidOperationException("The random write must run first.");
        if (_randomRead is not null)
            throw new InvalidOperationException("The random read was already measured.");
        cancellationToken.ThrowIfCancellationRequested();

        var updateOrdinals = UpdateOrdinals();
        var durations = new List<TimeSpan>(_fixture.Settings.RandomReadCount);
        var phaseStarted = Stopwatch.GetTimestamp();
        await using var connection = await SqliteConnectionFactory.OpenAsync(
                _databasePath,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT PageId, Name, CreateTime, UpdateTime, Revision, Tags, Text
            FROM Pages
            WHERE PageId = $pageId COLLATE BINARY
            LIMIT 1;
            """;
        var pageId = command.Parameters.Add("$pageId", SqliteType.Text);
        for (var ordinal = 0; ordinal < _fixture.Settings.RandomReadCount; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = _fixture.Permutation[ordinal];
            var page = _fixture.Pages[index];
            pageId.Value = page.PageId.ToString();
            var started = Stopwatch.GetTimestamp();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw IntegrityFailure();
            ValidateRow(
                reader,
                page,
                updateOrdinals.TryGetValue(index, out var updateOrdinal)
                    ? updateOrdinal
                    : null);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw IntegrityFailure();
            durations.Add(Stopwatch.GetElapsedTime(started));
        }

        _randomRead = new NotebookBenchmarkStorageMeasurement(
            Stopwatch.GetElapsedTime(phaseStarted),
            durations.Count,
            (long)durations.Count * _fixture.Settings.BodySizeBytes,
            durations);
        return _randomRead;
    }

    /// <summary>Validates every logical fixture value after all storage phases.</summary>
    public async Task ValidateAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_randomRead is null)
            throw new InvalidOperationException("Every storage phase must run before validation.");
        if (_validated)
            throw new InvalidOperationException("The benchmark was already validated.");

        var validation = await SchemaV2DatabaseValidator
            .ValidateAsync(_databasePath, cancellationToken)
            .ConfigureAwait(false);
        if (!validation.IsValid)
            throw IntegrityFailure();

        var updateOrdinals = UpdateOrdinals();
        await using var connection = await SqliteConnectionFactory.OpenAsync(
                _databasePath,
                SqliteOpenMode.ReadOnly,
                cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT PageId, Name, CreateTime, UpdateTime, Revision, Tags, Text
            FROM Pages
            ORDER BY InternalId;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken)
            .ConfigureAwait(false);
        var index = 0;
        var fingerprint = new NotebookLogicalFingerprintBuilder();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (index >= _fixture.Pages.Count)
                throw IntegrityFailure();
            ValidateRow(
                reader,
                _fixture.Pages[index],
                updateOrdinals.TryGetValue(index, out var updateOrdinal)
                    ? updateOrdinal
                    : null);
            fingerprint.Add(ReadCurrentRecord(reader));
            index++;
        }

        if (index != _fixture.Pages.Count ||
            !ChecksumEquals(fingerprint, _fixture.FinalLogicalChecksum))
        {
            throw IntegrityFailure();
        }
        _validated = true;
    }

    /// <summary>Returns the complete storage result after successful validation.</summary>
    public NotebookBenchmarkStorageResult GetResult()
    {
        ThrowIfDisposed();
        if (!_validated)
            throw new InvalidOperationException("The benchmark has not been validated.");
        return new NotebookBenchmarkStorageResult(
            _fixture.Descriptor,
            SequentialWrite,
            _sequentialRead!,
            _randomWrite!,
            _randomRead!);
    }

    /// <summary>Deletes the exact SQLite file set owned by this session.</summary>
    public ValueTask DisposeAsync()
    {
        if (_disposed)
            return ValueTask.CompletedTask;

        _disposed = true;
        List<Exception>? failures = null;
        foreach (var path in SqliteDatabaseFiles.Enumerate(_databasePath))
        {
            try
            {
                if (File.Exists(path) || new FileInfo(path).LinkTarget is not null)
                    File.Delete(path);
            }
            catch (Exception exception)
            {
                failures ??= [];
                failures.Add(exception);
            }
        }

        if (failures is not null)
            throw new AggregateException("The benchmark notebook cleanup failed.", failures);
        return ValueTask.CompletedTask;
    }

    private static async Task<NotebookBenchmarkStorageMeasurement>
        MeasureSequentialWriteAsync(
            string databasePath,
            NotebookBenchmarkFixture fixture,
            CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        await using var connection = await SqliteConnectionFactory.OpenAsync(
                databasePath,
                SqliteOpenMode.ReadWrite,
                cancellationToken)
            .ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Pages(PageId, Name, CreateTime, UpdateTime, Revision, Tags, Text)
            VALUES ($pageId, $name, $createTime, $updateTime, 1, $tags, $text);
            """;
        var pageId = command.Parameters.Add("$pageId", SqliteType.Text);
        var name = command.Parameters.Add("$name", SqliteType.Text);
        var createTime = command.Parameters.Add("$createTime", SqliteType.Text);
        var updateTime = command.Parameters.Add("$updateTime", SqliteType.Text);
        var tags = command.Parameters.Add("$tags", SqliteType.Text);
        var text = command.Parameters.Add("$text", SqliteType.Text);
        foreach (var page in fixture.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pageId.Value = page.PageId.ToString();
            name.Value = page.Name;
            createTime.Value = SchemaV2PageValueCodec.FormatTimestamp(page.CreateTimeUtc);
            updateTime.Value = SchemaV2PageValueCodec.FormatTimestamp(page.CreateTimeUtc);
            tags.Value = SchemaV2TagCodec.Encode([page.Tag]);
            text.Value = page.InitialBody;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new NotebookBenchmarkStorageMeasurement(
            Stopwatch.GetElapsedTime(started),
            fixture.Pages.Count,
            (long)fixture.Pages.Count * fixture.Settings.BodySizeBytes);
    }

    private Dictionary<int, int> UpdateOrdinals()
    {
        return Enumerable.Range(0, _fixture.Settings.RandomWriteCount)
            .ToDictionary(ordinal => _fixture.Permutation[ordinal], ordinal => ordinal);
    }

    private static void ValidateRow(
        SqliteDataReader reader,
        NotebookBenchmarkPage page,
        int? updateOrdinal)
    {
        var expectedUpdated = updateOrdinal.HasValue;
        var expectedUpdateTime = expectedUpdated
            ? NotebookBenchmarkFixture.UpdateTimeOrigin.AddSeconds(updateOrdinal!.Value)
            : page.CreateTimeUtc;
        if (!string.Equals(reader.GetString(0), page.PageId.ToString(), StringComparison.Ordinal) ||
            !string.Equals(reader.GetString(1), page.Name, StringComparison.Ordinal) ||
            !string.Equals(
                reader.GetString(2),
                SchemaV2PageValueCodec.FormatTimestamp(page.CreateTimeUtc),
                StringComparison.Ordinal) ||
            !string.Equals(
                reader.GetString(3),
                SchemaV2PageValueCodec.FormatTimestamp(expectedUpdateTime),
                StringComparison.Ordinal) ||
            reader.GetInt64(4) != (expectedUpdated ? 2 : 1) ||
            !string.Equals(
                reader.GetString(5),
                SchemaV2TagCodec.Encode([page.Tag]),
                StringComparison.Ordinal) ||
            !string.Equals(
                reader.GetString(6),
                expectedUpdated ? page.UpdatedBody : page.InitialBody,
                StringComparison.Ordinal))
        {
            throw IntegrityFailure();
        }
    }

    private static InvalidDataException IntegrityFailure() =>
        new("The deterministic benchmark fixture failed integrity validation.");

    private static CurrentNotebookPageRecord ReadCurrentRecord(
        SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetInt64(4),
            reader.GetString(5),
            reader.GetString(6));

    private static bool ChecksumEquals(
        NotebookLogicalFingerprintBuilder fingerprint,
        string expected) =>
        string.Equals(
            Convert.ToHexString(fingerprint.Build().PageDigest),
            expected,
            StringComparison.OrdinalIgnoreCase);

    private static void FlushToDisk(string databasePath)
    {
        using var stream = new FileStream(
            databasePath,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.Read);
        stream.Flush(flushToDisk: true);
    }

    private void ThrowIfDisposed() =>
        ObjectDisposedException.ThrowIf(_disposed, this);

    private sealed class MutableBenchmarkClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
}
