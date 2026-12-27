using System.Security.Cryptography;
using System.Text;
using MemoriaNote.Cli.Completion;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the public completion command and its read-only contract.</summary>
[TestFixture]
[Category("CliIntegration")]
[NonParallelizable]
public sealed class CompletionIntegrationTests
{
    const string ZeroCandidateResponse =
        "mn-completion-candidates\t1\nend\t0\n";

    /// <summary>Verifies benchmark help is available without executing its workload.</summary>
    [Test]
    public async Task NotebooksBenchmark_HelpDocumentsDiagnosticContract()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("notebooks", "benchmark", "--help");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput,
                Does.Contain("Usage: mn notebooks benchmark"));
            Assert.That(result.StandardOutput,
                Does.Contain("Press Ctrl+C to cancel"));
        }
    }

    /// <summary>Verifies completion writes only a deterministic zsh script.</summary>
    [Test]
    public async Task CompletionZsh_WritesDeterministicScriptToStandardOutput()
    {
        using var harness = new CliInProcessHarness();

        var first = await harness.RunAsync("completion", "zsh");
        var second = await harness.RunAsync("completion", "zsh");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.ExitCode, Is.Zero);
            Assert.That(first.StandardError, Is.Empty);
            Assert.That(first.StandardOutput, Is.EqualTo(second.StandardOutput));
            Assert.That(first.StandardOutput, Does.StartWith("#compdef mn\n"));
            Assert.That(first.StandardOutput, Does.EndWith("\n"));
            Assert.That(first.StandardOutput, Does.Not.Contain("\r"));
            Assert.That(
                ProviderInvocation(first.StandardOutput),
                Does.Not.Contain("--query-deadline-ms"));
        }
    }

    /// <summary>Verifies explicit public deadlines are embedded as one literal argument.</summary>
    [TestCase("1")]
    [TestCase("200")]
    [TestCase("500")]
    [TestCase("5000")]
    public async Task CompletionZsh_QueryDeadline_EmbedsOneProviderArgument(
        string deadline)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "zsh", "--query-deadline-ms", deadline);
        var invocation = ProviderInvocation(result.StandardOutput);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                invocation,
                Does.Contain("--query-deadline-ms " + deadline));
            Assert.That(
                invocation.Split("--query-deadline-ms", StringSplitOptions.None),
                Has.Length.EqualTo(2));
        }
    }

    /// <summary>Verifies invalid public deadlines produce no partial script.</summary>
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("5001")]
    [TestCase("not-an-integer")]
    public async Task CompletionZsh_InvalidQueryDeadline_ReturnsValidationError(
        string deadline)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "zsh", "--query-deadline-ms", deadline);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.StartWith("Error:"));
        }
    }

    /// <summary>Verifies completion does not initialize or modify runtime state.</summary>
    [Test]
    public async Task CompletionZsh_DoesNotCreatePersistentOrTemporaryState()
    {
        using var harness = new CliInProcessHarness();
        var before = EnumerateRelativePaths(harness.TestRoot);

        var result = await harness.RunAsync("completion", "zsh");
        var after = EnumerateRelativePaths(harness.TestRoot);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(after, Is.EqualTo(before));
            Assert.That(Directory.Exists(harness.ApplicationDataDirectory), Is.False);
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.TemporaryDirectory),
                Is.Empty);
        }
    }

    /// <summary>Verifies the public command writes a deterministic PowerShell script.</summary>
    [Test]
    public async Task CompletionPowerShell_WritesDeterministicScriptToStandardOutput()
    {
        using var harness = new CliInProcessHarness();

        var first = await harness.RunAsync("completion", "powershell");
        var second = await harness.RunAsync("completion", "powershell");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.ExitCode, Is.Zero, first.StandardError);
            Assert.That(first.StandardError, Is.Empty);
            Assert.That(first.StandardOutput, Is.EqualTo(second.StandardOutput));
            Assert.That(
                first.StandardOutput,
                Does.StartWith(
                    "# Generated by `mn completion powershell`. Do not edit.\n"));
            Assert.That(first.StandardOutput, Does.EndWith("}\n"));
            Assert.That(first.StandardOutput, Does.Not.Contain("\r"));
            Assert.That(
                first.StandardOutput,
                Does.Contain("$__mnCompletionQueryDeadline = $null\n"));
        }
    }

    /// <summary>Verifies PowerShell deadlines are emitted as one integer value.</summary>
    [TestCase("1")]
    [TestCase("200")]
    [TestCase("500")]
    [TestCase("5000")]
    public async Task CompletionPowerShell_QueryDeadline_EmbedsLiteralInteger(
        string deadline)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "powershell", "--query-deadline-ms", deadline);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                result.StandardOutput,
                Does.Contain($"$__mnCompletionQueryDeadline = {deadline}\n"));
            Assert.That(
                result.StandardOutput.Split(
                    "$__mnCompletionQueryDeadline = ",
                    StringSplitOptions.None),
                Has.Length.EqualTo(2));
        }
    }

    /// <summary>Verifies invalid PowerShell deadlines write no partial script.</summary>
    [TestCase("0")]
    [TestCase("-1")]
    [TestCase("5001")]
    [TestCase("not-an-integer")]
    public async Task CompletionPowerShell_InvalidQueryDeadline_ReturnsValidationError(
        string deadline)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "powershell", "--query-deadline-ms", deadline);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.StartWith("Error:"));
        }
    }

    /// <summary>Verifies PowerShell generation does not initialize runtime state.</summary>
    [Test]
    public async Task CompletionPowerShell_DoesNotCreatePersistentOrTemporaryState()
    {
        using var harness = new CliInProcessHarness();
        var before = EnumerateRelativePaths(harness.TestRoot);

        var result = await harness.RunAsync("completion", "powershell");
        var after = EnumerateRelativePaths(harness.TestRoot);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(after, Is.EqualTo(before));
            Assert.That(Directory.Exists(harness.ApplicationDataDirectory), Is.False);
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.WorkingDirectory),
                Is.Empty);
            Assert.That(
                Directory.EnumerateFileSystemEntries(harness.TemporaryDirectory),
                Is.Empty);
        }
    }

    /// <summary>Verifies unsupported shell names follow the parser error contract.</summary>
    [TestCase("fish")]
    [TestCase("pwsh")]
    public async Task Completion_WithUnsupportedShell_ReturnsValidationError(string shell)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync("completion", shell);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.StartWith("Error:"));
            Assert.That(result.StandardError, Does.Contain(shell));
        }
    }

    /// <summary>Verifies the internal provider command is absent from user-facing help.</summary>
    [Test]
    public async Task CompletionCandidates_IsHiddenFromHelp()
    {
        using var harness = new CliInProcessHarness();

        var rootHelp = await harness.RunAsync("--help");
        var completionHelp = await harness.RunAsync("completion", "--help");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootHelp.ExitCode, Is.Zero);
            Assert.That(completionHelp.ExitCode, Is.Zero);
            Assert.That(rootHelp.StandardOutput, Does.Not.Contain("candidates"));
            Assert.That(completionHelp.StandardOutput, Does.Not.Contain("candidates"));
        }
    }

    /// <summary>Verifies internal provider help documents its bounded deadline.</summary>
    [Test]
    public async Task CompletionCandidates_HelpDocumentsQueryDeadline()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates", "--help");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(
                result.StandardOutput,
                Does.Contain("--query-deadline-ms <milliseconds>"));
            Assert.That(result.StandardOutput, Does.Contain("(default: 200)"));
        }
    }

    private static string ProviderInvocation(string script)
    {
        const string start = "command mn completion candidates --protocol 1";
        const string end = "local provider_status=$?";
        var startIndex = script.IndexOf(start, StringComparison.Ordinal);
        var endIndex = script.IndexOf(end, startIndex, StringComparison.Ordinal);
        Assert.That(startIndex, Is.GreaterThanOrEqualTo(0));
        Assert.That(endIndex, Is.GreaterThan(startIndex));
        return script[startIndex..endIndex];
    }

    /// <summary>Verifies use completion returns normalized notebook entry candidates.</summary>
    [Test]
    public async Task CompletionCandidates_Use_ReturnsNotebookRecords()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("create", "other")).ExitCode, Is.Zero);
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "worn.mnote"),
            "not a SQLite database");

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--",
            "mn", "use", "wo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo(
                "mn-completion-candidates\t1\n" +
                "candidate\tnotebook\twork.mnote\twork.mnote\t\n" +
                "candidate\tnotebook\tworn.mnote\tworn.mnote\t\n" +
                "end\t2\n"));
        }
    }

    /// <summary>Verifies administrative contexts preserve notebook and new-name semantics.</summary>
    [Test]
    public async Task CompletionCandidates_AdministrativeContexts_ReturnExpectedRecords()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        Assert.That((await harness.RunAsync("create", "other")).ExitCode, Is.Zero);

        var notebook = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "4",
            "--",
            "mn", "notebooks", "backup", "--notebook", "wo");
        var create = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--",
            "mn", "create", "wo");
        var restore = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "4",
            "--",
            "mn", "notebooks", "restore", "--target", "wo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notebook.ExitCode, Is.Zero, notebook.StandardError);
            Assert.That(notebook.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.Notebook,
                        "work.mnote",
                        "work.mnote")
                ])));
            Assert.That(create.ExitCode, Is.Zero, create.StandardError);
            Assert.That(create.StandardOutput, Is.EqualTo(ZeroCandidateResponse));
            Assert.That(restore.ExitCode, Is.Zero, restore.StandardError);
            Assert.That(restore.StandardOutput, Is.EqualTo(ZeroCandidateResponse));
        }
    }

    /// <summary>Verifies ls completion returns notebook, page, and tag candidates.</summary>
    [Test]
    public async Task CompletionCandidates_Ls_ReturnsPilotRecords()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var matchingPage = await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-*",
            tags: ["active", "project-*"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-two",
            tags: ["review", "project-two"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "other",
            tags: ["active"]);

        var notebook = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "3",
            "--",
            "mn", "ls", "--notebook", "wo");
        var page = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "ls", "--notebook", "work",
            "--tag", "active", @"project-\*");
        var tag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "ls", "--notebook", "work",
            "--tag", "project");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notebook.ExitCode, Is.Zero);
            Assert.That(notebook.StandardError, Is.Empty);
            Assert.That(notebook.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.Notebook,
                        "work.mnote",
                        "work.mnote")
                ])));
            Assert.That(page.ExitCode, Is.Zero);
            Assert.That(page.StandardError, Is.Empty);
            Assert.That(page.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.PageNamePattern,
                        @"project-\*",
                        "project-*",
                        matchingPage.PageId.Value.ToString("N")[..8])
                ])));
            Assert.That(tag.ExitCode, Is.Zero);
            Assert.That(tag.StandardError, Is.Empty);
            Assert.That(tag.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.TagPattern,
                        @"project-\*",
                        "project-*"),
                    new CompletionCandidate(
                        CompletionCandidateKind.TagPattern,
                        "project-two",
                        "project-two")
                ])));
        }
    }

    /// <summary>Verifies cat completion returns every pilot candidate kind.</summary>
    [Test]
    public async Task CompletionCandidates_Cat_ReturnsPilotRecords()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var matchingPage = await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-*",
            "matching body",
            ["active", "project-*"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-two",
            tags: ["review", "project-two"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "other",
            tags: ["active"]);
        var pageId = matchingPage.PageId.Value.ToString("D");
        var pageIdPrefix = matchingPage.PageId.Value.ToString("N")[..4];

        var notebook = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "3",
            "--",
            "mn", "cat", "--notebook", "wo");
        var page = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "cat", "--notebook", "work",
            "--tag", "active", "project");
        var id = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "7",
            "--",
            "mn", "cat", "--notebook", "work",
            "--tag", "active", "--id", pageIdPrefix);
        var tag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "cat", "--notebook", "work",
            "--tag", "project");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(notebook.ExitCode, Is.Zero, notebook.StandardError);
            Assert.That(notebook.StandardOutput, Does.Contain(
                "candidate\tnotebook\twork.mnote\twork.mnote\t"));
            Assert.That(page.ExitCode, Is.Zero, page.StandardError);
            Assert.That(page.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.PageName,
                        "project-*",
                        "project-*",
                        matchingPage.PageId.Value.ToString("N")[..8])
                ])));
            Assert.That(id.ExitCode, Is.Zero, id.StandardError);
            Assert.That(id.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.PageId,
                        pageId,
                        pageId,
                        "project-*")
                ])));
            Assert.That(tag.ExitCode, Is.Zero, tag.StandardError);
            Assert.That(tag.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.TagPattern,
                        @"project-\*",
                        "project-*"),
                    new CompletionCandidate(
                        CompletionCandidateKind.TagPattern,
                        "project-two",
                        "project-two")
                ])));
        }
    }

    /// <summary>Verifies page workflow commands return bounded shared candidates.</summary>
    [Test]
    public async Task CompletionCandidates_PageWorkflow_ReturnsExpectedRecords()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var matchingPage = await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-*",
            "needle body",
            ["active", "project-*"]);
        var otherPage = await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-other",
            "needle body",
            ["active", "project-next"]);
        var pageId = matchingPage.PageId.Value.ToString("D");
        var pageIdPrefix = matchingPage.PageId.Value.ToString("N")[..4];

        var findName = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "8",
            "--",
            "mn", "find", "needle", "--notebook", "work",
            "--tag", "active", "--name", @"project-\*");
        var editName = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "edit", "--notebook", "work",
            "--tag", "active", "project");
        var editId = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "7",
            "--",
            "mn", "edit", "--notebook", "work",
            "--tag", "active", "--id", pageIdPrefix);
        var newTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "8",
            "--",
            "mn", "new", "page", "--notebook", "work",
            "--tag", "project-*", "--tag", "project");
        var renameName = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "rename", "--notebook", "work",
            "--tag", "active", "project");
        var renameReplacement = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "rename", "--notebook", "work", "project-*", "renamed");
        var deleteId = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "delete", "--notebook", "work", "--id", pageIdPrefix);
        var findKeyword = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--",
            "mn", "find", "nee");

        var expectedNames = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageName,
                "project-*",
                "project-*",
                matchingPage.PageId.Value.ToString("N")[..8]),
            new CompletionCandidate(
                CompletionCandidateKind.PageName,
                "project-other",
                "project-other",
                otherPage.PageId.Value.ToString("N")[..8])
        ]);
        var expectedId = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageId,
                pageId,
                pageId,
                "project-*")
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(findName.ExitCode, Is.Zero, findName.StandardError);
            Assert.That(findName.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.PageNamePattern,
                        @"project-\*",
                        "project-*",
                        matchingPage.PageId.Value.ToString("N")[..8])
                ])));
            Assert.That(editName.ExitCode, Is.Zero, editName.StandardError);
            Assert.That(editName.StandardOutput, Is.EqualTo(expectedNames));
            Assert.That(editId.ExitCode, Is.Zero, editId.StandardError);
            Assert.That(editId.StandardOutput, Is.EqualTo(expectedId));
            Assert.That(newTag.ExitCode, Is.Zero, newTag.StandardError);
            Assert.That(newTag.StandardOutput, Is.EqualTo(
                CompletionCandidateProtocol.Serialize(
                [
                    new CompletionCandidate(
                        CompletionCandidateKind.TagLabel,
                        "project-next",
                        "project-next")
                ])));
            Assert.That(renameName.ExitCode, Is.Zero, renameName.StandardError);
            Assert.That(renameName.StandardOutput, Is.EqualTo(expectedNames));
            Assert.That(renameReplacement.ExitCode, Is.Zero);
            Assert.That(renameReplacement.StandardOutput,
                Is.EqualTo(ZeroCandidateResponse));
            Assert.That(deleteId.ExitCode, Is.Zero, deleteId.StandardError);
            Assert.That(deleteId.StandardOutput, Is.EqualTo(expectedId));
            Assert.That(findKeyword.ExitCode, Is.Zero);
            Assert.That(findKeyword.StandardOutput, Is.EqualTo(ZeroCandidateResponse));
        }
    }

    /// <summary>Verifies tag and single-file workflows use their bounded candidate sets.</summary>
    [Test]
    public async Task CompletionCandidates_TagAndSingleFile_ReturnExpectedRecords()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        var alpha = await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "Alpha",
            tags: ["active", "common"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "Beta",
            tags: ["common", "review"]);
        var alphaId = alpha.PageId.Value.ToString("D");
        var alphaPrefix = alpha.PageId.Value.ToString("N")[..4];

        var getPage = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "get", "--notebook", "work",
            "--tag", "active", "A");
        var getTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "get", "--notebook", "work", "--tag", "co");
        var putTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "put", "input.txt", "--notebook", "work", "--tag", "co");
        var listTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "tags", "list", "--notebook", "work", "co");
        var showPage = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "5",
            "--",
            "mn", "tags", "show", "--notebook", "work", "A");
        var addTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "7",
            "--",
            "mn", "tags", "add", "Alpha", "--notebook", "work", "--tag", "r");
        var removeTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "8",
            "--",
            "mn", "tags", "remove", "--id", alphaPrefix,
            "--notebook", "work", "--tag", "c");
        var replaceTag = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "7",
            "--",
            "mn", "tags", "replace", "Alpha",
            "--notebook", "work", "--tag", "r");
        var clearId = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "tags", "clear", "--notebook", "work", "--id", alphaPrefix);
        var unresolvedAdd = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "tags", "add", "--notebook", "work", "--tag", "r");

        var expectedPage = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageName,
                "Alpha",
                "Alpha",
                alpha.PageId.Value.ToString("N")[..8])
        ]);
        var expectedPattern = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.TagPattern,
                "common",
                "common")
        ]);
        var expectedCommonLabel = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.TagLabel,
                "common",
                "common")
        ]);
        var expectedReviewLabel = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.TagLabel,
                "review",
                "review")
        ]);
        var expectedId = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageId,
                alphaId,
                alphaId,
                "Alpha")
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(getPage.StandardOutput, Is.EqualTo(expectedPage));
            Assert.That(getTag.StandardOutput, Is.EqualTo(expectedPattern));
            Assert.That(putTag.StandardOutput, Is.EqualTo(expectedCommonLabel));
            Assert.That(listTag.StandardOutput, Is.EqualTo(expectedPattern));
            Assert.That(showPage.StandardOutput, Is.EqualTo(expectedPage));
            Assert.That(addTag.StandardOutput, Is.EqualTo(expectedReviewLabel));
            Assert.That(removeTag.StandardOutput, Is.EqualTo(expectedCommonLabel));
            Assert.That(replaceTag.StandardOutput, Is.EqualTo(expectedReviewLabel));
            Assert.That(clearId.StandardOutput, Is.EqualTo(expectedId));
            Assert.That(unresolvedAdd.StandardOutput, Is.EqualTo(ZeroCandidateResponse));
            Assert.That(new[]
            {
                getPage, getTag, putTag, listTag, showPage,
                addTag, removeTag, replaceTag, clearId, unresolvedAdd
            }, Has.All.Property("ExitCode").Zero);
            Assert.That(new[]
            {
                getPage, getTag, putTag, listTag, showPage,
                addTag, removeTag, replaceTag, clearId, unresolvedAdd
            }, Has.All.Property("StandardError").Empty);
        }
    }

    /// <summary>Verifies cat page candidates retain exact literal semantics.</summary>
    [Test]
    public async Task CompletionCandidates_CatExactName_MatchesOneValue()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-*",
            "matching body");
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-other",
            "other body");

        var result = await harness.RunAsync(
            "cat", "--notebook", "work", "project-*");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo("matching body"));
        }
    }

    /// <summary>Verifies ls candidate values retain exact normal-command semantics.</summary>
    [Test]
    public async Task CompletionCandidates_LsExactPatterns_MatchOneValue()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-*",
            tags: ["project-*"]);
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-other",
            tags: ["project-other"]);

        var byPage = await harness.RunAsync(
            "ls", "--notebook", "work", @"project-\*");
        var byTag = await harness.RunAsync(
            "ls", "--notebook", "work", "--tag", @"project-\*");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(byPage.ExitCode, Is.Zero);
            Assert.That(byPage.StandardError, Is.Empty);
            Assert.That(
                byPage.StandardOutput,
                Is.EqualTo("project-*" + Environment.NewLine));
            Assert.That(byTag.ExitCode, Is.Zero);
            Assert.That(byTag.StandardError, Is.Empty);
            Assert.That(
                byTag.StandardOutput,
                Is.EqualTo("project-*" + Environment.NewLine));
        }
    }

    /// <summary>Verifies a find name candidate remains an exact normal-command glob.</summary>
    [Test]
    public async Task CompletionCandidates_FindExactNamePattern_MatchesOneValue()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-*",
            "needle body");
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project-other",
            "needle body");

        var result = await harness.RunAsync(
            "find", "needle", "--notebook", "work",
            "--name", @"project-\*", "--no-snippet");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain("project-*"));
            Assert.That(result.StandardOutput, Does.Not.Contain("project-other"));
        }
    }

    /// <summary>Verifies a process request reconstructs an omitted empty current token.</summary>
    [Test]
    [Category("Process")]
    public async Task CompletionCandidates_ProcessRestoresTrailingEmptyToken()
    {
        using var harness = new CliProcessHarness();
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "work.mnote"),
            "not a SQLite database");

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--",
            "mn", "use");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo(
                "mn-completion-candidates\t1\n" +
                "candidate\tnotebook\twork.mnote\twork.mnote\t\n" +
                "end\t1\n"));
        }
    }

    /// <summary>Verifies valid unsupported contexts return a complete zero response.</summary>
    [Test]
    public async Task CompletionCandidates_UnsupportedContext_ReturnsZeroResponse()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--",
            "mn", "ls", string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardOutput, Is.EqualTo(ZeroCandidateResponse));
            Assert.That(result.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies malformed internal requests publish no candidate frame.</summary>
    [Test]
    public async Task CompletionCandidates_UnsupportedProtocol_ReturnsValidationError()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "2",
            "--current", "2",
            "--",
            "mn", "use", string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("protocol"));
        }
    }

    /// <summary>Verifies an invalid cursor publishes no candidate frame.</summary>
    [Test]
    public async Task CompletionCandidates_InvalidCursor_ReturnsValidationError()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "4",
            "--",
            "mn", "use", string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("cursor"));
        }
    }

    /// <summary>Verifies provider deadline overrides remain positive and bounded.</summary>
    [TestCase("0")]
    [TestCase("5001")]
    public async Task CompletionCandidates_InvalidQueryDeadline_ReturnsValidationError(
        string deadline)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--query-deadline-ms", deadline,
            "--",
            "mn", "use", string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Does.Contain("between 1 and 5000"));
        }
    }

    /// <summary>Verifies a bounded provider deadline override is accepted.</summary>
    [Test]
    public async Task CompletionCandidates_QueryDeadlineOverride_IsAccepted()
    {
        using var harness = new CliInProcessHarness();
        await File.WriteAllTextAsync(
            Path.Combine(harness.WorkingDirectory, "work.mnote"),
            "not a SQLite database");

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--query-deadline-ms", "2000",
            "--",
            "mn", "use", "wo");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain("work.mnote"));
        }
    }

    /// <summary>Verifies lookup failures are silent complete empty responses.</summary>
    [Test]
    public async Task CompletionCandidates_MissingWorkspace_ReturnsZeroResponse()
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "4",
            "--",
            "mn", "use", "--workspace", "missing", string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardOutput, Is.EqualTo(ZeroCandidateResponse));
            Assert.That(result.StandardError, Is.Empty);
        }
    }

    /// <summary>Verifies provider reads do not modify notebooks or create side effects.</summary>
    [Test]
    public async Task CompletionCandidates_DoesNotModifyWorkspaceOrRuntimeState()
    {
        using var harness = new CliInProcessHarness();
        Assert.That((await harness.RunAsync("create", "work")).ExitCode, Is.Zero);
        var databasePath = Path.Combine(harness.WorkingDirectory, "work.mnote");
        await SchemaV2TestNotebook.CreatePageAsync(
            databasePath,
            "project",
            tags: ["active"]);
        var before = SnapshotEntries(harness.TestRoot);

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "6",
            "--",
            "mn", "ls", "--notebook", "work",
            "--tag", "active", string.Empty);
        var after = SnapshotEntries(harness.TestRoot);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(after, Is.EqualTo(before));
            Assert.That(Directory.Exists(harness.ApplicationDataDirectory), Is.False);
        }
    }

    /// <summary>Verifies process output is UTF-8 without BOM and uses LF.</summary>
    [Test]
    [Category("Process")]
    public async Task CompletionZsh_ProcessOutputUsesUtf8WithoutBomAndLf()
    {
        using var harness = new CliProcessHarness();

        var result = await harness.RunAsync("completion", "zsh");
        var bytes = result.StandardOutputBytes;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(bytes, Is.Not.Empty);
            Assert.That(bytes.Take(3), Is.Not.EqualTo(Encoding.UTF8.GetPreamble()));
            Assert.That(bytes, Does.Not.Contain((byte)'\r'));
            Assert.That(bytes[^1], Is.EqualTo((byte)'\n'));
            Assert.That(
                Encoding.UTF8.GetString(bytes),
                Does.StartWith("#compdef mn\n"));
        }
    }

    /// <summary>Verifies PowerShell process output is UTF-8 without BOM and uses LF.</summary>
    [Test]
    [Category("Process")]
    public async Task CompletionPowerShell_ProcessOutputUsesUtf8WithoutBomAndLf()
    {
        using var harness = new CliProcessHarness();

        var result = await harness.RunAsync("completion", "powershell");
        var bytes = result.StandardOutputBytes;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(bytes, Is.Not.Empty);
            Assert.That(bytes.Take(3), Is.Not.EqualTo(Encoding.UTF8.GetPreamble()));
            Assert.That(bytes, Does.Not.Contain((byte)'\r'));
            Assert.That(bytes[^1], Is.EqualTo((byte)'\n'));
            Assert.That(
                Encoding.UTF8.GetString(bytes),
                Does.StartWith(
                    "# Generated by `mn completion powershell`. Do not edit.\n"));
        }
    }

    /// <summary>Verifies candidate process framing is UTF-8 without BOM and uses LF.</summary>
    [Test]
    [Category("Process")]
    public async Task CompletionCandidates_ProcessOutputUsesUtf8WithoutBomAndLf()
    {
        using var harness = new CliProcessHarness();

        var result = await harness.RunAsync(
            "completion", "candidates",
            "--protocol", "1",
            "--current", "2",
            "--",
            "mn", "ls", string.Empty);
        var bytes = result.StandardOutputBytes;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(bytes.Take(3), Is.Not.EqualTo(Encoding.UTF8.GetPreamble()));
            Assert.That(bytes, Does.Not.Contain((byte)'\r'));
            Assert.That(bytes[^1], Is.EqualTo((byte)'\n'));
            Assert.That(Encoding.UTF8.GetString(bytes),
                Is.EqualTo(ZeroCandidateResponse));
        }
    }

    static string[] EnumerateRelativePaths(string root)
    {
        return Directory.EnumerateFileSystemEntries(
                root,
                "*",
                SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();
    }

    static EntrySnapshot[] SnapshotEntries(string root) =>
        Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => new EntrySnapshot(
                Path.GetRelativePath(root, path),
                File.Exists(path)
                    ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))
                    : null))
            .ToArray();

    sealed record EntrySnapshot(string Path, string? Sha256);
}
