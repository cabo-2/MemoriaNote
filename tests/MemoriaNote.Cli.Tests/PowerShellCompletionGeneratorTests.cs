using System.Text;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies PowerShell completion generation from production metadata.</summary>
[TestFixture]
public sealed class PowerShellCompletionGeneratorTests
{
    /// <summary>Verifies production commands and completion hints are serialized.</summary>
    [Test]
    public void Generate_ForProductionTree_ContainsCommandsOptionsAndHints()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(script, Does.Contain("'mn' = @{"));
            Assert.That(script, Does.Contain("'mn api v1' = @{"));
            Assert.That(script, Does.Contain("'mn notebooks import' = @{"));
            Assert.That(script, Does.Contain("'mn tags add' = @{"));
            Assert.That(
                script,
                Does.Contain("@{ Name = 'completion'; Description = " +
                    "'Generate shell completion scripts' }"));
            Assert.That(
                script,
                Does.Contain("Names = @('--workspace'); TakesValue = $true; " +
                    "Repeatable = $false; Kind = 'existing-directory'"));
            Assert.That(
                script,
                Does.Contain("Names = @('--tag'); TakesValue = $true; " +
                    "Repeatable = $true; Kind = 'tag-pattern'"));
            Assert.That(
                script,
                Does.Contain("Kind = 'new-file-from-page-name'"));
            Assert.That(script, Does.Contain("Kind = 'executable'"));
            Assert.That(
                script,
                Does.Contain("Values = @('fail', 'skip', 'replace')"));
            Assert.That(
                script,
                Does.Contain("Values = @('true', 'false')"));
            Assert.That(
                script,
                Does.Contain("Names = @('-l', '--long')"));
        }
    }

    /// <summary>Verifies the foundation stays disconnected from the public parser.</summary>
    [Test]
    public void ProductionTree_DoesNotPublishPowerShellCommand()
    {
        var tree = CreateProductionTree();
        var completion = tree.RootCommand.Subcommands.Single(
            command => command.Name == "completion");

        Assert.That(
            completion.Subcommands.Select(command => command.Name),
            Does.Not.Contain("powershell"));
    }

    /// <summary>Verifies the generated adapter uses supported public PowerShell APIs.</summary>
    [Test]
    public void Generate_AdapterUsesNativeRegistrationAndCompletionApis()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                script,
                Does.Contain("$PSVersionTable.PSVersion -ge [version]'7.6'"));
            Assert.That(script, Does.Contain("Register-ArgumentCompleter `\n"));
            Assert.That(script, Does.Contain("        -Native `\n"));
            Assert.That(
                script,
                Does.Contain("[System.Management.Automation.CompletionCompleters]" +
                    "::CompleteFilename($word)"));
            Assert.That(
                script,
                Does.Contain("[System.Management.Automation.CompletionCompleters]" +
                    "::CompleteCommand("));
            Assert.That(
                script,
                Does.Contain("[System.Management.Automation.CommandTypes]" +
                    "::Application"));
            Assert.That(script, Does.Contain("}.GetNewClosure()"));
            Assert.That(
                script,
                Does.Contain("Remove-Variable -Name __mnCompletionMetadata"));
        }
    }

    /// <summary>Verifies cursor mapping accepts literals without evaluating expressions.</summary>
    [Test]
    public void Generate_AstMappingIsLiteralOnlyAndCursorBounded()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                script,
                Does.Contain("$element.Extent.StartOffset -ge $cursor"));
            Assert.That(
                script,
                Does.Contain("$cursor - $element.Extent.StartOffset"));
            Assert.That(
                script,
                Does.Contain("$element.Extent.Text.Substring(0, $length)"));
            Assert.That(
                script,
                Does.Contain("$cursor -gt $lastEnd"));
            Assert.That(
                script,
                Does.Contain("StringConstantExpressionAst"));
            Assert.That(
                script,
                Does.Contain("ExpandableStringExpressionAst"));
            Assert.That(
                script,
                Does.Contain("$element.NestedExpressions.Count -eq 0"));
            Assert.That(
                script,
                Does.Contain("$null -eq $commandAst -or $cursorPosition -lt 0"));
            Assert.That(script, Does.Not.Contain("SafeGetValue"));
            Assert.That(script, Does.Not.Contain("Invoke-Expression"));
            Assert.That(script, Does.Not.Contain("ScriptBlock]::Create"));
        }
    }

    /// <summary>Verifies provider invocation passes every argument as data.</summary>
    [Test]
    public void Generate_ProviderInvocationUsesApplicationAndArgumentList()
    {
        var script = GenerateProductionScript(500);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                script,
                Does.Contain("-CommandType Application `\n"));
            Assert.That(script, Does.Contain("$startInfo.FileName = $application.Path"));
            Assert.That(script, Does.Contain("$startInfo.UseShellExecute = $false"));
            Assert.That(
                script,
                Does.Contain("$startInfo.ArgumentList.Add([string]$token)"));
            Assert.That(
                script,
                Does.Contain("$startInfo.ArgumentList.Add('--current')"));
            Assert.That(
                script,
                Does.Contain("$__mnCompletionQueryDeadline = 500"));
            Assert.That(script, Does.Not.Contain("Start-Process"));
            Assert.That(script, Does.Not.Contain("& $application"));
            Assert.That(script, Does.Contain("Complete-MnSpecialValues"));
            Assert.That(
                script,
                Does.Contain("$pathWord $false ([string]$context.ReplacementPrefix)"));
        }
    }

    /// <summary>Verifies protocol records are fully validated before use.</summary>
    [Test]
    public void Generate_ProtocolDecoderIsStrictAndBounded()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(script, Does.Contain("$utf8.GetByteCount($response) -gt 262144"));
            Assert.That(script, Does.Contain("mn-completion-candidates`t1"));
            Assert.That(script, Does.Contain("^[0-9A-F]{2}$"));
            Assert.That(script, Does.Contain("[System.Text.UTF8Encoding]::new($false, $true)"));
            Assert.That(script, Does.Contain("$records.Count -gt 100"));
            Assert.That(script, Does.Contain("$terminalCount -ne $records.Count"));
            Assert.That(
                script,
                Does.Contain("notebook|page-name|page-name-pattern|page-id|" +
                    "tag-label|tag-pattern"));
            Assert.That(script, Does.Contain("$process.ExitCode -ne 0"));
            Assert.That(script, Does.Contain("catch {\n                return @()"));
        }
    }

    /// <summary>Verifies generated values are treated as PowerShell data.</summary>
    [Test]
    public void Generate_QuotingSeparatesInsertionDisplayAndTooltip()
    {
        var script = GenerateProductionScript();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                PowerShellCompletionGenerator.QuoteLiteral("team's $value"),
                Is.EqualTo("'team''s $value'"));
            Assert.That(
                script,
                Does.Contain("$value.Replace(\"'\", \"''\")"));
            Assert.That(
                script,
                Does.Contain("$completionText,\n" +
                    "                $display,\n" +
                    "                $type,\n" +
                    "                $toolTip"));
            Assert.That(
                script,
                Does.Contain("[System.Management.Automation.CompletionResultType]" +
                    "::ParameterValue"));
            Assert.That(script, Does.Contain("Test-MnSafeDerivedOutputLeaf"));
            Assert.That(
                script,
                Does.Contain("'con', 'prn', 'aux', 'nul', 'clock$'"));
        }
    }

    /// <summary>Verifies generation is deterministic platform-independent text.</summary>
    [Test]
    public void Generate_ForSameTree_IsDeterministicLfText()
    {
        var first = GenerateProductionScript();
        var second = GenerateProductionScript();
        var bytes = Encoding.UTF8.GetBytes(first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.EqualTo(first));
            Assert.That(
                first,
                Does.StartWith(
                    "# Generated by `mn completion powershell`. Do not edit.\n"));
            Assert.That(first, Does.EndWith("}\n"));
            Assert.That(first, Does.Not.Contain("\r"));
            Assert.That(bytes, Is.Not.Empty);
            Assert.That(
                bytes.Take(3),
                Is.Not.EqualTo(new byte[] { 0xef, 0xbb, 0xbf }));
        }
    }

    /// <summary>Verifies omission leaves the provider default deadline authoritative.</summary>
    [Test]
    public void Generate_WithoutDeadline_UsesNullOverride()
    {
        var script = GenerateProductionScript();

        Assert.That(script, Does.Contain("$__mnCompletionQueryDeadline = $null"));
    }

    /// <summary>Verifies accepted deadline bounds are emitted as integer data.</summary>
    [TestCase(1)]
    [TestCase(200)]
    [TestCase(5000)]
    public void Generate_WithDeadline_EmitsLiteralInteger(int deadline)
    {
        var script = GenerateProductionScript(deadline);

        Assert.That(
            script,
            Does.Contain($"$__mnCompletionQueryDeadline = {deadline}\n"));
    }

    /// <summary>Verifies generator callers cannot bypass deadline bounds.</summary>
    [TestCase(0)]
    [TestCase(5001)]
    public void Generate_WithInvalidDeadline_RejectsValue(int deadline)
    {
        Assert.That(
            () => GenerateProductionScript(deadline),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    static string GenerateProductionScript(int? queryDeadlineMilliseconds = null)
    {
        var tree = CreateProductionTree();
        return PowerShellCompletionGenerator.Generate(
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
}
