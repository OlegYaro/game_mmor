using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>
/// Wave 4a (Г6, Б16, Б17; 05_progression §4.2, 03_combat_design §8): the orcs' camps grow by the points of their own treasury up to the
/// ceiling of the days, learn technologies with their craft points in the order their scouting weighs, take engines into a raid by the plan,
/// and show their intent by the engine yard and the gathering fire. Step 4, wave 4.4 (A3-01): the points wait for the player's readiness for
/// war; the tests of the points, the craft and the plan run without its gates (<see cref="Sim.SimTestData.WarReady"/>), the gates have
/// <see cref="War.WarReadinessTests"/>.
/// </summary>
public sealed class CampGrowthTests
{
    private static readonly string[] _warCampTechnologies =["siege_ram", "siege_mantlet", "wolf_riders"];

    /// <summary>Teaches settlement <paramref name="settlement"/> the technology <paramref name="technology"/> of its race's order.</summary>
    internal static void Teach(Simulation sim, int settlement, string technology)
    {
        GameWorld world = sim.World!;
        Assert.True(StrategicSettlements.TryGet(world, settlement, out SettlementRecord s));
        IReadOnlyList<TechOrderDef> order = FactionIds.RaceOf(sim.Content, s.Faction).TechOrderList;
        int index = order.ToList().FindIndex(t => t.Id == technology);
        Assert.True(index >= 0, technology);
        CampGrowthRecord record = world.Factions.CampGrowth.TryGet(settlement, out CampGrowthRecord known) ? known
            : new CampGrowthRecord(settlement, 0, 0, 0, FactionTable.Never, 0, FactionTable.Never);
        world.Factions.CampGrowth.Set(record with { Known = record.Known | (1UL << index) });
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void TheLevelOfPointsWaitsForItsReadinessAndTheCalendarLiftsAtMostOneLevelAboveIt()
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        RaceDef human = FactionIds.RaceOf(Data, Human);
        Assert.True(CampGrowth.GrowsByPoints(orc));
        Assert.False(CampGrowth.GrowsByPoints(human));

        // Step 4, wave 4.4 (A3-01): the war camp at the readiness 350, the stronghold at 650, instead of the floor days 18 and 36.
        Assert.Equal([0, 0, 1, 1, 1, 2], new (long Points, int Readiness)[] { (0, 1000), (200, 349), (200, 350), (599, 1000), (600, 649), (600, 650) }
            .Select(p => CampGrowth.LevelOfPoints(orc, p.Points, p.Readiness)));

        var camp = new SettlementRecord(5, Orc, 0, 0, 0, 240, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        Assert.Equal(0, FactionRules.LevelOf(orc, camp with { Might = 500 }, 20, 0, 1000)); // the might counts through the points only
        Assert.Equal(1, FactionRules.LevelOf(orc, camp, 32, 0, 0)); // the calendar, one level above the readiness's
        Assert.Equal(1, FactionRules.LevelOf(orc, camp, 55, 0, 349)); // not two
        Assert.Equal(2, FactionRules.LevelOf(orc, camp, 55, 0, 350));
        Assert.Equal(1, FactionRules.LevelOf(orc, camp, 20, 250, 350));
        Assert.Equal(0, FactionRules.LevelOf(orc, camp, 20, 250, 349)); // the points wait for the readiness
        Assert.Equal(2, FactionRules.LevelOf(orc, camp with { Level = 2 }, 0, 0, 0)); // never falls
        Assert.Equal(1, FactionRules.LevelOf(human, camp with { Faction = Human, Might = 60 }, 0, 0, 0)); // the humans keep the might's levels
        Assert.Equal((0, 1, 1, 2), (WarReadiness.LevelOf(orc, 349), WarReadiness.LevelOf(orc, 649), WarReadiness.CalendarCap(orc, 0), WarReadiness.CalendarCap(orc, 650)));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void CampsGrowByTheirTreasuryAndLearnTheRamFirstWithoutScouting()
    {
        Simulation sim = NewSmallGame(content: Sim.SimTestData.WarReady); // step 4, wave 4.4: the points without the readiness's gates
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;

        // 10 growth and 8 craft points a day at the camp (500 and 400 ‰ of 20): the war camp's 200 points on day 20.
        StepTo(sim, (20L * TicksPerDay) - 1);
        Assert.All(world.Factions.Settlements.Where(s => s.Faction == Orc), s => Assert.Equal(0, s.Level));
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord before));
        Assert.Equal((199, 159, 0UL), (before.Growth, before.Craft, before.Known));
        Assert.Null(CampGrowth.TargetOf(sim, Get(sim, camp))); // the camp's level opens no technology: it only saves
        Assert.Null(SettlementMaterializer.EngineYardOf(sim, Get(sim, camp)));

        // The war camp learns the ram in the hour it grows: 160 − 120 craft points left.
        StepTo(sim, 20L * TicksPerDay);
        Assert.All(world.Factions.Settlements.Where(s => s.Faction == Orc), s => Assert.Equal(1, s.Level));
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord grown));
        Assert.Equal((200, 40), (grown.Growth, grown.Craft));
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.True(CampGrowth.Knows(sim, camp, orc, 1, "siege_ram"));
        Assert.False(CampGrowth.Knows(sim, camp, orc, 1, "siege_mantlet"));
        Assert.Equal(new EngineYard(Id("siege_mantlet"), 500), SettlementMaterializer.EngineYardOf(sim, Get(sim, camp))); // 40 of 80

        // Then the mantlet (80 at 16 a day) and the wolves (100); the stronghold's 600 points on day 40 (20 a day at the war camp).
        StepTo(sim, 30L * TicksPerDay);
        Assert.All(_warCampTechnologies, t => Assert.True(CampGrowth.Knows(sim, camp, orc, 1, t), t));
        Assert.Null(CampGrowth.TargetOf(sim, Get(sim, camp))); // the catapult waits for the stronghold, fire arrows for the fire
        Assert.Equal(new EngineYard(Id("siege_mantlet"), 1000), SettlementMaterializer.EngineYardOf(sim, Get(sim, camp)));
        StepTo(sim, (40L * TicksPerDay) - 1);
        Assert.Equal(1, Get(sim, camp).Level);
        StepTo(sim, 40L * TicksPerDay);
        Assert.Equal(2, Get(sim, camp).Level);
        Assert.Equal("siege_catapult", CampGrowth.TargetOf(sim, Get(sim, camp))!.Id);

        // The humans grow by the calendar as before and have no record.
        Assert.All(world.Factions.Settlements.Where(s => s.Faction == Human), s => Assert.False(world.Factions.CampGrowth.TryGet(s.Id, out _)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WhatTheRaidsSawOrdersTheTechnologies()
    {
        Simulation sim = NewSmallGame(content: Sim.SimTestData.WarReady);
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;
        Assert.False(CampGrowth.SignalHolds("archers_on_wall_4", null));

        // Four archers on the wall seen: the mantlet weighs twice the ram and goes first.
        world.Factions.Intel.Set(Seen(shooters: 4));
        Assert.True(CampGrowth.SignalHolds("archers_on_wall_4", Seen(shooters: 4)));
        Assert.False(CampGrowth.SignalHolds("archers_on_wall_4", Seen(shooters: 3)));
        StepTo(sim, 20L * TicksPerDay);
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.True(CampGrowth.Knows(sim, camp, orc, 1, "siege_mantlet"));
        Assert.False(CampGrowth.Knows(sim, camp, orc, 1, "siege_ram"));

        // A gate of the second level seen ties the ram with the mantlet: the order decides.
        Assert.True(CampGrowth.SignalHolds("gate_stage_2", Seen(gate: 2)));
        Assert.False(CampGrowth.SignalHolds("gate_stage_2", Seen(gate: 1)));
        Assert.True(CampGrowth.SignalHolds("stone_walls", Seen(wall: 2)));
        Assert.False(CampGrowth.SignalHolds("stone_walls", Seen(wall: 1)));
        Assert.True(CampGrowth.SignalHolds("soldiers_in_field", Seen() with { PrepFlags = IntelFlags.ArmyAway }));
        Assert.False(CampGrowth.SignalHolds("unknown_signal", Seen(gate: 9)));
        Assert.False(CampGrowth.IsKnownSignal("gate_stage_x"));
        Assert.True(CampGrowth.IsKnownSignal("gate_stage_3"));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void APlunderHalvesThePointsOnceAndASubjugatedCampStandsStill()
    {
        Simulation sim = NewSmallGame();
        GameWorld world = sim.World!;
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Faction == Orc);
        int camp = settlements[at].Id;
        StepTo(sim, TicksPerDay);
        world.Factions.CampGrowth.Set(new CampGrowthRecord(camp, 150, 60, 0, FactionTable.Never, 0, FactionTable.Never));
        settlements[at] = settlements[at] with { State = SettlementState.Plundered, StateUntilTick = 5L * TicksPerDay };

        StepTo(sim, TicksPerDay + TicksPerHour);
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord halved));
        Assert.Equal((75, 30, 5L * TicksPerDay), (halved.Growth, halved.Craft, halved.PlunderMark)); // the 25th hour credits nothing at 10 and 8 a day
        StepTo(sim, 2L * TicksPerDay);
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord later));
        Assert.Equal((85, 38), (later.Growth, later.Craft)); // no second halving

        settlements[at] = settlements[at] with { State = SettlementState.Strategic, StateUntilTick = FactionTable.Never, SubjugatedSinceTick = sim.Tick };
        Assert.True(settlements[at].IsSubjugated);
        StepTo(sim, 3L * TicksPerDay);
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord still));
        Assert.Equal(later, still);
        Assert.Null(CampGrowth.TargetOf(sim, settlements[at]));
        Assert.Null(SettlementMaterializer.EngineYardOf(sim, settlements[at]));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void TheMightOfEventsAddsAtMostTwentyGrowthPointsADay()
    {
        Simulation sim = NewSmallGame();
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;
        Assert.True(CampGrowth.Add(sim, world, camp, 15, CampGrowthReason.Raid));
        Assert.True(CampGrowth.Add(sim, world, camp, 60, CampGrowthReason.Tribute));
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord today));
        Assert.Equal((20, 20, 75), (today.Growth, today.MightToday, Get(sim, camp).Might));

        StepTo(sim, TicksPerDay);
        Assert.True(CampGrowth.Add(sim, world, camp, 60, CampGrowthReason.Capture));
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord next));
        Assert.Equal((20 + 10 + 20, 20, 1L), (next.Growth, next.MightToday, next.MightDay));

        // The humans' might keeps no growth points.
        int town = world.Factions.Settlements.First(s => s.Faction == Human).Id;
        Assert.True(CampGrowth.Add(sim, world, town, 60, CampGrowthReason.Raid));
        Assert.False(world.Factions.CampGrowth.TryGet(town, out _));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheBlockGoesThroughItsSaveFormAndRefusesWhatIsWrong()
    {
        Simulation sim = NewSmallGame(content: Sim.SimTestData.WarReady);
        GameWorld world = sim.World!;
        Assert.Null(world.Factions.CampGrowth.Write(sim)); // nothing before the first hour
        StepTo(sim, 21L * TicksPerDay);
        IReadOnlyList<CampGrowthRecordDto> dto = world.Factions.CampGrowth.Write(sim)!;
        Assert.Equal(3, dto.Count);
        Assert.All(dto, r => Assert.Equal(["siege_ram"], r.Known));
        CampGrowthRecord[] before = [.. world.Factions.CampGrowth.Records];
        ulong hash = sim.ComputeHashes().Combined;

        Assert.Null(CampGrowthState.Read(sim, dto));
        Assert.Equal(before, world.Factions.CampGrowth.Records);
        Assert.Equal(hash, sim.ComputeHashes().Combined);

        int town = world.Factions.Settlements.First(s => s.Faction == Human).Id;
        Assert.Contains("unknown settlement", CampGrowthState.Read(sim, [dto[0] with { Settlement = town }]), StringComparison.Ordinal);
        Assert.Contains("unknown settlement", CampGrowthState.Read(sim, [dto[0] with { Settlement = 999 }]), StringComparison.Ordinal);
        Assert.Contains("technology", CampGrowthState.Read(sim, [dto[0] with { Known = ["siege_ram", "siege_ram"] }]), StringComparison.Ordinal);
        Assert.Contains("technology", CampGrowthState.Read(sim, [dto[0] with { Known = ["flying_carpet"] }]), StringComparison.Ordinal);
        Assert.Contains("out of range", CampGrowthState.Read(sim, [dto[1], dto[0]]), StringComparison.Ordinal);
        Assert.Contains("out of range", CampGrowthState.Read(sim, [dto[0] with { Craft = -1 }]), StringComparison.Ordinal);
        Assert.Contains("out of range", CampGrowthState.Read(sim, [dto[0] with { MightDay = 99 }]), StringComparison.Ordinal);
        Assert.True(world.Factions.CampGrowth.IsDefault); // a refused block leaves it empty

        // A file without the block (the fixtures of 3b): the next hour gives every camp the growth points of its level.
        Assert.Null(CampGrowthState.Read(sim, null));
        StepTo(sim, (21L * TicksPerDay) + TicksPerHour);
        Assert.All(world.Factions.CampGrowth.Records, r => Assert.True(r.Growth >= 200, $"{r.Settlement}: {r.Growth}"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheRaidsPlanBuysTheEnginesItsScoutingAsksFor()
    {
        (Simulation sim, _) = War.RaidTestWorld.NewTown(villagers: 3, content: Sim.SimTestData.WarReadyNoFirstRaidFloor);
        GameWorld world = sim.World!;
        RaceDef orc = FactionIds.RaceOf(sim.Content, Orc);
        int camp = world.Factions.SettlementsList[0].Id;
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { Level = 2, Garrison = 900 };

        // Nothing seen: no catapult, no mantlet, though the camp knows them.
        Teach(sim, camp, "siege_catapult");
        Teach(sim, camp, "siege_mantlet");
        Assert.DoesNotContain(RaidParty.Compose(sim, orc, 2, 900, wholeGate: false, camp), c => sim.Content.Get<UnitDef>(c.Unit).Engine is not null);

        // Stone walls and four archers seen: one catapult and one mantlet, first.
        world.Factions.Intel.Set(Seen(shooters: 4, wall: 2));
        List<PartyUnitCount> planned = RaidParty.Compose(sim, orc, 2, 900, wholeGate: false, camp);
        Assert.Equal(1, planned.Where(c => c.Unit == Id("siege_catapult")).Sum(c => c.Count));
        Assert.Equal(1, planned.Where(c => c.Unit == Id("siege_mantlet")).Sum(c => c.Count));

        // A war camp that knows only the ram's level technology does not field the catapult (level 3), and one without points none.
        Assert.DoesNotContain(RaidParty.Compose(sim, orc, 1, 900, wholeGate: true, camp), c => c.Unit == Id("siege_catapult"));
        Assert.DoesNotContain(RaidParty.Compose(sim, orc, 2, 20, wholeGate: true, camp), c => sim.Content.Get<UnitDef>(c.Unit).Engine is not null);

        // The garrison on the map never holds an engine.
        (List<DefId> units, _) =SettlementMaterializer.ComposeGarrison(sim.Content, orc, 2, 900, _ => true);
        Assert.DoesNotContain(units, u => sim.Content.Get<UnitDef>(u).Engine is not null);
        Assert.Contains(Id("wolf_rider"), units);
        Assert.DoesNotContain(Id("wolf_rider"), SettlementMaterializer.ComposeGarrison(sim.Content, orc, 2, 900).Units);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheGatheringFireBurnsUpAndTheForecastTellsTheEnginesOnceWarned()
    {
        (Simulation sim, _) = War.RaidTestWorld.NewTown(villagers: 3, content: Sim.SimTestData.WarReadyNoFirstRaidFloor);
        GameWorld world = sim.World!;
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        War.SiegeTestWorld.Fort(sim, "gate", center.X - 1, center.Y + 5);
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { Level = 2, Garrison = 900 };
        SettlementRecord camp = world.Factions.SettlementsList[0];
        Assert.Equal(0, SettlementMaterializer.GatheringFirePermille(sim, camp));

        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 600, 0, out PartyRecord? party, out _));
        int first = SettlementMaterializer.GatheringFirePermille(sim, camp);
        Assert.InRange(first, 1, 999);
        RaidForecast gathering = RaidForecast.Of(sim);
        Assert.True(gathering.Gathering);
        Assert.Empty(gathering.EngineList); // the herald has not told the composition yet

        StepTo(sim, party!.DepartTick - 1);
        Assert.True(SettlementMaterializer.GatheringFirePermille(sim, camp) > first);
        StepTo(sim, Math.Max(sim.Tick, party.WarnTick));
        RaidForecast warned = RaidForecast.Of(sim);
        Assert.Equal(RaidOutlook.Coming, warned.Outlook);
        Assert.Equal([new PartyUnitCount(Id("orc_ram"), 1)], warned.EngineList);
        Assert.False(warned.Gathering);
        Assert.Equal(0, SettlementMaterializer.GatheringFirePermille(sim, world.Factions.SettlementsList[0]));
        Assert.Equal(warned, warned with { });
    }

    private static IntelRecord Seen(int shooters = 0, int gate = 0, int wall = 0) =>
        new(Orc, Building.PlayerSettlement, 0, 10, 10, shooters, (byte)gate, (byte)wall, 0, false, [], 0, FactionTable.Never);

    private static SettlementRecord Get(Simulation sim, int id) =>
        StrategicSettlements.TryGet(sim.World!, id, out SettlementRecord s) ? s : throw new KeyNotFoundException(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
