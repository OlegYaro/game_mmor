using System.Collections.Concurrent;
using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.Sim.Strategies;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 3b, wave 3б.8 (A2-17, P-313): the raids' forward stands. A camp's raid pitches a stand on the camp's war path in the band of
/// the data, and the camp's raids set out from there; its guard grows to its cap; it is left after its days without a raid (never for the winter, in
/// which none is pitched) and stays a place of the search; it is no camp to the Horde, the subjugation, the chronicle or the dossier; a retaliation
/// for it comes from its camp; it survives a save tick for tick. The 128² game is too small for the band of the data: the tests narrow it.
/// </summary>
public sealed class StandTests
{
    // The band of the data narrowed to the 128² test game (the camp in a corner lies some 80 tiles from the town).
    private static string Narrow(string json)
    {
        string edited = json.Replace("\"standMinTiles\": 110, \"standMaxTiles\": 170, \"standClearance\": 48",
            "\"standMinTiles\": 30, \"standMaxTiles\": 90, \"standClearance\": 8", StringComparison.Ordinal);
        Assert.NotEqual(json, edited);
        return edited;
    }

    private static readonly Lazy<ContentCatalog> _near = new(() => BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals), ("balance/raids.json", Narrow))));

    // The same, with the winter as the first season (days 0-6).
    private static readonly Lazy<ContentCatalog> _nearWinter = new(() => BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals), ("balance/raids.json", Narrow), ("balance/time.json", WinterFirst))));

    // The same, without the stands' data.
    private static readonly Lazy<ContentCatalog> _noStands = new(() => BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals),
        ("balance/raids.json", json => System.Text.RegularExpressions.Regex.Replace(json, ",\\s*\"stands\": \\{[^}]*\\}", string.Empty)))));

    private static ContentCatalog Near => _near.Value;

    private static StandDef Rules => Near.Raids.Stands!;

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheFirstRaidPitchesTheStandOnTheCampsPathInTheBandAndSetsOutFromIt()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        int size = world.Size;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        SettlementRecord camp = Camp(world, campId);
        WarPath path = WarPathRules.PathOf(sim, world, camp, territory, territory.Radius + (long)sim.Content.Raids.EntryMarginTiles)!;
        int node = StandRules.PlaceOn(sim, world, path.Nodes, territory, Rules);
        Assert.True(node > 0, $"no place for the stand on the camp's path of {path.Nodes.Count} nodes");

        PartyRecord party = Launch(sim);
        SettlementRecord stand = Assert.Single(world.Factions.Settlements, s => s.IsStand);
        Assert.Equal((SettlementKind.Stand, campId, 0, Rules.StandGarrison, 0, SettlementState.Strategic),
            (stand.Kind, stand.Owner, stand.Level, stand.Garrison, stand.Treasury, stand.State));
        Assert.True(stand.Id > campId);
        Assert.Equal(path.Nodes[node], (stand.Y * size) + stand.X);
        Assert.Equal(sim.Tick + ((long)Rules.StandLeaveDays * sim.Calendar.TicksPerDay), stand.LeaveTick);
        long d = Squared(stand.X - territory.CenterX, stand.Y - territory.CenterY);
        Assert.InRange(d, (long)Rules.StandMinTiles * Rules.StandMinTiles, (long)Rules.StandMaxTiles * Rules.StandMaxTiles);
        Assert.False(territory.Contains(stand.X, stand.Y));

        // The raid sets out from the stand; its points and step are the camp's, and the camp's garrison pays for them.
        Assert.Equal(stand.Id, party.Source);
        Assert.Equal(camp.Garrison - party.Points, Camp(world, campId).Garrison);
        Assert.Equal(Rules.StandGarrison, Stand(world).Garrison);
        Assert.True(world.Factions.WarPaths.TryGet(stand.Id, out WarPath kept));
        Assert.Equal(path.Nodes.Skip(node), kept.Nodes);
        FactionEvent pitched = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.StandPitched);
        Assert.Equal((stand.Id, campId, Rules.StandGarrison), (pitched.Settlement, pitched.Shift, pitched.Total));
        Assert.Equal(StrategicSettlements.HomeOf(world, stand.Id), campId);
        Assert.Equal(campId, StrategicSettlements.HomeOf(world, campId));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void NoPlaceInTheBandOrNoDataLeavesTheRaidToTheCamp()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        WarPath path = WarPathRules.PathOf(sim, world, Camp(world, campId), territory, territory.Radius + (long)sim.Content.Raids.EntryMarginTiles)!;
        Assert.Equal(-1, StandRules.PlaceOn(sim, world, path.Nodes, territory, Rules with { StandMinTiles = 4000, StandMaxTiles = 4096 }));
        Assert.Equal(-1, StandRules.PlaceOn(sim, world, path.Nodes, territory, Rules with { StandClearance = 4096 })); // the camp is too near
        Assert.Equal(-1, StandRules.PlaceOn(sim, world, [path.Nodes[0]], territory, Rules));

        // Without the stands' data every raid comes from its camp.
        Assert.Null(_noStands.Value.Raids.Stands);
        (Simulation plain, int plainCamp) = NewGame(_noStands.Value);
        Assert.Equal(plainCamp, Launch(plain).Source);
        Assert.DoesNotContain(plain.World!.Factions.Settlements, s => s.IsStand);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheNextRaidSetsOutFromTheStandAndKeepsItStanding()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        PartyRecord first = Launch(sim);
        SettlementRecord stand = Stand(world);
        world.Factions.PartiesList.Clear();

        // Step 4, wave 4.3: the first raid has ended — the next one is no lesson and sets out at once.
        world.Factions.LastRaid = new LastRaidRecord(first.Source, first.Faction, first.EntryTile, sim.Tick, RaidOutcome.Retreated, 0);
        sim.Step(50);

        int campGarrison = Camp(world, campId).Garrison;
        PartyRecord second = Launch(sim);
        Assert.Equal(stand.Id, second.Source);
        Assert.Single(world.Factions.Settlements, s => s.IsStand);
        Assert.Equal(sim.Tick + ((long)Rules.StandLeaveDays * sim.Calendar.TicksPerDay), Stand(world).LeaveTick);
        Assert.Equal(campGarrison - second.Points, Camp(world, campId).Garrison);
        Assert.Equal(stand.Garrison, Stand(world).Garrison);

        // The survivors come home to the stand up to its cap, the rest to the camp.
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == stand.Id);
        settlements[index] = settlements[index] with { Garrison = Rules.StandGarrisonMax - 40 };
        Assert.Equal((campId, 60), StandRules.TakeHome(sim, world, stand.Id, 100));
        Assert.Equal(Rules.StandGarrisonMax, Stand(world).Garrison);
        Assert.Equal((campId, 70), StandRules.TakeHome(sim, world, stand.Id, 70));
        Assert.Equal((campId, 70), StandRules.TakeHome(sim, world, campId, 70));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheGuardGrowsHourByHourUpToItsCap()
    {
        (Simulation sim, _) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        long day = sim.Calendar.TicksPerDay;
        Factions.FactionTestWorld.StepTo(sim, ((sim.Tick / day) + 1) * day); // from the first tick of a day
        int start = Stand(world).Garrison;
        Factions.FactionTestWorld.StepTo(sim, sim.Tick + day);
        Assert.Equal(start + (Rules.StandGarrison * Rules.StandGrowthPermillePerDay / 1000), Stand(world).Garrison);

        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.IsStand);
        settlements[index] = settlements[index] with { Garrison = Rules.StandGarrisonMax - 1 };
        Factions.FactionTestWorld.StepTo(sim, sim.Tick + day);
        Assert.Equal(Rules.StandGarrisonMax, Stand(world).Garrison);
        Assert.Equal(SettlementState.Strategic, Stand(world).State);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-07")]
    public void AStandNoRaidLeftForItsDaysIsLeftAndStaysAPlaceOfTheSearch()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = Stand(world);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;

        // A day short of its leave tick it stands.
        int index = settlements.FindIndex(s => s.IsStand);
        settlements[index] = stand with { LeaveTick = sim.Tick + (2 * Factions.FactionTestWorld.TicksPerHour) };
        sim.Step(Factions.FactionTestWorld.TicksPerHour);
        Assert.Equal(SettlementState.Strategic, Stand(world).State);
        int guard = Stand(world).Garrison;
        int campBefore = Camp(world, campId).Garrison;

        // At its leave tick it is left: destroyed, still a stand, its guard scattered.
        sim.Step(2 * Factions.FactionTestWorld.TicksPerHour);
        SettlementRecord left = Assert.Single(world.Factions.Settlements, s => s.IsStand);
        Assert.Equal((SettlementState.Destroyed, 0, SettlementKind.Stand, campId), (left.State, left.Garrison, left.Kind, left.Owner));
        FactionEvent gone = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.StandLeft);
        Assert.Equal((stand.Id, campId, StandRules.LeftIdle), (gone.Settlement, gone.Shift, gone.Reason));
        Assert.True(gone.Total >= guard, $"the stand left with {gone.Total} of its {guard} points"); // it grew in the hour between
        Assert.True(Camp(world, campId).Garrison < campBefore + guard, "the stand's guard scatters, it does not feed the camp");
        Assert.Equal([stand.Id], StandRules.Abandoned(world).Select(s => s.Id));
        Assert.Null(FactionTable.Check(world.Factions.CaptureState(), sim.Content, world.Size));

        // The abandoned stand is a place the next raid's search may name; no raid sets out from it, and no new stand goes on its tile.
        Assert.Contains(SearchRules.KeyOfSettlement(stand.Id), SearchRules.CandidatesOf(sim, world, Orc, Camp(world, campId)));
        Assert.False(StrategicSettlements.TryGetStand(world, campId, out _));
        PartyRecord next = Launch(sim);
        Assert.NotEqual(stand.Id, next.Source);
        Assert.All(world.Factions.Settlements.Where(s => s.IsStand && s.Id != stand.Id), s => Assert.NotEqual((stand.X, stand.Y), (s.X, s.Y)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AStandWhoseCampIsGoneIsLeft()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int camp = settlements.FindIndex(s => s.Id == campId);
        settlements[camp] = settlements[camp] with { State = SettlementState.Destroyed, Garrison = 0 };
        sim.Step(Factions.FactionTestWorld.TicksPerHour);
        Assert.Equal(SettlementState.Destroyed, Stand(world).State);
        Assert.Equal(StandRules.LeftCampGone, Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.StandLeft).Reason);
        Assert.Equal(0, Camp(world, campId).Garrison); // nobody goes home to a burnt camp
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void InWinterNoStandIsPitchedButAStandingOneStays()
    {
        (Simulation sim, int campId) = NewGame(_nearWinter.Value);
        GameWorld world = sim.World!;
        Assert.True(Core.Economy.Seasons.IsWinter(sim));
        Assert.Equal(campId, Launch(sim).Source);
        Assert.DoesNotContain(world.Factions.Settlements, s => s.IsStand);
        world.Factions.PartiesList.Clear();

        // A stand pitched before the winter stays through it.
        SettlementRecord camp = Camp(world, campId);
        int id = world.Factions.Settlements[^1].Id + 1;
        world.Factions.SettlementsList.Add(new SettlementRecord(id, camp.Faction, camp.X - 20, camp.Y - 20, 0, Rules.StandGarrison, 0, SettlementState.Strategic,
            FactionTable.Never, AssaultMode.None, FactionTable.Never, Kind: SettlementKind.Stand, Owner: campId,
            LeaveTick: sim.Tick + ((long)Rules.StandLeaveDays * sim.Calendar.TicksPerDay)));
        Factions.FactionTestWorld.StepTo(sim, sim.Tick + sim.Calendar.TicksPerDay);
        Assert.True(Core.Economy.Seasons.IsWinter(sim));
        Assert.Equal(SettlementState.Strategic, Stand(world).State);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.StandLeft);
        Assert.Equal(id, Launch(sim).Source); // and its raids set out from it
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-05")]
    public void AStandIsNoCampToTheHordeTheSubjugationTheChronicleOrTheDossier()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        int camps = PartyRules.Camps(sim, "evil");
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = Stand(world);

        // The Horde: the camp joins, its stand never.
        if (sim.Content.Chief.Horde is not null)
        {
            Assert.Contains(campId, HordeRules.Joiners(sim, Orc));
            Assert.DoesNotContain(stand.Id, HordeRules.Joiners(sim, Orc));
        }

        // The chronicle counts camps, the dossier lists camps.
        Assert.Equal(camps, PartyRules.Camps(sim, "evil"));
        FactionView orcs = Assert.Single(FactionsView.Build(sim), f => f.Faction == Orc);
        Assert.Contains(orcs.Settlements, s => s.Id == campId);
        Assert.DoesNotContain(orcs.Settlements, s => s.Id == stand.Id);

        // A raid of the camps never sets out from a stand of its own accord (the nearest camp with a garrison).
        Assert.True(StrategicSettlements.TryGetStand(world, campId, out _));
        Assert.Equal(stand.Id, Launch(sim).Source);
        Assert.Equal(1, world.Factions.Settlements.Count(s => s.IsStand));

        // A hold that ran its time on a stand takes nothing.
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.IsStand);
        settlements[index] = settlements[index] with { AssaultMode = AssaultMode.Take, PlunderEndTick = sim.Tick - 1 };
        SettlementRecord held = settlements[index];
        EntityId fighter = CombatTestWorld.Spawn(sim, "unit_guard", Core.Factions.FactionIds.Player, stand.X, stand.Y);
        TakeRules.UpdateHold(sim, world, index, SettlementMaterializer.TemplateOf(sim.Content, held)!, [fighter]);
        Assert.Equal(held, settlements[index]);
        Assert.False(settlements[index].IsSubjugated);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARetaliationForAStandComesFromItsCampAndTheStandHasAHallToBurn()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = Stand(world);
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Retaliation, 0, stand.Id, out PartyRecord? revenge, out string? why, ladder: true), why);
        Assert.Equal(campId, revenge!.Source);

        // The stand's own layout: tents, a fire and the chief's tent, which burns like a camp's hall; no engine yard.
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, stand)!;
        Assert.True(template.Stand);
        Assert.Contains(template.Buildings, b => sim.Content.TryGetId(b.Building, out DefId def)
            && sim.Content.Get<BuildingDef>(def).Levels[0].Defense is { Kind: PlunderRules.HallKind });
        Assert.False(SettlementMaterializer.TemplateOf(sim.Content, Camp(world, campId))!.Stand);
        Assert.Null(SettlementMaterializer.EngineYardOf(sim, stand));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-05")]
    public void TheAimTakeIsRefusedForAStandWithItsReason()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        SettlementRecord stand = Stand(world);
        string take = FactionNames.AssaultModes[(int)AssaultMode.Take];
        Assert.Equal(TakeRules.StandNotTaken, TakeRules.WhyNotTake(stand));
        Assert.Equal(TakeRules.StandNotTaken, PlayerRaidRules.WhyNot(sim, stand.Id, AssaultMode.Take));
        Assert.Equal(TakeRules.StandNotTaken, CampaignRules.WhyNot(sim, stand.Id, take, default));

        // «Разорить» the stand, and taking its camp, are not refused for that.
        Assert.NotEqual(TakeRules.StandNotTaken, PlayerRaidRules.WhyNot(sim, stand.Id, AssaultMode.Plunder));
        Assert.NotEqual(TakeRules.StandNotTaken, CampaignRules.WhyNot(sim, stand.Id, FactionNames.AssaultModes[(int)AssaultMode.Plunder], default));
        Assert.Null(TakeRules.WhyNotTake(Camp(world, campId)));
        Assert.NotEqual(TakeRules.StandNotTaken, PlayerRaidRules.WhyNot(sim, campId, AssaultMode.Take));

        // The card and the raid's news say why, in both languages.
        Dictionary<string, string[]> strings = Content.LocalizationTests.ReadCsv(out _);
        foreach (string prefix in (string[])["ui.campaign.refused.", "ui.player_raid.refused."])
        {
            Assert.True(strings.TryGetValue(prefix + TakeRules.StandNotTaken, out string[]? cells), prefix);
            Assert.All(cells![1..3], text => Assert.False(string.IsNullOrWhiteSpace(text)));
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-SAVE-04")]
    public void AStandOnTheMapIsTakenDownAtItsLeaveUnlessFoughtOverAndASaveBetweenGoesOnTickForTick()
    {
        (Simulation sim, _) = NewGame(Near);
        GameWorld world = sim.World!;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.IsStand);
        SettlementMaterializer.Materialize(sim, world, index);
        SettlementRecord stand = Stand(world);
        Assert.Equal(SettlementState.Active, stand.State);
        List<EntityId> guard = SettlementMaterializer.GarrisonOf(sim, world, stand);
        Assert.NotEmpty(guard);

        // On 128² the hero at home is within the dematerialization's reach: the stand would stay on the map for ever. Its leave tick comes while
        // its guard is fought (took damage this very tick): it stays.
        settlements[index] = stand with { LeaveTick = sim.Tick };
        int hour = Factions.FactionTestWorld.TicksPerHour;
        for (int t = 0; t < hour + 1; t++)
        {
            ref Core.Combat.Combatant hit = ref world.Combatants.Get(guard[0]);
            hit = hit with { LastDamageTick = sim.Tick };
            sim.Step();
        }

        Assert.Equal(SettlementState.Active, Stand(world).State);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.StandLeft);

        // A save here goes on tick for tick; once quiet, the stand leaves the map and is left, in both.
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        for (int t = 0; t < 3 * hour; t++)
        {
            sim.Step();
            copy.Step();
            SubsystemHashes a = sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }

        foreach (Simulation run in (Simulation[])[sim, copy])
        {
            SettlementRecord left = Stand(run.World!);
            Assert.Equal((SettlementState.Destroyed, SettlementKind.Stand), (left.State, left.Kind));
            Assert.Empty(SettlementMaterializer.BuildingsOf(run.World!, left.Id));
            Assert.Empty(SettlementMaterializer.GarrisonOf(run, run.World!, left));
            Assert.Equal(StandRules.LeftIdle, Assert.Single(run.World!.FactionEvents, e => e.Kind == FactionEventKind.StandLeft).Reason);
        }
    }

    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData(PartyState.Marching, 20)]
    [InlineData(PartyState.Engaged, 20)]
    public void ASaveWithAStandGoesOnTickForTick(PartyState state, int ticksInto)
    {
        (Simulation sim, _) = NewGame(Near);
        Launch(sim);
        StepUntil(sim, state);
        sim.Step(ticksInto);
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(Stand(sim.World!), Stand(copy.World!));
        for (int i = 0; i < 1000; i++)
        {
            sim.Step();
            copy.Step();
            SubsystemHashes a = sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AStandIsHashedAndABrokenOneIsRefused()
    {
        (Simulation sim, int campId) = NewGame(Near);
        GameWorld world = sim.World!;
        ulong before = sim.ComputeHashes().Combined;
        Launch(sim);
        world.Factions.PartiesList.Clear();
        FactionTableState state = world.Factions.CaptureState();
        Assert.Null(FactionTable.Check(state, sim.Content, world.Size));
        SettlementRecord stand = Stand(world);

        // Only a stand's fields are hashed, and every one of them counts.
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.IsStand);
        ulong pitched = sim.ComputeHashes().Combined;
        settlements[index] = stand with { LeaveTick = stand.LeaveTick + 1 };
        Assert.NotEqual(pitched, sim.ComputeHashes().Combined);
        settlements[index] = stand;
        Assert.Equal(pitched, sim.ComputeHashes().Combined);
        Assert.NotEqual(before, pitched);

        FactionTableState Broken(Func<SettlementRecord, SettlementRecord> edit) =>
            state with { Settlements = [.. state.Settlements.Select(s => s.IsStand ? edit(s) : s)] };
        Assert.NotNull(FactionTable.Check(Broken(s => s with { Owner = 999 }), sim.Content, world.Size));
        Assert.NotNull(FactionTable.Check(Broken(s => s with { Owner = s.Id }), sim.Content, world.Size));
        Assert.NotNull(FactionTable.Check(Broken(s => s with { LeaveTick = -5 }), sim.Content, world.Size));
        Assert.NotNull(FactionTable.Check(Broken(s => s with { Kind = (SettlementKind)7 }), sim.Content, world.Size));
        Assert.NotNull(FactionTable.Check(state with { Settlements = [.. state.Settlements.Select(s => s.Id == campId ? s with { Owner = 1 } : s)] },
            sim.Content, world.Size));
    }

    [Fact]
    public void TheStandsAreCheckedWhenTheDataLoads()
    {
        RaidBalanceDef raids = Near.Raids with { Stands = Rules with { StandMinTiles = 200, StandMaxTiles = 100, StandGarrison = 300, StandGarrisonMax = 200 } };
        string[] paths = [.. raids.CheckConsistency().Select(p => p.Path)];
        Assert.Contains("stands.standMinTiles", paths);
        Assert.Contains("stands.standGarrison", paths);
        Assert.Empty(SimTestData.Real.Raids.CheckConsistency());
        StandDef real = SimTestData.Real.Raids.Stands!;
        Assert.Equal((110, 170, 48, 120, 100, 240, 20, true), (real.StandMinTiles, real.StandMaxTiles, real.StandClearance, real.StandGarrison,
            real.StandGrowthPermillePerDay, real.StandGarrisonMax, real.StandLeaveDays, real.NoPitchInWinter));
    }

    // A quiet 128² game of its own seed (as RaidTestWorld.NewOpenTown) with a campfire, a storage with berries, a farmer and an orc camp in the far
    // corner.
    private static (Simulation Sim, int Camp) NewGame(ContentCatalog content)
    {
        Simulation sim = Simulation.CreateNewGame(content, new NewGameOptions(0x5A5E_0019, 128, Difficulty.Normal));
        BuildingTestWorld.Build(sim, "campfire");
        JobTestWorld.Fill(sim, BuildingTestWorld.Build(sim, "storage"), "berries", 200); // something for the thieves to take
        JobTestWorld.SpawnIdle(sim, "farmer");
        int camp = AddCamp(sim, Orc);
        EndGrace(sim);
        return (sim, camp);
    }

    // A raid the camps decide (on the ladder), from the nearest camp with a garrison.
    private static PartyRecord Launch(Simulation sim)
    {
        Assert.True(RaidParty.TryLaunch(sim, sim.World!, Orc, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true), why);
        return party!;
    }

    private static SettlementRecord Camp(GameWorld world, int id) => world.Factions.Settlements.Single(s => s.Id == id);

    // The last stand of the table.
    private static SettlementRecord Stand(GameWorld world) => world.Factions.Settlements.Last(s => s.IsStand);

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);

    private static string WinterFirst(string json)
    {
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        System.Text.Json.Nodes.JsonArray seasons = root["items"]![0]!["seasons"]!.AsArray();
        System.Text.Json.Nodes.JsonNode winter = seasons[^1]!;
        seasons.RemoveAt(seasons.Count - 1);
        seasons.Insert(0, winter);
        return root.ToJsonString();
    }
}

/// <summary>
/// Concept rework step 3b, wave 3б.8 (A2-17), the acceptance on the large map: the novice plays 2048 for 40 days on the gauge's four seeds; on seed
/// 1001 the first raid pitches a stand and the second sets out from the same stand. The raids' sources of every seed go to the output (on 3003 the
/// clan's path has no place in the band: its raids come from the camp).
/// </summary>
[Trait("Category", "Simulation")]
public sealed class StandSimulationTests(ITestOutputHelper output)
{
    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void OnTheLargeMapTheFirstRaidPitchesAStandAndTheSecondSetsOutFromIt()
    {
        // Step 3b, wave 3б.9: the novice who leaves the stand alone (the novice of the catalog takes it by the advisor's «burn_stand», and the
        // next raid then pitches a new one).
        StrategyEntry catalog = StrategyCatalog.All.Single(e => e.Name == "novice_hints");
        var novice = catalog with { Create = () => new GuidedStrategy { LeavesStands = true } };
        var raids = new ConcurrentDictionary<ulong, List<(long Day, int Source, bool Stand, int Home)>>();
        Parallel.ForEach(_seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            long last = 0;
            var list = new List<(long, int, bool, int)>();
            StrategyRunner.Run(novice, seed, 2048, Difficulty.Normal, 40, bot =>
            {
                GameWorld world = bot.Sim.World!;
                foreach (FactionEvent e in world.FactionEvents)
                {
                    if (e.Sequence <= last)
                    {
                        continue;
                    }

                    last = e.Sequence;
                    if (e.Kind == FactionEventKind.RaidWarning && world.Factions.Parties.FirstOrDefault(p => p.Id == e.Shift) is { Kind: PartyKind.Raid } party
                        && StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source))
                    {
                        list.Add((e.Tick / bot.Sim.Calendar.TicksPerDay, source.Id, source.IsStand, StrategicSettlements.HomeOf(world, source.Id)));
                    }
                }
            });
            raids[seed] = list;
        });

        foreach ((ulong seed, List<(long Day, int Source, bool Stand, int Home)> list) in raids.OrderBy(p => p.Key))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{seed}: {string.Join("; ", list.Select(r => $"day {r.Day} from {(r.Stand ? "stand" : "camp")} {r.Source} (camp {r.Home})"))}"));
        }

        List<(long Day, int Source, bool Stand, int Home)> first = raids[1001];
        Assert.True(first.Count >= 2, $"seed 1001 had {first.Count} raids in 40 days");
        Assert.True(first[0].Stand, "the first raid of seed 1001 does not set out from a stand");
        Assert.Equal(first[0].Source, first[1].Source);
    }
}
