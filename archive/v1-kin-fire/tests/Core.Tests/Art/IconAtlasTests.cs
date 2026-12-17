using System.Text.Json;
using ArtGen;
using Core.Jobs;
using Core.Tests.Content;
using Game.Ui;
using Json.Schema;

namespace Core.Tests.Art;

/// <summary>
/// The icon atlas (iteration 2, wave 2, docs/iteration2/04_ui_design.md A7): ArtGen draws it the same way every time and the
/// committed PNG is that drawing; every icon id is drawn and unique; every item, building, profession and job of the content
/// has an icon in <c>data/ui/icons.json</c>, which names only icons the atlas has; the silhouettes of the icons differ in pairs.
/// </summary>
public sealed class IconAtlasTests(ITestOutputHelper output)
{
    // Item silhouettes must differ by at least this many pixels of the 16×16 mask (the design's rule); other icons are looser
    // because a group's icon may share a theme with an item's.
    private const int ItemDistance = 20;
    private const int AnyDistance = 8;

    private static string DataPath => Path.Combine(TestPaths.Data, IconsFile.Folder, IconsFile.FileName);

    private static IconsFile Icons { get; } = IconsFile.Parse(File.ReadAllText(DataPath));

    private static List<string> ContentIds(string folder, string file)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, folder, file)));
        return doc.RootElement.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToList();
    }

    private static int Distance(bool[] a, bool[] b)
    {
        int d = 0;
        for (int i = 0; i < a.Length; i++)
        {
            d += a[i] != b[i] ? 1 : 0;
        }

        return d;
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void TheCommittedAtlasIsWhatArtGenDraws()
    {
        byte[] drawn = IconArt.Png();

        Assert.Equal(drawn, IconArt.Png());
        PngContent.AssertCommittedMatches(IconArt.AtlasPath, drawn);
        Canvas atlas = IconArt.Generate();
        Assert.Equal((IconAtlasLayout.Width, IconAtlasLayout.Height), (atlas.Width, atlas.Height));
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void EveryIconIsUniqueDrawnAndInsideItsCell()
    {
        IReadOnlyList<string> ids = IconAtlasLayout.Ids;
        Canvas atlas = IconArt.Generate();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.InRange(ids.Count, 90, IconAtlasLayout.Columns * IconAtlasLayout.Rows);
        foreach (string id in ids)
        {
            int drawn = 0;
            for (int y = 0; y < IconAtlasLayout.Cell; y++)
            {
                for (int x = 0; x < IconAtlasLayout.Cell; x++)
                {
                    drawn += atlas.Get(IconAtlasLayout.CellX(id) + x, IconAtlasLayout.CellY(id) + y).A > 0 ? 1 : 0;
                }
            }

            Assert.True(drawn > IconAtlasLayout.Cell * IconAtlasLayout.Cell / 6, $"{id} is nearly empty ({drawn} pixels)");
        }

        Assert.Throws<KeyNotFoundException>(() => IconAtlasLayout.IndexOf("no_such_icon"));
        Assert.Throws<ArgumentException>(() => IconArt.Draw("no_such_icon"));
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void TheDataMatchesItsSchemaAndNamesOnlyDrawnIcons()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", IconsFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);

        foreach ((string section, IReadOnlyDictionary<string, string> map) in Icons.Sections)
        {
            Assert.NotEmpty(map);
            foreach ((string key, string icon) in map)
            {
                Assert.True(IconAtlasLayout.Has(icon), $"{section}.{key}: the atlas has no icon '{icon}'");
            }
        }

        Assert.Equal("item_wood", IconsFile.Lookup(Icons.Items, "wood"));
        Assert.Null(IconsFile.Lookup(Icons.Items, "no_such_item"));
        Assert.Null(IconsFile.Lookup(Icons.Items, null));
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void EveryItemBuildingProfessionAndJobHasAnIcon()
    {
        foreach (string id in ContentIds("items", "basic.json"))
        {
            Assert.True(Icons.Items.ContainsKey(id), $"item '{id}' has no icon");
        }

        foreach (string id in ContentIds("buildings", "buildings.json"))
        {
            Assert.True(Icons.Buildings.ContainsKey(id), $"building '{id}' has no icon");
        }

        foreach (string id in ContentIds("professions", "professions.json"))
        {
            Assert.True(Icons.Professions.ContainsKey(id), $"profession '{id}' has no icon");
        }

        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            Assert.True(Icons.Jobs.ContainsKey(JobKinds.Names[(int)kind]), $"job '{kind}' has no icon");
        }

        Assert.Equal(["food", "wood", "stone", "metal", "weapon", "money", "storage", "residents", "prosperity"], Icons.Groups.Keys.ToArray()); // step 3a: prosperity
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void SilhouettesDifferInPairs()
    {
        IReadOnlyList<string> ids = IconAtlasLayout.Ids;
        bool[][] masks = ids.Select(IconArt.Mask).ToArray();
        var tooClose = new List<string>();
        int closest = int.MaxValue;
        for (int i = 0; i < ids.Count; i++)
        {
            for (int j = i + 1; j < ids.Count; j++)
            {
                int d = Distance(masks[i], masks[j]);
                bool bothItems = ids[i].StartsWith("item_", StringComparison.Ordinal) && ids[j].StartsWith("item_", StringComparison.Ordinal);
                int need = bothItems ? ItemDistance : AnyDistance;
                closest = Math.Min(closest, d);
                if (d < need)
                {
                    tooClose.Add($"{ids[i]} / {ids[j]}: {d} < {need}");
                }
            }
        }

        output.WriteLine($"closest pair: {closest} pixels");
        Assert.True(tooClose.Count == 0, string.Join("; ", tooClose));
    }
}
