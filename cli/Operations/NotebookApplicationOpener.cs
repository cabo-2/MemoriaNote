#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using MemoriaNote.Application;

namespace MemoriaNote.Cli.Operations
{
    internal interface INotebookApplicationOpener
    {
        Task<InvocationResult<NotebookApplicationSession>> OpenAsync(
            string databasePath,
            InvocationTargetContext target,
            CancellationToken cancellationToken);
    }

    internal sealed class NotebookApplicationOpener : INotebookApplicationOpener
    {
        public async Task<InvocationResult<NotebookApplicationSession>> OpenAsync(
            string databasePath,
            InvocationTargetContext target,
            CancellationToken cancellationToken)
        {
            if (databasePath is null)
                throw new ArgumentNullException(nameof(databasePath));
            if (target is null)
                throw new ArgumentNullException(nameof(target));

            var result = await NotebookApplication.OpenAsync(
                    new NotebookOpenRequest(databasePath),
                    cancellationToken)
                .ConfigureAwait(false);
            return result.IsSuccess
                ? InvocationResult<NotebookApplicationSession>.Succeeded(result.Value!)
                : InvocationResult<NotebookApplicationSession>.Failed(
                    MapFailure(result.Failure!, target));
        }

        private static InvocationFailure MapFailure(
            NotebookFailure failure,
            InvocationTargetContext target)
        {
            var category = failure.Category switch
            {
                NotebookFailureCategory.Validation =>
                    InvocationFailureCategory.Validation,
                NotebookFailureCategory.NotFound =>
                    InvocationFailureCategory.NotFound,
                NotebookFailureCategory.Conflict =>
                    InvocationFailureCategory.Conflict,
                NotebookFailureCategory.Format =>
                    InvocationFailureCategory.Format,
                NotebookFailureCategory.DerivedData =>
                    InvocationFailureCategory.DerivedData,
                NotebookFailureCategory.AccessOrBusy =>
                    InvocationFailureCategory.AccessOrBusy,
                NotebookFailureCategory.UnexpectedStorage =>
                    InvocationFailureCategory.UnexpectedStorage,
                NotebookFailureCategory.Timeout =>
                    InvocationFailureCategory.Timeout,
                _ => throw new ArgumentOutOfRangeException(nameof(failure))
            };
            return new InvocationFailure(
                category,
                failure.Code,
                failure.Message,
                target);
        }
    }
}
