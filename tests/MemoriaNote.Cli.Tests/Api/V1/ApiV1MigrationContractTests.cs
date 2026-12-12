using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies source-generated notebook migration API contracts.</summary>
[TestFixture]
public sealed class ApiV1MigrationContractTests
{
    /// <summary>Verifies partial migration preserves complete counts and filtered issues.</summary>
    [Test]
    public void Serialize_PartialMigration_WritesTypedDataAndCause()
    {
        var data = new ApiV1NotebookMigrationData(
            ApiV1MigrationSourceKind.SchemaV1Notebook,
            "/workspace/legacy.mnote",
            "/workspace/current.mnote",
            resolutionPath: null,
            ApiV1MigrationReportLevel.Warning,
            dryRun: false,
            Counts(sourcePages: 2, migratedPages: 1, skippedPages: 1),
            errorCount: 1,
            warningCount: 0,
            infoCount: 1,
            [Issue("update-before-create", ApiV1MigrationIssueSeverity.Error)],
            "fingerprint",
            hasPageErrors: true,
            sourceModified: false,
            outputPublished: true);
        var response = new ApiV1Response<ApiV1NotebookMigrationData>(
            ApiV1OperationCatalog.NotebooksMigrate,
            ApiV1Outcome.Partial,
            ApiV1ExitStatus.Partial,
            data,
            error: new ApiV1Error(
                ApiV1ErrorRegistry.OperationPartial,
                new ApiV1PartialOperationDetails(1, "migration.page_errors")));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookMigrationResponse);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var serialized = root.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(root.GetProperty("outcome").GetString(), Is.EqualTo("partial"));
            Assert.That(serialized.GetProperty("sourceKind").GetString(),
                Is.EqualTo("schema-v1-notebook"));
            Assert.That(serialized.GetProperty("counts").GetProperty("sourcePages")
                .GetInt64(), Is.EqualTo(2));
            Assert.That(serialized.GetProperty("issues")[0].GetProperty("severity")
                .GetString(), Is.EqualTo("error"));
            Assert.That(root.GetProperty("error").GetProperty("details")
                .GetProperty("completedCount").GetInt64(), Is.EqualTo(1));
        }
    }

    private static ApiV1MigrationCounts Counts(
        long sourcePages,
        long migratedPages,
        long skippedPages) =>
        new(
            sourceMetadata: 3,
            migratedMetadata: 2,
            sourcePages,
            migratedPages,
            skippedPages,
            renamedPages: 0,
            tagOverrides: 0,
            nullTexts: 0,
            canonicalizedPageIds: 0,
            canonicalizedTimestamps: 0,
            droppedIndexes: sourcePages,
            new ApiV1MigrationContentTypeCounts(0, 0, sourcePages, 0));

    private static ApiV1MigrationIssueData Issue(
        string code,
        ApiV1MigrationIssueSeverity severity) =>
        new(
            code,
            severity,
            ApiV1MigrationChangeKind.Excluded,
            pageId: null,
            sourceRowId: 2,
            sourceIndex: 1,
            field: "updateTime",
            finalName: null,
            count: null,
            reason: null,
            actual: null,
            limit: null,
            metadataKeys: null);
}
