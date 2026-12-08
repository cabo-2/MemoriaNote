#nullable enable

using System;
using System.IO;

namespace MemoriaNote.Cli.Operations
{
    internal sealed class WorkspaceTargetResolver
    {
        internal InvocationResult<string> Resolve(InvocationTargetRequest request)
        {
            if (request is null)
                throw new ArgumentNullException(nameof(request));

            string workspacePath;
            try
            {
                workspacePath = string.IsNullOrWhiteSpace(request.WorkspaceOverride)
                    ? Path.GetFullPath(request.CurrentDirectory)
                    : Path.GetFullPath(
                        request.WorkspaceOverride,
                        request.CurrentDirectory);
            }
            catch (Exception exception) when (IsInvalidPathException(exception))
            {
                return InvocationResult<string>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.Validation,
                        InvocationFailureCodes.WorkspacePathInvalid,
                        request.WorkspaceOverride ?? request.CurrentDirectory));
            }

            if (File.Exists(workspacePath))
            {
                return InvocationResult<string>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.Validation,
                        InvocationFailureCodes.WorkspacePathNotDirectory,
                        workspacePath));
            }
            if (!Directory.Exists(workspacePath))
            {
                return InvocationResult<string>.Failed(
                    new InvocationFailure(
                        InvocationFailureCategory.NotFound,
                        InvocationFailureCodes.WorkspaceDirectoryMissing,
                        workspacePath));
            }

            return InvocationResult<string>.Succeeded(workspacePath);
        }

        private static bool IsInvalidPathException(Exception exception)
        {
            return exception is ArgumentException or
                NotSupportedException or
                PathTooLongException;
        }
    }
}
