#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MemoriaNote.Application;
using MemoriaNote.Domain;
using MemoriaNote.Persistence.SchemaV2;

namespace MemoriaNote.Diagnostics;

internal sealed record NotebookBenchmarkFixtureSettings(
    string Identity,
    int PageCount,
    int BodySizeBytes,
    int RandomWriteCount,
    int RandomReadCount,
    int TagCount)
{
    internal static NotebookBenchmarkFixtureSettings Default { get; } = new(
        "notebook-benchmark-v1",
        PageCount: 1024,
        BodySizeBytes: 4096,
        RandomWriteCount: 256,
        RandomReadCount: 512,
        TagCount: 16);
}

internal sealed record NotebookBenchmarkPage(
    PageId PageId,
    string Name,
    DateTimeOffset CreateTimeUtc,
    string InitialBody,
    string UpdatedBody,
    string Tag);

internal sealed class NotebookBenchmarkFixture
{
    internal const ulong PermutationSeed = 0x004D454D4F524941UL;
    internal static readonly DateTimeOffset CreateTimeOrigin =
        new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    internal static readonly DateTimeOffset UpdateTimeOrigin =
        new(2020, 1, 2, 0, 0, 0, TimeSpan.Zero);

    private NotebookBenchmarkFixture(
        NotebookBenchmarkFixtureSettings settings,
        IReadOnlyList<NotebookBenchmarkPage> pages,
        IReadOnlyList<int> permutation)
    {
        Settings = settings;
        Pages = pages;
        Permutation = permutation;
        UpdatedPageIndexes = permutation
            .Take(settings.RandomWriteCount)
            .ToHashSet();
    }

    internal NotebookBenchmarkFixtureSettings Settings { get; }

    internal IReadOnlyList<NotebookBenchmarkPage> Pages { get; }

    internal IReadOnlyList<int> Permutation { get; }

    internal IReadOnlySet<int> UpdatedPageIndexes { get; }

    internal string InitialLogicalChecksum => LogicalChecksum(updated: false);

    internal string FinalLogicalChecksum => LogicalChecksum(updated: true);

    internal NotebookBenchmarkFixtureDescriptor Descriptor => new(
        Settings.Identity,
        Settings.PageCount,
        Settings.BodySizeBytes,
        Settings.RandomWriteCount,
        Settings.RandomReadCount,
        Settings.TagCount);

    internal static NotebookBenchmarkFixture Create(
        NotebookBenchmarkFixtureSettings? settings = null)
    {
        settings ??= NotebookBenchmarkFixtureSettings.Default;
        Validate(settings);

        var pages = Enumerable.Range(0, settings.PageCount)
            .Select(index => CreatePage(settings, index))
            .ToArray();
        return new NotebookBenchmarkFixture(
            settings,
            Array.AsReadOnly(pages),
            Array.AsReadOnly(CreatePermutation(settings.PageCount)));
    }

    internal static ulong NextRandom(ref ulong state)
    {
        unchecked
        {
            state ^= state >> 12;
            state ^= state << 25;
            state ^= state >> 27;
            return state * 2685821657736338717UL;
        }
    }

    internal static string PageIdText(int index) =>
        "00000000-0000-4000-8000-" +
        (index + 1).ToString("x12", CultureInfo.InvariantCulture);

    internal static string PageName(int index) =>
        $"benchmark-page-{index:D6}";

    internal static string TagName(int index) =>
        $"benchmark-tag-{index:D2}";

    internal static string CreateBody(int pageIndex, int byteCount, int offset)
    {
        var characters = new char[byteCount];
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = (char)('a' +
                ((pageIndex + index + offset) % 26));
        }

        return new string(characters);
    }

    internal string StoredTimestamp(DateTimeOffset value) =>
        SchemaV2PageValueCodec.FormatTimestamp(value);

    private string LogicalChecksum(bool updated)
    {
        var updateOrdinals = Enumerable.Range(0, Settings.RandomWriteCount)
            .ToDictionary(ordinal => Permutation[ordinal], ordinal => ordinal);
        var builder = new NotebookLogicalFingerprintBuilder();
        for (var index = 0; index < Pages.Count; index++)
        {
            var page = Pages[index];
            var ordinal = 0;
            var isUpdated = updated && updateOrdinals.TryGetValue(index, out ordinal);
            var updateTime = isUpdated
                ? UpdateTimeOrigin.AddSeconds(ordinal)
                : page.CreateTimeUtc;
            builder.Add(new CurrentNotebookPageRecord(
                page.PageId.ToString(),
                page.Name,
                SchemaV2PageValueCodec.FormatTimestamp(page.CreateTimeUtc),
                SchemaV2PageValueCodec.FormatTimestamp(updateTime),
                isUpdated ? 2 : 1,
                SchemaV2TagCodec.Encode([page.Tag]),
                isUpdated ? page.UpdatedBody : page.InitialBody));
        }

        return Convert.ToHexString(builder.Build().PageDigest).ToLowerInvariant();
    }

    private static NotebookBenchmarkPage CreatePage(
        NotebookBenchmarkFixtureSettings settings,
        int index)
    {
        return new NotebookBenchmarkPage(
            PageId.FromGuid(Guid.Parse(PageIdText(index))),
            PageName(index),
            CreateTimeOrigin.AddSeconds(index),
            CreateBody(index, settings.BodySizeBytes, offset: 0),
            CreateBody(index, settings.BodySizeBytes, offset: 13),
            TagName(index % settings.TagCount));
    }

    private static int[] CreatePermutation(int count)
    {
        var values = Enumerable.Range(0, count).ToArray();
        var state = PermutationSeed;
        for (var index = values.Length - 1; index > 0; index--)
        {
            var swapIndex = (int)(NextRandom(ref state) % (ulong)(index + 1));
            (values[index], values[swapIndex]) =
                (values[swapIndex], values[index]);
        }

        return values;
    }

    private static void Validate(NotebookBenchmarkFixtureSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Identity))
            throw new ArgumentException("A fixture identity is required.", nameof(settings));
        if (settings.PageCount <= 0 || settings.BodySizeBytes <= 0 ||
            settings.TagCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(settings));
        }
        if (settings.RandomWriteCount < 0 ||
            settings.RandomWriteCount > settings.PageCount ||
            settings.RandomReadCount <= 0 ||
            settings.RandomReadCount > settings.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(settings));
        }
    }
}
