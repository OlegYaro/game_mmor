using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 3b, wave 3б.9 (A2-17, P-314): a stand taken and burnt. A campaign on a raid's stand takes no engine and at most
/// <c>standCampaignCap</c> fighters; a stand is only plundered or burnt (never subjugated) and only while it stands. Plundered or burnt, it brings
/// the chief <c>standGlory</c>, keeps its clan's raids away <c>standPeaceDays</c> (no retaliation), leaves the map for good (an abandoned stand) and
/// the map in it narrows the search for its camp to the area. The 128² game is too small for the band of the data: the tests narrow it as
/// <see cref="StandTests"/> does.
/// </summary>
public sealed class StandCampaignTests
{
    private static string Narrow(string json)
    {
        string edited = json.Replace("\"standMinTiles\": 110, \"standMaxTiles\": 170, \"standClearance\": 48",
            "\"standMinTiles\": 30, \"standMaxTiles\": 90, \"standClearance\": 8", StringComparison.Ordinal);
        Assert.NotEqual(json, edited);
        return edited;
    }

    // The same with a campaign cap of three on a stand.
    private static string NarrowCap(string json)
    {
        string edited = Narrow(json).Replace("\"standCampaignCap\": 24", "\"standCampaignCap\": 3", StringComparison.Ordinal);
        Assert.NotEqual(Narrow(json), edited);
        return edited;
    }

    private static readonly Lazy<ContentCatalog> _near = new(() => BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals), ("balance/raids.json", Narrow))));

    private static readonly Lazy<ContentCatalog> _nearCap = new(() => BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals), ("balance/raids.json", NarrowCap))));

    private static ContentCatalog Near => _near.Value;

    private static StandDef Rules => Near.Raids.Stands!;

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheStandsCampaignNumbersAndTheArcThatCountsStandsAreTheAgreedOnes()
    {
        StandDef real = SimTestData.Real.Raids.Stands!;
        Assert.Equal((24, 30, 7), (real.StandCampaignCap, real.StandGlory, real.StandPeaceDays));
        Assert.Equal(real.StandGlory, ChiefRules.FameOf(SimTestData.Real, ChiefDeeds.StandTaken));
        Assert.Equal(SimTestData.Real.Chief.Fame.CampDestroyed, ChiefRules.FameOf(SimTestData.Real, ChiefDeeds.CampDestroyed));

        MilestoneDef[] arc = [.. SimTestData.Real.Chief.Arc.SelectMany(a => a.Milestones)];
        Assert.Equal(["find_camp", "punish_camp"], arc.Where(m => m.Stands).Select(m => m.Id));
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.RaidRepelled, Stands: true).Problem());
        Assert.Null(new MilestoneDef("x", MilestoneKinds.CampFound, Side: "evil", Stands: true).Problem());

        // The clue of the map has its name for the game's strings.
        Assert.Equal("stand_map", InvestigationNames.Kinds[(int)ClueKind.StandMap]);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ACampaignOnAStandTakesNoEngineAndAtMostTheCap()
    {
        (Simulation sim, int campId) = NewGame(_nearCap.Value);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = Stand(world);
        Assert.Equal(3, sim.Content.Raids.Stands!.StandCampaignCap);

        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        var soldiers = new List<EntityId>();
        for (int i = 0; i < 5; i++)
        {
            (int x, int y) = CombatTestWorld.PassableAt(sim, hx, hy, 1 + (i / 4));
            soldiers.Add(CombatTestWorld.Soldier(sim, "guard", x, y));
        }

        (int ex, int ey) = CombatTestWorld.PassableAt(sim, hx, hy, 3);
        EntityId engine = CombatTestWorld.Spawn(sim, "siege_ballista", FactionIds.Player, ex, ey);
        Assert.True(Core.Siege.SiegeWorks.IsEngine(sim, engine));

        // The cap and the engine on a stand; a camp's campaign takes them all.
        Assert.Equal(3, CampaignRules.FighterCap(sim, stand.Id));
        Assert.Equal(CampaignRules.FighterCap(sim), CampaignRules.FighterCap(sim, campId));
        Assert.True(CampaignRules.IsStand(world, stand.Id));
        Assert.False(CampaignRules.IsStand(world, campId));
        Assert.Contains(engine, CampaignRules.DefaultFighters(sim));
        Assert.Equal(6, CampaignRules.DefaultFighters(sim, campId).Count);
        List<EntityId> going = CampaignRules.DefaultFighters(sim, stand.Id);
        Assert.Equal(3, going.Count);
        Assert.DoesNotContain(engine, going);
        List<EntityId> named = CampaignRules.FightersFor(sim, new UnitSelection([engine, .. soldiers]), stand.Id);
        Assert.Equal(soldiers.Take(3), named);
        Assert.Contains(engine, CampaignRules.FightersFor(sim, new UnitSelection([engine, .. soldiers]), campId));

        // The fog over the stand is a refusal as for a camp; once seen, the campaign goes with three and no engine.
        string destroy = FactionNames.AssaultModes[(int)AssaultMode.Plunder]; // step 4, wave 4.13: «Разорить»
        if (world.Fog.GetState(stand.X, stand.Y) == Core.Fog.FogState.Unknown)
        {
            Assert.Equal(CampaignRules.Unexplored, CampaignRules.WhyNot(sim, stand.Id, destroy, default));
        }

        world.Fog.Explore(stand.X, stand.Y, 1);
        sim.Enqueue(new CampaignSetCommand(stand.Id, destroy, default));
        sim.Step();
        Assert.True(CampaignRules.TryGet(world, out PartyRecord party), CampaignTestWorld.LastRefusal(sim));
        Assert.Equal(stand.Id, party.Target);
        List<EntityId> members = CampaignTestWorld.Fighters(sim);
        Assert.Equal(3, members.Count);
        Assert.DoesNotContain(engine, members);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-04")]
    public void AStandBurntBringsItsGloryThePeaceOfItsClanAndTheMapToItsCampAndIsLeftForGood()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = PlayerRaidTestWorld.Materialize(sim, Stand(world), distance: 6);
        PlayerRaidTestWorld.KillGarrison(sim, stand.Id);
        PlayerRaidTestWorld.Followers(sim, 1);
        PlayerRaidTestWorld.Burn(sim, stand.Id);
        int fameBefore = ChiefRules.Fame(sim);
        int relationBefore = RelationRules.Get(sim, FactionIds.Player, Orc);
        EntityId hall = PlunderRules.HallOf(sim, world, stand.Id);
        Assert.NotEqual(EntityId.None, hall);
        Core.Siege.Fortifications.Damage(sim, hall, Core.Siege.Fortifications.MaxHp(sim, hall), world.HeroEntity);
        sim.Step();

        // The stand is taken: destroyed, a stand still, with no leave tick; off the map; abandoned (a place of the search).
        SettlementRecord after = PlayerRaidTestWorld.Record(sim, stand.Id);
        Assert.Equal((SettlementState.Destroyed, SettlementKind.Stand, campId, FactionTable.Never, 0), (after.State, after.Kind, after.Owner, after.LeaveTick,
            after.Garrison));
        Assert.True(StandRules.IsTaken(after));
        Assert.Equal([stand.Id], StandRules.Taken(world).Select(s => s.Id));
        Assert.Contains(StandRules.Abandoned(world), s => s.Id == stand.Id);
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, stand.Id));
        Assert.Empty(StandRules.Found(sim));
        FactionEvent taken = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.StandTaken);
        long peace = (long)Rules.StandPeaceDays * sim.Calendar.TicksPerDay;
        Assert.Equal((stand.Id, campId, PlunderRules.Destroyed, Rules.StandPeaceDays, taken.Tick + peace),
            (taken.Settlement, taken.Shift, taken.Reason, taken.Total, taken.AtTick));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.SettlementDestroyed && e.Settlement == stand.Id);

        // The clan's peace instead of its retaliation and of the relation mark of a camp destroyed; the camp still stands.
        Assert.Equal(taken.Tick + peace, world.Factions.States.Single(s => s.Faction == Orc).CooldownUntilTick);
        Assert.Equal(relationBefore, RelationRules.Get(sim, FactionIds.Player, Orc));
        Assert.DoesNotContain(world.Factions.Parties, p => p.Kind == PartyKind.Retaliation);
        Assert.NotEqual(SettlementState.Destroyed, PlayerRaidTestWorld.Record(sim, campId).State);

        // Its own deed's fame.
        CombatTestWorld.StepUntil(sim, () => world.ChiefEvents.Any(e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.StandTaken), 3000);
        Assert.Equal(Rules.StandGlory, world.ChiefEvents.Last(e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.StandTaken).Amount);
        Assert.True(ChiefRules.Fame(sim) >= fameBefore + Rules.StandGlory);
        Assert.DoesNotContain(world.ChiefEvents, e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.CampDestroyed);

        // The map: the camp's investigation is at the area — the camp's own place among at most areaMax left.
        SearchDef search = sim.Content.Campaign.Scouting!.Search!;
        Investigation inv = Assert.Single(world.Investigations.All, i => i.IsOpen && i.Source == campId);
        Clue map = Assert.Single(inv.Clues, c => c.Kind == ClueKind.StandMap);
        Assert.Equal((ClueFrom.Trophy, stand.Id), (map.From, map.B));
        Assert.Equal(System.Numerics.BitOperations.PopCount(map.Excluded), map.A);
        Assert.InRange(inv.AliveCount, 1, search.AreaMax);
        Assert.True(inv.Level >= Investigation.Area, $"level {inv.Level}");
        int own = inv.Candidates.ToList().IndexOf(SearchRules.KeyOf(world, PlayerRaidTestWorld.Record(sim, campId)));
        Assert.True(own < 0 || inv.IsAlive(own), "the camp's own place is crossed out");

        // Nothing is left to take: both the raid and the campaign say so.
        Assert.Equal(PlayerRaidRules.StandLeft, PlayerRaidRules.WhyNot(sim, stand.Id, AssaultMode.Plunder));
        Assert.Equal(PlayerRaidRules.StandLeft, CampaignRules.WhyNot(sim, stand.Id, FactionNames.AssaultModes[(int)AssaultMode.Take], default));

        // A save keeps it, and a broken one (a stand standing with no leave tick) is refused.
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(bytes, SaveGame.ToBytes(loaded.Simulation!));
        Assert.True(StandRules.IsTaken(PlayerRaidTestWorld.Record(loaded.Simulation!, stand.Id)));
        FactionTableState state = world.Factions.CaptureState();
        Assert.Null(FactionTable.Check(state, sim.Content, world.Size));
        FactionTableState broken = state with
        {
            Settlements = [.. state.Settlements.Select(s => s.Id == stand.Id ? s with { State = SettlementState.Strategic } : s)],
        };
        Assert.NotNull(FactionTable.Check(broken, sim.Content, world.Size));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-10")]
    public void AStandPlunderedGivesItsLootAndIsLeftForGoodToo()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = PlayerRaidTestWorld.Materialize(sim, Stand(world), distance: 5);
        PlayerRaidTestWorld.KillGarrison(sim, stand.Id);
        PlayerRaidTestWorld.Followers(sim, 1);
        PlayerRaidTestWorld.Aim(sim, stand.Id, "plunder");
        int relationBefore = RelationRules.Get(sim, FactionIds.Player, Orc);
        int ticks = SettlementMaterializer.TemplateOf(sim.Content, stand)!.PlunderTicks;
        CombatTestWorld.StepUntil(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SettlementPlundered), ticks + 200);

        FactionEvent taken = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.StandTaken);
        Assert.Equal((stand.Id, campId, PlunderRules.Plundered), (taken.Settlement, taken.Shift, taken.Reason));
        SettlementRecord after = PlayerRaidTestWorld.Record(sim, stand.Id);
        Assert.True(StandRules.IsTaken(after));
        Assert.Empty(SettlementMaterializer.BuildingsOf(world, stand.Id));
        Assert.Empty(SettlementMaterializer.GarrisonOf(sim, world, after));
        Assert.False(PlayerRaidRules.HasParty(world));
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason == PlunderRules.Plundered);
        Assert.Equal(taken.AtTick, world.Factions.States.Single(s => s.Faction == Orc).CooldownUntilTick);
        Assert.Equal(relationBefore, RelationRules.Get(sim, FactionIds.Player, Orc)); // no mark of a camp plundered
        Assert.Single(world.Investigations.All.Single(i => i.IsOpen && i.Source == campId).Clues, c => c.Kind == ClueKind.StandMap);

        // The rest of the hour goes on with the stand gone (nothing comes back onto the map).
        sim.Step(Factions.FactionTestWorld.TicksPerHour);
        Assert.True(StandRules.IsTaken(PlayerRaidTestWorld.Record(sim, stand.Id)));
    }

    [Fact]
    public void TheGameHasTheWordsOfAStandTaken()
    {
        Dictionary<string, string[]> strings = Content.LocalizationTests.ReadCsv(out _);
        foreach (string key in (string[])["ui.campaign.refused.stand_left", "ui.player_raid.refused.stand_left", "ui.search.clue.stand_map",
                     "ui.map.search.excluded.stand_map", "ui.target.stand_only_burn", "ui.hero.deed.stand_taken", "ui.advisor.count.standfound",
                     "ui.advisor.count.standtaken", "goal.burn_stand.title", "goal.burn_stand.why", "goal.burn_stand.opens"])
        {
            Assert.True(strings.TryGetValue(key, out string[]? cells), key);
            Assert.All(cells![1..3], text => Assert.False(string.IsNullOrWhiteSpace(text), key));
        }
    }

    // A quiet 128² game (as StandTests) with a campfire, a storage with berries, a farmer and an orc camp in the far corner.
    private static (Simulation Sim, int Camp) NewGame(ContentCatalog content)
    {
        Simulation sim = Simulation.CreateNewGame(content, new NewGameOptions(0x5A5E_0019, 128, Difficulty.Normal));
        BuildingTestWorld.Build(sim, "campfire");
        JobTestWorld.Fill(sim, BuildingTestWorld.Build(sim, "storage"), "berries", 200);
        JobTestWorld.SpawnIdle(sim, "farmer");
        int camp = AddCamp(sim, Orc);
        EndGrace(sim);
        return (sim, camp);
    }

    private static PartyRecord Launch(Simulation sim)
    {
        Assert.True(RaidParty.TryLaunch(sim, sim.World!, Orc, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true), why);
        return party!;
    }

    private static SettlementRecord Stand(GameWorld world) => world.Factions.Settlements.Last(s => s.IsStand);
}
