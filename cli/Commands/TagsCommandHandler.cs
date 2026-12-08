using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;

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
                var result = await PageTargetResolver.ResolveTagsAsync(
                    session.PageTags,
                    selector,
                    token);
                if (!result.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToPageTargetResult(
                        result.Failure,
                        selector);
                }

                _output.WriteTagLabels(result.Value.Tags);
                return CliCommandResult.Success();
            }, cancellationToken);
        }

        internal Task<int> MutateAsync(
            string workspaceOption,
            string notebookOption,
            string pageName,
            string pageId,
            NotebookPageTagMutationKind kind,
            IEnumerable<string> labels,
            CancellationToken cancellationToken)
        {
            return MutateAsync(
                workspaceOption,
                notebookOption,
                pageName,
                pageId,
                kind,
                labels,
                requireLabels: true,
                cancellationToken);
        }

        internal Task<int> ClearAsync(
            string workspaceOption,
            string notebookOption,
            string pageName,
            string pageId,
            CancellationToken cancellationToken)
        {
            return MutateAsync(
                workspaceOption,
                notebookOption,
                pageName,
                pageId,
                NotebookPageTagMutationKind.Replace,
                Array.Empty<string>(),
                requireLabels: false,
                cancellationToken);
        }

        private Task<int> MutateAsync(
            string workspaceOption,
            string notebookOption,
            string pageName,
            string pageId,
            NotebookPageTagMutationKind kind,
            IEnumerable<string> labels,
            bool requireLabels,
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
                if (!PageTagCommandParser.TryValidateLabels(
                    labels,
                    out var canonicalLabels,
                    out var labelFailure))
                {
                    return labelFailure;
                }
                if (requireLabels && canonicalLabels.Count == 0)
                {
                    return CliCommandResult.Failure(
                        CliErrorKind.Validation,
                        "Specify at least one --tag <label> option.");
                }

                await using var session = await _targetResolver.ResolveAsync(
                    workspaceOption,
                    notebookOption,
                    token);
                var resolution = await PageTargetResolver.ResolveTagsAsync(
                    session.PageTags,
                    selector,
                    token);
                if (!resolution.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToPageTargetResult(
                        resolution.Failure,
                        selector);
                }

                var snapshot = resolution.Value;
                var mutation = await session.PageTags.MutateAsync(
                    snapshot.PageId,
                    snapshot.Revision,
                    new NotebookPageTagMutationRequest(kind, canonicalLabels),
                    token);
                if (!mutation.IsSuccess)
                {
                    return NotebookApplicationFailureMapper.ToCliResult(
                        mutation.Failure);
                }

                var result = mutation.Value;
                _output.WriteLine(
                    $"Page {CliMessage.Quote(result.Snapshot.Name)} " +
                    $"({result.Snapshot.PageId.Value:D}) tags: " +
                    $"{(result.Changed ? "changed" : "unchanged")}; " +
                    $"count={result.Snapshot.Tags.Count.ToString(CultureInfo.InvariantCulture)}.");
                return CliCommandResult.Success();
            }, cancellationToken);
        }
    }
}
