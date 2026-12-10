#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MemoriaNote.Cli.Api.V1;

/// <summary>Buffers one complete API document and spills large content to a private file.</summary>
internal sealed class ApiV1DocumentSpool : Stream
{
    private readonly ITemporaryFileStore _temporaryFileStore;
    private readonly long _memoryThreshold;
    private MemoryStream? _memory = new();
    private ITemporaryFile? _temporaryFile;
    private FileStream? _file;
    private bool _disposed;

    internal ApiV1DocumentSpool(
        ITemporaryFileStore temporaryFileStore,
        long memoryThreshold)
    {
        _temporaryFileStore = temporaryFileStore ??
            throw new ArgumentNullException(nameof(temporaryFileStore));
        if (memoryThreshold < 0)
            throw new ArgumentOutOfRangeException(nameof(memoryThreshold));

        _memoryThreshold = memoryThreshold;
    }

    internal bool IsFileBacked => _file is not null;

    public override bool CanRead => !_disposed;

    public override bool CanSeek => !_disposed;

    public override bool CanWrite => !_disposed;

    public override long Length
    {
        get
        {
            ThrowIfDisposed();
            return Active.Length;
        }
    }

    public override long Position
    {
        get
        {
            ThrowIfDisposed();
            return Active.Position;
        }
        set
        {
            ThrowIfDisposed();
            Active.Position = value;
        }
    }

    public override void Flush()
    {
        ThrowIfDisposed();
        Active.Flush();
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        return Active.FlushAsync(cancellationToken);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ThrowIfDisposed();
        return Active.Read(buffer, offset, count);
    }

    public override int Read(Span<byte> buffer)
    {
        ThrowIfDisposed();
        return Active.Read(buffer);
    }

    public override ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        return Active.ReadAsync(buffer, cancellationToken);
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        ThrowIfDisposed();
        return Active.Seek(offset, origin);
    }

    public override void SetLength(long value)
    {
        ThrowIfDisposed();
        EnsureCapacityFor(value);
        Active.SetLength(value);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ThrowIfDisposed();
        EnsureCapacityForWrite(count);
        Active.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ThrowIfDisposed();
        EnsureCapacityForWrite(buffer.Length);
        Active.Write(buffer);
    }

    public override ValueTask WriteAsync(
        ReadOnlyMemory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        EnsureCapacityForWrite(buffer.Length);
        return Active.WriteAsync(buffer, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            _file?.Dispose();
            _memory?.Dispose();
            _temporaryFile?.Dispose();
        }

        _file = null;
        _memory = null;
        _temporaryFile = null;
        _disposed = true;
        base.Dispose(disposing);
    }

    private Stream Active => (Stream?)_file ?? _memory!;

    private void EnsureCapacityForWrite(int count)
    {
        var requiredLength = Math.Max(Length, Position + count);
        EnsureCapacityFor(requiredLength);
    }

    private void EnsureCapacityFor(long requiredLength)
    {
        if (_file is not null || requiredLength <= _memoryThreshold)
            return;

        _temporaryFile = _temporaryFileStore.CreateFile("cli-api.json");
        _file = new FileStream(
            _temporaryFile.Path,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var position = _memory!.Position;
        _memory.Position = 0;
        _memory.CopyTo(_file);
        _file.Position = position;
        _memory.Dispose();
        _memory = null;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
