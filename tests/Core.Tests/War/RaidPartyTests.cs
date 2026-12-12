using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The raid party on the strategic layer (slice C3, FR-WAR-05, FR-WAR-16): composition within the points, the garrison
/// share and the fighter limit; the timeline (gathering, march, warning exactly 3 hours before the arrival, the gap after
/// the last raid); the entry tile and the direction; the fighters on the map; the survivors' points back home.
/// </summary>
public sealed class RaidPartyTests
{
    private static readonly string[] _campUnits = ["orc_warrior", "orc_archer"];

    private static ContentCatalog Data => SimTestData.Real;

    [Theory]
    [Trait("Req", "FR-WAR-16")]
    [InlineData(10, 0, CompassDirection.East)]
    [InlineData(-10, 0, CompassDirection.West)]
    [InlineData(0, -10, CompassDirection.North)]
    [InlineData(0, 10, CompassDirection.South)]
    [InlineData(10, -10, CompassDirection.NorthEast)]
    [InlineData(-10, -9, CompassDirection.NorthWest)]
    [InlineData(10, 10, CompassDirection.SouthEast)]
    [InlineData(-7, 10, CompassDirection.SouthWest)]
    [InlineData(12, 5, CompassDirection.SouthEast)] // 12 / 5 = 2.4: still a diagonal
    [InlineData(25, 10, CompassDirection.East)] // 2.5: straight
    [InlineData(0, 0, CompassDirection.North)]
    public void TheDirectionIsOneOfEight(long dx, long dy, CompassDirection direction) => Assert.Equal(direction, RaidParty.DirectionOf(dx, dy));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(15, 3)]
    [InlineData(16, 4)]
    [InlineData(1_000_000, 1000)]
    [InlineData(999_999, 999)]
    [InlineData(-4, 0)]
    public void TheIntegerSquareRootIsTheFloor(long value, long root) => Assert.Equal(root, RaidParty.ISqrt(value));

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    public void TheWarningComesExactlyThreeHoursBeforeTheArrivalFromTheEntrySide()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        PartyRecord party = ForceRaid(sim, 120);
        RaidBalanceDef raids = Data.Raids;
        Assert.Equal(party.DecisionTick + raids.GatherTicks, party.DepartTick);
        Assert.Equal(party.ArriveTick - raids.WarningTicks, party.WarnTick);
        Assert.True(party.WarnTick >= party.DepartTick);
        long travel = WarPathRules.MarchTicks(sim, sim.World!, party.Source, party.EntryTile); // step 3b (WLD-11): along the war path
        Assert.Equal(Math.Max(party.DepartTick + travel, party.DepartTick + raids.WarningTicks), party.ArriveTick);

        Factions.FactionTestWorld.StepTo(sim, party.WarnTick - 1);
        Assert.DoesNotContain(sim.World!.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning);
        Assert.False(AlarmRules.IsOn(sim));
        sim.Step();
        FactionEvent warning = Assert.Single(sim.World.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning);
        Assert.Equal((party.WarnTick, party.ArriveTick, Orc), (warning.Tick, warning.AtTick, warning.Faction));
        Assert.Equal(RaidParty.DirectionFromCenter(sim, sim.World, party.EntryTile), warning.Direction);
        Assert.Equal(AlarmReason.Raid, sim.World.Combat.Alarm.Reason);

        // The camp lies in the corner opposite the center: the warning points to it.
        SettlementRecord camp = sim.World.Factions.Settlements[0];
        Territory territory = Construction.GetTerritory(sim)!.Value;
        Assert.Equal(RaidParty.DirectionOf(camp.X - territory.CenterX, camp.Y - territory.CenterY), warning.Direction);

        Factions.FactionTestWorld.StepTo(sim, party.ArriveTick - 1);
        Assert.Equal(PartyState.Marching, Party(sim).State);
        sim.Step();
        PartyRecord arrived = Party(sim);
        Assert.Equal(PartyState.Engaged, arrived.State);
        Assert.Equal(RaidParty.CountOf(party.Composition), arrived.InitialCount);
        List<EntityId> members = Members(sim, arrived);
        Assert.Equal(arrived.InitialCount, members.Count);
        foreach (EntityId member in members)
        {
            Assert.Equal(Orc, sim.World.Combatants.Get(member).Faction);
            Position p = sim.Positions.Get(member);
            Assert.True(AgentMovement.Distance(p.TileX, p.TileY, party.EntryTile % 64, party.EntryTile / 64) <= RaidParty.SpawnRings);
        }

        Assert.Contains(sim.World.FactionEvents, e => e.Kind == FactionEventKind.RaidArrived && e.Total == members.Count);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheEntryTileLiesOutsideTheTerritoryAndReachesTheCenter()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        SettlementRecord camp = sim.World!.Factions.Settlements[0];
        int entry = RaidParty.FindEntryTile(sim, sim.World, camp.X, camp.Y);
        Assert.True(entry >= 0);
        Pathfinder ai = sim.World.PathfinderFor(PathSide.Ai);
        Assert.True(ai.Grid.IsPassable(entry));
        Assert.Contains(Core.Residents.Arrivals.MeetingTiles(sim), m => ai.IsReachable(entry, m));
        Territory territory = Construction.GetTerritory(sim)!.Value;

        // On the small map the point lies beyond the map; the entry is on the line towards the camp.
        Assert.Equal(RaidParty.DirectionOf(camp.X - territory.CenterX, camp.Y - territory.CenterY),
            RaidParty.DirectionFromCenter(sim, sim.World, entry));

        // Without a center there is no entry and no raid.
        Simulation empty = Factions.FactionTestWorld.NewSmallGame();
        Assert.Equal(-1, RaidParty.FindEntryTile(empty, empty.World!, 1, 1));
        Assert.False(RaidParty.TryLaunch(empty, empty.World!, Orc, PartyKind.Raid, 0, 0, out _, out string? reason));
        Assert.Contains("center", reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ThePartyFitsItsPointsTheGarrisonShareAndTheFighterLimit()
    {
        (Simulation sim, _) = NewTown(villagers: 3, garrison: 240);
        GameWorld world = sim.World!;
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 0, 0, out PartyRecord? party, out _));
        int formula = RaidDecision.RaidPoints(Data, FactionIds.RaceOf(Data, Orc), world.Factions.Settlements[0], Core.Buildings.Construction.SettlementPopulation(sim),
            Difficulty.Normal, 1000, retaliation: false);
        int share = 240 * Data.Raids.MaxGarrisonSharePermille / 1000;
        Assert.True(party!.Points <= Math.Min(formula, share));
        Assert.Equal(RaidParty.PointsOf(Data, party.Composition), party.Points);
        Assert.True(party.Points > Math.Min(formula, share) - 30, "A cheapest unit (30 points) would still fit.");
        Assert.Equal(240 - party.Points, world.Factions.Settlements[0].Garrison);

        // The level allows only warriors and archers at the camp (wolves from the war camp, rams from the stronghold).
        Assert.All(party.Composition, c => Assert.Contains(Data.Get(c.Unit).Id, _campUnits));
        Assert.Equal(party.Composition.OrderBy(c => c.Unit.Value), party.Composition);

        // A huge forced raid stops at forty fighters.
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 100_000, 0, out PartyRecord? horde, out _));
        Assert.Equal(Data.Raids.MaxFighters, RaidParty.CountOf(horde!.Composition));

        // A source needs a garrison of at least 60.
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        settlements[0] = settlements[0] with { Garrison = Data.Raids.MinSourceGarrison - 1 };
        Assert.False(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 0, 0, out _, out string? reason));
        Assert.Contains("garrison", reason, StringComparison.Ordinal);

        // Points below the cheapest unit field nobody.
        settlements[0] = settlements[0] with { Garrison = 240 };
        Assert.False(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 10, 0, out _, out reason));
        Assert.Contains("no unit fits", reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheStrongholdFieldsWolvesAndRams()
    {
        (Simulation sim, _) = NewTown(villagers: 3, content: Sim.SimTestData.WarReadyNoFirstRaidFloor); // step 4, wave 4.4: the plan without the readiness's gates
        GameWorld world = sim.World!;
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { Level = 2, Garrison = 900 };
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 1200, 0, out PartyRecord? party, out _));
        Assert.DoesNotContain("wolf_rider", party!.Composition.Select(c => Data.Get(c.Unit).Id)); // wave 4a (Б16): wolves are learned
        Factions.CampGrowthTests.Teach(sim, world.Factions.SettlementsList[0].Id, "wolf_riders");
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { Garrison = 900 };
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 1200, 0, out party, out _));
        string[] units = [.. party!.Composition.Select(c => Data.Get(c.Unit).Id)];
        Assert.Contains("wolf_rider", units);
        Assert.DoesNotContain("orc_ram", units); // iteration 2 (Б6): a ram by the plan only, for a whole gate (the town has none)

        // With a gate the plan buys exactly one ram for it, first.
        Building center = world.Buildings.Get(Construction.FindCenter(sim));
        SiegeTestWorld.Fort(sim, "gate", center.X - 1, center.Y + 5);
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { Garrison = 900 };
        Assert.True(RaidParty.TryLaunch(sim, world, Orc, PartyKind.Raid, 1200, 0, out party, out _));
        Assert.Equal(1, party!.Composition.Where(c => Data.Get(c.Unit).Id == "orc_ram").Sum(c => c.Count));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WithoutEnginesThePlanBuysNoneAndStopsAtTheStepsCap()
    {
        // Step 3b, wave 3б.7 (A2-26): a step of the ladder below the assault fields infantry only, however much the camp knows and has.
        (Simulation sim, _) = NewTown(villagers: 3, content: Sim.SimTestData.WarReadyNoFirstRaidFloor);
        RaceDef orcs = FactionIds.RaceOf(sim.Content, Orc);
        Assert.Contains(RaidParty.Compose(sim, orcs, 2, 900, wholeGate: true), c => Data.Get(c.Unit).Id == "orc_ram");
        List<PartyUnitCount> infantry = RaidParty.Compose(sim, orcs, 2, 900, wholeGate: true, maxFighters: 8, engines: false);
        Assert.DoesNotContain(infantry, c => Data.Get<UnitDef>(c.Unit).Engine is not null);
        Assert.Equal(8, RaidParty.CountOf(infantry));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ARaidArrivesNoEarlierThanADayAfterTheLastRaidEnded()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        List<FactionState> states = sim.World!.Factions.StatesList;
        int index = states.FindIndex(s => s.Faction == Orc);
        states[index] = states[index] with { LastRaidEndTick = sim.Tick };
        PartyRecord party = ForceRaid(sim, 60);
        Assert.Equal(sim.Tick - 1 + Data.Raids.MinArrivalGapTicks, party.ArriveTick);
        Assert.Equal(party.ArriveTick - Data.Raids.WarningTicks, party.WarnTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheSurvivorsGiveTheirPointsBackToTheGarrison()
    {
        (Simulation sim, _) = NewTown(villagers: 3, garrison: 240);
        PartyRecord party = ForceRaid(sim, 120);
        Assert.Equal(120, sim.World!.Factions.Settlements[0].Garrison);
        StepUntil(sim, PartyState.Engaged);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        Assert.False(RaidRules.BeginRetreat(sim, party.Id));
        StepUntil(sim, PartyState.Returning);
        PartyRecord home = Party(sim);
        Assert.Equal(sim.Tick + WarPathRules.MarchTicks(sim, sim.World, home.Source, home.EntryTile), home.ReturnTick);
        int survivors = RaidParty.PointsOf(Data, home.Composition);
        Assert.Equal(120, survivors);
        Factions.FactionTestWorld.StepTo(sim, home.ReturnTick);
        Assert.Empty(sim.World.Factions.Parties);

        // 120 left, 120 back, plus the hourly regrowth in between, never above the level's most.
        Assert.Equal(240, sim.World.Factions.Settlements[0].Garrison);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheConsoleRaidIsRefusedWithoutACampOrForAFactionThatIsNone()
    {
        (Simulation sim, _) = Jobs.JobTestWorld.NewSettlement();
        sim.Enqueue(new DevForceRaidCommand("orc", 0));
        sim.Enqueue(new DevForceRaidCommand("elf", 0));
        sim.Enqueue(new DevForceRaidCommand(string.Empty, 0));
        sim.Step();
        Assert.Empty(sim.World!.Factions.Parties);
        Assert.Equal(3, sim.World.CombatEvents.Count(e => e.Kind == CombatEventKind.CommandRejected && e.Name == DevForceRaidCommand.KindName));

        // Empty: the first faction whose race raids (the orcs).
        AddCamp(sim, Orc);
        sim.Enqueue(new DevForceRaidCommand(string.Empty, 0));
        sim.Step();
        Assert.Equal(Orc, Party(sim).Faction);
    }
}
