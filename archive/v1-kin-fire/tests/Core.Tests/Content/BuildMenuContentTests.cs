using System.Text.Json;
using Core.Content;
using Core.WorldGen;

namespace Core.Tests.Content;

/// <summary>
/// What the reworked menus need from the data and the strings (ADR 0012, "Тема интерфейса, меню строительства, карта"): the
/// build menu shows a picture (the finished level-1 frame of the building atlas), a description and the requirement names
/// of every building the player can place; the big map names settlement sites and points of interest; the HUD, the tool row,
/// the command mode and the details column have their texts. Keys as built by src/Game/Ui/BuildingText.cs and
/// src/Game/World/MinimapView.cs.
/// </summary>
public sealed class BuildMenuContentTests
{
    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-BUILD-01")]
    public void EveryBuildingHasADescription()
    {
        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        foreach (BuildingDef building in catalog.Buildings.Where(b => b.PlayerBuildable))
        {
            Assert.Contains("building." + building.Id.Replace(':', '.') + ".desc", rows.Keys);
        }

        // Written ahead of their data (the outpost comes with its slice).
        Assert.Contains("building.outpost.desc", rows.Keys);
        Assert.Contains("building.wall.desc", rows.Keys);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void EveryPlayerBuildingHasAMenuPicture()
    {
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;
        using JsonDocument table = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "art", "atlas.json")));
        HashSet<string> frames = [.. table.RootElement.GetProperty("cells").EnumerateArray()
            .Where(c => c.GetProperty("kind").GetString() == "building")
            .Select(c => c.GetProperty("id").GetString()!)];

        foreach (BuildingDef building in catalog.Buildings.Where(b => b.PlayerBuildable))
        {
            Assert.Contains(building.Id + "_l1_s3", frames);
        }
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void RequirementsDetailsAndMapLabelsHaveKeys()
    {
        Dictionary<string, string[]> rows = LocalizationTests.ReadCsv(out _);
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        foreach (string kind in catalog.Buildings.SelectMany(b => b.Levels).SelectMany(l => l.Requirements).Select(r => r.Kind).Distinct())
        {
            Assert.Contains("ui.build.req." + kind, rows.Keys);
        }

        foreach (string key in new[] { "cost", "time", "requires", "gives", "none", "free", "seconds", "levels", "can_build", "empty" })
        {
            Assert.Contains("ui.build.details." + key, rows.Keys);
        }

        foreach (string key in new[] { "housing", "storage", "work", "vein", "defense", "garrison", "era", "territory" })
        {
            Assert.Contains("ui.build.gives." + key, rows.Keys);
        }

        Assert.All(WorldNames.Factions, f => Assert.Contains("ui.map.site." + WorldNames.ToName(f), rows.Keys));
        Assert.All(WorldNames.PoiKinds, k => Assert.Contains("ui.map.poi." + WorldNames.ToName(k), rows.Keys));
        foreach (string key in new[]
        {
            "ui.map.title", "ui.map.hint", "ui.map.start", "ui.map.legend.raid", "ui.map.legend.view",
            "ui.window.build_button", "ui.window.map_button",
            "ui.command.bar_selected", "ui.command.bar_none", "ui.command.hint.follow", "ui.command.disband_question", "ui.command.selection_capped",
            "ui.res.tip.food", "ui.res.tax", "ui.res.people", "ui.res.trend.line", "ui.storage.col.trend", "ui.residents.col.health", "ui.residents.col.combat",
            "ui.build.category.territory",
        })
        {
            Assert.Contains(key, rows.Keys);
        }
    }
}
