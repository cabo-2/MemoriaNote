using System.Text;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies zsh completion generation from production command metadata.</summary>
[TestFixture]
public sealed class ZshCompletionGeneratorTests
{
    /// <summary>Verifies command metadata and completion-only hints are represented.</summary>
    [Test]
    public void Generate_ForProductionTree_ContainsCommandsOptionsAndHints()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                script,
                Does.Contain(
                    "'completion:Generate shell completion scripts'"));
            Assert.That(
                script,
                Does.Contain("'api:Run a versioned machine-readable CLI operation'"));
            Assert.That(script, Does.Contain("_mn_api()"));
            Assert.That(script, Does.Contain("_arguments -C -S"));
            Assert.That(script, Does.Contain("_mn_api_v1()"));
            Assert.That(
                script,
                Does.Contain("_mn_api_v1_workspace_x002e_status()"));
            Assert.That(
                script,
                Does.Contain("_mn_api_v1_notebooks_x002e_list()"));
            Assert.That(
                script,
                Does.Contain("_mn_api_v1_notebooks_x002e_create()"));
            Assert.That(
                script,
                Does.Contain("_mn_api_v1_notebooks_x002e_select()"));
            Assert.That(
                script,
                Does.Contain("_mn_api_v1_notebooks_x002e_metadata_x002e_get()"));
            Assert.That(
                script,
                Does.Contain("_mn_api_v1_notebooks_x002e_metadata_x002e_update()"));
            Assert.That(
                GetFunction(script, "_mn_api_v1"),
                Does.Contain("'workspace.status:Inspect workspace and selected " +
                    "notebook status'"));
            Assert.That(
                GetFunction(script, "_mn_api_v1_workspace_x002e_status"),
                Does.Contain("--workspace[Use this directory as the workspace " +
                    "for this invocation]:directory:_mn_directories"));
            Assert.That(
                GetFunction(
                    script,
                    "_mn_api_v1_notebooks_x002e_metadata_x002e_update"),
                Does.Contain("--read-only[Set whether the notebook is read-only]" +
                    ":true|false:(true false)"));
            Assert.That(script, Does.Contain("_mn_notebooks_import()"));
            Assert.That(script, Does.Contain("_mn_notebooks_benchmark()"));
            Assert.That(script, Does.Contain("_mn_notebooks_check()"));
            Assert.That(script, Does.Contain("_mn_notebooks_repair()"));
            Assert.That(script, Does.Contain("_mn_put()"));
            Assert.That(script, Does.Contain("_mn_get()"));
            Assert.That(script, Does.Contain("_mn_tags()"));
            Assert.That(script, Does.Contain("_mn_tags_list()"));
            Assert.That(script, Does.Contain("_mn_tags_add()"));
            Assert.That(
                script,
                Does.Contain("'(--workspace)--workspace[Use this directory as " +
                    "the workspace for this invocation]:directory:_mn_directories'"));
            Assert.That(script, Does.Contain("'1:source:_files'"));
            Assert.That(
                GetFunction(script, "_mn_put"),
                Does.Contain("'1:file:_files'"));
            Assert.That(
                GetFunction(script, "_mn_get"),
                Does.Contain("'2:file:->mn_page_name_output'"));
            Assert.That(
                GetFunction(script, "_mn_get"),
                Does.Contain("'1:page-name:->mn_dynamic'"));
            Assert.That(
                GetFunction(script, "_mn_get"),
                Does.Contain(
                    "_mn_page_name_output_path \"${line[1]-}\" \"$PREFIX\""));
            Assert.That(script, Does.Contain("_mn_safe_derived_output_leaf()"));
            Assert.That(script, Does.Contain("compadd -S '' -- \"$candidate\""));
            Assert.That(script, Does.Contain("$page_name == \"$current\"*"));
            Assert.That(
                script,
                Does.Contain("[[ ! -e $candidate && ! -L $candidate ]]"));
            Assert.That(
                script,
                Does.Contain("'(--output)--output[New repaired schema v2 notebook " +
                    "file]:notebook:_files'"));
            Assert.That(
                GetFunction(script, "_mn_notebooks_backup"),
                Does.Contain(
                    "'1:archive:_alternative '\\''file:file:_files'\\'' " +
                    "'\\''special-value:special value:(-)'\\'''"));
            Assert.That(
                GetFunction(script, "_mn_notebooks_restore"),
                Does.Contain(
                    "'1:archive:_alternative '\\''file:file:_files'\\'' " +
                    "'\\''special-value:special value:(-)'\\'''"));
            Assert.That(script, Does.Contain("'1:directory:_mn_directories'"));
            Assert.That(script, Does.Contain(":policy:(fail skip replace)'"));
            Assert.That(script, Does.Contain(":policy:(fail id-suffix)'"));
            Assert.That(
                GetFunction(script, "_mn_notebooks_import"),
                Does.Contain("*--extension[Select this literal file suffix; " +
                    "may be repeated]:extension:"));
            Assert.That(
                GetFunction(script, "_mn_notebooks_import"),
                Does.Contain("--strip-extension[Remove the selected extension " +
                    "from each imported page name]"));
            Assert.That(
                GetFunction(script, "_mn_notebooks_export"),
                Does.Contain("--append-txt[Append .txt after every encoded " +
                    "complete page name]"));
            Assert.That(script, Does.Contain(":value:(true false)'"));
            Assert.That(
                script,
                Does.Contain("'*--editor-arg[Pass an argument to --editor; " +
                    "may be repeated]:argument:'"));
            Assert.That(
                script,
                Does.Contain("'(-l --long)-l[Show all page metadata columns]'"));
            Assert.That(
                script,
                Does.Contain("'(-l --long)--long[Show all page metadata columns]'"));
            Assert.That(
                script,
                Does.Contain(
                    "'(--sort)--sort[Sort by name, updated, or created; " +
                    "default is name]:mode:(name updated created)'"));
            Assert.That(
                GetFunction(script, "_mn_find"),
                Does.Contain(
                    "'(--sort)--sort[Sort by name or updated; default is " +
                    "name]:mode:(name updated)'"));
            Assert.That(
                GetFunction(script, "_mn_find"),
                Does.Contain(
                    "'(--name)--name[Match the complete page name with a " +
                    "MemoriaNote glob]:page-name-pattern:->mn_dynamic'"));
            Assert.That(
                script,
                Does.Contain(
                    "'(-r --reverse)-r[Reverse every key of the selected sort order]'"));
            Assert.That(
                script,
                Does.Contain("'1:page-name-pattern:->mn_dynamic'"));
            Assert.That(
                script,
                Does.Contain(
                    "'find:Find pages whose bodies contain every literal keyword'"));
            Assert.That(script, Does.Contain("'*:keyword:'"));
            Assert.That(
                script,
                Does.Contain(
                    "'(--case-sensitive)--case-sensitive[Use ordinal " +
                    "case-sensitive literal matching]'"));
            Assert.That(
                script,
                Does.Contain(
                    "'(--no-snippet)--no-snippet[Omit the matched body snippet " +
                    "from each result]'"));
            Assert.That(
                GetFunction(script, "_mn_ls"),
                Does.Contain("*--tag[Require a tag-label MemoriaNote glob match; " +
                    "quote shell metacharacters; may be repeated]:tag-pattern:"));
            Assert.That(
                GetFunction(script, "_mn_ls"),
                Does.Contain("--show-tags[Append the canonical authoritative " +
                    "page tag set]"));
            Assert.That(
                GetFunction(script, "_mn_get"),
                Does.Contain("--untagged[Match only pages without tags]"));
            Assert.That(
                GetFunction(script, "_mn_put"),
                Does.Contain("*--tag[Set a literal initial tag label; may be " +
                    "repeated]:label:"));
            Assert.That(
                GetFunction(script, "_mn_tags_add"),
                Does.Contain("*--tag[Use a literal tag label; may be repeated]" +
                    ":label:->mn_dynamic"));
            Assert.That(
                GetFunction(script, "_mn_tags_list"),
                Does.Contain("'1:tag-pattern:->mn_dynamic'"));
            Assert.That(
                GetFunction(script, "_mn_tags_show"),
                Does.Contain("'1:page-name:->mn_dynamic'"));
            Assert.That(script, Does.Contain(":notebook:'"));
            Assert.That(
                GetFunction(script, "_mn_edit"),
                Does.Contain(
                    "'(--editor)--editor[Use this editor for this invocation]" +
                    ":executable:_command_names -e'"));
            Assert.That(
                GetFunction(script, "_mn_new"),
                Does.Contain(
                    "'(--editor)--editor[Use this editor for this invocation]" +
                    ":executable:_command_names -e'"));
            Assert.That(
                GetFunction(script, "_mn_rename"),
                Does.Contain("'1:page-name:->mn_dynamic'"));
            Assert.That(
                GetFunction(script, "_mn_rename"),
                Does.Contain("'2:new-name:'"));
        }
    }

    /// <summary>Verifies administrative paths retain their runtime semantics.</summary>
    [Test]
    public void ProductionMetadata_AdministrativePathsUseSemanticKinds()
    {
        var tree = CreateProductionTree();
        var create = Command(tree, "create");
        var status = Command(tree, "status");
        var notebooks = Command(tree, "notebooks");
        var check = Command(notebooks, "check");
        var repair = Command(notebooks, "repair");
        var backup = Command(notebooks, "backup");
        var restore = Command(notebooks, "restore");
        var migrate = Command(notebooks, "migrate");
        var import = Command(notebooks, "import");
        var export = Command(notebooks, "export");
        var metadata = Command(notebooks, "metadata");

        using (Assert.EnterMultipleScope())
        {
            AssertHint(tree, create.Arguments.Single(), CliCompletionKind.None);
            AssertHint(
                tree,
                Option(create, "--workspace"),
                CliCompletionKind.ExistingDirectory);
            AssertHint(
                tree,
                Option(status, "--workspace"),
                CliCompletionKind.ExistingDirectory);
            AssertHint(
                tree,
                Option(notebooks, "--workspace"),
                CliCompletionKind.ExistingDirectory);
            AssertHint(tree, check.Arguments.Single(), CliCompletionKind.ExistingFile);
            AssertHint(tree, repair.Arguments.Single(), CliCompletionKind.ExistingFile);
            AssertHint(tree, Option(repair, "--output"), CliCompletionKind.NewFilePath);
            AssertHint(tree, backup.Arguments.Single(), CliCompletionKind.NewFilePath, "-");
            AssertHint(tree, restore.Arguments.Single(), CliCompletionKind.ExistingFile, "-");
            AssertHint(tree, Option(restore, "--target"), CliCompletionKind.None);
            AssertHint(tree, migrate.Arguments.Single(), CliCompletionKind.ExistingFile);
            AssertHint(tree, Option(migrate, "--output"), CliCompletionKind.NewFilePath);
            AssertHint(tree, Option(migrate, "--resolution"), CliCompletionKind.ExistingFile);
            AssertHint(
                tree,
                Option(migrate, "--report-level"),
                CliCompletionKind.Values,
                "error",
                "warning",
                "info");
            AssertHint(tree, import.Arguments.Single(), CliCompletionKind.ExistingDirectory);
            AssertHint(tree, Option(import, "--notebook"), CliCompletionKind.Notebook);
            AssertHint(
                tree,
                Option(import, "--on-conflict"),
                CliCompletionKind.Values,
                "fail",
                "skip",
                "replace");
            AssertHint(tree, export.Arguments.Single(), CliCompletionKind.NewDirectoryPath);
            AssertHint(tree, Option(export, "--notebook"), CliCompletionKind.Notebook);
            AssertHint(
                tree,
                Option(export, "--name-conflict"),
                CliCompletionKind.Values,
                "fail",
                "id-suffix");
            AssertHint(tree, Option(metadata, "--notebook"), CliCompletionKind.Notebook);
            AssertHint(
                tree,
                Option(metadata, "--read-only"),
                CliCompletionKind.Values,
                "true",
                "false");
        }
    }

    /// <summary>Verifies obsolete commands stay absent and dynamic access is isolated.</summary>
    [Test]
    public void Generate_ForProductionTree_UsesOnlyHiddenDynamicProvider()
    {
        var script = GenerateProductionScript();
        var useFunction = GetFunction(script, "_mn_use");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(script, Does.Not.Contain("--completion"));
            Assert.That(script, Does.Not.Contain("mn work list"));
            Assert.That(script, Does.Not.Contain("'work:"));
            Assert.That(script, Does.Not.Contain("'page:"));
            Assert.That(script, Does.Not.Contain("_call_program"));
            Assert.That(script, Does.Not.Contain("eval"));
            Assert.That(
                script,
                Does.Contain("command mn completion candidates --protocol 1"));
            Assert.That(
                script,
                Does.Contain("_mn_request_words=(\"${words[@]}\")"));
            Assert.That(
                script,
                Does.Contain("--current \"$((_mn_request_current - 1))\""));
            Assert.That(useFunction, Does.Contain("'1:notebook:->mn_dynamic'"));
            Assert.That(useFunction, Does.Contain("_mn_dynamic_candidates"));
            Assert.That(
                GetFunction(script, "_mn_api_v1"),
                Does.Not.Contain("mn_dynamic"));
        }
    }

    /// <summary>Verifies the adapter validates a complete bounded protocol frame.</summary>
    [Test]
    public void Generate_DynamicAdapter_ValidatesBeforeRegisteringCandidates()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(script, Does.Contain("${#response} <= 262144"));
            Assert.That(script, Does.Contain("++record_count <= 100"));
            Assert.That(
                script,
                Does.Contain("terminal_count == record_count"));
            Assert.That(
                script,
                Does.Contain("$'mn-completion-candidates\\t1'"));
            Assert.That(script, Does.Contain("_mn_decode_candidate_field"));
            Assert.That(
                script,
                Does.Contain(
                    "compadd -V notebooks -X \"$REPLY\" -d notebook_displays"));
            Assert.That(script, Does.Contain("REPLY=\"%B${label}%b\""));
        }
    }

    /// <summary>Verifies generated text is deterministic and platform independent.</summary>
    [Test]
    public void Generate_ForSameTree_IsDeterministicLfText()
    {
        var first = GenerateProductionScript();
        var second = GenerateProductionScript();
        var bytes = Encoding.UTF8.GetBytes(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.EqualTo(first));
            Assert.That(first, Does.StartWith("#compdef mn\n"));
            Assert.That(first, Does.EndWith("_mn \"$@\"\n"));
            Assert.That(first, Does.Not.Contain("\r"));
            Assert.That(bytes, Is.Not.Empty);
            Assert.That(
                bytes.Take(3),
                Is.Not.EqualTo(new byte[] { 0xef, 0xbb, 0xbf }));
        }
    }

    /// <summary>Verifies omission leaves the provider default deadline in authority.</summary>
    [Test]
    public void Generate_WithoutDeadline_DoesNotOverrideProviderInvocation()
    {
        var script = GenerateProductionScript();
        var adapter = GetFunction(script, "_mn_dynamic_candidates");

        Assert.That(adapter, Does.Not.Contain("--query-deadline-ms"));
    }

    /// <summary>Verifies a validated deadline is emitted exactly once as literal data.</summary>
    [TestCase(1)]
    [TestCase(200)]
    [TestCase(500)]
    [TestCase(5000)]
    public void Generate_WithDeadline_EmitsOneLiteralProviderArgument(int deadline)
    {
        var script = GenerateProductionScript(deadline);
        var adapter = GetFunction(script, "_mn_dynamic_candidates");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                adapter,
                Does.Contain($"--query-deadline-ms {deadline}"));
            Assert.That(
                adapter.Split("--query-deadline-ms", StringSplitOptions.None),
                Has.Length.EqualTo(2));
            Assert.That(adapter, Does.Not.Contain("eval"));
        }
    }

    /// <summary>Verifies generator callers cannot bypass the public deadline bounds.</summary>
    [TestCase(0)]
    [TestCase(5001)]
    public void Generate_WithInvalidDeadline_RejectsValue(int deadline)
    {
        Assert.That(
            () => GenerateProductionScript(deadline),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    /// <summary>Verifies inherited workspace metadata keeps the published option order.</summary>
    [Test]
    public void Generate_ForProductionTree_PreservesInheritedOptionOrder()
    {
        var script = GenerateProductionScript();
        var useFunction = GetFunction(script, "_mn_use");
        var editFunction = GetFunction(script, "_mn_edit");
        var listFunction = GetFunction(script, "_mn_ls");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                useFunction.IndexOf("--root[", StringComparison.Ordinal),
                Is.LessThan(useFunction.IndexOf(
                    "--workspace[",
                    StringComparison.Ordinal)));
            Assert.That(
                editFunction.IndexOf("--editor-arg[", StringComparison.Ordinal),
                Is.LessThan(editFunction.IndexOf(
                    "--workspace[",
                    StringComparison.Ordinal)));
            Assert.That(
                listFunction.IndexOf("--long[", StringComparison.Ordinal),
                Is.LessThan(listFunction.IndexOf(
                    "--workspace[",
                    StringComparison.Ordinal)));
        }
    }

    /// <summary>Verifies descriptions are normalized and safely single-quoted.</summary>
    [Test]
    public void Escaping_WithWhitespaceQuotesAndMetacharacters_IsSafe()
    {
        const string description = "two  words\nwith 'quote': [value]\\path";

        var escaped = ZshCompletionGenerator.EscapeDescription(description);
        var quoted = ZshCompletionGenerator.QuoteWord(escaped);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                escaped,
                Is.EqualTo("two words with 'quote'\\: \\[value\\]\\\\path"));
            Assert.That(quoted, Does.StartWith("'two words"));
            Assert.That(quoted, Does.Contain("'\\''quote'\\''"));
            Assert.That(quoted, Does.Not.Contain("\n"));
        }
    }

    static string GenerateProductionScript(int? queryDeadlineMilliseconds = null)
    {
        var tree = CreateProductionTree();
        return ZshCompletionGenerator.Generate(
            tree.RootCommand,
            tree.Metadata,
            queryDeadlineMilliseconds);
    }

    static CliCommandTree CreateProductionTree() =>
        CliCommandTreeFactory.Create(
            () => throw new InvalidOperationException(
                "Completion generation must not create command handlers."),
            ApiV1WorkspaceNotebookCommandFactory.Create(
                () => throw new InvalidOperationException(
                    "Completion generation must not create API operations."))
                .Concat(ApiV1PageTagCommandFactory.Create(
                    () => throw new InvalidOperationException(
                        "Completion generation must not create API operations.")))
                .Concat(ApiV1MaintenanceCommandFactory.Create(
                    () => throw new InvalidOperationException(
                        "Completion generation must not create API operations.")))
                .Concat(ApiV1ArchiveCommandFactory.Create(
                    () => throw new InvalidOperationException(
                        "Completion generation must not create API operations.")))
                .Concat(ApiV1MigrationCommandFactory.Create(
                    () => throw new InvalidOperationException(
                        "Completion generation must not create API operations.")))
                .Concat(ApiV1TransferCommandFactory.Create(
                    () => throw new InvalidOperationException(
                        "Completion generation must not create API operations."))));

    static System.CommandLine.Command Command(
        CliCommandTree tree,
        string name) =>
        tree.RootCommand.Subcommands.Single(command => command.Name == name);

    static System.CommandLine.Command Command(
        System.CommandLine.Command parent,
        string name) =>
        parent.Subcommands.Single(command => command.Name == name);

    static System.CommandLine.Option Option(
        System.CommandLine.Command command,
        string name) =>
        command.Options.Single(option => option.Name == name);

    static void AssertHint(
        CliCommandTree tree,
        System.CommandLine.Symbol symbol,
        CliCompletionKind kind,
        params string[] values)
    {
        var hint = tree.Metadata.GetCompletion(symbol);
        Assert.That(hint, Is.Not.Null);
        Assert.That(hint!.Kind, Is.EqualTo(kind));
        Assert.That(hint.Values, Is.EqualTo(values));
    }

    static string GetFunction(string script, string name)
    {
        var start = script.IndexOf(name + "() {", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0));
        var end = script.IndexOf("}\n\n", start, StringComparison.Ordinal);
        Assert.That(end, Is.GreaterThan(start));
        return script[start..end];
    }
}
