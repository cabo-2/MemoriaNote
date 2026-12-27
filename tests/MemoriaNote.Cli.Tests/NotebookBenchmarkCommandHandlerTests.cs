using MemoriaNote.Cli.Operations;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the notebook benchmark command boundary without running its workload.</summary>
[TestFixture]
public sealed class NotebookBenchmarkCommandHandlerTests
{
    /// <summary>Verifies the default recommendation does not emit an override.</summary>
    [TestCase("zsh", 200, "  mn completion zsh")]
    [TestCase("zsh", 300, "  mn completion zsh --query-deadline-ms 300")]
    [TestCase("powershell", 200, "  mn completion powershell")]
    [TestCase(
        "powershell",
        300,
        "  mn completion powershell --query-deadline-ms 300")]
    public void CompletionGenerationCommand_UsesOverrideOnlyForNonDefault(
        string shell,
        int recommendationMilliseconds,
        string expected)
    {
        Assert.That(
            ProductionNotebookBenchmarkRunner.CompletionGenerationCommand(
                shell,
                recommendationMilliseconds),
            Is.EqualTo(expected));
    }

    /// <summary>Verifies the effective workspace is passed to the diagnostic runner.</summary>
    [Test]
    public async Task ExecuteAsync_ExistingWorkspace_InvokesRunnerOnce()
    {
        var workspace = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.BenchmarkCommandTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workspace);
        using var standardOutput = new StringWriter();
        using var standardError = new StringWriter();
        var output = new ConsoleCommandOutput(standardOutput, standardError);
        var runner = new RecordingRunner();
        var handler = new NotebookBenchmarkCommandHandler(
            new CliCommandExecutor(
                output,
                new CliErrorMapper(),
                NullLogger<CliCommandExecutor>.Instance),
            new WorkspaceTargetResolver(),
            runner);
        try
        {
            var exitCode = await handler.ExecuteAsync(
                workspace,
                CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.Zero);
                Assert.That(runner.CallCount, Is.EqualTo(1));
                Assert.That(runner.WorkspacePath, Is.EqualTo(Path.GetFullPath(workspace)));
                Assert.That(standardOutput.ToString(), Is.Empty);
                Assert.That(standardError.ToString(), Is.Empty);
            }
        }
        finally
        {
            Directory.Delete(workspace, recursive: true);
        }
    }

    private sealed class RecordingRunner : INotebookBenchmarkRunner
    {
        internal int CallCount { get; private set; }

        internal string? WorkspacePath { get; private set; }

        public Task<CliCommandResult> RunAsync(
            string workspacePath,
            CancellationToken cancellationToken)
        {
            CallCount++;
            WorkspacePath = workspacePath;
            return Task.FromResult(CliCommandResult.Success());
        }
    }
}
