#nullable enable

using System.IO;
using MemoriaNote.Cli.Operations;

namespace MemoriaNote.Cli.Commands;

internal static class HumanInvocationTargetRequestFactory
{
    internal static InvocationTargetRequest Create(
        string? workspaceOption,
        string? notebookOption = null) =>
        new(
            Directory.GetCurrentDirectory(),
            workspaceOption,
            notebookOption);
}
