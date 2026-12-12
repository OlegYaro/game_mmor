using Core.Buildings;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim;
using Core.WorldGen;
using Game.Cinema;
using Game.Ui;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Ui;

/// <summary>
/// The board of the clues of the search (concept rework step 3b wave 3б.5, A2-04; <see cref="SearchText"/>): which investigation it shows, the
/// title with the day of the raid and, once the camp is found, its clan and chief; the level and what the next one gives; every kind of clue in
/// words with who brought it, the day and the places it crossed out; the places «Показать» takes the camera to; «Послать по следу» with Core's
/// refusal; every word in both languages.
/// </summary>
public sealed class SearchTextTests
{
    private static readonly Lazy<Dictionary<string, string[]>> _strings = new(() => LocalizationTests.ReadCsv(out _));

    // The words in Russian, as the game's translation would give them (a missing key stays its key and fails the tests below).
    private static string Ru(string key) => _strings.Value.TryGetValue(key, out string[]? row) ? row[1] : key;

    // Seed 1001 on 2048: twelve sites of the orcs, three of them with a camp, so a circle has something to cross out.
    private static (Simulation Sim, SettlementRecord Camp) NewGame()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(1001, 2048, Difficulty.Normal));
        Build(sim, "campfire");
        SettlementRecord camp = sim.World!.Factions.Settlements.First(r => FactionIds.IsEvil(sim.Content, r.Faction));
        return (sim, camp);
    }

    // A raid of `camp` on the player warned of now: its investigation opens (the watchman's side).
    private static Investigation Raid(Simulation sim, SettlementRecord camp)
    {
        GameWorld world = sim.World!;
        Assert.True(RaidParty.TryLaunch(sim, world, camp.Faction, PartyKind.Raid, 60, camp.Id, out PartyRecord? party, out _));
        SearchRules.Open(sim, world, party!);
        return world.Investigations.All[^1];
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR-07")]
    public void TheBoardOfAnOpenSearchAsksWhoRaidedUsAndShowsTheWatchmansSideTheLevelAndWhatIsLeft()
    {
        (Simulation sim, SettlementRecord camp) = NewGame();
        Assert.Null(SearchText.Of(sim, 0, Ru));
        Assert.False(SearchText.HasAny(sim));

        Investigation opened = Raid(sim, camp);
        Assert.True(SearchText.HasOpen(sim));
        SearchBoardView view = SearchText.Of(sim, 0, Ru)!;
        Assert.Equal((opened.Id, true, (int)opened.Level), (view.Id, view.Open, view.Level));
        Assert.Equal("Кто напал на нас 1-го дня?", view.Title);
        Assert.Equal(Ru(SearchText.LevelKey(view.Level)), view.LevelName);
        Assert.Equal($"Осталось мест: {opened.AliveCount} из {opened.Candidates.Count}", view.LeftText);
        Assert.Equal((opened.AliveCount, opened.Candidates.Count), (view.Left, view.Total));

        // The watchman's clue: an arrow along the side, who and when, and the places it crossed out in words.
        SearchClueView side = Assert.Single(view.Clues);
        Assert.Equal((ClueKind.Direction, SearchGlyph.Compass), (side.Kind, side.Glyph));
        Assert.StartsWith("Дозорный, день 1: Набег пришёл с", side.Text);
        Assert.NotEqual((0, 0), (side.ArrowX, side.ArrowY));
        Clue clue = opened.Clues[0];
        int crossed = System.Numerics.BitOperations.PopCount(clue.Excluded);
        Assert.True(crossed > 0, "the watchman's side crosses places out on this map");
        Assert.StartsWith($"Вычеркнуто мест: {crossed} (", side.Crossed);
        Assert.Equal(crossed, side.Places.Count); // «Показать» goes to the places it crossed out

        // The places the card shows are the ones still left; with no track yet there is no «Послать по следу».
        Assert.Equal(opened.AliveCount, view.Places.Count);
        Assert.False(view.TrackShown);
        Assert.Null(view.TrackRefusal);
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void TheNextLevelSaysWhatItGivesFromNothingToAScoutedCamp()
    {
        (Simulation sim, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Investigation opened = Raid(sim, camp);
        int areaMax = sim.Content.Campaign.Scouting!.Search!.AreaMax;
        world.Investigations.Set(opened with { Clues = [], Alive = SearchRules.MaskOf(opened.Candidates.Count), Level = 0 });
        Assert.Equal("Дальше: узнаем сторону набега — круг мест сузится.", SearchText.Of(sim, 0, Ru)!.Next);

        world.Investigations.Set(world.Investigations.All[^1] with { Clues = opened.Clues, Alive = SearchRules.MaskOf(opened.Candidates.Count), Level = 1 });
        Assert.True(opened.Candidates.Count > areaMax);
        Assert.Equal($"Дальше: останется не больше {areaMax} мест. Пошлите следопыта по следу.", SearchText.Of(sim, 0, Ru)!.Next);

        // Found: closed at level three with the other places crossed out; scouted with the player's intel.
        Scouting.ExploreCamp(sim, world, camp);
        SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Scout);
        SearchBoardView found = SearchText.Of(sim, 0, Ru)!;
        Assert.Equal((false, Investigation.Found, string.Empty), (found.Open, found.Level, found.LeftText));
        Assert.Equal("Дальше: разведайте лагерь — узнаете его силу.", found.Next);
        Assert.False(SearchText.HasOpen(sim));
        Assert.True(SearchText.HasAny(sim)); // a found camp keeps its board
        Assert.Equal([(camp.X, camp.Y)], found.Places);
        Assert.False(found.TrackShown);

        world.Factions.Intel.Set(Scouting.Look(sim, camp)!);
        SearchBoardView scouted = SearchText.Of(sim, 0, Ru)!;
        Assert.Equal((Investigation.Scouted, "Лагерь разведан: можно выступать."), (scouted.Level, scouted.Next));
        Assert.Equal(Investigation.Scouted, SearchText.LevelNow(sim, world.Investigations.All[^1]));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR-09")]
    public void OnceTheCampIsFoundTheTitleNamesItsClanAndChiefAndTheSealingClueSaysSo()
    {
        (Simulation sim, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Raid(sim, camp);
        Scouting.ExploreCamp(sim, world, camp);
        SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Scout);

        CampName name = CampNames.Of(sim, camp.Id)!.Value;
        SearchBoardView view = SearchText.Of(sim, 0, Ru)!;
        Assert.Equal($"Налёт 1-го дня: клан «{Ru(MomentText.ClanKey(name.Clan))}», вождь {Ru(MomentText.ChiefKey(name.Chief))}", view.Title);
        SearchClueView seal = view.Clues[^1];
        Assert.Equal((ClueKind.Brand, SearchGlyph.Brand), (seal.Kind, seal.Glyph));
        Assert.Equal($"Следопыт, день 1: Лагерь найден: клан «{Ru(MomentText.ClanKey(name.Clan))}».", seal.Text);
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryKindOfClueIsToldInWordsWithItsMarkWhoBroughtItAndWhatItCrossedOut()
    {
        (Simulation sim, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Investigation opened = Raid(sim, camp);
        int count = opened.Candidates.Count;
        Assert.True(count >= 4);
        long day = 3 * sim.Calendar.TicksPerDay;
        Clue[] clues =
        [
            new(ClueKind.Direction, ClueFrom.Watchman, 0, 1, 0, 707, 0),
            new(ClueKind.TrailDirection, ClueFrom.Watchman, 0, 0, -1, 966, 1UL << 1),
            new(ClueKind.Distance, ClueFrom.Captive, day, 120, 250, 0, 0),
            new(ClueKind.Biome, ClueFrom.Trophy, day, (int)Biome.Forest, 0, 0, 0),
            new(ClueKind.Brand, ClueFrom.Trophy, day, camp.Id, 0, 0, 0),
            new(ClueKind.LostSector, ClueFrom.Scout, day, -1, 1, 866, 0),
            new(ClueKind.SiteEmpty, ClueFrom.Scout, day, 2, 0, 0, (1UL << 2) | (1UL << 3)),
            new(ClueKind.SiteOther, ClueFrom.Scout, day, 1, 0, 0, 1UL << 0),
            new(ClueKind.Biome, ClueFrom.Captive, day, (int)Biome.Forest, 0, 0, 0),
        ];
        world.Investigations.Set(opened with { Clues = clues, Alive = SearchRules.MaskOf(count) & ~(clues.Aggregate(0UL, (all, c) => all | c.Excluded)) });
        SearchBoardView view = SearchText.Of(sim, 0, Ru)!;

        Assert.Equal(clues.Length, view.Clues.Count);
        Assert.Equal([SearchGlyph.Compass, SearchGlyph.Compass, SearchGlyph.Distance, SearchGlyph.Biome, SearchGlyph.Brand, SearchGlyph.Compass, SearchGlyph.Empty, SearchGlyph.Other,
            SearchGlyph.Biome], view.Clues.Select(c => c.Glyph));
        Assert.All(view.Clues, c =>
        {
            Assert.DoesNotContain("{", c.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("ui.search", c.Text, StringComparison.Ordinal);
        });

        Assert.StartsWith("Дозорный, день 1: Набег пришёл ", view.Clues[0].Text);
        Assert.StartsWith("Дозорный, день 1: Следы налётчиков уходят на ", view.Clues[1].Text);
        Assert.Equal("Пленный, день 4: Лагерь примерно в 120 клетках от города (±25%).", view.Clues[2].Text);
        Assert.Equal("Трофеи, день 4: Грязь на трофеях: лес.", view.Clues[3].Text);
        Assert.StartsWith("Трофеи, день 4: На трофеях клеймо клана «", view.Clues[4].Text);
        Assert.StartsWith("Следопыт, день 4: Следопыт потерял след: налётчики ушли на ", view.Clues[5].Text);
        Assert.Equal("Следопыт, день 4: Туман разошёлся: там пусто, брошенные стоянки (мест: 2).", view.Clues[6].Text);
        Assert.Equal("Следопыт, день 4: Туман разошёлся: там стоит лагерь другого клана (мест: 1).", view.Clues[7].Text);
        Assert.Equal("Пленный, день 4: Вокруг их лагеря — лес.", view.Clues[8].Text); // wave 3б.6: the captive names the land, not the trophies' mud

        // A clue speaks of the places it crossed out; one that crossed nothing out, of the places left.
        Assert.Equal(2, view.Clues[6].Places.Count);
        Assert.StartsWith("Вычеркнуто мест: 2 (", view.Clues[6].Crossed);
        Assert.Equal(string.Empty, view.Clues[2].Crossed);
        Assert.Equal(opened.Candidates.Count - 4, view.Clues[2].Places.Count);
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void TheBoardShowsTheNewestOpenSearchElseTheNewestKeptAndAnIdAsksForAnother()
    {
        (Simulation sim, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Raid(sim, camp);
        Scouting.ExploreCamp(sim, world, camp);
        SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Scout);
        Assert.Equal(1, SearchText.Pick(sim)!.Id); // the only one kept, closed

        SettlementRecord other = world.Factions.Settlements.Where(r => FactionIds.IsEvil(sim.Content, r.Faction) && r.Id != camp.Id).First();
        Investigation second = Raid(sim, other);
        Assert.Equal(second.Id, SearchText.Pick(sim)!.Id); // the open one first
        Assert.Equal(1, SearchText.Of(sim, 1, Ru)!.Id);
        Assert.Null(SearchText.Of(sim, 99, Ru));
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    [Trait("Req", "FR-WAR-09")]
    public void FollowTheTrailIsOfferedForTheLastRaidsOpenSearchWithCoresRefusalAndNeverForAFoundCamp()
    {
        (Simulation sim, SettlementRecord camp) = NewGame();
        GameWorld world = sim.World!;
        Raid(sim, camp);
        int tile = (camp.Y * world.Size) + camp.X;
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, tile, sim.Tick, RaidOutcome.Retreated, 0, 1);

        SearchBoardView view = SearchText.Of(sim, 0, Ru)!;
        Assert.True(view.TrackShown);
        Assert.Equal(TrackText.Refusal(sim, Ru), view.TrackRefusal); // null when somebody can go, else the reason in words

        // The last raid is another camp's: this search's trail is not the one a press would follow.
        SettlementRecord other = world.Factions.Settlements.Where(r => FactionIds.IsEvil(sim.Content, r.Faction) && r.Id != camp.Id).First();
        world.Factions.LastRaid = new LastRaidRecord(other.Id, other.Faction, tile, sim.Tick, RaidOutcome.Retreated, 0, 1);
        Assert.False(SearchText.Of(sim, 0, Ru)!.TrackShown);

        // A found camp needs no trail.
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, tile, sim.Tick, RaidOutcome.Retreated, 0, 1);
        Scouting.ExploreCamp(sim, world, camp);
        SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Scout);
        Assert.False(SearchText.Of(sim, 0, Ru)!.TrackShown);
    }

    [Fact]
    public void AnArrowPointsAsTheIsometricMapShowsTheStep()
    {
        (float x, float y) = SearchText.ScreenStep(0, 0);
        Assert.Equal((0f, -1f), (x, y)); // no step: up

        (x, y) = SearchText.ScreenStep(1, 1);
        Assert.Equal((0f, 1f), (x, y)); // down the screen
        (x, y) = SearchText.ScreenStep(1, -1);
        Assert.Equal((1f, 0f), (x, y)); // right
        (x, y) = SearchText.ScreenStep(-4, 0);
        Assert.True(x < 0 && y < 0, "tiles of lower x lie up and to the left");
        Assert.Equal(1f, (x * x) + (y * y), 3);
    }

    [Fact]
    [Trait("Req", "FR-UI-09")]
    public void EveryWordOfTheBoardIsInBothLanguagesAndTakesItsArguments()
    {
        var keys = new List<string>
        {
            "ui.search.header", "ui.search.title", "ui.search.title.found", "ui.search.title.found_plain", "ui.search.level_of", "ui.search.left", "ui.search.clues",
            "ui.search.no_clues", "ui.search.clue.line", "ui.search.clue.found", "ui.search.clue.found_plain", "ui.search.clue.brand_plain", "ui.search.crossed",
            "ui.search.side_times", "ui.search.show", "ui.search.show.tip", "ui.search.show.none", "ui.search.track", "ui.search.map", "ui.search.map.tip",
            "ui.search.map.found", "ui.search.map.none", "letter.button.search", "ui.advisor.search", "ui.advisor.search.tip",
            "ui.search.ask", "ui.search.ask.tip", "ui.search.clue.distance_band", "ui.search.clue.unverified", "ui.search.clue.brand_captive",
            "ui.search.clue.brand_captive_plain", "ui.search.clue.biome_captive",
        };
        for (int level = 0; level <= SearchText.Levels; level++)
        {
            keys.Add(SearchText.LevelKey(level));
            keys.Add(SearchText.NextKey(level));
        }

        keys.AddRange(Enum.GetValues<ClueFrom>().Select(SearchText.FromKey));
        keys.AddRange(Enum.GetValues<ClueKind>().Select(SearchText.ClueKey));
        keys.AddRange(Enum.GetValues<Biome>().Select(SearchText.BiomeKey));
        foreach (string key in keys)
        {
            Assert.True(_strings.Value.TryGetValue(key, out string[]? row), $"'{key}' is not in locale/strings.csv");
            Assert.False(string.IsNullOrWhiteSpace(row![1]), $"'{key}' has no Russian text");
            Assert.False(string.IsNullOrWhiteSpace(row[2]), $"'{key}' has no English text");
        }

        // The pattern of a clue takes the numbers or names its kind gives it, in both languages.
        foreach (ClueKind kind in new[] { ClueKind.Direction, ClueKind.TrailDirection, ClueKind.LostSector, ClueKind.Distance, ClueKind.Biome, ClueKind.Brand, ClueKind.SiteEmpty, ClueKind.SiteOther })
        {
            string[] row = _strings.Value[SearchText.ClueKey(kind)];
            Assert.Contains("{0}", row[1], StringComparison.Ordinal);
            Assert.Contains("{0}", row[2], StringComparison.Ordinal);
        }

        Assert.Equal(Enum.GetValues<Biome>().Length, Enum.GetNames<Biome>().Length);
    }
}
