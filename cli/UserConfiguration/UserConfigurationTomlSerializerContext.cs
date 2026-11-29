using Tomlyn.Model;
using Tomlyn.Serialization;

namespace MemoriaNote.Cli.UserConfig
{
    [TomlSerializable(typeof(TomlTable), TypeInfoPropertyName = "TomlTable")]
    internal partial class UserConfigurationTomlSerializerContext : TomlSerializerContext
    {
    }
}
