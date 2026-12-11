using System.Text.Json.Serialization;

namespace MemoriaNote.Cli.Api.V1;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false)]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1EmptyData>),
    TypeInfoPropertyName = "EmptyDataResponse")]
[JsonSerializable(
    typeof(ApiV1StreamItem<ApiV1EmptyData>),
    TypeInfoPropertyName = "EmptyDataStreamItem")]
[JsonSerializable(typeof(ApiV1StreamResult))]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1WorkspaceStatusData>),
    TypeInfoPropertyName = "WorkspaceStatusResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookListData>),
    TypeInfoPropertyName = "NotebookListResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookCreateData>),
    TypeInfoPropertyName = "NotebookCreateResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookSelectData>),
    TypeInfoPropertyName = "NotebookSelectResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookMetadataData>),
    TypeInfoPropertyName = "NotebookMetadataResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookMetadataUpdateData>),
    TypeInfoPropertyName = "NotebookMetadataUpdateResponse")]
internal sealed partial class ApiV1JsonSerializerContext : JsonSerializerContext;
