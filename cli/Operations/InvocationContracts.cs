#nullable enable

using System;
using MemoriaNote.Application;
using MemoriaNote.Domain;

namespace MemoriaNote.Cli.Operations
{
    internal enum InvocationFailureCategory
    {
        Validation,
        NotFound,
        Conflict,
        Format,
        DerivedData,
        AccessOrBusy,
        UnexpectedStorage,
        Timeout
    }

    internal enum InvocationNotebookSource
    {
        Explicit,
        SavedSelection
    }

    internal sealed class InvocationTargetContext
    {
        internal InvocationTargetContext(
            string workspacePath,
            NotebookFileName? notebook = null,
            InvocationNotebookSource? notebookSource = null)
        {
            WorkspacePath = workspacePath ??
                throw new ArgumentNullException(nameof(workspacePath));
            Notebook = notebook;
            NotebookSource = notebookSource;
        }

        internal string WorkspacePath { get; }

        internal NotebookFileName? Notebook { get; }

        internal InvocationNotebookSource? NotebookSource { get; }
    }

    internal sealed class InvocationFailure
    {
        internal InvocationFailure(
            InvocationFailureCategory category,
            string code,
            string? detail = null,
            InvocationTargetContext? target = null)
        {
            if (string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("A failure code is required.", nameof(code));

            Category = category;
            Code = code;
            Detail = detail;
            Target = target;
        }

        internal InvocationFailureCategory Category { get; }

        internal string Code { get; }

        internal string? Detail { get; }

        internal InvocationTargetContext? Target { get; }
    }

    internal sealed class InvocationResult<T>
    {
        private InvocationResult(T? value, InvocationFailure? failure)
        {
            Value = value;
            Failure = failure;
        }

        internal bool IsSuccess => Failure is null;

        internal T? Value { get; }

        internal InvocationFailure? Failure { get; }

        internal static InvocationResult<T> Succeeded(T value)
        {
            if (value is null)
                throw new ArgumentNullException(nameof(value));

            return new InvocationResult<T>(value, null);
        }

        internal static InvocationResult<T> Failed(InvocationFailure failure)
        {
            return new InvocationResult<T>(
                default,
                failure ?? throw new ArgumentNullException(nameof(failure)));
        }
    }

    internal static class InvocationFailureCodes
    {
        internal const string WorkspacePathInvalid = "workspace.path_invalid";
        internal const string WorkspacePathNotDirectory = "workspace.path_not_directory";
        internal const string WorkspaceDirectoryMissing = "workspace.directory_missing";
        internal const string WorkspaceConfigurationInvalid =
            "workspace.configuration_invalid";
        internal const string WorkspaceConfigurationUnsupported =
            "workspace.configuration_unsupported";
        internal const string WorkspaceConfigurationAccess =
            "workspace.configuration_access";
        internal const string WorkspaceConfigurationRead =
            "workspace.configuration_read";
        internal const string NotebookNameInvalid = "notebook.name_invalid";
        internal const string NotebookSelectionMissing = "notebook.selection_missing";
    }

    internal static class InvocationFailureFactory
    {
        internal static InvocationFailure FromNotebookFailure(
            NotebookFailure failure,
            InvocationTargetContext? target = null)
        {
            if (failure is null)
                throw new ArgumentNullException(nameof(failure));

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
