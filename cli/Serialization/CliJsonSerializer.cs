using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MemoriaNote.Cli;

internal static class CliJsonSerializer
{
    internal static string SerializeStrings(IEnumerable<string> values)
    {
        var array = values?.ToArray() ?? Array.Empty<string>();
        return JsonSerializer.Serialize(
            array,
            CliJsonSerializerContext.Default.StringArray);
    }
}

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(string[]), TypeInfoPropertyName = "StringArray")]
internal sealed partial class CliJsonSerializerContext : JsonSerializerContext;
