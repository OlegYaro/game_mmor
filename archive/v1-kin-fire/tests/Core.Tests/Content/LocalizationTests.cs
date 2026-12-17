using Core.Content;

namespace Core.Tests.Content;

public sealed class LocalizationTests
{
    // Godot translation CSV: first column "keys", then one column per locale code (docs: localization_using_spreadsheets).
    // Values may be quoted (commas and line breaks inside quotes, "" for a quote).
    internal static Dictionary<string, string[]> ReadCsv(out string[] header)
    {
        List<string[]> records = ParseCsv(File.ReadAllText(Path.Combine(TestPaths.Locale, "strings.csv")));
        header = records[0];
        Dictionary<string, string[]> rows = new(StringComparer.Ordinal);
        foreach (string[] cells in records.Skip(1))
        {
            Assert.True(rows.TryAdd(cells[0], cells), "Duplicate key " + cells[0]);
        }

        return rows;
    }

    private static List<string[]> ParseCsv(string text)
    {
        List<string[]> records = [];
        List<string> cells = [];
        System.Text.StringBuilder cell = new();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                cells.Add(cell.ToString());
                cell.Clear();
                if (cells.Count > 1 || cells[0].Length > 0)
                {
                    records.Add([.. cells]);
                }

                cells.Clear();
            }
            else if (c != '\r')
            {
                cell.Append(c);
            }
        }

        if (cell.Length > 0 || cells.Count > 0)
        {
            cells.Add(cell.ToString());
            records.Add([.. cells]);
        }

        return records;
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryKeyHasRussianAndEnglish()
    {
        Dictionary<string, string[]> rows = ReadCsv(out string[] header);

        Assert.Equal(["keys", "ru", "en"], header);
        Assert.NotEmpty(rows);
        foreach ((string key, string[] cells) in rows)
        {
            Assert.Equal(3, cells.Length);
            Assert.False(string.IsNullOrWhiteSpace(cells[1]), key + " has no ru");
            Assert.False(string.IsNullOrWhiteSpace(cells[2]), key + " has no en");
        }

        Assert.Contains("ui.hud.day", rows.Keys);
        Assert.Contains("ui.speed.paused", rows.Keys);
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryContentItemHasANameKey()
    {
        Dictionary<string, string[]> rows = ReadCsv(out _);
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        foreach (ItemDef item in catalog.Items)
        {
            Assert.Contains(item.EffectiveNameKey, rows.Keys);
        }
    }

    /// <summary>
    /// The build menu (src/Game/Ui/BuildMenu.cs) lists every building of the catalog under a tab per category, so each
    /// building needs its name and each used category its tab title. Keys as built by src/Game/Ui/BuildingText.cs.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-BUILD-01")]
    public void EveryBuildingHasANameAndACategoryKey()
    {
        Dictionary<string, string[]> rows = ReadCsv(out _);
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        foreach (BuildingDef building in catalog.Buildings)
        {
            Assert.Contains("building." + building.Id.Replace(':', '.') + ".name", rows.Keys);
            Assert.Contains("ui.build.category." + building.Category, rows.Keys);
        }

        Assert.Contains("building.sawmill.name", rows.Keys);
        Assert.Contains("building.stonecutter.name", rows.Keys);
    }

    /// <summary>
    /// A grey building names the requirement it misses (MVP i4, src/Game/Ui/BuildingText.RequirementText): the era by its
    /// name, the residents needed, or the specialist; keys of every era and requirement kind exist.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-TECH-03")]
    public void EveryEraAndRequirementReasonHasAKey()
    {
        Dictionary<string, string[]> rows = ReadCsv(out _);
        ContentCatalog catalog = ContentCatalog.Load(TestPaths.LoadDataSource()).Catalog!;

        Assert.All(catalog.Eras, era => Assert.Contains("era." + era.Id + ".name", rows.Keys));
        foreach (string kind in new[] { "era", "population", "specialist" })
        {
            Assert.Contains("ui.build.reason.need_" + kind, rows.Keys);
        }

        Assert.All(catalog.Buildings.SelectMany(b => b.Levels).SelectMany(l => l.Requirements).Where(r => r.Kind == "specialist"),
            r => Assert.Contains("profession." + r.Value + ".name", rows.Keys));
    }

    /// <summary>
    /// Keys the game builds from Core's names (src/Game/Ui/ResidentsWindow.cs, BuildingText.ResultKey, BuildMode): the
    /// Residents window names every job kind a resident walks to or works at (a craftsman in a workshop, a miner, a
    /// drilling soldier included), its phase and its state; every result Core still gives has a message and a reason.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryJobKindPhaseStateAndResultTheGameNamesHasAKey()
    {
        Dictionary<string, string[]> rows = ReadCsv(out _);

        Assert.All(Core.Jobs.JobKinds.Names.Skip(1), name => Assert.Contains("ui.residents.work." + name, rows.Keys));
        Assert.All(Core.Jobs.JobKinds.PhaseNames, name => Assert.Contains("ui.residents.phase." + name, rows.Keys));
        Assert.All(Enum.GetNames<Core.Residents.ResidentState>(), name => Assert.Contains("ui.residents.state." + name.ToLowerInvariant(), rows.Keys));
        Assert.All(Core.Jobs.JobKinds.WorkTypes, kind => Assert.Contains("ui.residents.job." + Core.Jobs.JobKinds.NameOf(kind), rows.Keys));

        // None and Ok are no messages; the rest are results Core no longer gives (P-75, wave 2 of the army).
        string[] notShown = ["none", "ok", "too_far_from_center", "disband_forbidden", "not_skilled", "level_too_low"];
        foreach (Core.Buildings.BuildResult result in Enum.GetValues<Core.Buildings.BuildResult>())
        {
            string name = Core.Buildings.Construction.NameOf(result);
            if (!notShown.Contains(name))
            {
                Assert.Contains("ui.build.result." + name, rows.Keys);
                Assert.Contains("build.reason." + name, rows.Keys);
            }
        }
    }

    // The stop reasons the game finds itself (src/Game/Ui/TimeWarpDriver.cs).
    private static readonly string[] _gameStops = ["letter", "news", "battle"];

    /// <summary>
    /// The fast time (concept rework step 1, wave 3, UX-19; src/Game/Ui/Hud.cs, TimeWarpDriver.cs): every stop reason Core names, the
    /// game's own (a letter, the news, the battle), every refusal and block, and every goal's line, tip and caption have a text.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-TIME-02")]
    [Trait("Req", "FR-UI-09")]
    public void EveryKeyOfTheFastTimeHasAText()
    {
        Dictionary<string, string[]> rows = ReadCsv(out _);
        Assert.All(Enum.GetValues<Core.Sim.TimeStop>(), stop => Assert.Contains(Core.Sim.TimeWarp.KeyOf(stop), rows.Keys));
        Assert.All(_gameStops, name => Assert.Contains("ui.warp.stop." + name, rows.Keys));
        Assert.All(Enum.GetValues<Core.Sim.WaitRefusal>(), r => Assert.Contains("ui.warp.refused." + Core.Sim.TimeWarp.NameOf(r), rows.Keys));
        Assert.All(Enum.GetValues<Core.Sim.FastBlock>(), b => Assert.Contains("ui.warp.block." + Core.Sim.TimeWarp.NameOf(b), rows.Keys));
        foreach (Core.Sim.WaitGoal goal in Enum.GetValues<Core.Sim.WaitGoal>().Where(g => g != Core.Sim.WaitGoal.None))
        {
            string name = Core.Sim.TimeWarp.NameOf(goal);
            Assert.Contains("ui.warp.goal." + name, rows.Keys);
            Assert.Contains("ui.warp.goal_tip." + name, rows.Keys);
            Assert.Contains("ui.warp.on." + name, rows.Keys);
        }
    }
}
