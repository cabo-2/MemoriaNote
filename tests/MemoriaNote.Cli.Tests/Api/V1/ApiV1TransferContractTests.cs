using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies source-generated bulk transfer API contracts.</summary>
[TestFixture]
public sealed class ApiV1TransferContractTests
{
    /// <summary>Verifies dry-run reports planned counts without claiming a change.</summary>
    [Test]
    public void Serialize_ImportDryRun_WritesModesCountsAndNoChange()
    {
        var response = new ApiV1Response<ApiV1NotebookImportData>(
            ApiV1OperationCatalog.NotebooksImport,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            new ApiV1NotebookImportData(
                new ApiV1NotebookReference("notes.mnote", "/workspace/notes.mnote"),
                "/workspace/input",
                [".txt", ".md"],
                ApiV1ImportNameMode.StripSelectedExtension,
                ApiV1ImportConflictPolicy.Replace,
                dryRun: true,
                createdCount: 2,
                replacedCount: 1,
                skippedCount: 0));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookImportResponse);

        using var document = JsonDocument.Parse(json);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(data.GetProperty("extensions").EnumerateArray()
                .Select(value => value.GetString()), Is.EqualTo(new[] { ".txt", ".md" }));
            Assert.That(data.GetProperty("nameMode").GetString(),
                Is.EqualTo("strip-selected-extension"));
            Assert.That(data.GetProperty("conflictPolicy").GetString(),
                Is.EqualTo("replace"));
            Assert.That(data.GetProperty("createdCount").GetInt32(), Is.EqualTo(2));
            Assert.That(data.GetProperty("changed").GetBoolean(), Is.False);
        }
    }

    /// <summary>Verifies invalid extension details disclose only the input index.</summary>
    [Test]
    public void Serialize_InvalidExtension_WritesOnlyIndex()
    {
        var definition = ApiV1ErrorRegistry.ImportInvalidExtension;
        var response = new ApiV1Response<ApiV1NotebookImportData>(
            ApiV1OperationCatalog.NotebooksImport,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data: null,
            error: new ApiV1Error(definition, new ApiV1ExtensionIndexDetails(2)));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookImportResponse);

        using var document = JsonDocument.Parse(json);
        var details = document.RootElement.GetProperty("error").GetProperty("details");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(details.GetProperty("index").GetInt32(), Is.EqualTo(2));
            Assert.That(details.EnumerateObject().Count(), Is.EqualTo(1));
        }
    }
}
