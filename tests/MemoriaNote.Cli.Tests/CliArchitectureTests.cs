using System.Xml.Linq;
using System.Text.Json;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Guards the CLI boundary after the TUI and reactive stack removal.</summary>
[TestFixture]
public sealed class CliArchitectureTests
{
    static readonly string[] ForbiddenSourceReferences =
    {
        "Terminal.Gui",
        "ReactiveUI",
        "ReactiveMarbles",
        "Fody",
        "MemoriaNoteViewModel",
        "ITerminalUi"
    };

    static readonly string[] ForbiddenSharedOperationReferences =
    {
        "CliCommandResult",
        "CliErrorKind",
        "CliMessage",
        "ConsoleCommandOutput",
        "System.CommandLine",
        "System.Text.Json"
    };

    static readonly string[] RemovedFiles =
    {
        "cli/MemoriaNoteViewModel.cs",
        "cli/Commands/ITerminalUi.cs",
        "cli/Editors/EditorMode.cs",
        "cli/Editors/IPageEditorWorkflow.cs",
        "cli/Editors/PageEditorNameDocument.cs",
        "cli/Editors/PageEditorWorkflow.cs",
        "cli/SearchOptionDisplay.cs",
        "cli/FodyWeavers.xml",
        "cli/FodyWeavers.xsd"
    };

    static readonly string[] RemovedLegacyConfigurationFiles =
    {
        "cli/ConfigurationCli.cs",
        "cli/Commands/CliCommandContextFactory.cs",
        "cli/Commands/ConfigurationCommandHandlers.cs",
        "cli/Commands/ICliCommandContextFactory.cs",
        "cli/Commands/LegacyConfigurationEditorOptionsProvider.cs",
        "core/Configuration.cs",
        "core/ConfigurationDefaults.cs",
        "core/ConfigurationStore.cs",
        "core/FileConfigurationStore.cs",
        "core/JsonConfigurationSerializer.cs",
        "core/LoggerType.cs",
        "core/WorkspaceSettings.cs"
    };

    static readonly string[] RemovedTargetAdapterFiles =
    {
        "cli/Commands/NotebookTargetSessionResolver.cs",
        "cli/Commands/WorkspacePathResolver.cs"
    };

    static readonly string[] ForbiddenHumanTargetAdapterReferences =
    {
        "INotebookTargetSessionResolver",
        "NotebookTargetSessionResolver",
        "NotebookTargetSession",
        "WorkspacePathResolver"
    };

    static readonly string[] ForbiddenApiFoundationReferences =
    {
        "CliComposition",
        "CliCommandHandlers",
        "CliCommandResult",
        "ConsoleCommandOutput",
        "CommandPrompt",
        "ExternalEditor",
        "UserConfiguration",
        "UserConfig"
    };

    /// <summary>Verifies that production CLI source has no removed framework references.</summary>
    [Test]
    public void ProductionSources_DoNotReferenceRemovedTuiTypes()
    {
        var repositoryRoot = FindRepositoryRoot();
        var cliDirectory = Path.Combine(repositoryRoot, "cli");
        var sourceFiles = Directory.EnumerateFiles(
            cliDirectory,
            "*.cs",
            SearchOption.AllDirectories)
            .Where(file => !IsBuildArtifact(cliDirectory, file));
        var violations = sourceFiles
            .SelectMany(file => ForbiddenSourceReferences
                .Where(reference => File.ReadAllText(file).Contains(
                    reference,
                    StringComparison.Ordinal))
                .Select(reference =>
                    $"{Path.GetRelativePath(repositoryRoot, file)}: {reference}"))
            .ToList();

        Assert.That(
            violations,
            Is.Empty,
            () => string.Join(Environment.NewLine, violations));
    }

    /// <summary>Verifies target resolution delegates authoritative validation to one open.</summary>
    [Test]
    public void NotebookTargetResolver_UsesOnlyApplicationOpenValidation()
    {
        var repositoryRoot = FindRepositoryRoot();
        var resolverPath = Path.Combine(
            repositoryRoot,
            "cli",
            "Operations",
            "NotebookTargetResolver.cs");
        var openerPath = Path.Combine(
            repositoryRoot,
            "cli",
            "Operations",
            "NotebookApplicationOpener.cs");
        var resolverSource = File.ReadAllText(resolverPath);
        var openerSource = File.ReadAllText(openerPath);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resolverSource, Does.Contain("_applicationOpener.OpenAsync"));
            Assert.That(openerSource, Does.Contain("NotebookApplication.OpenAsync"));
            Assert.That(resolverSource, Does.Not.Contain("ValidateCurrentAsync"));
            Assert.That(resolverSource, Does.Not.Contain("INotebookFormatValidator"));
            Assert.That(openerSource, Does.Not.Contain("ValidateCurrentAsync"));
            Assert.That(openerSource, Does.Not.Contain("INotebookFormatValidator"));
        }
    }

    /// <summary>Verifies shared operations do not depend on presentation contracts.</summary>
    [Test]
    public void SharedOperationSources_DoNotReferencePresentationTypes()
    {
        var repositoryRoot = FindRepositoryRoot();
        var operationsDirectory = Path.Combine(repositoryRoot, "cli", "Operations");
        var violations = Directory.EnumerateFiles(operationsDirectory, "*.cs")
            .SelectMany(file => ForbiddenSharedOperationReferences
                .Where(reference => File.ReadAllText(file).Contains(
                    reference,
                    StringComparison.Ordinal))
                .Select(reference =>
                    $"{Path.GetRelativePath(repositoryRoot, file)}: {reference}"))
            .ToList();

        Assert.That(
            violations,
            Is.Empty,
            () => string.Join(Environment.NewLine, violations));
    }

    /// <summary>
    /// Verifies human handlers consume typed shared targets without legacy adapters.
    /// </summary>
    [Test]
    public void HumanCommandSources_DoNotReferenceLegacyTargetAdapters()
    {
        var repositoryRoot = FindRepositoryRoot();
        var commandsDirectory = Path.Combine(repositoryRoot, "cli", "Commands");
        var violations = Directory.EnumerateFiles(commandsDirectory, "*.cs")
            .SelectMany(file => ForbiddenHumanTargetAdapterReferences
                .Where(reference => File.ReadAllText(file).Contains(
                    reference,
                    StringComparison.Ordinal))
                .Select(reference =>
                    $"{Path.GetRelativePath(repositoryRoot, file)}: {reference}"))
            .ToList();

        Assert.That(
            violations,
            Is.Empty,
            () => string.Join(Environment.NewLine, violations));
    }

    /// <summary>Verifies obsolete human target adapters are absent.</summary>
    [Test]
    public void RemovedTargetAdapterFiles_AreAbsent()
    {
        var repositoryRoot = FindRepositoryRoot();
        var remainingFiles = RemovedTargetAdapterFiles
            .Select(relativePath => Path.Combine(
                repositoryRoot,
                relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Where(File.Exists)
            .Select(file => Path.GetRelativePath(repositoryRoot, file))
            .ToList();

        Assert.That(
            remainingFiles,
            Is.Empty,
            () => string.Join(Environment.NewLine, remainingFiles));
    }

    /// <summary>Verifies read-only composition does not construct write workflow services.</summary>
    [Test]
    public void ReadOnlyComposition_DoesNotReferenceNormalOrWriteCapableServices()
    {
        var repositoryRoot = FindRepositoryRoot();
        var sourcePath = Path.Combine(
            repositoryRoot,
            "cli",
            "Operations",
            "ReadOnlyOperationComposition.cs");
        var source = File.ReadAllText(sourcePath);
        var forbidden = new[]
        {
            "CliComposition",
            "TemporaryFileStore",
            "ILogger",
            "ExternalEditor",
            "NotebookApplicationSession",
            "INotebookPageWriter",
            "INotebookPageTagWriter"
        };

        Assert.That(
            forbidden.Where(source.Contains),
            Is.Empty);
    }

    /// <summary>Verifies completion provider composition remains read-only and headless.</summary>
    [Test]
    public void CompletionProvider_DoesNotReferenceWriteOrHumanServices()
    {
        var repositoryRoot = FindRepositoryRoot();
        var sourcePath = Path.Combine(
            repositoryRoot,
            "cli",
            "Completion",
            "CompletionCandidateProvider.cs");
        var source = File.ReadAllText(sourcePath);
        var forbidden = new[]
        {
            "CliComposition",
            "TemporaryFileStore",
            "ILogger",
            "ExternalEditor",
            "NotebookApplicationSession",
            "INotebookPageWriter",
            "INotebookPageTagWriter"
        };

        Assert.That(
            forbidden.Where(source.Contains),
            Is.Empty);
    }

    /// <summary>Verifies API framing does not require human or user-configuration services.</summary>
    [Test]
    public void ApiFoundation_DoesNotReferenceHumanOrUserConfigurationServices()
    {
        var repositoryRoot = FindRepositoryRoot();
        var apiDirectory = Path.Combine(repositoryRoot, "cli", "Api");
        var violations = Directory.EnumerateFiles(
                apiDirectory,
                "*.cs",
                SearchOption.AllDirectories)
            .SelectMany(file => ForbiddenApiFoundationReferences
                .Where(reference => File.ReadAllText(file).Contains(
                    reference,
                    StringComparison.Ordinal))
                .Select(reference =>
                    $"{Path.GetRelativePath(repositoryRoot, file)}: {reference}"))
            .ToList();

        Assert.That(
            violations,
            Is.Empty,
            () => string.Join(Environment.NewLine, violations));
    }

    /// <summary>Verifies that production and CLI test projects omit removed packages.</summary>
    [Test]
    public void Projects_DoNotReferenceRemovedPackages()
    {
        var repositoryRoot = FindRepositoryRoot();
        var projectPaths = new[]
        {
            Path.Combine(repositoryRoot, "cli", "mn.csproj"),
            Path.Combine(
                repositoryRoot,
                "tests",
                "MemoriaNote.Cli.Tests",
                "MemoriaNote.Cli.Tests.csproj")
        };
        var violations = projectPaths
            .SelectMany(projectPath => XDocument.Load(projectPath)
                .Descendants()
                .Where(element => element.Name.LocalName == "PackageReference")
                .Select(element => new
                {
                    ProjectPath = projectPath,
                    PackageName = (string?)element.Attribute("Include")
                }))
            .Where(reference => reference.PackageName != null &&
                ForbiddenSourceReferences.Any(forbidden =>
                    reference.PackageName.Contains(
                        forbidden,
                        StringComparison.OrdinalIgnoreCase)))
            .Select(reference =>
                $"{Path.GetRelativePath(repositoryRoot, reference.ProjectPath)}: " +
                reference.PackageName)
            .ToList();

        Assert.That(
            violations,
            Is.Empty,
            () => string.Join(Environment.NewLine, violations));
    }

    /// <summary>Verifies the production CLI cannot fall back to reflection-based JSON metadata.</summary>
    [Test]
    public void CliProject_DisablesJsonSerializerReflectionFallback()
    {
        var repositoryRoot = FindRepositoryRoot();
        var project = XDocument.Load(Path.Combine(repositoryRoot, "cli", "mn.csproj"));
        var property = project
            .Descendants()
            .SingleOrDefault(element =>
                element.Name.LocalName == "JsonSerializerIsReflectionEnabledByDefault");

        Assert.That(property?.Value.Trim(), Is.EqualTo("false"));
    }

    /// <summary>Verifies the production CLI cannot fall back to reflection-based TOML metadata.</summary>
    [Test]
    public void CliProject_DisablesTomlynReflectionFallback()
    {
        var repositoryRoot = FindRepositoryRoot();
        var project = XDocument.Load(Path.Combine(repositoryRoot, "cli", "mn.csproj"));
        var property = project
            .Descendants()
            .SingleOrDefault(element =>
                element.Name.LocalName == "TomlynIsReflectionEnabledByDefault");

        Assert.That(property?.Value.Trim(), Is.EqualTo("false"));
    }

    /// <summary>Verifies that restored transitive dependency graphs omit removed packages.</summary>
    [Test]
    public void RestoredDependencies_DoNotContainRemovedPackages()
    {
        var repositoryRoot = FindRepositoryRoot();
        var assetPaths = new[]
        {
            Path.Combine(repositoryRoot, "cli", "obj", "project.assets.json"),
            Path.Combine(
                repositoryRoot,
                "tests",
                "MemoriaNote.Cli.Tests",
                "obj",
                "project.assets.json")
        };
        var violations = assetPaths
            .SelectMany(assetPath => ReadPackageNames(assetPath)
                .Where(packageName => ForbiddenSourceReferences.Any(forbidden =>
                    packageName.Contains(
                        forbidden,
                        StringComparison.OrdinalIgnoreCase)))
                .Select(packageName =>
                    $"{Path.GetRelativePath(repositoryRoot, assetPath)}: {packageName}"))
            .ToList();

        Assert.That(
            violations,
            Is.Empty,
            () => string.Join(Environment.NewLine, violations));
    }

    /// <summary>Verifies that removed source and weaving files are absent.</summary>
    [Test]
    public void RemovedTuiFiles_AreAbsent()
    {
        var repositoryRoot = FindRepositoryRoot();
        var remainingFiles = RemovedFiles
            .Select(relativePath => Path.Combine(
                repositoryRoot,
                relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Where(File.Exists)
            .Select(file => Path.GetRelativePath(repositoryRoot, file))
            .ToList();

        Assert.That(
            remainingFiles,
            Is.Empty,
            () => string.Join(Environment.NewLine, remainingFiles));
    }

    /// <summary>Verifies the obsolete source-controlled completion tree is absent.</summary>
    [Test]
    public void LegacyCompletionDirectory_IsAbsent()
    {
        var repositoryRoot = FindRepositoryRoot();

        Assert.That(
            Directory.Exists(Path.Combine(repositoryRoot, "misc")),
            Is.False);
    }

    /// <summary>Verifies the removed legacy JSON configuration files are absent.</summary>
    [Test]
    public void RemovedLegacyConfigurationFiles_AreAbsent()
    {
        var repositoryRoot = FindRepositoryRoot();
        var remainingFiles = RemovedLegacyConfigurationFiles
            .Select(relativePath => Path.Combine(
                repositoryRoot,
                relativePath.Replace('/', Path.DirectorySeparatorChar)))
            .Where(File.Exists)
            .Select(file => Path.GetRelativePath(repositoryRoot, file))
            .ToList();

        Assert.That(
            remainingFiles,
            Is.Empty,
            () => string.Join(Environment.NewLine, remainingFiles));
    }

    static bool IsBuildArtifact(string cliDirectory, string path)
    {
        return Path.GetRelativePath(cliDirectory, path)
                .Split(
                    new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                    StringSplitOptions.RemoveEmptyEntries)
                .Any(directory => directory == "bin" || directory == "obj");
    }

    static IEnumerable<string> ReadPackageNames(string assetPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(assetPath));
        return document.RootElement
            .GetProperty("libraries")
            .EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Split('/')[0])
            .ToArray();
    }

    static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MemoriaNote.sln")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
