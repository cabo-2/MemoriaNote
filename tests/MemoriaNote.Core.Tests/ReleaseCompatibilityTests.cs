using System.Text.Json;
using MemoriaNote.Archive;
using MemoriaNote.Persistence.SchemaV2;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests;

/// <summary>Checks the release descriptor against the implemented data formats.</summary>
[TestFixture]
public sealed class ReleaseCompatibilityTests
{
    /// <summary>Checks current and legacy notebook and archive capabilities.</summary>
    [Test]
    public void Descriptor_MatchesDataFormatVersions()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MemoriaNote.sln")))
            root = root.Parent;
        Assert.That(root, Is.Not.Null);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root!.FullName, ".github", "scripts", "release-compatibility.json")));
        var notebook = document.RootElement.GetProperty("notebook");
        var archive = document.RootElement.GetProperty("archive");
        var currentSchema = SchemaV2Format.UserVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(notebook.GetProperty("currentSchema").GetString(), Is.EqualTo(currentSchema));
            Assert.That(notebook.GetProperty("readableSchemas").EnumerateArray().Select(x => x.GetString()),
                Is.EqualTo(new[] { currentSchema }));
            Assert.That(notebook.GetProperty("migrationInputSchemas").EnumerateArray().Select(x => x.GetString()),
                Is.EqualTo(new[] { ArchiveV1Format.SupportedSourceNotebookFormatVersion }));
            Assert.That(archive.GetProperty("formatVersion").GetInt32(), Is.EqualTo(ArchiveV1Format.ArchiveFormatVersion));
            Assert.That(archive.GetProperty("restoreContentModels").EnumerateArray().Select(x => x.GetInt32()),
                Is.EqualTo(new[] { ArchiveV1ContentModel2Format.ContentModelVersion }));
            Assert.That(archive.GetProperty("migrationInputContentModels").EnumerateArray().Select(x => x.GetInt32()),
                Is.EqualTo(new[] { ArchiveV1Format.ContentModelVersion }));
            Assert.That(archive.GetProperty("writeContentModel").GetInt32(), Is.EqualTo(ArchiveV1ContentModel2Format.ContentModelVersion));
        }
    }
}
