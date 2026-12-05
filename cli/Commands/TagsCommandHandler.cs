using System;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;

namespace MemoriaNote.Cli
{
    internal sealed class TagsCommandHandler
    {
        readonly CliCommandExecutor _executor;
        readonly INotebookTargetSessionResolver _targetResolver;
        readonly ICommandOutput _output;

        internal TagsCommandHandler(
            CliCommandExecutor executor,
            INotebookTargetSessionResolver targetResolver,
            ICommandOutput output)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
            _targetResolver = targetResolver ??
                throw new ArgumentNullException(nameof(targetResolver));
            _output = output ?? throw new ArgumentNullException(nameof(output));
        }

        internal Task<int> ListAsync(
            string workspaceOption,
            string notebookOption,
            string pattern,
            bool longFormat,
            int? limit,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(async token =>
            {
                if (pattern != null)
                {
                    var validation = NotebookPageTagValidator.ValidatePattern(pattern);
                    if (!validation.IsSuccess)
                    {
                        return NotebookApplicationFailureMapper.ToCliResult(
                            validation.Failure);
                    }
                }
                if (limit <= 0)
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "Tag limit must be greater than zero.");
                }

                await using var session = await _targetResolver.ResolveAsync(
                    workspaceOption,
                    notebookOption,
                    token);
                var result = await session.PageTags.QueryCatalogAsync(
                    new NotebookTagCatalogQueryRequest(
                        pattern,
                        longFormat
                            ? NotebookTagCatalogProjection.LabelWithUsageCount
                            : NotebookTagCatalogProjection.Label,
                        limit),
                    token);
                if (!result.IsSuccess)
                    return NotebookApplicationFailureMapper.ToCliResult(result.Failure);

                _output.WriteTagCatalog(result.Value, longFormat);
                return CliCommandResult.Success();
            }, cancellationToken);
        }

        internal Task<int> ShowAsync(
            string workspaceOption,
            string notebookOption,
            string pageName,
            string pageId,
            CancellationToken cancellationToken)
        {
            return _executor.ExecuteAsync(async token =>
            {
                if (!PageTargetCommandParser.TryCreateSelector(
                    pageName,
                    pageId,
                    out var selector,
                    out var selectorFailure))
                {
                    return selectorFailure;
                }

                await using var session = await _targetResolver.ResolveAsync(
                    workspaceOption,
                    notebookOption,
                    token);
                var result = await session.PageTags.ResolveAsync(selector, token);
                if (!result.IsSuccess)
                {
                    return PageTargetCommandParser.ToResolutionFailure(
                        result.Failure,
                        selector);
                }

                _output.WriteTagLabels(result.Value.Tags);
                return CliCommandResult.Success();
            }, cancellationToken);
        }
    }
}
