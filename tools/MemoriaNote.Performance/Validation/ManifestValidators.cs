using System.Text.RegularExpressions;
using MemoriaNote.Performance.Contracts;

namespace MemoriaNote.Performance.Validation;

internal static partial class ManifestValidators
{
    static readonly HashSet<string> ArtifactInputKinds =
        ["publish-directory", "extracted-archive"];
    static readonly HashSet<string> CacheModes =
        ["process-cold", "warm-reopen", "fresh-state", "os-cold-diagnostic"];
    static readonly HashSet<string> ResetPolicies = ["per-trial", "reuse-state"];
    static readonly HashSet<string> ApiJsonModes = ["single-document", "stream"];
    static readonly HashSet<string> ExecutableKinds = ["target", "zsh"];
    static readonly HashSet<string> CompletionVariants = ["provider", "zsh"];
    static readonly HashSet<string> CompletionCandidateKinds =
    [
        "notebook",
        "page-name",
        "page-name-pattern",
        "page-id",
        "tag-label",
        "tag-pattern"
    ];

    internal static IReadOnlyList<string> Validate(ScenarioManifestDocument manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var issues = new List<string>();
        if (manifest.SchemaVersion != ScenarioManifestDocument.CurrentSchemaVersion)
        {
            issues.Add(
                $"schemaVersion must be '{ScenarioManifestDocument.CurrentSchemaVersion}'.");
        }
        if (manifest.Scenarios.Count == 0)
            issues.Add("scenarios must contain at least one scenario.");

        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var comparisons = new HashSet<string>(StringComparer.Ordinal);
        foreach (var scenario in manifest.Scenarios)
        {
            var prefix = string.IsNullOrWhiteSpace(scenario.ScenarioId)
                ? "scenario"
                : $"scenario '{scenario.ScenarioId}'";
            ValidateIdentifier(scenario.ScenarioId, $"{prefix}.scenarioId", issues);
            if (!identifiers.Add(scenario.ScenarioId))
                issues.Add($"{prefix}.scenarioId is duplicated.");
            ValidateIdentifier(scenario.ScenarioVersion, $"{prefix}.scenarioVersion", issues);
            RequireText(scenario.Description, $"{prefix}.description", issues);
            if (scenario.Availability.Count == 0 ||
                scenario.Availability.Any(string.IsNullOrWhiteSpace))
            {
                issues.Add($"{prefix}.availability must contain non-empty values.");
            }
            foreach (var group in scenario.Groups)
                ValidateIdentifier(group, $"{prefix}.groups[]", issues);
            if (scenario.Groups.Count != scenario.Groups.Distinct(StringComparer.Ordinal).Count())
                issues.Add($"{prefix}.groups cannot contain duplicate values.");
            if (scenario.Comparison != null)
            {
                ValidateIdentifier(
                    scenario.Comparison.ConditionId,
                    $"{prefix}.comparison.conditionId",
                    issues);
                ValidateIdentifier(
                    scenario.Comparison.Variant,
                    $"{prefix}.comparison.variant",
                    issues);
                if (scenario.Comparison.ExpectedLogicalItemCount < 0)
                {
                    issues.Add(
                        $"{prefix}.comparison.expectedLogicalItemCount " +
                        "cannot be negative.");
                }
                var comparisonKey =
                    $"{scenario.Comparison.ConditionId}\0{scenario.Comparison.Variant}";
                if (!comparisons.Add(comparisonKey))
                {
                    issues.Add(
                        $"{prefix}.comparison condition and variant are duplicated.");
                }
            }
            if (!ArtifactInputKinds.Contains(scenario.ArtifactInputKind))
                issues.Add($"{prefix}.artifactInputKind is not supported.");
            if (!CacheModes.Contains(scenario.CacheMode))
                issues.Add($"{prefix}.cacheMode is not supported.");
            if (!ResetPolicies.Contains(scenario.ResetPolicy))
                issues.Add($"{prefix}.resetPolicy is not supported.");
            if (scenario.WarmupCount < 0)
                issues.Add($"{prefix}.warmupCount cannot be negative.");
            if (scenario.MeasurementCount <= 0)
                issues.Add($"{prefix}.measurementCount must be positive.");
            if (scenario.MeasurementCount < 20)
                issues.Add($"{prefix}.measurementCount must be at least 20 for p95.");
            if (scenario.TimeoutMilliseconds <= 0)
                issues.Add($"{prefix}.timeoutMilliseconds must be positive.");
            if ((scenario.DatasetId == null) != (scenario.ScaleId == null))
                issues.Add($"{prefix}.datasetId and scaleId must be specified together.");

            ValidateCommand(scenario.Command, $"{prefix}.command", issues);
            ValidateExpected(scenario.Expected, $"{prefix}.expected", issues);
            for (var index = 0; index < scenario.Arrange.Count; index++)
            {
                ValidateCommand(
                    scenario.Arrange[index].Command,
                    $"{prefix}.arrange[{index}].command",
                    issues);
                ValidateExpected(
                    scenario.Arrange[index].Expected,
                    $"{prefix}.arrange[{index}].expected",
                    issues);
            }
        }

        return issues;
    }

    internal static IReadOnlyList<string> Validate(DatasetManifestDocument manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var issues = new List<string>();
        if (manifest.SchemaVersion is not ("1" or "2"))
        {
            issues.Add("schemaVersion must be '1' or '2'.");
        }
        ValidateIdentifier(manifest.DatasetId, "datasetId", issues);
        ValidateIdentifier(manifest.DatasetVersion, "datasetVersion", issues);
        if (manifest.Languages.Count == 0 || manifest.Languages.Any(string.IsNullOrWhiteSpace))
            issues.Add("languages must contain non-empty values.");
        RequireText(manifest.Source.Name, "source.name", issues);
        RequireText(manifest.Source.Url, "source.url", issues);
        RequireText(manifest.Source.Revision, "source.revision", issues);
        ValidateOptionalSha256(manifest.Source.ArchiveSha256, "source.archiveSha256", issues);
        if (manifest.SchemaVersion == "2")
        {
            if (manifest.Source.Kind != "git")
                issues.Add("source.kind must be 'git' for schema version 2.");
            RequireText(manifest.Source.ContentRoot, "source.contentRoot", issues);
            if (manifest.Source.SparsePaths == null || manifest.Source.SparsePaths.Count == 0)
                issues.Add("source.sparsePaths must not be empty for schema version 2.");
            else
            {
                foreach (var path in manifest.Source.SparsePaths)
                    ValidateRelativePath(path, "source.sparsePaths[]", issues);
            }
            ValidateSha256(manifest.Source.ContentSha256, "source.contentSha256", issues);
            if (manifest.Selection.IncludeGlobs == null ||
                manifest.Selection.IncludeGlobs.Count == 0)
            {
                issues.Add("selection.includeGlobs must not be empty for schema version 2.");
            }
            if (manifest.Selection.ExcludedPathSegments == null)
            {
                issues.Add(
                    "selection.excludedPathSegments is required for schema version 2.");
            }
            RequireText(manifest.Transform.OutputEncoding, "transform.outputEncoding", issues);
            RequireText(manifest.Transform.Newline, "transform.newline", issues);
            RequireText(manifest.Transform.PageNameStrategy, "transform.pageNameStrategy", issues);
            if (manifest.Transform.TitleFields == null || manifest.Transform.TitleFields.Count == 0)
                issues.Add("transform.titleFields must not be empty for schema version 2.");
            if (manifest.Transform.TagFields == null)
                issues.Add("transform.tagFields is required for schema version 2.");
            if (manifest.Statistics == null)
                issues.Add("statistics is required for schema version 2.");
            else
            {
                if (manifest.Statistics.SourceMarkdownCount !=
                    manifest.Statistics.EligiblePageCount +
                    manifest.Statistics.ExcludedPageCount)
                {
                    issues.Add(
                        "statistics.sourceMarkdownCount must equal eligiblePageCount plus " +
                        "excludedPageCount.");
                }
                if (manifest.Statistics.SelectedPageCount != manifest.Prepared.PageCount)
                {
                    issues.Add(
                        "statistics.selectedPageCount must equal prepared.pageCount.");
                }
                if (manifest.Statistics.EligiblePageCount <
                    manifest.Statistics.SelectedPageCount)
                {
                    issues.Add(
                        "statistics.eligiblePageCount cannot be smaller than selectedPageCount.");
                }
                if (manifest.Statistics.FrontMatterTitleCount +
                    manifest.Statistics.HeadingTitleCount +
                    manifest.Statistics.PathTitleCount !=
                    manifest.Statistics.SelectedPageCount)
                {
                    issues.Add(
                        "statistics title source counts must equal selectedPageCount.");
                }
            }
        }
        if (manifest.Licenses.Count == 0)
            issues.Add("licenses must contain at least one license record.");
        for (var index = 0; index < manifest.Licenses.Count; index++)
        {
            var license = manifest.Licenses[index];
            RequireText(license.Expression, $"licenses[{index}].expression", issues);
            RequireText(license.AppliesTo, $"licenses[{index}].appliesTo", issues);
            RequireText(license.LicenseFile, $"licenses[{index}].licenseFile", issues);
            RequireText(license.Attribution, $"licenses[{index}].attribution", issues);
        }
        RequireText(manifest.Selection.Description, "selection.description", issues);
        if (manifest.Selection.Scales.Count == 0)
            issues.Add("selection.scales must contain at least one scale.");
        var scaleIdentifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var scale in manifest.Selection.Scales)
        {
            ValidateIdentifier(scale.ScaleId, "selection.scales[].scaleId", issues);
            if (!scaleIdentifiers.Add(scale.ScaleId))
                issues.Add($"scaleId '{scale.ScaleId}' is duplicated.");
            if (scale.PageCount <= 0)
                issues.Add($"scale '{scale.ScaleId}' pageCount must be positive.");
        }
        RequireText(manifest.Transform.Name, "transform.name", issues);
        ValidateIdentifier(manifest.Transform.Version, "transform.version", issues);
        RequireText(manifest.Prepared.RelativePath, "prepared.relativePath", issues);
        ValidateSha256(manifest.Prepared.Sha256, "prepared.sha256", issues);
        if (manifest.Prepared.PageCount <= 0)
            issues.Add("prepared.pageCount must be positive.");
        if (manifest.Prepared.TotalBytes <= 0)
            issues.Add("prepared.totalBytes must be positive.");
        ValidateRelativePath(manifest.Prepared.RelativePath, "prepared.relativePath", issues);
        if (manifest.Selection.Scales.Any(
            scale => scale.PageCount > manifest.Prepared.PageCount))
        {
            issues.Add("selection scale pageCount cannot exceed prepared.pageCount.");
        }
        if (manifest.SchemaVersion == "2" &&
            manifest.Selection.Scales.Count > 0 &&
            manifest.Selection.Scales.Max(scale => scale.PageCount) !=
                manifest.Prepared.PageCount)
        {
            issues.Add("prepared.pageCount must equal the largest scale pageCount.");
        }

        return issues;
    }

    internal static IReadOnlyList<string> Validate(TaggedFixtureDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var issues = new List<string>();
        if (descriptor.SchemaVersion != TaggedFixtureDescriptor.CurrentSchemaVersion)
            issues.Add("schemaVersion must be '1'.");
        if (descriptor.FixtureVersion != TaggedFixtureDescriptor.CurrentFixtureVersion)
            issues.Add("fixtureVersion must be 'tagged-cm2-v1'.");
        ValidateSha256(descriptor.LogicalId, "logicalId", issues);
        ValidateIdentifier(descriptor.DatasetId, "datasetId", issues);
        ValidateIdentifier(descriptor.DatasetVersion, "datasetVersion", issues);
        ValidateSha256(descriptor.PreparedSha256, "preparedSha256", issues);
        ValidateIdentifier(descriptor.ScaleId, "scaleId", issues);
        if (descriptor.PageCount <= 0)
            issues.Add("pageCount must be positive.");
        if (descriptor.TaggedPageCount < 0 || descriptor.UntaggedPageCount < 0)
            issues.Add("tagged and untagged page counts cannot be negative.");
        if (descriptor.TaggedPageCount + descriptor.UntaggedPageCount !=
            descriptor.PageCount)
        {
            issues.Add("taggedPageCount plus untaggedPageCount must equal pageCount.");
        }
        if (descriptor.DistinctTagCount < 0)
            issues.Add("distinctTagCount cannot be negative.");
        if (string.IsNullOrWhiteSpace(descriptor.Archive.FileName) ||
            descriptor.Archive.FileName.Contains('/') ||
            descriptor.Archive.FileName.Contains('\\') ||
            descriptor.Archive.FileName is "." or ".." ||
            Path.GetFileName(descriptor.Archive.FileName) != descriptor.Archive.FileName)
        {
            issues.Add("archive.fileName must be a file name without a directory.");
        }
        ValidateSha256(descriptor.Archive.Sha256, "archive.sha256", issues);
        return issues;
    }

    static void ValidateCommand(
        ProcessCommandDefinition command,
        string path,
        List<string> issues)
    {
        if (!ExecutableKinds.Contains(command.Executable))
            issues.Add($"{path}.executable is not supported.");
        if (command.Arguments.Any(argument => argument == null))
            issues.Add($"{path}.arguments cannot contain null.");
        RequireText(command.WorkingDirectory, $"{path}.workingDirectory", issues);
        foreach (var variable in command.Environment)
        {
            RequireText(variable.Key, $"{path}.environment key", issues);
            if (variable.Value == null)
                issues.Add($"{path}.environment value cannot be null.");
        }
    }

    static void ValidateExpected(
        ExpectedProcessResult expected,
        string path,
        List<string> issues)
    {
        if (expected.StandardOutputContains.Any(string.IsNullOrEmpty))
            issues.Add($"{path}.standardOutputContains cannot contain empty values.");
        if (expected.StandardErrorContains.Any(string.IsNullOrEmpty))
            issues.Add($"{path}.standardErrorContains cannot contain empty values.");
        if (expected.StandardOutputLineCount < 0)
            issues.Add($"{path}.standardOutputLineCount cannot be negative.");
        if (expected.ApiJson != null)
            ValidateApiJson(expected.ApiJson, $"{path}.apiJson", issues);
        if (expected.Completion != null)
            ValidateCompletion(expected.Completion, $"{path}.completion", issues);
        for (var index = 0; index < expected.FileSystemEntries.Count; index++)
        {
            var entry = expected.FileSystemEntries[index];
            var entryPath = $"{path}.fileSystemEntries[{index}]";
            RequireText(entry.Path, $"{entryPath}.path", issues);
            if (entry.Kind is not ("file" or "directory"))
                issues.Add($"{entryPath}.kind is not supported.");
            if (!entry.Exists && (entry.SizeBytes != null || entry.Sha256 != null))
                issues.Add($"{entryPath} cannot specify size or hash when exists is false.");
            if (entry.Kind == "directory" && (entry.SizeBytes != null || entry.Sha256 != null))
                issues.Add($"{entryPath} directory cannot specify size or hash.");
            if (entry.SizeBytes < 0)
                issues.Add($"{entryPath}.sizeBytes cannot be negative.");
            ValidateOptionalSha256(entry.Sha256, $"{entryPath}.sha256", issues);
        }
    }

    static void ValidateCompletion(
        CompletionExpectation expected,
        string path,
        List<string> issues)
    {
        if (!CompletionVariants.Contains(expected.Variant))
            issues.Add($"{path}.variant is not supported.");
        if (expected.ProtocolVersion <= 0)
            issues.Add($"{path}.protocolVersion must be positive.");
        RequireText(expected.SemanticInput, $"{path}.semanticInput", issues);
        ValidateIdentifier(expected.PrefixClass, $"{path}.prefixClass", issues);
        if (expected.CandidateKind != null &&
            !CompletionCandidateKinds.Contains(expected.CandidateKind))
        {
            issues.Add($"{path}.candidateKind is not supported.");
        }
        if (expected.CandidateCount < 0 || expected.CandidateCount > 100)
            issues.Add($"{path}.candidateCount must be between 0 and 100.");
        if (expected.CandidateCount > 0 && expected.CandidateKind == null)
            issues.Add($"{path}.candidateKind is required for non-empty output.");
        if (expected.RequiredValues.Count > expected.CandidateCount)
            issues.Add($"{path}.requiredValues cannot exceed candidateCount.");
        if (expected.RequiredValues.Any(value => value == null))
            issues.Add($"{path}.requiredValues cannot contain null.");
        if (expected.RequiredValues.Distinct(StringComparer.Ordinal).Count() !=
            expected.RequiredValues.Count)
        {
            issues.Add($"{path}.requiredValues cannot contain duplicates.");
        }
    }

    static void ValidateApiJson(
        ApiJsonExpectation expected,
        string path,
        List<string> issues)
    {
        if (!ApiJsonModes.Contains(expected.Mode))
            issues.Add($"{path}.mode is not supported.");
        ValidateIdentifier(expected.Operation, $"{path}.operation", issues);
        if (expected.ItemCount < 0)
            issues.Add($"{path}.itemCount cannot be negative.");
        if (expected.Mode == "stream" && expected.ItemCount == null)
            issues.Add($"{path}.itemCount is required for stream output.");
        if (expected.Mode == "stream" && expected.ItemsPointer != null)
            issues.Add($"{path}.itemsPointer is not valid for stream output.");
        if ((expected.ItemCount == null) != (expected.ItemsPointer == null) &&
            expected.Mode == "single-document")
        {
            issues.Add(
                $"{path}.itemCount and itemsPointer must be specified together " +
                "for single-document output.");
        }
        if (expected.ItemsPointer != null)
            ValidateJsonPointer(expected.ItemsPointer, $"{path}.itemsPointer", issues);
        foreach (var value in expected.ExpectedValues)
            ValidateJsonPointer(value.Pointer, $"{path}.expectedValues[].pointer", issues);
        if (expected.ExpectedValues.Select(value => value.Pointer)
            .Distinct(StringComparer.Ordinal).Count() != expected.ExpectedValues.Count)
        {
            issues.Add($"{path}.expectedValues cannot contain duplicate pointers.");
        }
    }

    static void ValidateJsonPointer(string value, string path, List<string> issues)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '/')
        {
            issues.Add($"{path} must be a non-empty JSON Pointer.");
            return;
        }
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '~')
                continue;
            if (index + 1 >= value.Length || value[index + 1] is not ('0' or '1'))
            {
                issues.Add($"{path} contains an invalid JSON Pointer escape.");
                return;
            }
            index++;
        }
    }

    static void ValidateIdentifier(string value, string path, List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(value) || !IdentifierPattern().IsMatch(value))
            issues.Add($"{path} must match {IdentifierPattern()}.");
    }

    static void RequireText(string? value, string path, List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(value))
            issues.Add($"{path} is required.");
    }

    static void ValidateOptionalSha256(string? value, string path, List<string> issues)
    {
        if (value != null)
            ValidateSha256(value, path, issues);
    }

    static void ValidateSha256(string? value, string path, List<string> issues)
    {
        if (value == null || !Sha256Pattern().IsMatch(value))
            issues.Add($"{path} must be a lowercase SHA-256 value.");
    }

    static void ValidateRelativePath(string? value, string path, List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value) ||
            value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => segment == ".."))
        {
            issues.Add($"{path} must be a contained relative path.");
        }
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();
}
