using Tomlyn.Model;
using Tomlyn.Serialization;

namespace MemoriaNote.Persistence
{
    [TomlSerializable(typeof(TomlTable), TypeInfoPropertyName = "TomlTable")]
    internal partial class WorkspaceTomlSerializerContext : TomlSerializerContext
    {
    }
}
