#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;
using MemoriaNote.Persistence.SchemaV2;

namespace MemoriaNote.Application;

/// <summary>Describes one bounded workspace notebook candidate query.</summary>
public sealed class WorkspaceNotebookCandidateQueryRequest
{
    /// <summary>The largest accepted candidate result limit.</summary>
    public const int MaximumLimit = 100;

    /// <summary>Initializes a workspace notebook candidate query.</summary>
    /// <param name="prefix">The ordinal notebook leaf-name prefix, which may be empty.</param>
    /// <param name="limit">The positive maximum number of candidates to return.</param>
    public WorkspaceNotebookCandidateQueryRequest(
        string prefix,
        int limit = MaximumLimit)
    {
        Prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        if (limit is <= 0 or > MaximumLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                $"A workspace notebook candidate limit must be between 1 and {MaximumLimit}.");
        }

        Limit = limit;
    }

    /// <summary>Gets the ordinal notebook leaf-name prefix.</summary>
    public string Prefix { get; }

    /// <summary>Gets the maximum number of candidates to return.</summary>
    public int Limit { get; }
}

/// <summary>Represents one validated live notebook candidate in a workspace.</summary>
public sealed class WorkspaceNotebookCandidate
{
    internal WorkspaceNotebookCandidate(
        NotebookFileName fileName,
        WorkspaceNotebookStatusKind status)
    {
        FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
        if (status is not WorkspaceNotebookStatusKind.Ready and
            not WorkspaceNotebookStatusKind.ReadOnly)
        {
            throw new ArgumentOutOfRangeException(nameof(status));
        }

        Status = status;
    }

    /// <summary>Gets the normalized workspace-root notebook leaf file name.</summary>
    public NotebookFileName FileName { get; }

    /// <summary>Gets whether the live notebook permits changes.</summary>
    public WorkspaceNotebookStatusKind Status { get; }
}

/// <summary>Queries validated live notebook candidates without changing workspace state.</summary>
public static class WorkspaceNotebookApplication
{
    /// <summary>Returns bounded live notebook candidates in ordinal leaf-name order.</summary>
    /// <param name="workspacePath">The resolved workspace directory.</param>
    /// <param name="request">The prefix and hard result limit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task<IReadOnlyList<WorkspaceNotebookCandidate>> QueryCandidatesAsync(
        string workspacePath,
        WorkspaceNotebookCandidateQueryRequest request,
        CancellationToken cancellationToken = default) =>
        new WorkspaceNotebookCandidateUseCase(new SchemaV2NotebookFormatValidator())
            .QueryAsync(workspacePath, request, cancellationToken);
}

internal sealed class WorkspaceNotebookCandidateUseCase
{
    private readonly INotebookFormatValidator _notebookFormatValidator;

    internal WorkspaceNotebookCandidateUseCase(
        INotebookFormatValidator notebookFormatValidator)
    {
        _notebookFormatValidator = notebookFormatValidator ??
            throw new ArgumentNullException(nameof(notebookFormatValidator));
    }

    internal async Task<IReadOnlyList<WorkspaceNotebookCandidate>> QueryAsync(
        string workspacePath,
        WorkspaceNotebookCandidateQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspacePath);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedWorkspacePath = Path.GetFullPath(workspacePath);
        var candidates = new SortedDictionary<string, WorkspaceNotebookCandidate>(
            StringComparer.Ordinal);
        var workspace = new DirectoryInfo(normalizedWorkspacePath);
        foreach (var entry in workspace.EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!entry.Name.StartsWith(request.Prefix, StringComparison.Ordinal) ||
                !TryGetCandidate(entry, out var fileName, out var path))
            {
                continue;
            }

            var candidate = await ValidateAsync(fileName!, path!, cancellationToken)
                .ConfigureAwait(false);
            if (candidate is null)
                continue;

            candidates.Add(fileName!.Value, candidate);
            if (candidates.Count > request.Limit)
                candidates.Remove(candidates.Last().Key);
        }

        return candidates.Values.ToArray();
    }

    private static bool TryGetCandidate(
        FileSystemInfo entry,
        out NotebookFileName? fileName,
        out string? path)
    {
        fileName = null;
        path = null;
        if (!entry.Name.EndsWith(NotebookFileName.Extension, StringComparison.Ordinal))
            return false;

        var isSymbolicLink = entry.LinkTarget is not null;
        if ((entry.Attributes & FileAttributes.Directory) != 0 ||
            (isSymbolicLink && Directory.Exists(entry.FullName)))
        {
            return false;
        }

        try
        {
            fileName = NotebookFileName.FromStoredValue(entry.Name);
            path = entry.FullName;
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private async Task<WorkspaceNotebookCandidate?> ValidateAsync(
        NotebookFileName fileName,
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            var validation = await _notebookFormatValidator
                .ValidateCurrentAsync(path, cancellationToken)
                .ConfigureAwait(false);
            return new WorkspaceNotebookCandidate(
                fileName,
                validation.IsReadOnly
                    ? WorkspaceNotebookStatusKind.ReadOnly
                    : WorkspaceNotebookStatusKind.Ready);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is
            UnsupportedNotebookFormatVersionException or
            InvalidDataException or
            UnauthorizedAccessException or
            IOException)
        {
            return null;
        }
    }
}
