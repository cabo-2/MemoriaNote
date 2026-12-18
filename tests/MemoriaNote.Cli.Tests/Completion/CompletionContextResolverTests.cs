using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.Completion;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Completion;

/// <summary>Verifies tolerant completion context resolution from semantic tokens.</summary>
[TestFixture]
public sealed class CompletionContextResolverTests
{
    /// <summary>Verifies a partial use argument resolves from production metadata.</summary>
    [Test]
    public void Resolve_UseArgument_ReturnsNotebookContext()
    {
        var context = Resolve(2, "mn", "use", "wo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(context.Command.Name, Is.EqualTo("use"));
            Assert.That(context.CurrentHint?.Kind, Is.EqualTo(CliCompletionKind.Notebook));
            Assert.That(context.CurrentHint?.ContextRole,
                Is.EqualTo(CliCompletionContextRole.Notebook));
            Assert.That(context.Prefix, Is.EqualTo("wo"));
            Assert.That(context.NotebookOverride, Is.Null);
        }
    }

    /// <summary>Verifies root and command workspace options resolve by token position.</summary>
    [Test]
    public void Resolve_WorkspaceOverrides_UsesNearestExplicitValue()
    {
        var root = Resolve(
            4,
            "mn",
            "--workspace",
            "/root-workspace",
            "use",
            string.Empty);
        var leaf = Resolve(
            5,
            "mn",
            "--workspace",
            "/root-workspace",
            "use",
            "--workspace=/leaf-workspace",
            string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.IsValid, Is.True);
            Assert.That(root.WorkspaceOverride, Is.EqualTo("/root-workspace"));
            Assert.That(leaf.IsValid, Is.True);
            Assert.That(leaf.WorkspaceOverride, Is.EqualTo("/leaf-workspace"));
        }
    }

    /// <summary>Verifies an attached option value remains the current prefix.</summary>
    [Test]
    public void Resolve_AttachedOptionValue_ReturnsOptionContext()
    {
        var context = Resolve(2, "mn", "cat", "--notebook=wo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(context.CurrentHint?.Kind, Is.EqualTo(CliCompletionKind.Notebook));
            Assert.That(context.Prefix, Is.EqualTo("wo"));
            Assert.That(context.NotebookOverride, Is.Null);
        }
    }

    /// <summary>Verifies confirmed filters and targets are collected without current input.</summary>
    [Test]
    public void Resolve_CatIdContext_CollectsConfirmedValues()
    {
        var context = Resolve(
            7,
            "mn",
            "cat",
            "--tag",
            "active",
            "--notebook",
            "work",
            "--id",
            "ab");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(context.CurrentHint?.Kind, Is.EqualTo(CliCompletionKind.PageId));
            Assert.That(context.Prefix, Is.EqualTo("ab"));
            Assert.That(context.NotebookOverride, Is.EqualTo("work"));
            Assert.That(context.TagPatterns, Is.EqualTo(new[] { "active" }));
            Assert.That(context.PageId, Is.Null);
        }
    }

    /// <summary>Verifies the option separator preserves option-looking argument data.</summary>
    [Test]
    public void Resolve_OptionSeparator_TreatsCurrentTokenAsArgument()
    {
        var context = Resolve(3, "mn", "use", "--", "--draft");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(context.CurrentHint?.Kind, Is.EqualTo(CliCompletionKind.Notebook));
            Assert.That(context.Prefix, Is.EqualTo("--draft"));
        }
    }

    /// <summary>Verifies unknown and contradictory input produces no dynamic context.</summary>
    [TestCase(new[] { "mn", "use", "--unknown", "" }, 3)]
    [TestCase(new[] { "mn", "use", "--root", "" }, 3)]
    [TestCase(new[] { "mn", "ls", "--untagged", "--tag", "" }, 4)]
    [TestCase(
        new[] { "mn", "use", "--workspace", "one", "--workspace", "two", "" },
        6)]
    public void Resolve_InvalidInput_ReturnsInvalidContext(
        string[] tokens,
        int currentIndex)
    {
        var context = Resolve(currentIndex, tokens);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.False);
            Assert.That(context.CurrentHint, Is.Null);
        }
    }

    /// <summary>Verifies malformed internal cursor input is rejected.</summary>
    [TestCase(0)]
    [TestCase(3)]
    public void Resolve_InvalidCurrentIndex_Throws(int currentIndex)
    {
        var resolver = CreateResolver();

        Assert.That(
            () => resolver.Resolve(new[] { "mn", "use", string.Empty }, currentIndex),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    private static CompletionContext Resolve(int currentIndex, params string[] tokens) =>
        CreateResolver().Resolve(tokens, currentIndex);

    private static CompletionContextResolver CreateResolver()
    {
        var tree = CliCommandTreeFactory.Create(
            () => throw new InvalidOperationException(
                "Context resolution must not create command handlers."));
        return new CompletionContextResolver(tree.RootCommand, tree.Metadata);
    }
}
