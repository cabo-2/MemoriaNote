using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the XCLI-1420 tag catalog and page-tag read commands.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class TagsReadIntegrationTests
{
    /// <summary>Verifies catalog ordering, filtering, usage counts, and limits.</summary>
    [Test]
    public async Task TagsList_ReportsDistinctCurrentlyUsedLabels()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Alpha",
            tags: ["project-a", "active", "slash\\tag"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Beta",
            tags: ["active", "review"]);
        await SchemaV2TestNotebook.CreatePageAsync(path, "Untagged", tags: []);

        var shortResult = await harness.RunAsync("tags", "list");
        var longResult = await harness.RunAsync("tags", "list", "--long");
        var filtered = await harness.RunAsync(
            "tags", "list", "--limit", "1", "project*");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shortResult.ExitCode, Is.Zero, shortResult.StandardError);
            Assert.That(
                Lines(shortResult.StandardOutput),
                Is.EqualTo(new[] { "active", "project-a", "review", "slash\\\\tag" }));
            Assert.That(
                Lines(longResult.StandardOutput),
                Is.EqualTo(new[]
                {
                    "PAGES TAG",
                    "2     active",
                    "1     project-a",
                    "1     review",
                    "1     slash\\\\tag"
                }));
            Assert.That(Lines(filtered.StandardOutput), Is.EqualTo(new[] { "project-a" }));
            Assert.That(shortResult.StandardError, Is.Empty);
            Assert.That(longResult.StandardError, Is.Empty);
            Assert.That(filtered.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies name and Page ID targets return canonical tag labels only.</summary>
    [Test]
    public async Task TagsShow_ResolvesNameAndIdWithoutPageBodyOutput()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var tagged = await SchemaV2TestNotebook.CreatePageAsync(
            path,
            "Tagged",
            "body must not be written",
            ["日本語", "active", "project"]);
        await SchemaV2TestNotebook.CreatePageAsync(path, "Empty", tags: []);
        var prefix = tagged.PageId.ToString().Replace("-", string.Empty)[..8];

        var byName = await harness.RunAsync("tags", "show", "Tagged");
        var byId = await harness.RunAsync("tags", "show", "--id", prefix);
        var empty = await harness.RunAsync("tags", "show", "Empty");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(byName.ExitCode, Is.Zero, byName.StandardError);
            Assert.That(
                Lines(byName.StandardOutput),
                Is.EqualTo(new[] { "active", "project", "日本語" }));
            Assert.That(Lines(byId.StandardOutput), Is.EqualTo(Lines(byName.StandardOutput)));
            Assert.That(empty.ExitCode, Is.Zero, empty.StandardError);
            Assert.That(empty.StandardOutput, Is.Empty);
            Assert.That(byName.StandardOutput, Does.Not.Contain("body must not be written"));
            Assert.That(byName.StandardError, Is.Empty);
            Assert.That(byId.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies help and invalid catalog input do not resolve a workspace.</summary>
    [Test]
    public async Task TagsRead_PreflightAndGroupHelp_HaveNoWorkspaceSideEffects()
    {
        using var harness = new CliInProcessHarness();

        var help = await harness.RunAsync("tags");
        var invalidPattern = await harness.RunAsync("tags", "list", "[z-a]");
        var invalidLimit = await harness.RunAsync("tags", "list", "--limit", "0");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(help.ExitCode, Is.Zero);
            Assert.That(help.StandardOutput, Does.Contain("Usage: mn tags [command] [options]"));
            Assert.That(help.StandardOutput, Does.Contain("list"));
            Assert.That(help.StandardOutput, Does.Contain("show"));
            Assert.That(help.StandardError, Is.Empty);
            Assert.That(invalidPattern.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalidPattern.StandardError, Does.Contain("not valid"));
            Assert.That(invalidLimit.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(invalidLimit.StandardError, Does.Contain("greater than zero"));
            Assert.That(File.Exists(harness.ConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies missing and ambiguous targets use existing page error contracts.</summary>
    [Test]
    public async Task TagsShow_TargetFailures_AreClassifiedWithoutOutput()
    {
        using var harness = await CreateHarnessAsync();
        var path = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.InsertPageAsync(
            path,
            Guid.Parse("11111111-0000-0000-0000-000000000001"),
            "First",
            "body");
        await SchemaV2TestNotebook.InsertPageAsync(
            path,
            Guid.Parse("11112222-0000-0000-0000-000000000002"),
            "Second",
            "body");

        var missing = await harness.RunAsync("tags", "show", "Missing");
        var ambiguous = await harness.RunAsync("tags", "show", "--id", "1111");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missing.ExitCode, Is.EqualTo((int)CliExitCode.NotFound));
            Assert.That(missing.StandardOutput, Is.Empty);
            Assert.That(missing.StandardError, Does.Contain("No page matched"));
            Assert.That(ambiguous.ExitCode, Is.EqualTo((int)CliExitCode.Conflict));
            Assert.That(ambiguous.StandardOutput, Is.Empty);
            Assert.That(ambiguous.StandardError, Does.Contain("more than one page"));
        }
    }

    private static async Task<CliInProcessHarness> CreateHarnessAsync()
    {
        var harness = new CliInProcessHarness();
        var create = await harness.RunAsync("create", "work.mnote");
        var use = await harness.RunAsync("use", "work");
        if (create.ExitCode != 0 || use.ExitCode != 0)
        {
            harness.Dispose();
            throw new InvalidOperationException(create.StandardError + use.StandardError);
        }
        return harness;
    }

    private static string[] Lines(string output) => output.Split(
        new[] { '\r', '\n' },
        StringSplitOptions.RemoveEmptyEntries);
}
