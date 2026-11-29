using System.Text.Json;
using NUnit.Framework;

namespace MemoriaNote.Cli.Tests;

/// <summary>Verifies the CLI uses source-generated System.Text.Json metadata.</summary>
[TestFixture]
public sealed class SystemTextJsonAotTests
{
    /// <summary>Verifies reflection fallback is disabled in the CLI test process.</summary>
    [Test]
    public void ReflectionSerialization_IsDisabledForCliTests()
    {
        Assert.That(JsonSerializer.IsReflectionEnabledByDefault, Is.False);
    }

    /// <summary>Verifies empty input uses the generated string array contract.</summary>
    [Test]
    public void SerializeStrings_EmptyInput_WritesEmptyArray()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(CliJsonSerializer.SerializeStrings(null), Is.EqualTo("[]"));
            Assert.That(CliJsonSerializer.SerializeStrings(Array.Empty<string>()), Is.EqualTo("[]"));
        }
    }

    /// <summary>Verifies ordering and escaping remain compatible with the default serializer.</summary>
    [Test]
    public void SerializeStrings_Values_PreserveOrderAndEscaping()
    {
        var result = CliJsonSerializer.SerializeStrings(new[]
        {
            "first",
            "quote\"",
            "slash\\",
            "line\nbreak",
            "日本語"
        });

        Assert.That(
            result,
            Is.EqualTo(
                "[\"first\",\"quote\\u0022\",\"slash\\\\\",\"line\\nbreak\"," +
                "\"\\u65E5\\u672C\\u8A9E\"]"));
    }
}
