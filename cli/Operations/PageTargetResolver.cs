#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Operations
{
    internal static class PageTargetResolver
    {
        internal static async Task<InvocationResult<NotebookPage>> ResolveAsync(
            INotebookPageApplication pages,
            PageSelector selector,
            NotebookPageTagFilter? tagFilter,
            CancellationToken cancellationToken)
        {
            if (pages is null)
                throw new ArgumentNullException(nameof(pages));
            if (selector is null)
                throw new ArgumentNullException(nameof(selector));

            var result = await pages.ResolveAsync(
                    selector,
                    tagFilter,
                    cancellationToken)
                .ConfigureAwait(false);
            return result.IsSuccess
                ? InvocationResult<NotebookPage>.Succeeded(result.Value!)
                : InvocationResult<NotebookPage>.Failed(
                    InvocationFailureFactory.FromNotebookFailure(result.Failure!));
        }

        internal static Task<InvocationResult<NotebookPage>> ResolveAsync(
            INotebookPageApplication pages,
            PageSelector selector,
            CancellationToken cancellationToken)
        {
            return ResolveAsync(pages, selector, null, cancellationToken);
        }

        internal static async Task<InvocationResult<NotebookPageTagSnapshot>>
            ResolveTagsAsync(
                INotebookPageTagApplication pageTags,
                PageSelector selector,
                CancellationToken cancellationToken)
        {
            if (pageTags is null)
                throw new ArgumentNullException(nameof(pageTags));
            if (selector is null)
                throw new ArgumentNullException(nameof(selector));

            var result = await pageTags.ResolveAsync(selector, cancellationToken)
                .ConfigureAwait(false);
            return result.IsSuccess
                ? InvocationResult<NotebookPageTagSnapshot>.Succeeded(result.Value!)
                : InvocationResult<NotebookPageTagSnapshot>.Failed(
                    InvocationFailureFactory.FromNotebookFailure(result.Failure!));
        }
    }
}
