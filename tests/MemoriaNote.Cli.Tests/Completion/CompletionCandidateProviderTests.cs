using MemoriaNote.Cli.Commands;
using MemoriaNote.Cli.Completion;
using MemoriaNote.Cli.Operations;
using MemoriaNote.Application;
using MemoriaNote.Domain;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Completion;

/// <summary>Verifies provider dispatch, bounds, and soft-failure behavior.</summary>
[TestFixture]
public sealed class CompletionCandidateProviderTests
{
    /// <summary>Verifies use completion queries the effective workspace with fixed bounds.</summary>
    [Test]
    public async Task QueryAsync_UseNotebook_MapsReadOnlyCandidates()
    {
        var operations = new RecordingReadOperations(
        [
            new CompletionNotebookCandidate("alpha.mnote"),
            new CompletionNotebookCandidate("archive.mnote")
        ]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "use", "--workspace", "/notes", "a"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.CallCount, Is.EqualTo(1));
            Assert.That(operations.Target?.CurrentDirectory, Is.EqualTo("/current"));
            Assert.That(operations.Target?.WorkspaceOverride, Is.EqualTo("/notes"));
            Assert.That(operations.Prefix, Is.EqualTo("a"));
            Assert.That(operations.Limit,
                Is.EqualTo(CompletionCandidateProtocol.MaximumCandidateCount));
            Assert.That(operations.Deadline,
                Is.EqualTo(CompletionCandidateProvider.DefaultDeadline));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "alpha.mnote", "archive.mnote" }));
            Assert.That(candidates.Select(candidate => candidate.Description),
                Is.EqualTo(new[] { string.Empty, string.Empty }));
        }
    }

    /// <summary>Verifies ls notebook completion reuses workspace discovery.</summary>
    [Test]
    public async Task QueryAsync_LsNotebook_MapsWorkspaceCandidates()
    {
        var operations = new RecordingReadOperations(
        [
            new CompletionNotebookCandidate("alpha.mnote")
        ]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "ls", "--notebook", "a"],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.NotebookCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("a"));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "alpha.mnote" }));
        }
    }

    /// <summary>Verifies ls page completion decodes prefixes and exact-escapes results.</summary>
    [Test]
    public async Task QueryAsync_LsPagePattern_MapsFilteredExactPatterns()
    {
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(
                    "01234567-89ab-cdef-0123-456789abcdef",
                    "project-*"),
                new CompletionPageCandidate(
                    "89abcdef-0123-4567-89ab-cdef01234567",
                    @"project[1]\draft?")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            [
                "mn", "--workspace", "/notes", "ls",
                "--notebook", "work", "--tag", "active",
                "--tag", "project-*", @"project\*"
            ],
            currentIndex: 10,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.Target?.WorkspaceOverride, Is.EqualTo("/notes"));
            Assert.That(operations.Target?.NotebookOverride, Is.EqualTo("work"));
            Assert.That(operations.Prefix, Is.EqualTo("project*"));
            Assert.That(operations.PrefixKind,
                Is.EqualTo(NotebookPageCandidatePrefixKind.Name));
            Assert.That(operations.TagFilter?.Patterns,
                Is.EqualTo(new[] { "active", "project-*" }));
            Assert.That(operations.TagFilter?.Untagged, Is.False);
            Assert.That(operations.Limit,
                Is.EqualTo(CompletionCandidateProtocol.MaximumCandidateCount));
            Assert.That(operations.Deadline,
                Is.EqualTo(CompletionCandidateProvider.DefaultDeadline));
            Assert.That(candidates.Select(candidate => candidate.Kind),
                Is.All.EqualTo(CompletionCandidateKind.PageNamePattern));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[]
                {
                    @"project-\*",
                    @"project\[1\]\\draft\?"
                }));
            Assert.That(candidates.Select(candidate => candidate.Display),
                Is.EqualTo(new[] { "project-*", @"project[1]\draft?" }));
            Assert.That(candidates.Select(candidate => candidate.Description),
                Is.EqualTo(new[] { "01234567", "89abcdef" }));
        }
    }

    /// <summary>Verifies ls page completion carries the untagged condition.</summary>
    [Test]
    public async Task QueryAsync_LsPagePattern_CarriesUntaggedFilter()
    {
        var operations = new RecordingReadOperations([])
        {
            PageResult = []
        };
        var provider = CreateProvider(operations);

        await provider.QueryAsync(
            "/current",
            ["mn", "ls", "--untagged", string.Empty],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.TagFilter?.Patterns, Is.Empty);
            Assert.That(operations.TagFilter?.Untagged, Is.True);
        }
    }

    /// <summary>Verifies ls tag completion returns exact tag patterns.</summary>
    [Test]
    public async Task QueryAsync_LsTagPattern_MapsCatalogLabels()
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult =
            [
                new CompletionTagCandidate("project-*"),
                new CompletionTagCandidate(@"project[1]\draft?")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "ls", "--notebook", "work", "--tag", @"project\*"],
            currentIndex: 5,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.EqualTo(1));
            Assert.That(operations.Target?.NotebookOverride, Is.EqualTo("work"));
            Assert.That(operations.Prefix, Is.EqualTo("project*"));
            Assert.That(operations.Limit,
                Is.EqualTo(CompletionCandidateProtocol.MaximumCandidateCount));
            Assert.That(operations.Deadline,
                Is.EqualTo(CompletionCandidateProvider.DefaultDeadline));
            Assert.That(candidates.Select(candidate => candidate.Kind),
                Is.All.EqualTo(CompletionCandidateKind.TagPattern));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[]
                {
                    @"project-\*",
                    @"project\[1\]\\draft\?"
                }));
            Assert.That(candidates.Select(candidate => candidate.Display),
                Is.EqualTo(new[] { "project-*", @"project[1]\draft?" }));
        }
    }

    /// <summary>Verifies cat notebook completion reuses workspace discovery.</summary>
    [Test]
    public async Task QueryAsync_CatNotebook_MapsWorkspaceCandidates()
    {
        var operations = new RecordingReadOperations(
        [
            new CompletionNotebookCandidate("alpha.mnote")
        ]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "cat", "--notebook", "a"],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.NotebookCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("a"));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "alpha.mnote" }));
        }
    }

    /// <summary>Verifies page workflow notebook options reuse workspace discovery.</summary>
    [TestCase("find")]
    [TestCase("edit")]
    [TestCase("new")]
    [TestCase("rename")]
    [TestCase("delete")]
    public async Task QueryAsync_PageWorkflowNotebook_MapsWorkspaceCandidates(
        string command)
    {
        var operations = new RecordingReadOperations(
        [
            new CompletionNotebookCandidate("alpha.mnote")
        ]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", command, "--notebook", "a"],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.NotebookCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("a"));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "alpha.mnote" }));
        }
    }

    /// <summary>Verifies find name completion uses exact patterns and tag filters.</summary>
    [Test]
    public async Task QueryAsync_FindPagePattern_MapsFilteredExactPatterns()
    {
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(
                    "01234567-89ab-cdef-0123-456789abcdef",
                    "project-*")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "find", "keyword", "--tag", "active", "--name", "pro"],
            currentIndex: 6,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("pro"));
            Assert.That(operations.PrefixKind,
                Is.EqualTo(NotebookPageCandidatePrefixKind.Name));
            Assert.That(operations.TagFilter?.Patterns,
                Is.EqualTo(new[] { "active" }));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.PageNamePattern));
            Assert.That(candidates[0].Value, Is.EqualTo(@"project-\*"));
            Assert.That(candidates[0].Display, Is.EqualTo("project-*"));
        }
    }

    /// <summary>Verifies cat page names remain literal and carry tag filters.</summary>
    [Test]
    public async Task QueryAsync_CatPageName_MapsFilteredExactNames()
    {
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(
                    "01234567-89ab-cdef-0123-456789abcdef",
                    "project-*")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "cat", "--tag", "active", "project-*"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("project-*"));
            Assert.That(operations.PrefixKind,
                Is.EqualTo(NotebookPageCandidatePrefixKind.Name));
            Assert.That(operations.TagFilter?.Patterns,
                Is.EqualTo(new[] { "active" }));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.PageName));
            Assert.That(candidates[0].Value, Is.EqualTo("project-*"));
            Assert.That(candidates[0].Display, Is.EqualTo("project-*"));
            Assert.That(candidates[0].Description, Is.EqualTo("01234567"));
        }
    }

    /// <summary>Verifies exact page workflow targets share literal page candidates.</summary>
    [TestCase("edit")]
    [TestCase("rename")]
    [TestCase("delete")]
    public async Task QueryAsync_PageWorkflowName_MapsFilteredExactNames(
        string command)
    {
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(
                    "01234567-89ab-cdef-0123-456789abcdef",
                    "project-*")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", command, "--tag", "active", "pro"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("pro"));
            Assert.That(operations.TagFilter?.Patterns,
                Is.EqualTo(new[] { "active" }));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.PageName));
            Assert.That(candidates[0].Value, Is.EqualTo("project-*"));
        }
    }

    /// <summary>Verifies cat Page IDs are complete and carry the untagged filter.</summary>
    [Test]
    public async Task QueryAsync_CatPageId_MapsCompleteIds()
    {
        const string pageId = "01234567-89ab-cdef-0123-456789abcdef";
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(pageId, "project")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "cat", "--untagged", "--id", "0123"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("0123"));
            Assert.That(operations.PrefixKind,
                Is.EqualTo(NotebookPageCandidatePrefixKind.PageId));
            Assert.That(operations.TagFilter?.Patterns, Is.Empty);
            Assert.That(operations.TagFilter?.Untagged, Is.True);
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.PageId));
            Assert.That(candidates[0].Value, Is.EqualTo(pageId));
            Assert.That(candidates[0].Display, Is.EqualTo(pageId));
            Assert.That(candidates[0].Description, Is.EqualTo("project"));
        }
    }

    /// <summary>Verifies exact page workflow selectors share complete Page IDs.</summary>
    [TestCase("edit")]
    [TestCase("rename")]
    [TestCase("delete")]
    public async Task QueryAsync_PageWorkflowId_MapsCompleteIds(string command)
    {
        const string pageId = "01234567-89ab-cdef-0123-456789abcdef";
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(pageId, "project")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", command, "--untagged", "--id", "0123"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.PrefixKind,
                Is.EqualTo(NotebookPageCandidatePrefixKind.PageId));
            Assert.That(operations.TagFilter?.Untagged, Is.True);
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.PageId));
            Assert.That(candidates[0].Value, Is.EqualTo(pageId));
        }
    }

    /// <summary>Verifies cat tag completion returns exact tag patterns.</summary>
    [Test]
    public async Task QueryAsync_CatTagPattern_MapsCatalogLabels()
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult =
            [
                new CompletionTagCandidate("project-*")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "cat", "--tag", "project"],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("project"));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.TagPattern));
            Assert.That(candidates[0].Value, Is.EqualTo(@"project-\*"));
            Assert.That(candidates[0].Display, Is.EqualTo("project-*"));
        }
    }

    /// <summary>Verifies page workflow filters share exact tag patterns.</summary>
    [TestCase("find")]
    [TestCase("edit")]
    [TestCase("rename")]
    [TestCase("delete")]
    public async Task QueryAsync_PageWorkflowTagPattern_MapsCatalogLabels(
        string command)
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult =
            [
                new CompletionTagCandidate("project-*")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", command, "--tag", "project"],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.EqualTo(1));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.TagPattern));
            Assert.That(candidates[0].Value, Is.EqualTo(@"project-\*"));
        }
    }

    /// <summary>Verifies new returns literal catalog labels not already specified.</summary>
    [Test]
    public async Task QueryAsync_NewTagLabel_ExcludesSpecifiedLabels()
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult =
            [
                new CompletionTagCandidate("project"),
                new CompletionTagCandidate("project-*")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "new", "page", "--tag", "project", "--tag", "pro"],
            currentIndex: 6,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("pro"));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.TagLabel));
            Assert.That(candidates[0].Value, Is.EqualTo("project-*"));
            Assert.That(candidates[0].Display, Is.EqualTo("project-*"));
        }
    }

    /// <summary>Verifies get page names carry tag filters and use exact values.</summary>
    [Test]
    public async Task QueryAsync_GetPageName_MapsFilteredExactNames()
    {
        var operations = new RecordingReadOperations([])
        {
            PageResult =
            [
                new CompletionPageCandidate(
                    "01234567-89ab-cdef-0123-456789abcdef",
                    "project")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "get", "--tag", "active", "pro"],
            currentIndex: 4,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.PageCallCount, Is.EqualTo(1));
            Assert.That(operations.Prefix, Is.EqualTo("pro"));
            Assert.That(operations.TagFilter?.Patterns,
                Is.EqualTo(new[] { "active" }));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "project" }));
        }
    }

    /// <summary>Verifies tag list patterns use exact escaped catalog labels.</summary>
    [Test]
    public async Task QueryAsync_TagsListPattern_MapsCatalogLabels()
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult = [new CompletionTagCandidate("project-*")]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "tags", "list", "project"],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.EqualTo(1));
            Assert.That(candidates, Has.Count.EqualTo(1));
            Assert.That(candidates[0].Kind,
                Is.EqualTo(CompletionCandidateKind.TagPattern));
            Assert.That(candidates[0].Value, Is.EqualTo(@"project-\*"));
        }
    }

    /// <summary>Verifies put and replace use catalog labels minus prior inputs.</summary>
    [TestCase(new[] { "mn", "put", "file.txt", "--tag", "used", "--tag", "pro" }, 6)]
    [TestCase(new[] { "mn", "tags", "replace", "page", "--tag", "used", "--tag", "pro" }, 7)]
    public async Task QueryAsync_CatalogTagLabel_ExcludesSpecifiedLabels(
        string[] tokens,
        int currentIndex)
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult =
            [
                new CompletionTagCandidate("used"),
                new CompletionTagCandidate("project")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            tokens,
            currentIndex,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.EqualTo(1));
            Assert.That(operations.MutationTagCallCount, Is.Zero);
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "project" }));
        }
    }

    /// <summary>Verifies add and remove use the resolved target-specific set.</summary>
    [TestCase("add", NotebookPageTagMutationKind.Add)]
    [TestCase("remove", NotebookPageTagMutationKind.Remove)]
    public async Task QueryAsync_TagMutation_UsesResolvedTargetSet(
        string command,
        NotebookPageTagMutationKind expectedKind)
    {
        var operations = new RecordingReadOperations([])
        {
            MutationTagResult =
            [
                new CompletionTagCandidate("used"),
                new CompletionTagCandidate("project")
            ]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            [
                "mn", "tags", command, "target", "--tag", "used",
                "--tag", "pro"
            ],
            currentIndex: 7,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.TagCallCount, Is.Zero);
            Assert.That(operations.MutationTagCallCount, Is.EqualTo(1));
            Assert.That(operations.Selector?.Name, Is.EqualTo("target"));
            Assert.That(operations.MutationKind, Is.EqualTo(expectedKind));
            Assert.That(operations.Prefix, Is.EqualTo("pro"));
            Assert.That(candidates.Select(candidate => candidate.Value),
                Is.EqualTo(new[] { "project" }));
        }
    }

    /// <summary>Verifies mutation candidates accept a resolved Page ID target.</summary>
    [Test]
    public async Task QueryAsync_TagMutationId_UsesNormalizedSelector()
    {
        var operations = new RecordingReadOperations([])
        {
            MutationTagResult = []
        };
        var provider = CreateProvider(operations);

        await provider.QueryAsync(
            "/current",
            ["mn", "tags", "remove", "--id", "ABCDEF12", "--tag", string.Empty],
            currentIndex: 6,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(operations.MutationTagCallCount, Is.EqualTo(1));
            Assert.That(operations.Selector?.PageIdPrefix, Is.EqualTo("abcdef12"));
        }
    }

    /// <summary>Verifies unresolved mutation targets do not fall back to the catalog.</summary>
    [TestCase(new[] { "mn", "tags", "add", "--tag", "pro" }, 4)]
    [TestCase(new[] { "mn", "tags", "remove", "--id", "ab", "--tag", "pro" }, 6)]
    public async Task QueryAsync_UnresolvedTagMutation_ReturnsNoCandidates(
        string[] tokens,
        int currentIndex)
    {
        var operations = new RecordingReadOperations([])
        {
            TagResult = [new CompletionTagCandidate("project")],
            MutationTagResult = [new CompletionTagCandidate("project")]
        };
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            tokens,
            currentIndex,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates, Is.Empty);
            Assert.That(operations.TagCallCount, Is.Zero);
            Assert.That(operations.MutationTagCallCount, Is.Zero);
        }
    }

    /// <summary>Verifies explicit globs preserve free pattern input without reads.</summary>
    [TestCase("page-*", false)]
    [TestCase("tag?", true)]
    [TestCase("[ab]", false)]
    [TestCase("trailing\\", true)]
    public async Task QueryAsync_LsExplicitOrInvalidGlob_DoesNotReadState(
        string prefix,
        bool tagContext)
    {
        var operations = new RecordingReadOperations([]);
        var provider = CreateProvider(operations);
        var tokens = tagContext
            ? new[] { "mn", "ls", "--tag", prefix }
            : new[] { "mn", "ls", prefix };

        var candidates = await provider.QueryAsync(
            "/current",
            tokens,
            currentIndex: tokens.Length - 1,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates, Is.Empty);
            Assert.That(operations.PageCallCount, Is.Zero);
            Assert.That(operations.TagCallCount, Is.Zero);
        }
    }

    /// <summary>Verifies new-value contexts return a complete empty result.</summary>
    [Test]
    public async Task QueryAsync_NewPageName_DoesNotReadState()
    {
        var operations = new RecordingReadOperations([]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "new", "pa"],
            currentIndex: 2,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates, Is.Empty);
            Assert.That(operations.CallCount, Is.Zero);
        }
    }

    /// <summary>Verifies contradictory input does not reach read operations.</summary>
    [Test]
    public async Task QueryAsync_InvalidContext_DoesNotReadState()
    {
        var operations = new RecordingReadOperations([]);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "use", "--root", string.Empty],
            currentIndex: 3,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(candidates, Is.Empty);
            Assert.That(operations.CallCount, Is.Zero);
        }
    }

    /// <summary>Verifies typed read failures become a soft empty result.</summary>
    [Test]
    public async Task QueryAsync_ReadFailure_ReturnsNoCandidates()
    {
        var operations = new RecordingReadOperations(result: null);
        var provider = CreateProvider(operations);

        var candidates = await provider.QueryAsync(
            "/current",
            ["mn", "use", string.Empty],
            currentIndex: 2,
            CancellationToken.None);

        Assert.That(candidates, Is.Empty);
    }

    /// <summary>Verifies caller cancellation is not converted into a soft result.</summary>
    [Test]
    public void QueryAsync_CallerCancellation_Propagates()
    {
        var operations = new RecordingReadOperations([])
        {
            ThrowCancellation = true
        };
        var provider = CreateProvider(operations);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(
            async () => await provider.QueryAsync(
                "/current",
                ["mn", "use", string.Empty],
                currentIndex: 2,
                cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private static CompletionCandidateProvider CreateProvider(
        ICompletionReadOperations operations)
    {
        var tree = CliCommandTreeFactory.Create(
            () => throw new InvalidOperationException(
                "Candidate lookup must not create command handlers."));
        return new CompletionCandidateProvider(
            new CompletionContextResolver(tree.RootCommand, tree.Metadata),
            operations);
    }

    private sealed class RecordingReadOperations : ICompletionReadOperations
    {
        private readonly IReadOnlyList<CompletionNotebookCandidate>? _result;

        internal RecordingReadOperations(
            IReadOnlyList<CompletionNotebookCandidate>? result)
        {
            _result = result;
        }

        internal int CallCount { get; private set; }

        internal int NotebookCallCount { get; private set; }

        internal int PageCallCount { get; private set; }

        internal int TagCallCount { get; private set; }

        internal int MutationTagCallCount { get; private set; }

        internal InvocationTargetRequest? Target { get; private set; }

        internal string? Prefix { get; private set; }

        internal int Limit { get; private set; }

        internal TimeSpan Deadline { get; private set; }

        internal NotebookPageTagFilter? TagFilter { get; private set; }

        internal NotebookPageCandidatePrefixKind? PrefixKind { get; private set; }

        internal PageSelector? Selector { get; private set; }

        internal NotebookPageTagMutationKind? MutationKind { get; private set; }

        internal IReadOnlyList<CompletionPageCandidate>? PageResult { get; init; }

        internal IReadOnlyList<CompletionTagCandidate>? TagResult { get; init; }

        internal IReadOnlyList<CompletionTagCandidate>? MutationTagResult { get; init; }

        internal bool ThrowCancellation { get; init; }

        public Task<IReadOnlyList<CompletionNotebookCandidate>?>
            QueryWorkspaceNotebooksAsync(
                InvocationTargetRequest targetRequest,
                string prefix,
                int limit,
                TimeSpan deadline,
                CancellationToken cancellationToken)
        {
            CallCount++;
            NotebookCallCount++;
            Target = targetRequest;
            Prefix = prefix;
            Limit = limit;
            Deadline = deadline;
            if (ThrowCancellation)
                cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_result);
        }

        public Task<IReadOnlyList<CompletionPageCandidate>?> QueryPagesAsync(
            InvocationTargetRequest targetRequest,
            string prefix,
            NotebookPageCandidatePrefixKind prefixKind,
            NotebookPageTagFilter? tagFilter,
            int limit,
            TimeSpan deadline,
            CancellationToken cancellationToken)
        {
            CallCount++;
            PageCallCount++;
            Target = targetRequest;
            Prefix = prefix;
            PrefixKind = prefixKind;
            TagFilter = tagFilter;
            Limit = limit;
            Deadline = deadline;
            return Task.FromResult(PageResult);
        }

        public Task<IReadOnlyList<CompletionTagCandidate>?> QueryTagsAsync(
            InvocationTargetRequest targetRequest,
            string prefix,
            int limit,
            TimeSpan deadline,
            CancellationToken cancellationToken)
        {
            CallCount++;
            TagCallCount++;
            Target = targetRequest;
            Prefix = prefix;
            Limit = limit;
            Deadline = deadline;
            return Task.FromResult(TagResult);
        }

        public Task<IReadOnlyList<CompletionTagCandidate>?>
            QueryTagMutationTagsAsync(
                InvocationTargetRequest targetRequest,
                PageSelector selector,
                NotebookPageTagMutationKind mutationKind,
                string prefix,
                int limit,
                TimeSpan deadline,
                CancellationToken cancellationToken)
        {
            CallCount++;
            MutationTagCallCount++;
            Target = targetRequest;
            Selector = selector;
            MutationKind = mutationKind;
            Prefix = prefix;
            Limit = limit;
            Deadline = deadline;
            return Task.FromResult(MutationTagResult);
        }
    }
}
