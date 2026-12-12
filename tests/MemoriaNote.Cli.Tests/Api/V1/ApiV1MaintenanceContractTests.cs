using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies source-generated notebook maintenance API contracts.</summary>
[TestFixture]
public sealed class ApiV1MaintenanceContractTests
{
    /// <summary>Verifies check layers and nullable issue values use stable tokens.</summary>
    [Test]
    public void Serialize_CheckReport_WritesTypedLayersAndIssues()
    {
        var data = new ApiV1NotebookCheckData(
            "/workspace/source.mnote",
            2,
            valid: false,
            sourceModified: false,
            issueCount: 1,
            [
                new ApiV1CheckLayerData(
                    ApiV1CheckLayerKind.Triggers,
                    ApiV1CheckLayerStatus.Failed,
                    [new ApiV1CheckIssueData("trigger-missing", "trigger", null, null)])
            ]);
        var definition = ApiV1ErrorRegistry.NotebookCheckIssues;
        var response = new ApiV1Response<ApiV1NotebookCheckData>(
            ApiV1OperationCatalog.NotebooksCheck,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data,
            error: new ApiV1Error(definition, new ApiV1IssueCountDetails(1)));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookCheckResponse);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var layer = root.GetProperty("data").GetProperty("layers")[0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(layer.GetProperty("layer").GetString(), Is.EqualTo("triggers"));
            Assert.That(layer.GetProperty("status").GetString(), Is.EqualTo("failed"));
            Assert.That(layer.GetProperty("issues")[0].GetProperty("expected").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("error").GetProperty("details")
                .GetProperty("issueCount").GetInt32(), Is.EqualTo(1));
        }
    }

    /// <summary>Verifies a repair refusal preserves publication and nullability state.</summary>
    [Test]
    public void Serialize_RepairRefusal_WritesCompleteReportState()
    {
        var data = new ApiV1NotebookRepairData(
            "/workspace/source.mnote",
            "/workspace/output.mnote",
            2,
            ApiV1RepairPreflightStatus.Refused,
            [new ApiV1RepairIssueData("authoritative-value-invalid", "Metadata", 2)],
            metadataCount: null,
            pageCount: null,
            logicalFingerprint: null,
            outputValidationPassed: false,
            outputPublished: false,
            sourceModified: false,
            copiedAuthoritativeData: [],
            rebuiltDerivedData: []);
        var definition = ApiV1ErrorRegistry.NotebookRepairRefused;
        var response = new ApiV1Response<ApiV1NotebookRepairData>(
            ApiV1OperationCatalog.NotebooksRepair,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data,
            error: new ApiV1Error(definition, new ApiV1IssueCountDetails(1)));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookRepairResponse);

        using var document = JsonDocument.Parse(json);
        var report = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.GetProperty("preflightStatus").GetString(),
                Is.EqualTo("refused"));
            Assert.That(report.GetProperty("metadataCount").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(report.GetProperty("outputPublished").GetBoolean(), Is.False);
            Assert.That(report.GetProperty("changed").GetBoolean(), Is.False);
        }
    }
}
