using MemoriaNote.Diagnostics;
using NUnit.Framework;

namespace MemoriaNote.Core.Tests.Diagnostics;

/// <summary>Verifies the deterministic notebook benchmark fixture contract.</summary>
[TestFixture]
public sealed class NotebookBenchmarkFixtureTests
{
    /// <summary>Verifies fixed logical values at the fixture boundaries.</summary>
    [Test]
    public void Create_DefaultFixture_HasFixedBoundaryValues()
    {
        var fixture = NotebookBenchmarkFixture.Create();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fixture.Descriptor.Identity, Is.EqualTo("notebook-benchmark-v1"));
            Assert.That(fixture.Pages, Has.Count.EqualTo(1024));
            Assert.That(fixture.Pages[0].PageId.ToString(),
                Is.EqualTo("00000000-0000-4000-8000-000000000001"));
            Assert.That(fixture.Pages[1023].PageId.ToString(),
                Is.EqualTo("00000000-0000-4000-8000-000000000400"));
            Assert.That(fixture.Pages[0].Name, Is.EqualTo("benchmark-page-000000"));
            Assert.That(fixture.Pages[1023].Name, Is.EqualTo("benchmark-page-001023"));
            Assert.That(fixture.Pages[0].Tag, Is.EqualTo("benchmark-tag-00"));
            Assert.That(fixture.Pages[1023].Tag, Is.EqualTo("benchmark-tag-15"));
            Assert.That(fixture.Pages[0].InitialBody, Has.Length.EqualTo(4096));
            Assert.That(fixture.Pages[0].InitialBody[..26],
                Is.EqualTo("abcdefghijklmnopqrstuvwxyz"));
            Assert.That(fixture.Pages[0].UpdatedBody[..26],
                Is.EqualTo("nopqrstuvwxyzabcdefghijklm"));
            Assert.That(fixture.UpdatedPageIndexes, Has.Count.EqualTo(256));
            Assert.That(fixture.Permutation.Take(8),
                Is.EqualTo(new[] { 629, 949, 63, 696, 681, 962, 591, 684 }));
            Assert.That(fixture.Permutation.TakeLast(8),
                Is.EqualTo(new[] { 998, 724, 105, 823, 258, 425, 330, 451 }));
            Assert.That(fixture.InitialLogicalChecksum, Is.EqualTo(
                "178f4a4f744047d5228f4f9db3a9a4e87681b87a28f901e36c1fc99bb24fdb75"));
            Assert.That(fixture.FinalLogicalChecksum, Is.EqualTo(
                "3048b3340c1b349af7f28a48a9ce9f2230753c11b20a1619e808464e592701e5"));
        }
    }

    /// <summary>Verifies xorshift64* wraparound remains runtime-independent.</summary>
    [Test]
    public void NextRandom_FixedSeed_HasStableVector()
    {
        var state = NotebookBenchmarkFixture.PermutationSeed;

        var values = Enumerable.Range(0, 4)
            .Select(_ => NotebookBenchmarkFixture.NextRandom(ref state))
            .ToArray();

        Assert.That(values, Is.EqualTo(new ulong[]
        {
            0x0ABE7683C57CADC3UL,
            0x9F2885D69FD771BCUL,
            0xFFE35A6D527C208DUL,
            0xB4F3FE90F4D59137UL
        }));
    }
}
