using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Save;
using Core.Siege.Assault;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Factions;
using Core.Tests.Sim;
using Core.WorldGen;
using Game.World;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The circle of the search (concept rework step 3b, A2-03, WLD-05, A2-15; <see cref="SearchRules"/>): every raid on the player opens an
/// investigation of the places its camp may stand at — the generator's sites of its race and its camps off them — and every clue crosses some
/// out: the watchman's side, the trail's first marks, where a scout lost the trail, the fog over a place (nothing there, or another clan's camp)
/// and the brand on the trophies. The levels go 0 nothing, 1 the side, 2 the area, 3 found, 4 scouted. A site with no camp is an abandoned camp,
/// never marked as a camp. The camp's character is its clan's hand on the trail.
/// </summary>
public sealed class InvestigationTests
{
    private static SearchDef Rules => SimTestData.Real.Campaign.Scouting!.Search!;

    private static readonly Lazy<Dictionary<string, string[]>> _strings = new(() => LocalizationTests.ReadCsv(out _));

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ASectorIsAnIntegerConeFromTheTownsCenterAndAWidenedOneHoldsTheCamp()
    {
        Assert.True(SearchRules.InSector(10, 0, 1, 0, 707));
        Assert.True(SearchRules.InSector(10, 9, 1, 0, 707)); // 42°
        Assert.False(SearchRules.InSector(10, 11, 1, 0, 707)); // 48°
        Assert.False(SearchRules.InSector(0, 10, 1, 0, 707));
        Assert.False(SearchRules.InSector(-10, 0, 1, 0, 707));
        Assert.True(SearchRules.InSector(0, 0, 1, 0, 707)); // the center itself
        Assert.True(SearchRules.InSector(0, 10, 1, 0, 0)); // a half circle holds the right angle
        Assert.False(SearchRules.InSector(-10, 1, 1, 0, 0));
        Assert.True(SearchRules.InSector(-10, 0, 1, 0, -1000)); // the whole circle

        Assert.Equal(707, SearchRules.HoldingCos(10, 3, 1, 0, 707));
        int widened = SearchRules.HoldingCos(0, 10, 1, 0, 707);
        Assert.True(SearchRules.InSector(0, 10, 1, 0, widened));
        Assert.False(SearchRules.InSector(0, 10, 1, 0, widened + 1));
        Assert.Equal(-1000, SearchRules.HoldingCos(-10, 0, 1, 0, 966));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheWatchmansSideAndTheTrailCrossOutThePlacesOutsideTheirSectorsAndTheLevelRises()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        Assert.True(world.Investigations.IsDefault);

        PartyRecord party = s.Raid(1);
        Investigation opened = Assert.Single(world.Investigations.All);
        Assert.Equal((Investigations.FirstId, s.Source.Id, s.Source.Faction, party.Id, s.Sim.Tick, true), (opened.Id, opened.Source, opened.Faction, opened.Party, opened.OpenedTick, opened.IsOpen));
        Assert.Equal(s.Keys, opened.Candidates);

        // The watchman: ±45° towards the entry crosses out the places at 60° and behind; five are left, the side is known.
        Clue side = Assert.Single(opened.Clues);
        Assert.Equal((ClueKind.Direction, ClueFrom.Watchman, Rules.DirectionCosPermille), (side.Kind, side.From, side.C));
        Assert.Equal(s.Bits("B", "C"), side.Excluded);
        Assert.Equal((5, Investigation.Side), (opened.AliveCount, opened.Level));
        FactionEvent told = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.ClueFound);
        Assert.Equal(("direction", opened.Id, (int)Investigation.Side), (told.Reason, told.Shift, told.Total));

        // The map shows the places under the fog: the ones left plain, the crossed ones with why.
        IReadOnlyList<MinimapSearchMark> marks = MinimapMarks.SearchMarks(s.Sim);
        Assert.Equal(7, marks.Count);
        Assert.Equal(5, marks.Count(m => m.Alive));
        Assert.Equal(ClueKind.Direction, Assert.Single(marks, m => m.Tile == s.Tile("C")).Excluded);

        // The watchmen read the trail's first marks: ±15° leaves the camp and the two places at 8°; the area is known.
        s.Trail(party);
        SearchRules.OnRaidEnd(s.Sim, world, party);
        Investigation narrowed = Assert.Single(world.Investigations.All);
        Clue trail = narrowed.Clues[^1];
        Assert.Equal((ClueKind.TrailDirection, ClueFrom.Watchman, Rules.TrailCosPermille), (trail.Kind, trail.From, trail.C));
        Assert.Equal(s.Bits("A", "E"), trail.Excluded);
        Assert.Equal((3, Investigation.Area), (narrowed.AliveCount, narrowed.Level));
        Assert.True(narrowed.IsAlive(0), "the camp's own place is never crossed out");
        Assert.Equal(trail, narrowed.ExcludedBy(s.Index("A")));
        Assert.Null(narrowed.ExcludedBy(s.Index("D")));

        // Read again, the same trail crosses nothing more out: such a clue is not kept.
        SearchRules.OnRaidEnd(s.Sim, world, party);
        Assert.Equal(narrowed.Clues.Count, Assert.Single(world.Investigations.All).Clues.Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheFogOverAPlaceCrossesItOutAsAnEmptyOneOrAnotherClansCamp()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        s.Raid(1);

        // Camp A burnt down after the warning stands empty; camp B is another clan's. Both are seen now.
        s.Destroy("A");
        world.Fog.Explore(s.Place("A").X, s.Place("A").Y, 1);
        world.Fog.Explore(s.Place("B").X, s.Place("B").Y, 1);
        SearchRules.Tick(s.Sim, world);

        Investigation seen = Assert.Single(world.Investigations.All);
        Clue empty = Assert.Single(seen.Clues, c => c.Kind == ClueKind.SiteEmpty);
        Assert.Equal((ClueFrom.Scout, 1, s.Bits("A")), (empty.From, empty.A, empty.Excluded));
        Assert.Null(seen.Clues.SingleOrDefault(c => c.Kind == ClueKind.SiteOther)); // B was crossed out by the watchman already
        Assert.Equal(4, seen.AliveCount);

        // Another clan's camp still left (D) is crossed out as such once seen.
        world.Fog.Explore(s.Place("D").X, s.Place("D").Y, 1);
        SearchRules.Tick(s.Sim, world);
        Clue other = Assert.Single(Assert.Single(world.Investigations.All).Clues, c => c.Kind == ClueKind.SiteOther);
        Assert.Equal(s.Bits("D"), other.Excluded);

        // A seen place is drawn by what stands there, not as a «?».
        Assert.DoesNotContain(MinimapMarks.SearchMarks(s.Sim), m => m.Tile == s.Tile("A") || m.Tile == s.Tile("D"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ALostTrailNamesTheSectorWhereTheScoutStood()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        PartyRecord party = s.Raid(1);
        RaidTrail trail = s.Trail(party);

        // Lost along the camp's own line: every place left lies within ±30°, nothing is crossed out and nothing is kept.
        int clues = Assert.Single(world.Investigations.All).Clues.Count;
        SearchRules.OnTrailLost(s.Sim, world, s.Trip(trail, s.Along(0, 0, 40)));
        Assert.Equal(clues, Assert.Single(world.Investigations.All).Clues.Count);

        // Lost 20° off it: the place at −20° lies 40° away and is crossed out; the camp (20° away) and the rest stay.
        SearchRules.OnTrailLost(s.Sim, world, s.Trip(trail, s.Along(940, 342, 40)));
        Clue lost = Assert.Single(world.Investigations.All).Clues[^1];
        Assert.Equal((ClueKind.LostSector, ClueFrom.Scout, Rules.LostSectorCosPermille, s.Bits("E")), (lost.Kind, lost.From, lost.C, lost.Excluded));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheBrandOnTheTrophiesNamesTheClanAndLeavesOnlyItsCampOnceThatIsOnTheMap()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        PartyRecord party = s.Raid(1);

        SearchRules.OnTrophies(s.Sim, world, party, 0); // no trophy, no brand
        Assert.DoesNotContain(Assert.Single(world.Investigations.All).Clues, c => c.Kind == ClueKind.Brand);

        // The camp is not on the map: the name is remembered and nothing is crossed out.
        SearchRules.OnTrophies(s.Sim, world, party, 2);
        Clue named = Assert.Single(world.Investigations.All).Clues[^1];
        Assert.Equal((ClueKind.Brand, ClueFrom.Trophy, s.Source.Id, 0, 0UL), (named.Kind, named.From, named.A, named.C, named.Excluded));

        // With the camp's intel the brand leaves its camp alone: the area is known, the camp not found yet.
        world.Factions.Intel.Set(Scouting.Look(s.Sim, s.Source)!);
        SearchRules.OnTrophies(s.Sim, world, party, 2);
        Investigation branded = Assert.Single(world.Investigations.All);
        Assert.Equal((1, Investigation.Area, true), (branded.AliveCount, branded.Level, branded.IsOpen));
        Assert.True(SearchRules.Holds(world, branded.Clues[^1], s.Keys[0], s.Center.X, s.Center.Y));
        Assert.False(SearchRules.Holds(world, branded.Clues[^1], s.Keys[s.Index("D")], s.Center.X, s.Center.Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void FoundTheInvestigationClosesAtLevelThreeWithTheOtherPlacesCrossedOutAndRisesToFourWithIntel()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        s.Raid(1);

        Scouting.ExploreCamp(s.Sim, world, s.Source); // the scout stands at the camp
        SearchRules.OnFound(s.Sim, world, s.Source.Id, ClueFrom.Scout);
        Investigation found = Assert.Single(world.Investigations.All);
        Assert.Equal((false, Investigation.Found, 1, s.Sim.Tick), (found.IsOpen, found.Level, found.AliveCount, found.ClosedTick));
        Assert.Equal((ClueKind.Brand, ClueFrom.Scout, 1), (found.Clues[^1].Kind, found.Clues[^1].From, found.Clues[^1].C));
        FactionEvent closed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.InvestigationClosed);
        Assert.Equal((SearchRules.ClosedFound, s.Source.Id, found.Id, (int)Investigation.Found, found.OpenedTick),
            (closed.Reason, closed.Settlement, closed.Shift, closed.Total, closed.AtTick));
        Assert.Empty(MinimapMarks.SearchMarks(s.Sim)); // a closed investigation leaves no «?»

        world.Factions.Intel.Set(Scouting.Look(s.Sim, s.Source)!);
        SearchRules.Tick(s.Sim, world);
        Assert.Equal(Investigation.Scouted, Assert.Single(world.Investigations.All).Level);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WAR-09")]
    public void TheHuntersWordClosesTheInvestigationOfTheLastRaid()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        s.Raid(1);
        ScoutingDef scouting = s.Sim.Content.Campaign.Scouting!;
        world.Factions.LastRaid = new LastRaidRecord(s.Source.Id, s.Source.Faction, s.Entry, s.Sim.Tick - scouting.TrackGuaranteeTicks, RaidOutcome.Retreated, 0, 1);

        // The hunters bring the camp's intel with their word: found and scouted at once.
        s.Sim.Step();
        Investigation told = Assert.Single(world.Investigations.All);
        Assert.Equal((false, Investigation.Scouted, ClueFrom.Hunters, 1), (told.IsOpen, told.Level, told.Clues[^1].From, told.AliveCount));
        Assert.Equal(SearchRules.ClosedHunters, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.InvestigationClosed).Reason);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ACampKnownAtTheWarningOrGoneBeforeItIsFoundClosesItsInvestigation()
    {
        Search known = NewSearch();
        Scouting.ExploreCamp(known.Sim, known.Sim.World!, known.Source);
        known.Raid(1);
        Investigation at = Assert.Single(known.Sim.World!.Investigations.All);
        Assert.Equal((false, Investigation.Found, known.Sim.Tick), (at.IsOpen, at.Level, at.ClosedTick));
        Assert.Equal(SearchRules.ClosedKnown, Assert.Single(known.Sim.World.FactionEvents, e => e.Kind == FactionEventKind.InvestigationClosed).Reason);

        Search gone = NewSearch();
        GameWorld world = gone.Sim.World!;
        gone.Raid(1);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(r => r.Id == gone.Source.Id);
        settlements[index] = settlements[index] with { State = SettlementState.Destroyed };
        SearchRules.Tick(gone.Sim, world);
        Investigation closed = Assert.Single(world.Investigations.All);
        Assert.Equal((false, Investigation.Side), (closed.IsOpen, closed.Level));
        FactionEvent e = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.InvestigationClosed);
        Assert.Equal((SearchRules.ClosedGone, 0), (e.Reason, e.Settlement)); // the camp is not named: it was never found
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AtMostMaxOpenAreKeptAndAnOpenOnePushedOutIsClosedWithItsSummary()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        Assert.Equal(2, Rules.MaxOpen);
        s.Raid(1);
        s.Raid(2);
        s.Raid(3);

        Assert.Equal([2, 3], world.Investigations.All.Select(i => i.Id));
        Assert.Equal(4, world.Investigations.NextId);
        FactionEvent pushed = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.InvestigationClosed);
        Assert.Equal((SearchRules.ClosedSuperseded, 1, (int)Investigation.Side), (pushed.Reason, pushed.Shift, pushed.Total));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheClansHandMakesTheTrailsOfAFuriousCampStrongerAndOfACunningOneWeaker()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        var hands = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int id = 1; id <= 200; id++)
        {
            string personality = AssaultCommander.PersonalityOf(s.Sim, id).Id;
            int hand = SearchRules.PersonalityStrength(s.Sim, id);
            Assert.Equal(Rules.StrengthOf(personality), hand);
            hands[personality] = hand;
        }

        Assert.Equal((150, -150, 0), (hands["furious"], hands["cunning"], hands["cautious"]));

        // The way back laid from the raid's record carries the hand of its camp.
        RaidTrailDef trails = s.Sim.Content.Raids.Trail!;
        world.Factions.LastRaid = new LastRaidRecord(s.Source.Id, s.Source.Faction, s.Entry, s.Sim.Tick, RaidOutcome.Retreated, 0, 2);
        RaidTrail laid = TrailRules.LayFromRecord(s.Sim, world)!;
        int expected = TrailRules.RetreatStrengthOf(trails, 2, loot: false, brokenWithFugitives: false) + SearchRules.PersonalityStrength(s.Sim, s.Source.Id);
        Assert.All(laid.Marks, m => Assert.Equal(expected, m.Strength));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void OnTheSmallMapWithItsOneSiteTheInvestigationKnowsTheAreaAtOnce()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        SettlementRecord camp = world.Factions.Settlements.First(r => r.Faction == CombatTestWorld.Orc);
        Assert.Single(world.Map.SettlementSites, site => WorldNames.IsEvil(site.Faction));
        Territory territory = Construction.GetTerritory(sim)!.Value;

        SearchRules.Open(sim, world, Party(sim, 1, camp, (territory.CenterY * world.Size) + territory.CenterX + 5));
        Investigation one = Assert.Single(world.Investigations.All);
        Assert.Equal([SearchRules.KeyOf(world, camp)], one.Candidates);
        Assert.Equal((1, Investigation.Area, true), (one.AliveCount, one.Level, one.IsOpen));
        SearchRules.Tick(sim, world);
        Assert.Equal(Investigation.Area, Assert.Single(world.Investigations.All).Level);
        Assert.Empty(SearchRules.AbandonedSites(world)); // its one site has its camp
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfAnInvestigationContinuesTickForTickAndABrokenBlockIsRefused()
    {
        Search s = NewSearch();
        GameWorld world = s.Sim.World!;
        PartyRecord party = s.Raid(1);
        s.Trail(party);
        SearchRules.OnRaidEnd(s.Sim, world, party);
        SearchRules.OnTrophies(s.Sim, world, party, 1);
        s.Raid(2);
        s.Sim.Step();

        Simulation copy = SiegeWorksTests.RoundTrip(s.Sim);
        Assert.Equal(world.Investigations.All, copy.World!.Investigations.All);
        Assert.Equal(world.Investigations.NextId, copy.World.Investigations.NextId);
        for (int i = 0; i < 50; i++)
        {
            s.Sim.Step();
            copy.Step();
            Assert.Null(s.Sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        }

        InvestigationsDto good = world.Investigations.Write()!;
        InvestigationDto first = good.Items[0];
        Assert.Null(Investigations.Read(s.Sim, null));
        Assert.True(world.Investigations.IsDefault);
        Assert.Null(Investigations.Read(s.Sim, good));
        Assert.Equal(copy.World.Investigations.All, world.Investigations.All);

        ClueDto clue = first.Clues[0];
        Assert.NotNull(Investigations.Read(s.Sim, good with { NextId = first.Id })); // not below the next number
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [good.Items[1], first] })); // out of order
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Source = 999 }] }));
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Candidates = [.. first.Candidates.Reverse()] }] }));
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Candidates = [] }] }));
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Clues = [clue with { Kind = "smoke" }] }] }));
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Clues = [clue, clue] }] })); // the same places crossed twice
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Clues = [clue with { Excluded = 1UL << 40 }] }] }));
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { Level = Investigation.Found }] })); // found and still open
        Assert.NotNull(Investigations.Read(s.Sim, good with { Items = [first with { OpenedTick = s.Sim.Tick + 1 }] }));
        Assert.True(world.Investigations.IsDefault); // a refused block leaves none
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-UI-09")]
    public void EveryKeyTheMapShowsForTheSearchIsInBothLanguages()
    {
        IEnumerable<string> keys = InvestigationNames.Kinds.Select((_, i) => MinimapMarks.ExcludedKey((ClueKind)i))
            .Concat([MinimapMarks.AbandonedKey, MinimapMarks.SearchKey, MinimapMarks.SearchAliveKey, "ui.map.place.known.abandonedsites"]);
        foreach (string key in keys)
        {
            Assert.True(_strings.Value.TryGetValue(key, out string[]? row), $"'{key}' is not in locale/strings.csv");
            Assert.False(string.IsNullOrWhiteSpace(row![1]), $"'{key}' has no Russian text");
            Assert.False(string.IsNullOrWhiteSpace(row[2]), $"'{key}' has no English text");
        }

        Assert.Equal(Enum.GetValues<ClueKind>().Length, InvestigationNames.Kinds.Count);
        Assert.Equal(Enum.GetValues<ClueFrom>().Length, InvestigationNames.Sources.Count);
    }

    // Seed 1001 on 2048: twelve sites of the orcs, three of them with a camp. The empty ones are abandoned camps, never camps on the map; a raid
    // opens a circle of places under the fog, and the trail's first marks narrow it.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "FR-WORLD-05")]
    public void OnTheLargeMapTheEmptySitesAreAbandonedCampsAndARaidOpensACircleOfPlacesTheTrailNarrows()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(1001, 2048, Difficulty.Normal));
        Build(sim, "campfire");
        GameWorld world = sim.World!;
        int orcSites = world.Map.SettlementSites.Count(site => WorldNames.IsEvil(site.Faction));
        IReadOnlyList<int> abandoned = SearchRules.AbandonedSites(world);
        Assert.NotEmpty(abandoned);
        Assert.Equal(orcSites - world.Factions.Settlements.Count(r => FactionIds.IsEvil(sim.Content, r.Faction)), abandoned.Count);
        Assert.All(abandoned, i => Assert.Equal(0, SearchRules.SettlementAt(world, world.Map.SettlementSites[i].X, world.Map.SettlementSites[i].Y)));

        // A raid of each camp: the map shows every place under the fog as a «?», the watchman leaves 3 to 12 of them, and the way there's first
        // marks leave no more (the way of a camp that bends early is read wide: no clue lies); together the trails narrow the circle.
        int before = 0;
        int after = 0;
        Investigation narrowed = null!;
        foreach (SettlementRecord camp in world.Factions.Settlements.Where(r => r.Faction == CombatTestWorld.Orc).ToList())
        {
            Assert.True(RaidParty.TryLaunch(sim, world, camp.Faction, PartyKind.Raid, 60, camp.Id, out PartyRecord? party, out _));
            SearchRules.Open(sim, world, party!);
            Investigation opened = world.Investigations.All[^1];
            Assert.Equal((orcSites, ClueKind.Direction), (opened.Candidates.Count, opened.Clues[0].Kind));
            Assert.InRange(opened.Candidates.Count(key => SearchRules.TryTileOf(world, key, out (int X, int Y) at) && !world.Fog.IsExplored(at.X, at.Y)), 3, 12);
            Assert.InRange(opened.AliveCount, 3, 12);
            Assert.All(MinimapMarks.SearchMarks(sim), m => Assert.False(world.Fog.IsExplored(m.Tile % world.Size, m.Tile / world.Size)));
            before += opened.AliveCount;

            SearchRules.OnRaidEnd(sim, world, party!);
            narrowed = world.Investigations.All[^1];
            Assert.True(narrowed.AliveCount <= opened.AliveCount);
            Assert.True(narrowed.IsAlive(IndexOf(narrowed, SearchRules.KeyOf(world, camp))), "the raid's camp is never crossed out");
            after += narrowed.AliveCount;
        }

        Assert.True(after < before, $"the trails narrow the circles: {before} places before, {after} after");

        // An abandoned site still left is crossed out as empty once the fog over it opens, and it is marked as an abandoned camp, never as a camp.
        int left = abandoned.Select(site => IndexOf(narrowed, site)).First(narrowed.IsAlive);
        SettlementSite seen = world.Map.SettlementSites[narrowed.Candidates[left]];
        world.Fog.Explore(seen.X, seen.Y, 1);
        SearchRules.Tick(sim, world);
        Clue nothing = world.Investigations.All[^1].Clues[^1];
        Assert.Equal((ClueKind.SiteEmpty, 1UL << left), (nothing.Kind, nothing.Excluded));
        int seenTile = (seen.Y * world.Size) + seen.X;
        Assert.Contains(seenTile, MinimapMarks.AbandonedSeen(sim));
        Assert.DoesNotContain(seenTile, MinimapMarks.CampsSeen(sim));
        Assert.DoesNotContain(MinimapMarks.SearchMarks(sim), m => m.Tile == seenTile);
    }

    private static int IndexOf(Investigation investigation, int key) => investigation.Candidates.ToList().IndexOf(key);

    // A game on the shared 512² map with a campfire (its orc camp in the fog).
    private static Simulation NewGame()
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(SimTestData.Real),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        Build(sim, "campfire");
        return sim;
    }

    // A raid of `camp` on the player warned of now, entering at `entry`.
    private static PartyRecord Party(Simulation sim, int id, SettlementRecord camp, int entry) =>
        new(id, camp.Faction, PartyKind.Raid, camp.Id, Building.PlayerSettlement, 60, [], PartyState.Marching, sim.Tick, sim.Tick, sim.Tick + 1000, sim.Tick,
            entry, 0, FactionTable.Never);

    // The game of the 512² map with six more camps of the orcs around the town, at the distance of the raid's camp and turned from its direction
    // by +8° (D), −8° (F), +20° (A), −20° (E), +60° (B) and 180° (C); all in the fog.
    private static Search NewSearch()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        SettlementRecord source = world.Factions.Settlements.First(r => r.Faction == CombatTestWorld.Orc);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        var search = new Search(sim, source, (territory.CenterX, territory.CenterY));
        long dx = source.X - territory.CenterX;
        long dy = source.Y - territory.CenterY;
        long length = RaidParty.ISqrt((dx * dx) + (dy * dy));
        foreach ((string name, int cos, int sin) in new[] { ("D", 990, 139), ("F", 990, -139), ("A", 940, 342), ("E", 940, -342), ("B", 500, 866), ("C", -1000, 0) })
        {
            (int x, int y) = search.Along(cos, sin, length);
            Assert.Equal(FogState.Unknown, world.Fog.GetState(x, y));
            List<SettlementRecord> settlements = world.Factions.SettlementsList;
            int id = settlements.Max(r => r.Id) + 1;
            settlements.Add(new SettlementRecord(id, source.Faction, x, y, 0, 240, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never));
            search.Camps[name] = id;
        }

        Assert.Equal(FogState.Unknown, world.Fog.GetState(source.X, source.Y));
        Assert.True(SearchRules.KeyOf(world, source) >= 0, "the raid's camp stands on its site");
        return search;
    }

    private sealed class Search(Simulation sim, SettlementRecord source, (int X, int Y) center)
    {
        public Simulation Sim { get; } = sim;

        public SettlementRecord Source { get; } = source;

        public (int X, int Y) Center { get; } = center;

        public Dictionary<string, int> Camps { get; } = new(StringComparer.Ordinal);

        // The places in their strict order: the camp's site, then the camps off the sites by number.
        public IReadOnlyList<int> Keys => [SearchRules.KeyOf(Sim.World!, Source), .. Camps.Values.Order().Select(SearchRules.KeyOfSettlement)];

        // The entry of the raids: 30 tiles from the center towards the camp.
        public int Entry
        {
            get
            {
                (int x, int y) = Along(1000, 0, 30);
                return (y * Sim.World!.Size) + x;
            }
        }

        public int Index(string camp) => Keys.ToList().IndexOf(SearchRules.KeyOfSettlement(Camps[camp]));

        public ulong Bits(params string[] camps) => camps.Aggregate(0UL, (bits, camp) => bits | (1UL << Index(camp)));

        public (int X, int Y) Place(string camp)
        {
            Assert.True(StrategicSettlements.TryGet(Sim.World!, Camps[camp], out SettlementRecord record));
            return (record.X, record.Y);
        }

        public int Tile(string camp) => (Place(camp).Y * Sim.World!.Size) + Place(camp).X;

        // The tile `length` tiles from the center in the direction of the camp turned by the angle of (cos, sin) in thousandths; (0, 0): unturned.
        public (int X, int Y) Along(int cos, int sin, long length)
        {
            (cos, sin) = cos == 0 && sin == 0 ? (1000, 0) : (cos, sin);
            long dx = Source.X - Center.X;
            long dy = Source.Y - Center.Y;
            long rx = ((dx * cos) - (dy * sin)) / 1000;
            long ry = ((dx * sin) + (dy * cos)) / 1000;
            long size = Math.Max(1, RaidParty.ISqrt((rx * rx) + (ry * ry)));
            int last = Sim.World!.Size - 3;
            return ((int)Math.Clamp(Center.X + (rx * length / size), 2, last), (int)Math.Clamp(Center.Y + (ry * length / size), 2, last));
        }

        // A raid of the camp warned of now: its investigation opens.
        public PartyRecord Raid(int id)
        {
            PartyRecord party = Party(Sim, id, Source, Entry);
            SearchRules.Open(Sim, Sim.World!, party);
            return party;
        }

        // The raid's way back: five marks along the camp's line from 10 to 50 tiles out, the last at the camp.
        public RaidTrail Trail(PartyRecord party)
        {
            int size = Sim.World!.Size;
            List<TrailMark> marks = [.. Enumerable.Range(1, 5).Select(step => Along(1000, 0, 10 * step)).Select(p => new TrailMark((p.Y * size) + p.X, TrailMarkKind.Path, 900))];
            marks.Add(new TrailMark((Source.Y * size) + Source.X, TrailMarkKind.Path, 900));
            return Sim.World.Factions.Trails.Add(new RaidTrail(0, Source.Id, Source.Faction, party.Id, TrailLeg.Retreat, Sim.Tick, marks, 0), 3);
        }

        // A scout on `trail` standing on `at`.
        public ScoutTrip Trip(RaidTrail trail, (int X, int Y) at) =>
            new(Core.Entities.EntityId.None, Core.Entities.EntityId.None, Source.Id, 0, Sim.Tick, FactionTable.Never, FactionTable.Never, null, ScoutPurpose.Track,
                trail.Id, 1, (at.Y * Sim.World!.Size) + at.X, Sim.Tick, 0, ScoutMode.Reading);

        public void Destroy(string camp)
        {
            List<SettlementRecord> settlements = Sim.World!.Factions.SettlementsList;
            int index = settlements.FindIndex(r => r.Id == Camps[camp]);
            settlements[index] = settlements[index] with { State = SettlementState.Destroyed };
        }
    }
}
