using System;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;

namespace MemoriaNote.Cli.Commands
{
    internal sealed class NotebookListCommandHandler
    {
        readonly CliCommandExecutor _executor;
        readonly WorkspaceTargetResolver _workspaceResolver;
        readonly WorkspaceNotebookListUseCase _notebookList;
        readonly ICommandOutput _output;

        internal NotebookListCommandHandler(
            CliCommandExecutor executor,
            WorkspaceTargetResolver workspaceResolver,
            WorkspaceNotebookListUseCase notebookList,
            ICommandOutput output)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _workspaceResolver = workspaceResolver ??
                throw new ArgumentNullException(nameof(workspaceResolver));
            _notebookList = notebookList ??
                throw new ArgumentNullException(nameof(notebookList));
            _output = output ?? throw new ArgumentNullException(nameof(output));
        }

        internal Task<int> ExecuteAsync(
            string workspaceOption,
            bool longFormat,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(async token =>
            {
                var workspace = _workspaceResolver.Resolve(
                    HumanInvocationTargetRequestFactory.Create(workspaceOption));
                if (!workspace.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToWorkspaceTargetResult(
                        workspace.Failure!);
                }

                var workspacePath = workspace.Value!;
                var entries = await _notebookList
                    .ListAsync(workspacePath, token)
                    .ConfigureAwait(false);
                _output.WriteWorkspaceNotebookList(entries, longFormat);
                return CliCommandResult.Success();
            }, cancellationToken);
        }
    }
}
