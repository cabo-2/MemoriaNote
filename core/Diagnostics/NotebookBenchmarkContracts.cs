#nullable enable

using System;
using System.Collections.Generic;

namespace MemoriaNote.Diagnostics;

/// <summary>Describes the fixed logical workload used by a notebook benchmark.</summary>
public sealed class NotebookBenchmarkFixtureDescriptor
{
    internal NotebookBenchmarkFixtureDescriptor(
        string identity,
        int pageCount,
        int bodySizeBytes,
        int randomWriteCount,
        int randomReadCount,
        int tagCount)
    {
        Identity = identity;
        PageCount = pageCount;
        BodySizeBytes = bodySizeBytes;
        RandomWriteCount = randomWriteCount;
        RandomReadCount = randomReadCount;
        TagCount = tagCount;
    }

    /// <summary>Gets the versioned fixture identity.</summary>
    public string Identity { get; }

    /// <summary>Gets the number of pages in the fixture.</summary>
    public int PageCount { get; }

    /// <summary>Gets the exact UTF-8 body byte count for each page.</summary>
    public int BodySizeBytes { get; }

    /// <summary>Gets the number of deterministic random page updates.</summary>
    public int RandomWriteCount { get; }

    /// <summary>Gets the number of deterministic random point reads.</summary>
    public int RandomReadCount { get; }

    /// <summary>Gets the number of distinct fixture tag labels.</summary>
    public int TagCount { get; }
}

/// <summary>Reports one measured storage phase.</summary>
public sealed class NotebookBenchmarkStorageMeasurement
{
    internal NotebookBenchmarkStorageMeasurement(
        TimeSpan elapsed,
        int operationCount,
        long logicalByteCount,
        IReadOnlyList<TimeSpan>? operationDurations = null)
    {
        Elapsed = elapsed;
        OperationCount = operationCount;
        LogicalByteCount = logicalByteCount;
        OperationDurations = operationDurations is null
            ? Array.Empty<TimeSpan>()
            : Array.AsReadOnly([.. operationDurations]);
    }

    /// <summary>Gets the complete measured phase duration.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>Gets the number of completed logical operations.</summary>
    public int OperationCount { get; }

    /// <summary>Gets the number of logical body bytes consumed by the phase.</summary>
    public long LogicalByteCount { get; }

    /// <summary>Gets individual operation durations when the phase records them.</summary>
    public IReadOnlyList<TimeSpan> OperationDurations { get; }
}

/// <summary>Reports the completed storage portion of a notebook benchmark.</summary>
public sealed class NotebookBenchmarkStorageResult
{
    internal NotebookBenchmarkStorageResult(
        NotebookBenchmarkFixtureDescriptor fixture,
        NotebookBenchmarkStorageMeasurement sequentialWrite,
        NotebookBenchmarkStorageMeasurement sequentialRead,
        NotebookBenchmarkStorageMeasurement randomWrite,
        NotebookBenchmarkStorageMeasurement randomRead)
    {
        Fixture = fixture;
        SequentialWrite = sequentialWrite;
        SequentialRead = sequentialRead;
        RandomWrite = randomWrite;
        RandomRead = randomRead;
    }

    /// <summary>Gets the fixed fixture descriptor.</summary>
    public NotebookBenchmarkFixtureDescriptor Fixture { get; }

    /// <summary>Gets the sequential write measurement.</summary>
    public NotebookBenchmarkStorageMeasurement SequentialWrite { get; }

    /// <summary>Gets the sequential read measurement.</summary>
    public NotebookBenchmarkStorageMeasurement SequentialRead { get; }

    /// <summary>Gets the random write measurement.</summary>
    public NotebookBenchmarkStorageMeasurement RandomWrite { get; }

    /// <summary>Gets the random point-read measurement.</summary>
    public NotebookBenchmarkStorageMeasurement RandomRead { get; }
}
