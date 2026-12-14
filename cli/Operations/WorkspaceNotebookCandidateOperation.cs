#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Operations;

internal readonly record struct WorkspaceNotebookEntryCandidate(
    NotebookFileName FileName);

internal interface IWorkspaceNotebookCandidateSource
{
    Task<IReadOnlyList<WorkspaceNotebookEntryCandidate>> QueryAsync(
        string workspacePath,
        string prefix,
        int limit,
        CancellationToken cancellationToken);
}

internal sealed class WorkspaceNotebookCandidateSource : IWorkspaceNotebookCandidateSource
{
    public Task<IReadOnlyList<WorkspaceNotebookEntryCandidate>> QueryAsync(
        string workspacePath,
        string prefix,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspacePath);
        ArgumentNullException.ThrowIfNull(prefix);
        cancellationToken.ThrowIfCancellationRequested();

        var candidates = new SortedDictionary<string, WorkspaceNotebookEntryCandidate>(
            StringComparer.Ordinal);
        var workspace = new DirectoryInfo(Path.GetFullPath(workspacePath));
        foreach (var entry in workspace.EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!entry.Name.StartsWith(prefix, StringComparison.Ordinal) ||
                !TryGetFileName(entry, out var fileName))
            {
                continue;
            }

            candidates.Add(
                fileName!.Value,
                new WorkspaceNotebookEntryCandidate(fileName));
            if (candidates.Count > limit)
                candidates.Remove(candidates.Last().Key);
        }

        return Task.FromResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>(
            candidates.Values.ToArray());
    }

    private static bool TryGetFileName(
        FileSystemInfo entry,
        out NotebookFileName? fileName)
    {
        fileName = null;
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
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

internal sealed class WorkspaceNotebookCandidateOperation
{
    internal const int MaximumCandidateCount = 100;

    private readonly WorkspaceTargetResolver _workspaceResolver;
    private readonly IWorkspaceNotebookCandidateSource _source;

    internal WorkspaceNotebookCandidateOperation(
        WorkspaceTargetResolver workspaceResolver,
        IWorkspaceNotebookCandidateSource source)
    {
        _workspaceResolver = workspaceResolver ??
            throw new ArgumentNullException(nameof(workspaceResolver));
        _source = source ?? throw new ArgumentNullException(nameof(source));
    }

    internal async Task<InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>> QueryAsync(
        InvocationTargetRequest targetRequest,
        string prefix,
        int limit,
        TimeSpan deadline,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targetRequest);
        if (prefix is null)
            throw new ArgumentNullException(nameof(prefix));

        var workspace = _workspaceResolver.Resolve(targetRequest);
        if (!workspace.IsSuccess)
        {
            return InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>.Failed(
                workspace.Failure!);
        }

        if (limit is <= 0 or > MaximumCandidateCount)
        {
            return ValidationFailure(
                "notebook.candidate.invalid_limit",
                $"A notebook candidate limit must be between 1 and " +
                $"{MaximumCandidateCount}.",
                workspace.Value!);
        }
        if (!BoundedQueryDeadline.IsValid(deadline))
        {
            return ValidationFailure(
                "notebook.candidate.invalid_deadline",
                "A notebook candidate deadline must be greater than zero.",
                workspace.Value!);
        }

        using var deadlineCancellation = new CancellationTokenSource();
        deadlineCancellation.CancelAfter(deadline);
        using var effectiveCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            deadlineCancellation.Token);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidates = await _source.QueryAsync(
                    workspace.Value!,
                    prefix,
                    limit,
                    effectiveCancellation.Token)
                .ConfigureAwait(false);
            return InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>.Succeeded(
                candidates);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (deadlineCancellation.IsCancellationRequested)
        {
            return InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>.Failed(
                new InvocationFailure(
                    InvocationFailureCategory.Timeout,
                    "notebook.candidate.timeout",
                    "The notebook candidate query exceeded its execution time limit.",
                    new InvocationTargetContext(workspace.Value!)));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StorageFailure(
                InvocationFailureCategory.AccessOrBusy,
                "notebook.candidate.access",
                exception,
                workspace.Value!);
        }
        catch (IOException exception)
        {
            return StorageFailure(
                InvocationFailureCategory.UnexpectedStorage,
                "notebook.candidate.read",
                exception,
                workspace.Value!);
        }
    }

    private static InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>
        ValidationFailure(
            string code,
            string detail,
            string workspacePath) =>
        InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>.Failed(
            new InvocationFailure(
                InvocationFailureCategory.Validation,
                code,
                detail,
                new InvocationTargetContext(workspacePath)));

    private static InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>
        StorageFailure(
            InvocationFailureCategory category,
            string code,
            Exception exception,
            string workspacePath) =>
        InvocationResult<IReadOnlyList<WorkspaceNotebookEntryCandidate>>.Failed(
            new InvocationFailure(
                category,
                code,
                exception.Message,
                new InvocationTargetContext(workspacePath)));
}

internal static class BoundedQueryDeadline
{
    private static readonly TimeSpan Maximum =
        TimeSpan.FromMilliseconds(uint.MaxValue - 1d);

    internal static bool IsValid(TimeSpan deadline) =>
        deadline > TimeSpan.Zero && deadline <= Maximum;
}
