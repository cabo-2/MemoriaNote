using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies parser and semantic validation cooperate safely.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class CliValidationIntegrationTests
{
    /// <summary>
    /// Verifies incomplete option values retain the parser diagnostic contract.
    /// </summary>
    [Test]
    public async Task IncompleteOptionValues_ReturnValidationErrors()
    {
        var cases = new (string[] Arguments, string Option)[]
        {
            (["ls", "--tag"], "--tag"),
            (["ls", "--limit"], "--limit"),
            (["ls", "--limit", "invalid"], "--limit"),
            (["ls", "--sort"], "--sort"),
            (["cat", "--id"], "--id"),
            (["find", "word", "--tag"], "--tag"),
            (["tags", "add", "page", "--tag"], "--tag")
        };
        using var harness = new CliInProcessHarness();

        foreach (var testCase in cases)
        {
            var result = await harness.RunAsync(testCase.Arguments);
            var label = string.Join(' ', testCase.Arguments);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(
                    result.ExitCode,
                    Is.EqualTo((int)CliExitCode.Validation),
                    label);
                Assert.That(result.StandardOutput, Is.Empty, label);
                Assert.That(result.StandardError, Does.StartWith("Error:"), label);
                Assert.That(
                    result.StandardError,
                    Does.Contain(testCase.Option),
                    label);
            }
        }
    }
}
