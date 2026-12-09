#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Domain;
using MemoriaNote.Persistence;

namespace MemoriaNote.Cli.Operations;

internal interface IReadOnlyNotebookApplicationOpener
{
    Task<InvocationResult<NotebookReadApplicationSession>> OpenAsync(
        string databasePath,
        InvocationTargetContext target,
        CancellationToken cancellationToken);
}

internal sealed class ReadOnlyNotebookApplicationOpener :
    IReadOnlyNotebookApplicationOpener
{
    public async Task<InvocationResult<NotebookReadApplicationSession>> OpenAsync(
        string databasePath,
        InvocationTargetContext target,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(databasePath);
        ArgumentNullException.ThrowIfNull(target);
        var result = await NotebookApplication.OpenReadOnlyAsync(
                new NotebookOpenRequest(databasePath),
                cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? InvocationResult<NotebookReadApplicationSession>.Succeeded(result.Value!)
            : InvocationResult<NotebookReadApplicationSession>.Failed(
                InvocationFailureFactory.FromNotebookFailure(
                    result.Failure!,
                    target));
    }
}

internal sealed class ResolvedReadOnlyNotebookTarget : IAsyncDisposable
{
    private readonly NotebookReadApplicationSession _application;

    internal ResolvedReadOnlyNotebookTarget(
        string workspacePath,
        NotebookFileName notebookFileName,
        string databasePath,
        NotebookReadApplicationSession application)
    {
        WorkspacePath = workspacePath ?? throw new ArgumentNullException(nameof(workspacePath));
        NotebookFileName = notebookFileName ??
            throw new ArgumentNullException(nameof(notebookFileName));
        DatabasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));
        _application = application ?? throw new ArgumentNullException(nameof(application));
    }

    internal string WorkspacePath { get; }

    internal NotebookFileName NotebookFileName { get; }

    internal string DatabasePath { get; }

    internal NotebookDescriptor Notebook => _application.Notebook;

    internal INotebookPageCandidateApplication PageCandidates =>
        _application.PageCandidates;

    internal INotebookPageTagReadApplication PageTags => _application.PageTags;

    public ValueTask DisposeAsync() => _application.DisposeAsync();
}

internal sealed class ReadOnlyNotebookTargetResolver
{
    private readonly NotebookTargetReferenceResolver _referenceResolver;
    private readonly IReadOnlyNotebookApplicationOpener _applicationOpener;

    internal ReadOnlyNotebookTargetResolver(
        WorkspaceTargetResolver workspaceResolver,
        IWorkspaceConfigurationStore workspaceConfigurationStore,
        IReadOnlyNotebookApplicationOpener applicationOpener)
    {
        _referenceResolver = new NotebookTargetReferenceResolver(
            workspaceResolver,
            workspaceConfigurationStore);
        _applicationOpener = applicationOpener ??
            throw new ArgumentNullException(nameof(applicationOpener));
    }

    internal async Task<InvocationResult<ResolvedReadOnlyNotebookTarget>> ResolveAsync(
        InvocationTargetRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var reference = _referenceResolver.Resolve(request);
        if (!reference.IsSuccess)
        {
            return InvocationResult<ResolvedReadOnlyNotebookTarget>.Failed(
                reference.Failure!);
        }

        var target = reference.Value!;
        var opened = await _applicationOpener.OpenAsync(
                target.DatabasePath,
                target.CreateContext(),
                cancellationToken)
            .ConfigureAwait(false);
        if (!opened.IsSuccess)
        {
            return InvocationResult<ResolvedReadOnlyNotebookTarget>.Failed(
                opened.Failure!);
        }

        return InvocationResult<ResolvedReadOnlyNotebookTarget>.Succeeded(
            new ResolvedReadOnlyNotebookTarget(
                target.WorkspacePath,
                target.NotebookFileName,
                target.DatabasePath,
                opened.Value!));
    }
}
