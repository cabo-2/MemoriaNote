using NUnit.Framework;
using Tomlyn;

namespace MemoriaNote.Core.Tests.Functional;

/// <summary>Verifies Core uses source-generated Tomlyn metadata.</summary>
[TestFixture]
public sealed class TomlynAotTests
{
    /// <summary>Verifies reflection fallback is disabled and DOM metadata is available.</summary>
    [Test]
    public void TomlSerialization_UsesGeneratedMetadataWithoutReflectionFallback()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TomlSerializer.IsReflectionEnabledByDefault, Is.False);
            Assert.That(WorkspaceTomlSerializerContext.Default.TomlTable, Is.Not.Null);
        }
    }
}
