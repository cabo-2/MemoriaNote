using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using MemoriaNote.Cli.Tests.Infrastructure;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies the API v1 namespace, leaf registry, and parser boundary.</summary>
[TestFixture]
public sealed class ApiV1CommandBoundaryTests
{
    /// <summary>Verifies an empty registration set still exposes only the namespace.</summary>
    [Test]
    public void ProductionTree_HasApiNamespaceAndNoRegisteredLeaves()
    {
        var tree = CreateTree();
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.Zero);
            Assert.That(v1.Subcommands, Is.Empty);
            Assert.That(
                ApiV1OperationCatalog.Coverage,
                Has.Count.EqualTo(26));
        }
    }

    /// <summary>Verifies XCLI-1610 registers exactly its six full-literal leaves.</summary>
    [Test]
    public void WorkspaceNotebookFactory_RegistersSixDottedOperations()
    {
        var registrations = ApiV1WorkspaceNotebookCommandFactory.Create(
            () => throw new InvalidOperationException("Operations must remain lazy."));
        var tree = CreateTree([.. registrations]);
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(6));
            Assert.That(
                v1.Subcommands.Select(command => command.Name),
                Is.EqualTo(new[]
                {
                    "workspace.status",
                    "notebooks.list",
                    "notebooks.create",
                    "notebooks.select",
                    "notebooks.metadata.get",
                    "notebooks.metadata.update"
                }));
            Assert.That(v1.Subcommands.Any(command => command.Name == "notebooks"),
                Is.False);
        }
    }

    /// <summary>Verifies XCLI-1620 page operations use full-literal leaves.</summary>
    [Test]
    public void PageTagFactory_RegistersPageOperations()
    {
        var registrations = ApiV1PageTagCommandFactory.Create(
            () => throw new InvalidOperationException("Operations must remain lazy."));
        var tree = CreateTree([.. registrations]);
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(13));
            Assert.That(
                v1.Subcommands.Select(command => command.Name),
                Is.EqualTo(new[]
                {
                    "pages.create",
                    "pages.update",
                    "pages.get",
                    "pages.list",
                    "pages.find",
                    "pages.rename",
                    "pages.delete",
                    "tags.list",
                    "tags.get",
                    "tags.add",
                    "tags.remove",
                    "tags.replace",
                    "tags.clear"
                }));
            Assert.That(v1.Subcommands.Any(command => command.Name == "pages"), Is.False);
        }
    }

    /// <summary>Verifies maintenance operations use full-literal leaves.</summary>
    [Test]
    public void MaintenanceFactory_RegistersMaintenanceOperations()
    {
        var registrations = ApiV1MaintenanceCommandFactory.Create(
            () => throw new InvalidOperationException("Operations must remain lazy."));
        var tree = CreateTree([.. registrations]);
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(2));
            Assert.That(
                v1.Subcommands.Select(command => command.Name),
                Is.EqualTo(new[] { "notebooks.check", "notebooks.repair" }));
            Assert.That(v1.Subcommands.Any(command => command.Name == "notebooks"),
                Is.False);
        }
    }

    /// <summary>Verifies archive operations use full-literal leaves.</summary>
    [Test]
    public void ArchiveFactory_RegistersArchiveOperations()
    {
        var registrations = ApiV1ArchiveCommandFactory.Create(
            () => throw new InvalidOperationException("Operations must remain lazy."));
        var tree = CreateTree([.. registrations]);
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(2));
            Assert.That(
                v1.Subcommands.Select(command => command.Name),
                Is.EqualTo(new[] { "notebooks.backup", "notebooks.restore" }));
            Assert.That(v1.Subcommands.Any(command => command.Name == "notebooks"),
                Is.False);
        }
    }

    /// <summary>Verifies migration uses one full-literal leaf.</summary>
    [Test]
    public void MigrationFactory_RegistersMigrationOperation()
    {
        var registrations = ApiV1MigrationCommandFactory.Create(
            () => throw new InvalidOperationException("Operations must remain lazy."));
        var tree = CreateTree([.. registrations]);
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(1));
            Assert.That(v1.Subcommands.Single().Name, Is.EqualTo("notebooks.migrate"));
            Assert.That(v1.Subcommands.Any(command => command.Name == "notebooks"),
                Is.False);
        }
    }

    /// <summary>Verifies transfer operations use full-literal leaves.</summary>
    [Test]
    public void TransferFactory_RegistersTransferOperations()
    {
        var registrations = ApiV1TransferCommandFactory.Create(
            () => throw new InvalidOperationException("Operations must remain lazy."));
        var tree = CreateTree([.. registrations]);
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(2));
            Assert.That(
                v1.Subcommands.Select(command => command.Name),
                Is.EqualTo(new[] { "notebooks.import", "notebooks.export" }));
            Assert.That(v1.Subcommands.Any(command => command.Name == "notebooks"),
                Is.False);
        }
    }

    /// <summary>Verifies all production factories now cover the complete v1 catalog.</summary>
    [Test]
    public void ProductionFactories_RegisterAllTwentySixOperations()
    {
        var registrations = CreateProductionRegistrations();
        var tree = CreateTree(registrations);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.ApiV1Operations.Count, Is.EqualTo(26));
            Assert.That(tree.ApiV1Operations.Operations,
                Is.EquivalentTo(ApiV1OperationCatalog.Coverage));
        }
    }

    /// <summary>Verifies API v1 exposes only static and native completion kinds.</summary>
    [Test]
    public void CompletionMetadata_AllApiV1OperationsRemainStaticOnly()
    {
        var tree = CreateTree(CreateProductionRegistrations());
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");
        var dynamicKinds = new[]
        {
            CliCompletionKind.Notebook,
            CliCompletionKind.PageName,
            CliCompletionKind.PageNamePattern,
            CliCompletionKind.PageId,
            CliCompletionKind.TagLabel,
            CliCompletionKind.TagPattern
        };
        var symbols = v1.Subcommands.SelectMany(command =>
            command.Options.Cast<Symbol>().Concat(command.Arguments));

        var assignedKinds = symbols.Select(tree.Metadata.GetCompletion)
            .Where(hint => hint is not null)
            .Select(hint => hint!.Kind);

        Assert.That(assignedKinds.Intersect(dynamicKinds), Is.Empty);
    }

    /// <summary>Verifies API v1 path direction and closed values are explicit.</summary>
    [Test]
    public void CompletionMetadata_ClassifiesPathsAndClosedValues()
    {
        var tree = CreateTree(CreateProductionRegistrations());
        var api = tree.RootCommand.Subcommands.Single(command => command.Name == "api");
        var v1 = api.Subcommands.Single(command => command.Name == "v1");

        using (Assert.EnterMultipleScope())
        {
            AssertHint(
                tree,
                Argument(Operation(v1, "notebooks.check"), "source"),
                CliCompletionKind.ExistingFile);
            AssertHint(
                tree,
                Option(Operation(v1, "notebooks.repair"), "--output"),
                CliCompletionKind.NewFilePath);
            AssertHint(
                tree,
                Argument(Operation(v1, "notebooks.backup"), "archive"),
                CliCompletionKind.NewFilePath);
            AssertHint(
                tree,
                Argument(Operation(v1, "notebooks.restore"), "archive"),
                CliCompletionKind.ExistingFile);
            AssertHint(
                tree,
                Option(Operation(v1, "notebooks.migrate"), "--output"),
                CliCompletionKind.NewFilePath);
            AssertHint(
                tree,
                Argument(Operation(v1, "notebooks.import"), "directory"),
                CliCompletionKind.ExistingDirectory);
            AssertHint(
                tree,
                Argument(Operation(v1, "notebooks.export"), "directory"),
                CliCompletionKind.NewDirectoryPath);
            AssertHint(
                tree,
                Option(Operation(v1, "pages.list"), "--sort"),
                CliCompletionKind.Values,
                "name",
                "updated",
                "created");
            AssertHint(
                tree,
                Option(Operation(v1, "pages.find"), "--sort"),
                CliCompletionKind.Values,
                "name",
                "updated");
        }
    }

    /// <summary>Verifies one full literal leaf is registered without resource groups.</summary>
    [Test]
    public void RegisteredLeaf_UsesTheExactDottedOperationToken()
    {
        var tree = CreateTree(CreateRequiredWorkspaceStatusRegistration());

        var valid = tree.RootCommand.Parse(
            ["api", "v1", "workspace.status", "value"],
            tree.ParserConfiguration);
        var spaceAlias = tree.RootCommand.Parse(
            ["api", "v1", "workspace", "status", "value"],
            tree.ParserConfiguration);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(valid.Errors, Is.Empty);
            Assert.That(
                tree.ApiV1Operations.TryGetOperation(
                    valid.CommandResult.Command,
                    out var operation),
                Is.True);
            Assert.That(operation, Is.EqualTo(ApiV1OperationCatalog.WorkspaceStatus));
            Assert.That(spaceAlias.Errors, Is.Not.Empty);
            Assert.That(
                tree.ApiV1Operations.TryGetOperation(
                    spaceAlias.CommandResult.Command,
                    out _),
                Is.False);
        }
    }

    /// <summary>Verifies duplicate and out-of-coverage registrations fail at construction.</summary>
    [Test]
    public void Registry_RejectsDuplicateAndUnknownOperations()
    {
        var duplicate = CreateRequiredWorkspaceStatusRegistration();
        Assert.That(
            () => CreateTree(duplicate, duplicate),
            Throws.InvalidOperationException);
        Assert.That(
            () => new ApiV1OperationRegistration(
                "workspace.unknown",
                "Unknown operation"),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    /// <summary>Verifies validation after leaf recognition becomes a v1 stdout response.</summary>
    [Test]
    public async Task RecognizedLeafValidation_WritesVersionedJsonWithoutParserMessage()
    {
        var tree = CreateTree(CreateRequiredWorkspaceStatusRegistration());
        var parsed = tree.RootCommand.Parse(
            ["api", "v1", "workspace.status"],
            tree.ParserConfiguration);
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.ApiV1CommandBoundaryTests-{Guid.NewGuid():N}");
        using var temporaryFiles = new TemporaryFileStore(temporaryDirectory);
        var responder = new ApiV1ParseErrorResponder(
            new ApiV1DocumentWriter(temporaryFiles));
        using var output = new StringWriter();

        var exit = await responder.TryWriteAsync(
            parsed,
            tree.ApiV1Operations,
            output);

        using var document = JsonDocument.Parse(output.ToString());
        var root = document.RootElement;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.EqualTo((int)ApiV1ExitStatus.Validation));
            Assert.That(root.GetProperty("format").GetString(), Is.EqualTo("memorianote.cli-api"));
            Assert.That(root.GetProperty("operation").GetString(), Is.EqualTo("workspace.status"));
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo("failure"));
            Assert.That(root.GetProperty("exitStatus").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("error").GetProperty("code").GetString(),
                Is.EqualTo("request.invalid"));
            Assert.That(output.ToString(), Does.Not.Contain("Required argument"));
            Assert.That(output.ToString(), Does.EndWith("\n"));
        }
        if (Directory.Exists(temporaryDirectory))
            Directory.Delete(temporaryDirectory, recursive: true);
    }

    /// <summary>Verifies failures before leaf recognition remain human parser diagnostics.</summary>
    [Test]
    public async Task UnknownLeaf_IsNotClaimedByTheJsonResponder()
    {
        var tree = CreateTree(CreateRequiredWorkspaceStatusRegistration());
        var parsed = tree.RootCommand.Parse(
            ["api", "v1", "workspace.unknown"],
            tree.ParserConfiguration);
        var temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"MemoriaNote.ApiV1CommandBoundaryTests-{Guid.NewGuid():N}");
        using var temporaryFiles = new TemporaryFileStore(temporaryDirectory);
        var responder = new ApiV1ParseErrorResponder(
            new ApiV1DocumentWriter(temporaryFiles));
        using var output = new StringWriter();

        var exit = await responder.TryWriteAsync(
            parsed,
            tree.ApiV1Operations,
            output);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exit, Is.Null);
            Assert.That(output.ToString(), Is.Empty);
        }
        if (Directory.Exists(temporaryDirectory))
            Directory.Delete(temporaryDirectory, recursive: true);
    }

    /// <summary>Verifies public API namespace help is human-readable and side-effect free.</summary>
    [TestCase("api")]
    [TestCase("api v1")]
    [TestCase("api v1 workspace.status")]
    [TestCase("api v1 notebooks.list")]
    [TestCase("api v1 notebooks.create")]
    [TestCase("api v1 notebooks.select")]
    [TestCase("api v1 notebooks.metadata.get")]
    [TestCase("api v1 notebooks.metadata.update")]
    [TestCase("api v1 notebooks.check")]
    [TestCase("api v1 notebooks.repair")]
    [TestCase("api v1 notebooks.backup")]
    [TestCase("api v1 notebooks.restore")]
    [TestCase("api v1 notebooks.migrate")]
    [TestCase("api v1 notebooks.import")]
    [TestCase("api v1 notebooks.export")]
    [TestCase("api v1 pages.get")]
    [TestCase("api v1 pages.list")]
    [TestCase("api v1 pages.find")]
    [TestCase("api v1 pages.create")]
    [TestCase("api v1 pages.update")]
    [TestCase("api v1 pages.rename")]
    [TestCase("api v1 pages.delete")]
    [TestCase("api v1 tags.list")]
    [TestCase("api v1 tags.get")]
    [TestCase("api v1 tags.add")]
    [TestCase("api v1 tags.remove")]
    [TestCase("api v1 tags.replace")]
    [TestCase("api v1 tags.clear")]
    [Category("CliIntegration")]
    [NonParallelizable]
    public async Task ProductionNamespaceHelp_IsHumanReadable(string commandPath)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(
            commandPath.Split(' ').Append("--help").ToArray());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.Zero, result.StandardError);
            Assert.That(result.StandardOutput, Does.Contain($"Usage: mn {commandPath}"));
            Assert.That(result.StandardOutput, Does.Not.Contain("memorianote.cli-api"));
            Assert.That(result.StandardError, Is.Empty);
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
        }
    }

    /// <summary>Verifies unsupported versions and unimplemented leaves stay outside JSON.</summary>
    [TestCase("api")]
    [TestCase("api v1")]
    [TestCase("api v2")]
    [TestCase("api v1 pages list")]
    [Category("CliIntegration")]
    [NonParallelizable]
    public async Task ProductionUnrecognizedBoundary_UsesStderrOnly(string arguments)
    {
        using var harness = new CliInProcessHarness();

        var result = await harness.RunAsync(arguments.Split(' '));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.ExitCode, Is.EqualTo((int)CliExitCode.Validation));
            Assert.That(result.StandardOutput, Is.Empty);
            Assert.That(result.StandardError, Is.Not.Empty);
            Assert.That(result.StandardError, Does.Not.Contain("memorianote.cli-api"));
            Assert.That(File.Exists(harness.UserConfigurationPath), Is.False);
        }
    }

    private static CliCommandTree CreateTree(
        params ApiV1OperationRegistration[] registrations) =>
        CliCommandTreeFactory.Create(
            () => throw new InvalidOperationException("Handlers must remain lazy."),
            registrations);

    private static ApiV1OperationRegistration[] CreateProductionRegistrations() =>
        ApiV1WorkspaceNotebookCommandFactory.Create(
                () => throw new InvalidOperationException())
            .Concat(ApiV1PageTagCommandFactory.Create(
                () => throw new InvalidOperationException()))
            .Concat(ApiV1MaintenanceCommandFactory.Create(
                () => throw new InvalidOperationException()))
            .Concat(ApiV1ArchiveCommandFactory.Create(
                () => throw new InvalidOperationException()))
            .Concat(ApiV1MigrationCommandFactory.Create(
                () => throw new InvalidOperationException()))
            .Concat(ApiV1TransferCommandFactory.Create(
                () => throw new InvalidOperationException()))
            .ToArray();

    private static Command Operation(Command v1, string name) =>
        v1.Subcommands.Single(command => command.Name == name);

    private static Argument Argument(Command command, string name) =>
        command.Arguments.Single(argument => argument.Name == name);

    private static Option Option(Command command, string name) =>
        command.Options.Single(option => option.Name == name);

    private static void AssertHint(
        CliCommandTree tree,
        Symbol symbol,
        CliCompletionKind kind,
        params string[] values)
    {
        var hint = tree.Metadata.GetCompletion(symbol);
        Assert.That(hint, Is.Not.Null);
        Assert.That(hint!.Kind, Is.EqualTo(kind));
        Assert.That(hint.Values, Is.EqualTo(values));
    }

    private static ApiV1OperationRegistration
        CreateRequiredWorkspaceStatusRegistration() =>
        new(
            ApiV1OperationCatalog.WorkspaceStatus,
            "Inspect workspace status",
            static (command, _) =>
            {
                var required = new Argument<string>("required")
                {
                    Arity = ArgumentArity.ExactlyOne
                };
                command.Arguments.Add(required);
                command.SetAction(_ => 0);
            });
}
