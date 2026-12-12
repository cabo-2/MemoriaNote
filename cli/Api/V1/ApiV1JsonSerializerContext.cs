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
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookCheckData>),
    TypeInfoPropertyName = "NotebookCheckResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookRepairData>),
    TypeInfoPropertyName = "NotebookRepairResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookBackupData>),
    TypeInfoPropertyName = "NotebookBackupResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookRestoreData>),
    TypeInfoPropertyName = "NotebookRestoreResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookMigrationData>),
    TypeInfoPropertyName = "NotebookMigrationResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookImportData>),
    TypeInfoPropertyName = "NotebookImportResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1NotebookExportData>),
    TypeInfoPropertyName = "NotebookExportResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1PageData>),
    TypeInfoPropertyName = "PageResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1PageListData>),
    TypeInfoPropertyName = "PageListResponse")]
[JsonSerializable(
    typeof(ApiV1StreamItem<ApiV1PageSummaryData>),
    TypeInfoPropertyName = "PageSummaryStreamItem")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1PageFindData>),
    TypeInfoPropertyName = "PageFindResponse")]
[JsonSerializable(
    typeof(ApiV1StreamItem<ApiV1PageFindItemData>),
    TypeInfoPropertyName = "PageFindStreamItem")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1PageMutationData>),
    TypeInfoPropertyName = "PageMutationResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1PageDeleteData>),
    TypeInfoPropertyName = "PageDeleteResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1TagCatalogData>),
    TypeInfoPropertyName = "TagCatalogResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1PageTagsData>),
    TypeInfoPropertyName = "PageTagsResponse")]
[JsonSerializable(
    typeof(ApiV1Response<ApiV1TagMutationData>),
    TypeInfoPropertyName = "TagMutationResponse")]
internal sealed partial class ApiV1JsonSerializerContext : JsonSerializerContext;
