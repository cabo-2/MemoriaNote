using System.Diagnostics;
using System.Reflection;
using System.Text;
using MemoriaNote.Application;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.Completion;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the generated dynamic completion adapter in actual zsh.</summary>
[TestFixture]
[Category("Process")]
public sealed class ZshCompletionAdapterTests
{
    static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(10);

    static IEnumerable<TestCaseData> UseRequests()
    {
        yield return new TestCaseData(
                new[] { "mn", "use", "wo $x '*[]' 日本", "ignored $(command)" },
                3)
            .SetName("UseCompletion_PartialPrefix_PassesOnlyCursorTokens");
        yield return new TestCaseData(
                new[] { "mn", "--workspace", "root space", "use", string.Empty },
                5)
            .SetName("UseCompletion_EmptyPrefix_PassesInheritedWorkspace");
        yield return new TestCaseData(
                new[] { "mn", "use", "--workspace", "local space", "wo" },
                5)
            .SetName("UseCompletion_PartialPrefix_PassesCommandWorkspace");
    }

    static IEnumerable<TestCaseData> InvalidResponses()
    {
        yield return InvalidResponse(
            "mn-completion-candidates\t2\nend\t0\n",
            "ProtocolVersion");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\n" +
            "candidate\tnotebook\tbad%2fvalue\tbad\t\nend\t1\n",
            "LowercasePercentEncoding");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\n" +
            "candidate\tnotebook\t%E0%80%80\tbad\t\nend\t1\n",
            "InvalidUtf8");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\n" +
            "candidate\tunknown\tvalue\tvalue\t\nend\t1\n",
            "UnknownKind");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\n" +
            "candidate\tnotebook\tvalue\tvalue\t\nend\t0\n",
            "CountMismatch");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\nend\t0\nend\t0\n",
            "DuplicateTerminal");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\nend\t1+0\n",
            "NonDecimalCount");
        yield return InvalidResponse(
            "mn-completion-candidates\t1\nend\t0",
            "MissingFinalLf");
    }

    /// <summary>Verifies an explicit generated deadline reaches the provider once.</summary>
    [Test]
    public void GeneratedDeadline_IsPassedAsOneLiteralProviderArgument()
    {
        var result = RunAdapter(
            "mn-completion-candidates\t1\nend\t0\n",
            0,
            createProvider: true,
            current: 3,
            new[] { "mn", "use", string.Empty },
            generatedDeadlineMilliseconds: 500);

        Assert.That(result.RequestArguments, Is.EqualTo(new[]
        {
            "completion", "candidates", "--protocol", "1",
            "--query-deadline-ms", "500",
            "--current", "2", "--", "mn", "use", string.Empty
        }));
    }

    /// <summary>Verifies use requests and decoded candidates remain array data.</summary>
    [TestCaseSource(nameof(UseRequests))]
    public void UseCompletion_PassesContextAndCandidateAsData(
        string[] tokens,
        int current)
    {
        const string value = "team $x 'quote' `tick` [draft]* 日本.mnote";
        var response = CompletionCandidateProtocol.Serialize(
            new[]
            {
                new CompletionCandidate(
                    CompletionCandidateKind.Notebook,
                    value,
                    value,
                    "read-only")
            });

        var result = RunAdapter(response, 0, createProvider: true, current, tokens);
        var expectedRequest = new[]
        {
            "completion", "candidates", "--protocol", "1",
            "--current", (current - 1).ToString(), "--"
        }.Concat(tokens.Take(current));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.RequestArguments, Is.EqualTo(expectedRequest));
            Assert.That(
                result.StandardOutput,
                Is.EqualTo(
                    "group\tnotebooks\n" +
                    "explanation\t%Bnotebooks%b\n" +
                    $"candidate\t{value}\t{value} -- read-only\n" +
                    "status\t0\n"));
            Assert.That(result.StandardOutput, Does.Not.Contain("function-called"));
        }
    }

    /// <summary>Verifies ls requests and exact pattern candidates remain array data.</summary>
    [Test]
    public void LsCompletion_PassesFiltersAndPatternsAsData()
    {
        const string pageValue = @"project-\*";
        const string tagValue = @"team\[1\]";
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageNamePattern,
                pageValue,
                "project-*",
                "01234567"),
            new CompletionCandidate(
                CompletionCandidateKind.TagPattern,
                tagValue,
                "team[1]")
        ]);
        var tokens = new[]
        {
            "mn", "ls", "--notebook", "work",
            "--tag", "active", "pro $x `tick`"
        };

        var result = RunAdapter(
            response,
            0,
            createProvider: true,
            current: 7,
            tokens);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.RequestArguments, Is.EqualTo(new[]
            {
                "completion", "candidates", "--protocol", "1",
                "--current", "6", "--"
            }.Concat(tokens)));
            Assert.That(result.StandardOutput, Is.EqualTo(
                "group\tpages\n" +
                "explanation\t%Bpages%b\n" +
                $"candidate\t{pageValue}\tproject-* -- 01234567\n" +
                "group\ttags\n" +
                "explanation\t%Btags%b\n" +
                $"candidate\t{tagValue}\tteam[1]\n" +
                "status\t0\n"));
            Assert.That(result.StandardOutput, Does.Not.Contain("function-called"));
        }
    }

    /// <summary>Verifies cat exact targets and filters remain array data.</summary>
    [Test]
    public void CatCompletion_PassesExactTargetsAsData()
    {
        const string pageName = "team $x `tick` [draft]* 日本";
        const string pageId = "01234567-89ab-cdef-0123-456789abcdef";
        const string tagValue = @"team\[1\]";
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.PageName,
                pageName,
                pageName,
                "01234567"),
            new CompletionCandidate(
                CompletionCandidateKind.PageId,
                pageId,
                pageId,
                pageName),
            new CompletionCandidate(
                CompletionCandidateKind.TagPattern,
                tagValue,
                "team[1]")
        ]);
        var tokens = new[]
        {
            "mn", "cat", "--notebook", "work",
            "--tag", "active", "--id", "0123 $x"
        };

        var result = RunAdapter(
            response,
            0,
            createProvider: true,
            current: 8,
            tokens);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.RequestArguments, Is.EqualTo(new[]
            {
                "completion", "candidates", "--protocol", "1",
                "--current", "7", "--"
            }.Concat(tokens)));
            Assert.That(result.StandardOutput, Is.EqualTo(
                "group\tpages\n" +
                "explanation\t%Bpages%b\n" +
                $"candidate\t{pageName}\t{pageName} -- 01234567\n" +
                "group\tpage IDs\n" +
                "explanation\t%Bpage IDs%b\n" +
                $"candidate\t{pageId}\t{pageId} -- {pageName}\n" +
                "group\ttags\n" +
                "explanation\t%Btags%b\n" +
                $"candidate\t{tagValue}\tteam[1]\n" +
                "status\t0\n"));
            Assert.That(result.StandardOutput, Does.Not.Contain("function-called"));
        }
    }

    /// <summary>Verifies every dynamic kind has a bold default group heading.</summary>
    [Test]
    public void DynamicAdapter_GroupsCandidateKindsWithBoldHeadings()
    {
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                "notes.mnote",
                "notes.mnote"),
            new CompletionCandidate(
                CompletionCandidateKind.PageName,
                "page",
                "page"),
            new CompletionCandidate(
                CompletionCandidateKind.PageId,
                "0123456789abcdef0123456789abcdef",
                "01234567"),
            new CompletionCandidate(
                CompletionCandidateKind.TagLabel,
                "tag",
                "tag")
        ]);

        var result = RunAdapter(
            response,
            0,
            createProvider: true,
            3,
            new[] { "mn", "use", string.Empty });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain(
                "group\tnotebooks\nexplanation\t%Bnotebooks%b\n"));
            Assert.That(result.StandardOutput, Does.Contain(
                "group\tpages\nexplanation\t%Bpages%b\n"));
            Assert.That(result.StandardOutput, Does.Contain(
                "group\tpage IDs\nexplanation\t%Bpage IDs%b\n"));
            Assert.That(result.StandardOutput, Does.Contain(
                "group\ttags\nexplanation\t%Btags%b\n"));
            Assert.That(result.StandardOutput, Does.EndWith("status\t0\n"));
        }
    }

    /// <summary>Verifies actual zsh reaches the real provider with an empty prefix.</summary>
    [Test]
    public void UseCompletion_EmptyPrefix_UsesRealProviderProcess()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            3,
            new[] { "mn", "use", string.Empty },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo(
                "group\tnotebooks\n" +
                "explanation\t%Bnotebooks%b\n" +
                "candidate\twork.mnote\twork.mnote\n" +
                "status\t0\n"));
        }
    }

    /// <summary>Verifies actual zsh reaches the real ls page provider.</summary>
    [Test]
    public void LsCompletion_EmptyPrefix_UsesRealProviderProcess()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[] { "mn", "ls", "--notebook", "work", string.Empty },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePilotWorkspace);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo(
                "group\tpages\n" +
                "explanation\t%Bpages%b\n" +
                "candidate\tproject-\\*\tproject-* -- 01234567\n" +
                "status\t0\n"));
        }
    }

    /// <summary>Verifies actual zsh reaches the real cat Page ID provider.</summary>
    [Test]
    public void CatCompletion_PageIdPrefix_UsesRealProviderProcess()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            6,
            new[] { "mn", "cat", "--notebook", "work", "--id", "0123" },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePilotWorkspace);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo(
                "group\tpage IDs\n" +
                "explanation\t%Bpage IDs%b\n" +
                "candidate\t01234567-89ab-cdef-0123-456789abcdef\t" +
                "01234567-89ab-cdef-0123-456789abcdef -- project-*\n" +
                "status\t0\n"));
        }
    }

    /// <summary>Verifies actual zsh reaches every page workflow provider context.</summary>
    [Test]
    public void PageWorkflowCompletion_UsesRealProviderProcess()
    {
        var find = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            7,
            new[]
            {
                "mn", "find", "needle", "--notebook", "work",
                "--name", @"project-\*"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePageWorkflowWorkspace);
        var edit = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[] { "mn", "edit", "--notebook", "work", "project" },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePageWorkflowWorkspace);
        var @new = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            7,
            new[]
            {
                "mn", "new", "page", "--notebook", "work", "--tag", "pro"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePageWorkflowWorkspace);
        var rename = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[] { "mn", "rename", "--notebook", "work", "project" },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePageWorkflowWorkspace);
        var renameReplacement = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            6,
            new[]
            {
                "mn", "rename", "--notebook", "work", "project-*", "renamed"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePageWorkflowWorkspace);
        var delete = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            6,
            new[] { "mn", "delete", "--notebook", "work", "--id", "0123" },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigurePageWorkflowWorkspace);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(find.ExitCode, Is.Zero, find.StandardError);
            Assert.That(find.StandardError, Is.Empty);
            Assert.That(find.StandardOutput, Is.EqualTo(
                "group\tpages\n" +
                "explanation\t%Bpages%b\n" +
                "candidate\tproject-\\*\tproject-* -- 01234567\n" +
                "status\t0\n"));
            Assert.That(edit.ExitCode, Is.Zero, edit.StandardError);
            Assert.That(edit.StandardOutput, Is.EqualTo(
                "group\tpages\n" +
                "explanation\t%Bpages%b\n" +
                "candidate\tproject-*\tproject-* -- 01234567\n" +
                "status\t0\n"));
            Assert.That(@new.ExitCode, Is.Zero, @new.StandardError);
            Assert.That(@new.StandardOutput, Is.EqualTo(
                "group\ttags\n" +
                "explanation\t%Btags%b\n" +
                "candidate\tproject-*\tproject-*\n" +
                "status\t0\n"));
            Assert.That(rename.ExitCode, Is.Zero, rename.StandardError);
            Assert.That(rename.StandardOutput, Is.EqualTo(edit.StandardOutput));
            Assert.That(renameReplacement.ExitCode, Is.Zero,
                renameReplacement.StandardError);
            Assert.That(renameReplacement.StandardOutput, Is.EqualTo("status\t1\n"));
            Assert.That(delete.ExitCode, Is.Zero, delete.StandardError);
            Assert.That(delete.StandardOutput, Is.EqualTo(
                "group\tpage IDs\n" +
                "explanation\t%Bpage IDs%b\n" +
                "candidate\t01234567-89ab-cdef-0123-456789abcdef\t" +
                "01234567-89ab-cdef-0123-456789abcdef -- project-*\n" +
                "status\t0\n"));
        }
    }

    /// <summary>Verifies actual zsh reaches tag and single-file provider contexts.</summary>
    [Test]
    public void TagAndSingleFileCompletion_UsesRealProviderProcess()
    {
        var get = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[] { "mn", "get", "--notebook", "work", "pro" },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigureTagSingleFileWorkspace);
        var putTag = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            7,
            new[]
            {
                "mn", "put", "input.txt", "--notebook", "work", "--tag", "co"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigureTagSingleFileWorkspace);
        var addTag = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            8,
            new[]
            {
                "mn", "tags", "add", "project", "--notebook", "work",
                "--tag", "r"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigureTagSingleFileWorkspace);
        var removeTag = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            8,
            new[]
            {
                "mn", "tags", "remove", "project", "--notebook", "work",
                "--tag", "a"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigureTagSingleFileWorkspace);
        var unresolvedAdd = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            7,
            new[]
            {
                "mn", "tags", "add", "--notebook", "work", "--tag", "r"
            },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000,
            configureRealWorkspace: ConfigureTagSingleFileWorkspace);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(get.StandardOutput, Does.StartWith(
                "group\tpages\n" +
                "explanation\t%Bpages%b\n" +
                "candidate\tproject\tproject -- "));
            Assert.That(get.StandardOutput, Does.EndWith("\nstatus\t0\n"));
            Assert.That(putTag.StandardOutput, Is.EqualTo(
                "group\ttags\n" +
                "explanation\t%Btags%b\n" +
                "candidate\tcommon\tcommon\n" +
                "status\t0\n"));
            Assert.That(addTag.StandardOutput, Is.EqualTo(
                "group\ttags\n" +
                "explanation\t%Btags%b\n" +
                "candidate\treview\treview\n" +
                "status\t0\n"));
            Assert.That(removeTag.StandardOutput, Is.EqualTo(
                "group\ttags\n" +
                "explanation\t%Btags%b\n" +
                "candidate\tactive\tactive\n" +
                "status\t0\n"));
            Assert.That(unresolvedAdd.StandardOutput, Is.EqualTo("status\t1\n"));
            Assert.That(new[] { get, putTag, addTag, removeTag, unresolvedAdd },
                Has.All.Property("StandardError").Empty);
        }
    }

    /// <summary>Verifies user description formatting overrides the bold default.</summary>
    [Test]
    public void DynamicAdapter_WithDescriptionStyle_UsesConfiguredHeading()
    {
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                "notes.mnote",
                "notes.mnote")
        ]);

        var result = RunAdapter(
            response,
            0,
            createProvider: true,
            3,
            new[] { "mn", "use", string.Empty },
            groupFormat: "-- %d --");

        Assert.That(result.StandardOutput, Does.Contain(
            "explanation\t-- notebooks --\n"));
    }

    /// <summary>Verifies malformed responses are discarded as one unit.</summary>
    [TestCaseSource(nameof(InvalidResponses))]
    public void DynamicAdapter_WithInvalidResponse_DiscardsAllCandidates(
        string response)
    {
        var result = RunAdapter(
            response,
            0,
            createProvider: true,
            3,
            new[] { "mn", "use", string.Empty });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo("status\t1\n"));
        }
    }

    /// <summary>Verifies a provider process failure preserves shell responsiveness.</summary>
    [Test]
    public void DynamicAdapter_WithProviderFailure_DiscardsResponse()
    {
        var result = RunAdapter(
            "mn-completion-candidates\t1\nend\t0\n",
            7,
            createProvider: true,
            3,
            new[] { "mn", "use", string.Empty });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo("status\t1\n"));
        }
    }

    /// <summary>Verifies an unavailable provider preserves shell responsiveness.</summary>
    [Test]
    public void DynamicAdapter_WithoutProvider_PreservesShell()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: false,
            3,
            new[] { "mn", "use", string.Empty });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo("status\t1\n"));
        }
    }

    /// <summary>Verifies provider failure does not remove static option metadata.</summary>
    [Test]
    public void DynamicAdapter_WithProviderFailure_PreservesStaticOptions()
    {
        var result = RunAdapter(
            "mn-completion-candidates\t1\nend\t0\n",
            7,
            createProvider: true,
            3,
            new[] { "mn", "use", string.Empty },
            recordStaticSpecifications: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain(
                "spec\t_mn_use\t(--workspace)--workspace["));
            Assert.That(result.StandardOutput, Does.Contain(
                "spec\t_mn_use\t1:notebook:->mn_dynamic\n"));
            Assert.That(result.StandardOutput, Does.EndWith("status\t1\n"));
        }
    }

    /// <summary>Verifies fixed values remain static and do not start the provider.</summary>
    [Test]
    public void FixedValueCompletion_DoesNotStartDynamicProvider()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            4,
            new[] { "mn", "ls", "--sort", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain(
                "--sort[Sort by name, updated, or created; default is name]" +
                ":mode:(name updated created)"));
            Assert.That(result.StandardOutput, Does.EndWith("status\t0\n"));
            Assert.That(result.RequestArguments, Is.Empty);
        }
    }

    /// <summary>Verifies nested administrative notebook completion reaches the provider.</summary>
    [Test]
    public void AdministrativeNotebookCompletion_PassesNestedContextAsData()
    {
        const string value = "team notes.mnote";
        var response = CompletionCandidateProtocol.Serialize(
        [
            new CompletionCandidate(
                CompletionCandidateKind.Notebook,
                value,
                value,
                "ready")
        ]);
        var tokens = new[]
        {
            "mn", "notebooks", "backup", "--notebook", "team"
        };

        var result = RunAdapter(
            response,
            0,
            createProvider: true,
            5,
            tokens);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.RequestArguments, Is.EqualTo(new[]
            {
                "completion", "candidates", "--protocol", "1",
                "--current", "4", "--",
                "mn", "notebooks", "backup", "--notebook", "team"
            }));
            Assert.That(result.StandardOutput, Does.Contain(
                $"candidate\t{value}\t{value} -- ready\n"));
            Assert.That(result.StandardOutput, Does.EndWith("status\t0\n"));
        }
    }

    /// <summary>Verifies administrative static positions never invoke the provider.</summary>
    [Test]
    public void AdministrativeStaticCompletion_DoesNotStartDynamicProvider()
    {
        var create = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            3,
            new[] { "mn", "create", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);
        var restore = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[] { "mn", "notebooks", "restore", "--target", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);
        var migrate = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[]
            {
                "mn", "notebooks", "migrate", "--report-level", string.Empty
            },
            recordStaticSpecifications: true,
            enterDynamicState: false);
        var backup = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            4,
            new[] { "mn", "notebooks", "backup", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(create.StandardOutput, Does.Contain(
                "spec\t_mn_create\t1:notebook:\n"));
            Assert.That(restore.StandardOutput, Does.Contain(
                "--target[New notebook file name in the workspace root; " +
                ".mnote is optional]:notebook:"));
            Assert.That(migrate.StandardOutput, Does.Contain(
                "--report-level[Report detail\\: error, warning (default), " +
                "or info]:level:(error warning info)"));
            Assert.That(backup.StandardOutput, Does.Contain(
                "1:archive:_alternative"));
            Assert.That(
                new[] { create, restore, migrate, backup }
                    .SelectMany(result => result.RequestArguments),
                Is.Empty);
        }
    }

    /// <summary>Verifies page workflow fixed and executable values stay native.</summary>
    [Test]
    public void PageWorkflowStaticCompletion_DoesNotStartDynamicProvider()
    {
        var find = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            4,
            new[] { "mn", "find", "--sort", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);
        var edit = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            4,
            new[] { "mn", "edit", "--editor", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);
        var @new = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            4,
            new[] { "mn", "new", "--editor", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(find.StandardOutput, Does.Contain(
                "--sort[Sort by name or updated; default is name]" +
                ":mode:(name updated)"));
            Assert.That(edit.StandardOutput, Does.Contain(
                "--editor[Use this editor for this invocation]" +
                ":executable:_command_names -e"));
            Assert.That(@new.StandardOutput, Does.Contain(
                "--editor[Use this editor for this invocation]" +
                ":executable:_command_names -e"));
            Assert.That(find.RequestArguments, Is.Empty);
            Assert.That(edit.RequestArguments, Is.Empty);
            Assert.That(@new.RequestArguments, Is.Empty);
        }
    }

    /// <summary>Verifies get output metadata does not start the dynamic provider.</summary>
    [Test]
    public void GetOutputCompletion_DoesNotStartDynamicProvider()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            4,
            new[] { "mn", "get", "page", string.Empty },
            recordStaticSpecifications: true,
            enterDynamicState: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain(
                "spec\t_mn_get\t2:file:->mn_page_name_output\n"));
            Assert.That(result.StandardOutput, Does.Not.Contain("group\t"));
            Assert.That(result.StandardOutput, Does.EndWith("status\t0\n"));
            Assert.That(result.RequestArguments, Is.Empty);
        }
    }

    /// <summary>Verifies get derives the exact page name and then a text suffix.</summary>
    [Test]
    public void GetOutputCompletion_DerivesTwoStageCandidates()
    {
        var first = RunDerivedGetOutput("memo", string.Empty);
        var partial = RunDerivedGetOutput("memo", "mem");
        var mismatch = RunDerivedGetOutput("memo", "mo");
        var patternPrefix = RunDerivedGetOutput("memo", "m*");
        var second = RunDerivedGetOutput("memo", "memo");
        var quoted = RunDerivedGetOutput("team $x 'draft' [1]", string.Empty);
        var hiddenExtension = RunDerivedGetOutput(".env", string.Empty);
        var existingExtension = RunDerivedGetOutput(".env", ".env");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.StandardOutput, Is.EqualTo(
                "suffix\t\n" +
                "candidate\tmemo\n" +
                "status\t0\n"));
            Assert.That(partial.StandardOutput, Is.EqualTo(
                "suffix\t\n" +
                "candidate\tmemo\n" +
                "status\t0\n"));
            Assert.That(mismatch.StandardOutput, Is.EqualTo("status\t0\n"));
            Assert.That(patternPrefix.StandardOutput, Is.EqualTo("status\t0\n"));
            Assert.That(second.StandardOutput, Is.EqualTo(
                "candidate\tmemo.txt\n" +
                "status\t0\n"));
            Assert.That(quoted.StandardOutput, Does.Contain(
                "candidate\tteam $x 'draft' [1]\n"));
            Assert.That(hiddenExtension.StandardOutput, Does.Contain(
                "candidate\t.env\n"));
            Assert.That(existingExtension.StandardOutput,
                Is.EqualTo("status\t0\n"));
        }
    }

    /// <summary>Verifies derived candidates never select existing entries.</summary>
    [Test]
    public void GetOutputCompletion_ExistingCandidateProducesNoCandidate()
    {
        var first = RunDerivedGetOutput(
            "memo",
            string.Empty,
            root => File.WriteAllText(Path.Combine(root, "memo"), "existing"));
        var partial = RunDerivedGetOutput(
            "memo",
            "mem",
            root => File.WriteAllText(Path.Combine(root, "memo"), "existing"));
        var exact = RunDerivedGetOutput(
            "memo",
            "memo",
            root => File.WriteAllText(Path.Combine(root, "memo"), "existing"));
        var text = RunDerivedGetOutput(
            "memo",
            "memo",
            root => File.WriteAllText(Path.Combine(root, "memo.txt"), "existing"));
        var directory = RunDerivedGetOutput(
            "memo",
            string.Empty,
            root => Directory.CreateDirectory(Path.Combine(root, "memo")));
        var danglingLink = RunDerivedGetOutput(
            "memo",
            string.Empty,
            root => File.CreateSymbolicLink(
                Path.Combine(root, "memo"),
                Path.Combine(root, "missing")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.StandardOutput, Is.EqualTo("status\t0\n"));
            Assert.That(partial.StandardOutput, Is.EqualTo("status\t0\n"));
            Assert.That(exact.StandardOutput, Is.EqualTo(
                "candidate\tmemo.txt\n" +
                "status\t0\n"));
            Assert.That(text.StandardOutput, Is.EqualTo("status\t0\n"));
            Assert.That(directory.StandardOutput, Is.EqualTo("status\t0\n"));
            Assert.That(danglingLink.StandardOutput, Is.EqualTo("status\t0\n"));
        }
    }

    /// <summary>Verifies unsafe or nonportable page names retain native path completion.</summary>
    [TestCase(".")]
    [TestCase("..")]
    [TestCase("-memo")]
    [TestCase("path/name")]
    [TestCase(@"path\name")]
    [TestCase("memo.")]
    [TestCase("memo?")]
    [TestCase("memo\"")]
    [TestCase("CON.md")]
    [TestCase("conin$.txt")]
    [TestCase("COM¹.log")]
    public void GetOutputCompletion_UnsafeLeafFallsBackToFiles(string pageName)
    {
        var result = RunDerivedGetOutput(pageName, string.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo("files\nstatus\t0\n"));
            Assert.That(result.RequestArguments, Is.Empty);
        }
    }

    /// <summary>Verifies the final derived leaf respects the portable UTF-8 byte limit.</summary>
    [Test]
    public void GetOutputCompletion_EnforcesFinalUtf8ByteLimit()
    {
        var exactLimitName = new string('a', 251);
        var overLimitName = new string('a', 252);
        var exact = RunDerivedGetOutput(exactLimitName, exactLimitName);
        var over = RunDerivedGetOutput(overLimitName, overLimitName);
        var unicode = new string('日', 84);
        var unicodeOver = RunDerivedGetOutput(unicode, unicode);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exact.StandardOutput, Does.Contain(
                $"candidate\t{exactLimitName}.txt\n"));
            Assert.That(over.StandardOutput, Is.EqualTo("files\nstatus\t0\n"));
            Assert.That(unicodeOver.StandardOutput,
                Is.EqualTo("files\nstatus\t0\n"));
        }
    }

    /// <summary>Verifies two real ZLE Tab presses advance the staged candidate.</summary>
    [Test]
    public void GetOutputCompletion_TwoTabsProduceTextLeafInRealZle()
    {
        var result = RunInteractiveGetOutputCompletion();
        var partial = RunInteractiveGetOutputCompletion(
            "mn get memo mem\t\t\u0018");
        var mismatch = RunInteractiveGetOutputCompletion(
            "mn get memo mo\t\u0018");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo memo.txt "));
            Assert.That(partial.ExitCode, Is.Zero, partial.StandardError);
            Assert.That(partial.StandardError, Is.Empty);
            Assert.That(partial.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo memo.txt "));
            Assert.That(mismatch.ExitCode, Is.Zero, mismatch.StandardError);
            Assert.That(mismatch.StandardError, Is.Empty);
            Assert.That(mismatch.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo mo"));
            Assert.That(mismatch.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn get memo memo"));
        }
    }

    /// <summary>Verifies real ZLE suppresses candidates that already exist.</summary>
    [Test]
    public void GetOutputCompletion_ExistingFilesAreSuppressedInRealZle()
    {
        var first = RunInteractiveGetOutputCompletion(
            "mn get memo \t\u0018",
            root => File.WriteAllText(Path.Combine(root, "memo"), "existing"));
        var partial = RunInteractiveGetOutputCompletion(
            "mn get memo mem\t\u0018",
            root => File.WriteAllText(Path.Combine(root, "memo"), "existing"));
        var exact = RunInteractiveGetOutputCompletion(
            "mn get memo memo\t\u0018",
            root => File.WriteAllText(Path.Combine(root, "memo"), "existing"));
        var text = RunInteractiveGetOutputCompletion(
            "mn get memo memo\t\u0018",
            root => File.WriteAllText(Path.Combine(root, "memo.txt"), "existing"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                new[] { first, partial, exact, text }.Select(result => result.ExitCode),
                Is.All.EqualTo(0));
            Assert.That(
                new[] { first, partial, exact, text }
                    .Select(result => result.StandardError),
                Is.All.EqualTo(string.Empty));
            Assert.That(first.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo "));
            Assert.That(first.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn get memo memo"));
            Assert.That(partial.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo mem"));
            Assert.That(partial.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn get memo memo"));
            Assert.That(exact.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo memo.txt "));
            Assert.That(text.StandardOutput, Does.Contain(
                "MN_RESULT:mn get memo memo"));
            Assert.That(text.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn get memo memo.txt"));
        }
    }

    /// <summary>Verifies actual ZLE provides administrative native paths.</summary>
    [Test]
    public void AdministrativePathCompletion_WorksInRealZle()
    {
        var existingFile = RunInteractiveCompletion(
            "mn notebooks check ex\t\u0018",
            root => File.WriteAllText(
                Path.Combine(root, "existing.mnote"),
                "fixture"));
        var existingDirectory = RunInteractiveCompletion(
            "mn notebooks import sou\t\u0018",
            root =>
            {
                Directory.CreateDirectory(Path.Combine(root, "source"));
                File.WriteAllText(Path.Combine(root, "source.txt"), "fixture");
            });
        var newDirectory = RunInteractiveCompletion(
            "mn notebooks export des\t\u0018",
            root =>
            {
                Directory.CreateDirectory(Path.Combine(root, "destination"));
                File.WriteAllText(Path.Combine(root, "destination.txt"), "fixture");
            });
        var workspace = RunInteractiveCompletion(
            "mn status --workspace wor\t\u0018",
            root =>
            {
                Directory.CreateDirectory(Path.Combine(root, "workspace"));
                File.WriteAllText(Path.Combine(root, "workspace.mnote"), "fixture");
            });
        var fileOnly = RunInteractiveCompletion(
            "mn notebooks import onl\t\u0018",
            root => File.WriteAllText(Path.Combine(root, "only.txt"), "fixture"));
        var notebooksWorkspaceFileOnly = RunInteractiveCompletion(
            "mn notebooks check --workspace admin\t\u0018",
            root => File.WriteAllText(
                Path.Combine(root, "administrative.mnote"),
                "fixture"));
        var catWorkspaceFileOnly = RunInteractiveCompletion(
            "mn cat --workspace catw\t\u0018",
            root => File.WriteAllText(
                Path.Combine(root, "catworkspace.mnote"),
                "fixture"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(existingFile.ExitCode, Is.Zero, existingFile.StandardError);
            Assert.That(existingDirectory.ExitCode, Is.Zero, existingDirectory.StandardError);
            Assert.That(newDirectory.ExitCode, Is.Zero, newDirectory.StandardError);
            Assert.That(workspace.ExitCode, Is.Zero, workspace.StandardError);
            Assert.That(fileOnly.ExitCode, Is.Zero, fileOnly.StandardError);
            Assert.That(
                notebooksWorkspaceFileOnly.ExitCode,
                Is.Zero,
                notebooksWorkspaceFileOnly.StandardError);
            Assert.That(
                catWorkspaceFileOnly.ExitCode,
                Is.Zero,
                catWorkspaceFileOnly.StandardError);
            Assert.That(existingFile.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks check existing.mnote "));
            Assert.That(existingDirectory.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks import source/"));
            Assert.That(newDirectory.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks export destination/"));
            Assert.That(workspace.StandardOutput, Does.Contain(
                "MN_RESULT:mn status --workspace workspace/"));
            Assert.That(fileOnly.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks import onl"));
            Assert.That(fileOnly.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn notebooks import only.txt"));
            Assert.That(notebooksWorkspaceFileOnly.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks check --workspace admin"));
            Assert.That(notebooksWorkspaceFileOnly.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn notebooks check --workspace administrative.mnote"));
            Assert.That(catWorkspaceFileOnly.StandardOutput, Does.Contain(
                "MN_RESULT:mn cat --workspace catw"));
            Assert.That(catWorkspaceFileOnly.StandardOutput, Does.Not.Contain(
                "MN_RESULT:mn cat --workspace catworkspace.mnote"));
        }
    }

    /// <summary>Verifies actual ZLE combines the archive dash with native paths.</summary>
    [Test]
    public void AdministrativeArchiveCompletion_OffersDashInRealZle()
    {
        var backup = RunInteractiveCompletion(
            "mn notebooks backup -- -\t\u0018");
        var restore = RunInteractiveCompletion(
            "mn notebooks restore --target restored -- -\t\u0018");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(backup.ExitCode, Is.Zero, backup.StandardError);
            Assert.That(restore.ExitCode, Is.Zero, restore.StandardError);
            Assert.That(backup.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks backup -- - "));
            Assert.That(restore.StandardOutput, Does.Contain(
                "MN_RESULT:mn notebooks restore --target restored -- - "));
        }
    }

    /// <summary>Verifies corrupt notebook state is a silent zero-candidate result.</summary>
    [Test]
    public void DynamicAdapter_WithCorruptNotebook_PreservesShell()
    {
        var result = RunAdapter(
            string.Empty,
            0,
            createProvider: true,
            5,
            new[] { "mn", "ls", "--notebook", "work", string.Empty },
            useRealProvider: true,
            realProviderDeadlineMilliseconds: 2000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(result.StandardOutput, Is.EqualTo("status\t1\n"));
        }
    }

    static TestCaseData InvalidResponse(string response, string name) =>
        new(response) { TestName = $"DynamicAdapter_Invalid{name}_DiscardsAll" };

    static AdapterResult RunAdapter(
        string response,
        int providerExitCode,
        bool createProvider,
        int current,
        IReadOnlyList<string> tokens,
        bool useRealProvider = false,
        int? realProviderDeadlineMilliseconds = null,
        int? generatedDeadlineMilliseconds = null,
        string? groupFormat = null,
        Action<string>? configureRealWorkspace = null,
        bool recordStaticSpecifications = false,
        bool enterDynamicState = true,
        bool enterDerivedState = false,
        string? derivedPageName = null,
        string? derivedPrefix = null,
        Action<string>? configureWorkingDirectory = null)
    {
        var zshPath = FindZsh();
        if (OperatingSystem.IsWindows())
            Assert.Ignore("Actual zsh verification runs on supported Unix hosts.");
        Assert.That(
            zshPath,
            Is.Not.Null,
            "zsh is required for actual shell completion verification.");

        var root = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.ZshCompletionTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var completionPath = Path.Combine(root, "_mn");
            var driverPath = Path.Combine(root, "driver.zsh");
            var responsePath = Path.Combine(root, "response.txt");
            var requestPath = Path.Combine(root, "request.txt");
            File.WriteAllText(
                completionPath,
                GenerateProductionScript(generatedDeadlineMilliseconds),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.WriteAllText(
                driverPath,
                DriverScript,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.WriteAllText(
                responsePath,
                response,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            configureWorkingDirectory?.Invoke(root);
            if (useRealProvider)
            {
                if (configureRealWorkspace is null)
                {
                    File.WriteAllText(
                        Path.Combine(root, "work.mnote"),
                        "not a SQLite database",
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                }
                else
                {
                    configureRealWorkspace(root);
                }
            }

            if (createProvider)
            {
                var providerPath = Path.Combine(root, "mn");
                File.WriteAllText(
                    providerPath,
                    useRealProvider ? RealProviderScript : ProviderScript,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(
                        providerPath,
                        UnixFileMode.UserRead |
                        UnixFileMode.UserWrite |
                        UnixFileMode.UserExecute);
                }
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = zshPath!,
                WorkingDirectory = root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add(driverPath);
            startInfo.ArgumentList.Add(current.ToString());
            foreach (var token in tokens)
                startInfo.ArgumentList.Add(token);
            startInfo.Environment["PATH"] = useRealProvider
                ? root + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
                : root;
            startInfo.Environment["MN_TEST_COMPLETION_SCRIPT"] = completionPath;
            startInfo.Environment["MN_TEST_RESPONSE"] = responsePath;
            startInfo.Environment["MN_TEST_REQUEST_LOG"] = requestPath;
            startInfo.Environment["MN_TEST_EXIT_CODE"] = providerExitCode.ToString();
            startInfo.Environment["MN_TEST_COMMAND"] = tokens.FirstOrDefault(
                token => token is
                    "create" or "use" or "status" or "notebooks" or
                    "ls" or "cat" or "find" or "edit" or
                    "new" or "rename" or "delete" or "put" or "get" or
                    "tags") ?? "use";
            if (tokens.Contains("notebooks"))
            {
                var notebooksIndex = Array.IndexOf(tokens.ToArray(), "notebooks");
                startInfo.Environment["MN_TEST_NOTEBOOK_COMMAND"] =
                    notebooksIndex >= 0 && notebooksIndex + 1 < tokens.Count
                        ? tokens[notebooksIndex + 1]
                        : "list";
            }
            if (tokens.Contains("tags"))
            {
                var tagsIndex = Array.IndexOf(tokens.ToArray(), "tags");
                startInfo.Environment["MN_TEST_TAG_COMMAND"] =
                    tagsIndex >= 0 && tagsIndex + 1 < tokens.Count
                        ? tokens[tagsIndex + 1]
                        : "list";
            }
            if (recordStaticSpecifications)
                startInfo.Environment["MN_TEST_RECORD_STATIC"] = "1";
            if (enterDynamicState)
                startInfo.Environment["MN_TEST_ENTER_DYNAMIC"] = "1";
            if (enterDerivedState)
            {
                startInfo.Environment["MN_TEST_ENTER_DERIVED"] = "1";
                startInfo.Environment["MN_TEST_PAGE_NAME"] = derivedPageName ?? string.Empty;
                startInfo.Environment["MN_TEST_DERIVED_PREFIX"] = derivedPrefix ?? string.Empty;
            }
            if (useRealProvider)
            {
                startInfo.Environment["MN_TEST_DOTNET_HOST"] =
                    Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
                startInfo.Environment["MN_TEST_CLI_ASSEMBLY"] = GetCliAssemblyPath();
                if (realProviderDeadlineMilliseconds.HasValue)
                {
                    startInfo.Environment["MN_TEST_QUERY_DEADLINE_MS"] =
                        realProviderDeadlineMilliseconds.Value.ToString();
                }
            }
            if (groupFormat is not null)
                startInfo.Environment["MN_TEST_GROUP_FORMAT"] = groupFormat;

            using var process = Process.Start(startInfo) ??
                throw new InvalidOperationException("zsh could not be started.");
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(ProcessTimeout))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("The zsh adapter test timed out.");
            }

            return new AdapterResult(
                process.ExitCode,
                standardOutput.GetAwaiter().GetResult(),
                standardError.GetAwaiter().GetResult(),
                File.Exists(requestPath)
                    ? File.ReadAllLines(requestPath, Encoding.UTF8)
                    : Array.Empty<string>());
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    static string? FindZsh()
    {
        if (OperatingSystem.IsWindows())
            return null;

        return new[] { "/usr/bin/zsh", "/bin/zsh" }
            .FirstOrDefault(File.Exists);
    }

    static AdapterResult RunDerivedGetOutput(
        string pageName,
        string prefix,
        Action<string>? configureWorkingDirectory = null) =>
        RunAdapter(
            string.Empty,
            0,
            createProvider: false,
            4,
            new[] { "mn", "get", pageName, prefix },
            enterDynamicState: false,
            enterDerivedState: true,
            derivedPageName: pageName,
            derivedPrefix: prefix,
            configureWorkingDirectory: configureWorkingDirectory);

    static AdapterResult RunInteractiveGetOutputCompletion(
        string input = "mn get memo \t\t\u0018",
        Action<string>? configureWorkingDirectory = null) =>
        RunInteractiveCompletion(input, configureWorkingDirectory);

    static AdapterResult RunInteractiveCompletion(
        string input,
        Action<string>? configureWorkingDirectory = null)
    {
        var zshPath = FindZsh();
        if (OperatingSystem.IsWindows())
            Assert.Ignore("Actual zsh verification runs on supported Unix hosts.");
        Assert.That(
            zshPath,
            Is.Not.Null,
            "zsh is required for actual shell completion verification.");

        var root = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.ZshZleTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var completionPath = Path.Combine(root, "_mn");
            var driverPath = Path.Combine(root, "driver.zsh");
            File.WriteAllText(
                completionPath,
                GenerateProductionScript(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.WriteAllText(
                driverPath,
                InteractiveDriverScript,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            configureWorkingDirectory?.Invoke(root);

            var startInfo = new ProcessStartInfo
            {
                FileName = zshPath!,
                WorkingDirectory = root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add(driverPath);
            startInfo.Environment["MN_TEST_ZSH"] = zshPath!;
            startInfo.Environment["MN_TEST_COMPLETION_SCRIPT"] = completionPath;
            startInfo.Environment["MN_TEST_INPUT"] = input;

            using var process = Process.Start(startInfo) ??
                throw new InvalidOperationException("zsh could not be started.");
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(ProcessTimeout))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("The interactive zsh test timed out.");
            }

            return new AdapterResult(
                process.ExitCode,
                standardOutput.GetAwaiter().GetResult(),
                standardError.GetAwaiter().GetResult(),
                Array.Empty<string>());
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    static string GenerateProductionScript(int? queryDeadlineMilliseconds = null)
    {
        var tree = CliCommandTreeFactory.Create(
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
        return ZshCompletionGenerator.Generate(
            tree.RootCommand,
            tree.Metadata,
            queryDeadlineMilliseconds);
    }

    static string GetCliAssemblyPath() =>
        Assembly.GetExecutingAssembly()
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "CliAssemblyPath")
            .Value ?? throw new InvalidOperationException(
                "The CLI assembly path is unavailable.");

    static void ConfigurePilotWorkspace(string root)
    {
        var databasePath = Path.Combine(root, "work.mnote");
        var created = NotebookApplication.CreateAsync(
                new NotebookCreateRequest(databasePath, "Work"))
            .GetAwaiter()
            .GetResult();
        Assert.That(created.IsSuccess, Is.True, created.Failure?.Message);
        created.Value!.DisposeAsync().AsTask().GetAwaiter().GetResult();
        SchemaV2TestNotebook.InsertPageAsync(
                databasePath,
                Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"),
                "project-*",
                "body")
            .GetAwaiter()
            .GetResult();
    }

    static void ConfigurePageWorkflowWorkspace(string root)
    {
        ConfigurePilotWorkspace(root);
        SchemaV2TestNotebook.CreatePageAsync(
                Path.Combine(root, "work.mnote"),
                "tag-source",
                tags: ["project-*"])
            .GetAwaiter()
            .GetResult();
    }

    static void ConfigureTagSingleFileWorkspace(string root)
    {
        var databasePath = Path.Combine(root, "work.mnote");
        var created = NotebookApplication.CreateAsync(
                new NotebookCreateRequest(databasePath, "Work"))
            .GetAwaiter()
            .GetResult();
        Assert.That(created.IsSuccess, Is.True, created.Failure?.Message);
        created.Value!.DisposeAsync().AsTask().GetAwaiter().GetResult();
        SchemaV2TestNotebook.CreatePageAsync(
                databasePath,
                "project",
                "body",
                tags: ["active", "common"])
            .GetAwaiter()
            .GetResult();
        SchemaV2TestNotebook.CreatePageAsync(
                databasePath,
                "other",
                tags: ["common", "review"])
            .GetAwaiter()
            .GetResult();
    }

    const string ProviderScript = """
        #!/bin/sh
        : > "$MN_TEST_REQUEST_LOG"
        for argument in "$@"; do
          printf '%s\n' "$argument" >> "$MN_TEST_REQUEST_LOG"
        done
        /bin/cat "$MN_TEST_RESPONSE"
        exit "$MN_TEST_EXIT_CODE"
        """;

    const string RealProviderScript = """
        #!/bin/sh
        if [ -n "$MN_TEST_QUERY_DEADLINE_MS" ]; then
          command_name=$1
          subcommand_name=$2
          shift 2
          exec "$MN_TEST_DOTNET_HOST" "$MN_TEST_CLI_ASSEMBLY" \
            "$command_name" "$subcommand_name" \
            --query-deadline-ms "$MN_TEST_QUERY_DEADLINE_MS" "$@"
        fi
        exec "$MN_TEST_DOTNET_HOST" "$MN_TEST_CLI_ASSEMBLY" "$@"
        """;

    const string DriverScript = """
        fpath=("${MN_TEST_COMPLETION_SCRIPT:h}" $fpath)
        autoload -Uz _mn

        if [[ -n ${MN_TEST_GROUP_FORMAT+x} ]]; then
          zstyle ':completion:*:descriptions' format "$MN_TEST_GROUP_FORMAT"
        fi

        _arguments() {
          if [[ -n ${MN_TEST_RECORD_STATIC+x} ]]; then
            local specification
            for specification in "$@"; do
              print -r -- $'spec\t'"${funcstack[2]}"$'\t'"$specification"
            done
          fi
          case ${funcstack[2]} in
            _mn)
              state=arguments
              line=($MN_TEST_COMMAND)
              ;;
            _mn_tags)
              state=arguments
              line=($MN_TEST_TAG_COMMAND)
              ;;
            _mn_notebooks)
              state=arguments
              line=($MN_TEST_NOTEBOOK_COMMAND)
              ;;
            _mn_get)
              if [[ -n ${MN_TEST_ENTER_DERIVED+x} ]]; then
                state=mn_page_name_output
                line=("$MN_TEST_PAGE_NAME")
                PREFIX=$MN_TEST_DERIVED_PREFIX
              elif [[ -n ${MN_TEST_ENTER_DYNAMIC+x} ]]; then
                state=mn_dynamic
              fi
              ;;
            _mn_use|_mn_ls|_mn_cat|_mn_find|_mn_edit|_mn_new|_mn_rename|_mn_delete|_mn_put|_mn_notebooks_backup|_mn_notebooks_import|_mn_notebooks_export|_mn_notebooks_metadata|_mn_tags_list|_mn_tags_show|_mn_tags_add|_mn_tags_remove|_mn_tags_replace|_mn_tags_clear)
              [[ -n ${MN_TEST_ENTER_DYNAMIC+x} ]] && state=mn_dynamic
              ;;
          esac
        }

        _describe() {
          return 0
        }

        compadd() {
          local group explanation display_name suffix
          local -i suffix_set=0
          local -a values displays
          while (( $# )); do
            case $1 in
              -V)
                group=$2
                shift 2
                ;;
              -d)
                display_name=$2
                shift 2
                ;;
              -X)
                explanation=$2
                shift 2
                ;;
              -S)
                suffix=$2
                suffix_set=1
                shift 2
                ;;
              --)
                shift
                values=("$@")
                break
                ;;
              *)
                shift
                ;;
            esac
          done
          if [[ -n ${MN_TEST_ENTER_DERIVED+x} ]]; then
            (( suffix_set )) && print -r -- $'suffix\t'"$suffix"
            local value
            for value in "${values[@]}"; do
              print -r -- $'candidate\t'"$value"
            done
            return 0
          fi
          displays=("${(@P)display_name}")
          print -r -- $'group\t'"$group"
          print -r -- $'explanation\t'"$explanation"
          local -i index
          for (( index = 1; index <= ${#values}; index++ )); do
            print -r -- $'candidate\t'"$values[index]"$'\t'"$displays[index]"
          done
        }

        _files() {
          print -r -- files
          return 0
        }

        mn() {
          print -r -- function-called
          return 99
        }

        local current=$1
        shift
        words=("$@")
        CURRENT=$current
        _mn
        print -r -- $'status\t'"$?"
        exit 0
        """;

    const string InteractiveDriverScript = """
        zmodload zsh/zpty || exit 1
        zpty mn_test_shell "$MN_TEST_ZSH" -f || exit 1
        zpty -w mn_test_shell 'PS1="MN_PROMPT>"'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w mn_test_shell 'fpath=("${MN_TEST_COMPLETION_SCRIPT:h}" $fpath)'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w mn_test_shell 'autoload -Uz compinit && compinit -u -D'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w mn_test_shell 'autoload -Uz _mn'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w mn_test_shell 'mn_dump_buffer() { print -r -- "MN_RESULT:$BUFFER"; zle .send-break }'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w mn_test_shell 'zle -N mn_dump_buffer'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w mn_test_shell 'bindkey "^X" mn_dump_buffer'
        zpty -r -m mn_test_shell setup '*MN_PROMPT>*' || exit 1
        zpty -w -n mn_test_shell "$MN_TEST_INPUT"
        zpty -r -m mn_test_shell result '*MN_RESULT:*MN_PROMPT>*' || exit 1
        print -r -- "$result"
        zpty -d mn_test_shell
        """;

    sealed record AdapterResult(
        int ExitCode,
        string StandardOutput,
        string StandardError,
        IReadOnlyList<string> RequestArguments);
}
