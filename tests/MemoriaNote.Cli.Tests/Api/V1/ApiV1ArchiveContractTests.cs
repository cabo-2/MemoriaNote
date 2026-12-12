using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies source-generated notebook archive API contracts.</summary>
[TestFixture]
public sealed class ApiV1ArchiveContractTests
{
    /// <summary>Verifies archive validation reports retain stable issue data.</summary>
    [Test]
    public void Serialize_RestoreValidationFailure_WritesTypedReportAndDetails()
    {
        var validation = new ApiV1ArchiveValidationData(
            ApiV1ArchiveClassification.MalformedZip,
            [new ApiV1ArchiveValidationIssueData(
                "malformed-zip",
                "archive",
                "ZIP container",
                null)]);
        var data = new ApiV1NotebookRestoreData(
            "/workspace/broken.zip",
            new ApiV1NotebookReference(
                "restored.mnote",
                "/workspace/restored.mnote"),
            dryRun: true,
            metadataCount: null,
            pageCount: null,
            outputPublished: false,
            validation);
        var definition = ApiV1ErrorRegistry.ArchiveValidationFailed;
        var response = new ApiV1Response<ApiV1NotebookRestoreData>(
            ApiV1OperationCatalog.NotebooksRestore,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data,
            error: new ApiV1Error(
                definition,
                new ApiV1ArchiveValidationDetails(
                    "/workspace/broken.zip",
                    ApiV1ArchiveClassification.MalformedZip,
                    issueCount: 1)));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookRestoreResponse);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var report = root.GetProperty("data").GetProperty("validation");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.GetProperty("classification").GetString(),
                Is.EqualTo("malformed-zip"));
            Assert.That(report.GetProperty("issues")[0].GetProperty("code").GetString(),
                Is.EqualTo("malformed-zip"));
            Assert.That(root.GetProperty("error").GetProperty("details")
                .GetProperty("issueCount").GetInt32(), Is.EqualTo(1));
        }
    }

    /// <summary>Verifies dry-run restore cannot report a published change.</summary>
    [Test]
    public void RestoreData_DryRunAndPublishedOutput_IsRejected()
    {
        Assert.That(
            () => new ApiV1NotebookRestoreData(
                "/workspace/backup.zip",
                new ApiV1NotebookReference(
                    "restored.mnote",
                    "/workspace/restored.mnote"),
                dryRun: true,
                metadataCount: 1,
                pageCount: 2,
                outputPublished: true,
                validation: null),
            Throws.ArgumentException);
    }
}
