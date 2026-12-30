using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.Completion;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Checks release metadata against the implemented CLI contracts.</summary>
[TestFixture]
public sealed class ReleaseCompatibilityTests
{
    /// <summary>Checks the API and candidate provider versions.</summary>
    [Test]
    public void Descriptor_MatchesCliProtocolVersions()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MemoriaNote.sln")))
            root = root.Parent;
        Assert.That(root, Is.Not.Null);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root!.FullName, ".github", "scripts", "release-compatibility.json")));
        var api = document.RootElement.GetProperty("cliApi");
        var completion = document.RootElement.GetProperty("completion");
        var commandTree = CliCommandTreeFactory.Create(() => throw new InvalidOperationException(
            "Release compatibility inspection must not create command handlers."));
        var adapters = commandTree.RootCommand.Subcommands.Single(command => command.Name == "completion")
            .Subcommands.Where(command => !command.Hidden).Select(command => command.Name);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(api.GetProperty("supportedVersions").EnumerateArray().Select(x => x.GetInt32()),
                Is.EqualTo(new[] { ApiV1Protocol.Version }));
            Assert.That(completion.GetProperty("providerProtocolRevision").GetInt32(),
                Is.EqualTo(CompletionCandidateProtocol.Version));
            Assert.That(completion.GetProperty("adapters").EnumerateArray().Select(x => x.GetString()),
                Is.EquivalentTo(adapters));
        }
    }
}
