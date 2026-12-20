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
            Assert.That(
                context.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.Notebook));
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

    /// <summary>Verifies find name patterns use the list-style dynamic context.</summary>
    [Test]
    public void Resolve_FindName_ReturnsPagePatternContext()
    {
        var context = Resolve(
            6,
            "mn",
            "find",
            "keyword",
            "--tag",
            "active",
            "--name",
            "pro");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(
                context.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.PageNamePattern));
            Assert.That(context.Prefix, Is.EqualTo("pro"));
            Assert.That(context.TagPatterns, Is.EqualTo(new[] { "active" }));
            Assert.That(context.PageNamePattern, Is.Null);
        }
    }

    /// <summary>Verifies rename target and replacement positions stay distinct.</summary>
    [Test]
    public void Resolve_RenamePositions_DistinguishesTargetAndReplacement()
    {
        var nameTarget = Resolve(2, "mn", "rename", "ol");
        var nameReplacement = Resolve(3, "mn", "rename", "old", "ne");
        var idTarget = Resolve(3, "mn", "rename", "--id", "ab");
        var idReplacement = Resolve(
            4,
            "mn",
            "rename",
            "--id",
            "abcdef12",
            "ne");
        var idAfterReplacement = Resolve(
            4,
            "mn",
            "rename",
            "ne",
            "--id",
            "ab");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(nameTarget.IsValid, Is.True);
            Assert.That(
                nameTarget.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.PageName));
            Assert.That(nameReplacement.IsValid, Is.True);
            Assert.That(nameReplacement.CurrentHint?.Kind, Is.EqualTo(CliCompletionKind.None));
            Assert.That(nameReplacement.PageName, Is.EqualTo("old"));
            Assert.That(idTarget.IsValid, Is.True);
            Assert.That(
                idTarget.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.PageId));
            Assert.That(idReplacement.IsValid, Is.True);
            Assert.That(idReplacement.CurrentHint, Is.Null);
            Assert.That(idReplacement.PageName, Is.Null);
            Assert.That(idAfterReplacement.IsValid, Is.True);
            Assert.That(
                idAfterReplacement.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.PageId));
            Assert.That(idAfterReplacement.PageName, Is.Null);
        }
    }

    /// <summary>Verifies get separates the exact target from its new output path.</summary>
    [Test]
    public void Resolve_GetPositions_CollectsTargetAndFilters()
    {
        var target = Resolve(
            4,
            "mn",
            "get",
            "--tag",
            "active",
            "pro");
        var output = Resolve(
            5,
            "mn",
            "get",
            "--tag",
            "active",
            "project",
            string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.IsValid, Is.True);
            Assert.That(target.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.PageName));
            Assert.That(target.TagPatterns, Is.EqualTo(new[] { "active" }));
            Assert.That(output.IsValid, Is.True);
            Assert.That(output.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.NewFilePathFromPageName));
            Assert.That(output.PageName, Is.EqualTo("project"));
        }
    }

    /// <summary>Verifies nested tag mutations collect target and prior literal labels.</summary>
    [Test]
    public void Resolve_TagMutation_CollectsTargetAndLabels()
    {
        var context = Resolve(
            7,
            "mn",
            "tags",
            "add",
            "page",
            "--tag",
            "used",
            "--tag",
            "pro");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(context.Command.Name, Is.EqualTo("add"));
            Assert.That(context.CurrentHint?.Kind,
                Is.EqualTo(CliCompletionKind.TagLabel));
            Assert.That(context.PageName, Is.EqualTo("page"));
            Assert.That(context.TagLabels, Is.EqualTo(new[] { "used" }));
            Assert.That(context.Prefix, Is.EqualTo("pro"));
        }
    }

    /// <summary>Verifies nested administrative notebook options use shared metadata.</summary>
    [Test]
    public void Resolve_AdministrativeNotebook_ReturnsNotebookContext()
    {
        var context = Resolve(
            4,
            "mn",
            "notebooks",
            "backup",
            "--notebook",
            "wo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.IsValid, Is.True);
            Assert.That(context.Command.Name, Is.EqualTo("backup"));
            Assert.That(context.CurrentHint?.Kind, Is.EqualTo(CliCompletionKind.Notebook));
            Assert.That(context.CurrentHint?.ContextRole,
                Is.EqualTo(CliCompletionContextRole.Notebook));
            Assert.That(context.Prefix, Is.EqualTo("wo"));
        }
    }

    /// <summary>Verifies impossible rename selector positions return no context.</summary>
    [TestCase(new[] { "mn", "rename", "old", "new", "--id", "ab" }, 5)]
    [TestCase(new[] { "mn", "rename", "--id", "abcdef12", "new", "extra" }, 5)]
    public void Resolve_InvalidRenamePosition_ReturnsInvalidContext(
        string[] tokens,
        int currentIndex)
    {
        var context = Resolve(currentIndex, tokens);

        Assert.That(context.IsValid, Is.False);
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
