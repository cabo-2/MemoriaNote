using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Cli.Operations;

namespace MemoriaNote.Cli.Commands
{
    internal sealed class TagsCommandHandler
    {
        readonly CliCommandExecutor _executor;
        readonly NotebookTargetResolver _targetResolver;
        readonly ICommandOutput _output;

        internal TagsCommandHandler(
            CliCommandExecutor executor,
            NotebookTargetResolver targetResolver,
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

                var resolved = await ResolveTargetAsync(
                    workspaceOption,
                    notebookOption,
                    token);
                if (!resolved.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToNotebookTargetResult(
                        resolved.Failure);
                }

                await using var target = resolved.Value;
                var result = await target.PageTags.QueryCatalogAsync(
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

                var resolved = await ResolveTargetAsync(
                    workspaceOption,
                    notebookOption,
                    token);
                if (!resolved.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToNotebookTargetResult(
                        resolved.Failure);
                }

                await using var target = resolved.Value;
                var result = await PageTargetResolver.ResolveTagsAsync(
                    target.PageTags,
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

                var resolved = await ResolveTargetAsync(
                    workspaceOption,
                    notebookOption,
                    token);
                if (!resolved.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToNotebookTargetResult(
                        resolved.Failure);
                }

                await using var target = resolved.Value;
                var resolution = await PageTargetResolver.ResolveTagsAsync(
                    target.PageTags,
                    selector,
                    token);
                if (!resolution.IsSuccess)
                {
                    return HumanOperationFailureMapper.ToPageTargetResult(
                        resolution.Failure,
                        selector);
                }

                var snapshot = resolution.Value;
                var mutation = await target.PageTags.MutateAsync(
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

        private Task<InvocationResult<ResolvedNotebookTarget>> ResolveTargetAsync(
            string workspaceOption,
            string notebookOption,
            CancellationToken cancellationToken) =>
            _targetResolver.ResolveAsync(
                HumanInvocationTargetRequestFactory.Create(
                    workspaceOption,
                    notebookOption),
                cancellationToken);
    }
}
