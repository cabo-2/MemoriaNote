using System.Text.Json;
using MemoriaNote.Cli.Api.V1;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests.Api.V1;

/// <summary>Verifies source-generated workspace and notebook API contracts.</summary>
[TestFixture]
public sealed class ApiV1WorkspaceNotebookContractTests
{
    /// <summary>Verifies status preserves a selected notebook and numeric format.</summary>
    [Test]
    public void Serialize_WorkspaceStatus_WritesTypedState()
    {
        var response = new ApiV1Response<ApiV1WorkspaceStatusData>(
            ApiV1OperationCatalog.WorkspaceStatus,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            new ApiV1WorkspaceStatusData(
                "/workspace",
                new ApiV1NotebookReference(
                    "notes.mnote",
                    "/workspace/notes.mnote"),
                ApiV1WorkspaceStatusKind.ReadOnly,
                ApiV1WorkspaceStatusSubject.Notebook,
                formatVersion: 2));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.WorkspaceStatusResponse);

        using var document = JsonDocument.Parse(json);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(data.GetProperty("workspacePath").GetString(),
                Is.EqualTo("/workspace"));
            Assert.That(data.GetProperty("selection").GetProperty("name").GetString(),
                Is.EqualTo("notes.mnote"));
            Assert.That(data.GetProperty("status").GetString(), Is.EqualTo("read-only"));
            Assert.That(data.GetProperty("subject").GetString(), Is.EqualTo("notebook"));
            Assert.That(data.GetProperty("formatVersion").GetInt64(), Is.EqualTo(2));
        }
    }

    /// <summary>Verifies list entries retain nullability and stable tokens.</summary>
    [Test]
    public void Serialize_NotebookList_WritesNullableEntryFields()
    {
        var response = new ApiV1Response<ApiV1NotebookListData>(
            ApiV1OperationCatalog.NotebooksList,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            new ApiV1NotebookListData(
                "/workspace",
                [
                    new ApiV1NotebookListEntry(
                        "missing.mnote",
                        "/workspace/missing.mnote",
                        isCurrent: true,
                        ApiV1NotebookStatusKind.Missing,
                        entryKind: null,
                        formatVersion: null)
                ]));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookListResponse);

        using var document = JsonDocument.Parse(json);
        var entry = document.RootElement.GetProperty("data")
            .GetProperty("entries")[0];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.GetProperty("status").GetString(), Is.EqualTo("missing"));
            Assert.That(entry.GetProperty("entryKind").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(entry.GetProperty("formatVersion").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
        }
    }

    /// <summary>Verifies metadata distinguishes managed and extension null values.</summary>
    [Test]
    public void Serialize_Metadata_WritesManagedAndExtensionValuesLosslessly()
    {
        var response = new ApiV1Response<ApiV1NotebookMetadataData>(
            ApiV1OperationCatalog.NotebooksMetadataGet,
            ApiV1Outcome.Success,
            ApiV1ExitStatus.Success,
            new ApiV1NotebookMetadataData(
                new ApiV1NotebookDescriptor(
                    "notes.mnote",
                    "/workspace/notes.mnote",
                    formatVersion: 2,
                    readOnly: false),
                new ApiV1ManagedMetadata(
                    "Title",
                    string.Empty,
                    "Author",
                    "tag",
                    readOnly: false,
                    createTime: null),
                [new ApiV1MetadataExtension("X-Nullable", null)]));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookMetadataResponse);

        using var document = JsonDocument.Parse(json);
        var data = document.RootElement.GetProperty("data");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(data.GetProperty("managed").GetProperty("createTime").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
            Assert.That(data.GetProperty("managed").GetProperty("readOnly").GetBoolean(),
                Is.False);
            Assert.That(data.GetProperty("extensions")[0].GetProperty("key").GetString(),
                Is.EqualTo("X-Nullable"));
            Assert.That(data.GetProperty("extensions")[0].GetProperty("value").ValueKind,
                Is.EqualTo(JsonValueKind.Null));
        }
    }

    /// <summary>Verifies operation-specific errors use generated typed details.</summary>
    [Test]
    public void Serialize_NotebookNotFound_WritesStableErrorDetails()
    {
        var definition = ApiV1ErrorRegistry.NotebookNotFound;
        var response = new ApiV1Response<ApiV1NotebookMetadataData>(
            ApiV1OperationCatalog.NotebooksMetadataGet,
            ApiV1Outcome.Failure,
            definition.ExitStatus,
            data: null,
            error: new ApiV1Error(
                definition,
                new ApiV1NotebookNotFoundDetails(
                    "/workspace",
                    "notes.mnote",
                    "/workspace/notes.mnote")));

        var json = JsonSerializer.Serialize(
            response,
            ApiV1JsonSerializerContext.Default.NotebookMetadataResponse);

        using var document = JsonDocument.Parse(json);
        var error = document.RootElement.GetProperty("error");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.GetProperty("code").GetString(),
                Is.EqualTo("notebook.not_found"));
            Assert.That(error.GetProperty("details").GetProperty("workspacePath").GetString(),
                Is.EqualTo("/workspace"));
            Assert.That(error.GetProperty("details").GetProperty("name").GetString(),
                Is.EqualTo("notes.mnote"));
            Assert.That(error.GetProperty("details").GetProperty("path").GetString(),
                Is.EqualTo("/workspace/notes.mnote"));
        }
    }
}
