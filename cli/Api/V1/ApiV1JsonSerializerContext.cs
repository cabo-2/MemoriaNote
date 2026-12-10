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
internal sealed partial class ApiV1JsonSerializerContext : JsonSerializerContext;
