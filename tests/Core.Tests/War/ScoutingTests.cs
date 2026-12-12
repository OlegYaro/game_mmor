using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The scout lodge (wave 4b, Г3, 06_plan Г3, owner's question 10 = (а)): the order «Разведать» sends a resident, no hero and no soldier, to a
/// known camp; it comes back with a fresh intel record or does not come back. The block is the lodge's own (<see cref="ScoutingState"/>),
/// its tick runs in the simulation's travel system, right after the travel.
/// </summary>
public sealed class ScoutingTests
{
    private static ScoutingDef Rules => Sim.SimTestData.Real.Campaign.Scouting!;

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheLodgeSendsALaborerToAKnownCampAndItBringsBackAFreshReport()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sim.SimTestData.WithFile("balance/campaign.json", NoLoss));
        GameWorld world = sim.World!;
        (int mx, int my) = CombatTestWorld.MeetingTile(sim);
        EntityId soldier = CombatTestWorld.Soldier(sim, "guard", mx, my);
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        EntityId laborer = JobTestWorld.SpawnIdle(sim, sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id);
        Assert.Equal(Scouting.UnknownCamp, Scouting.WhyNot(sim, lodge, camp.Id)); // nobody has seen its site
        Assert.Equal(Scouting.NotALodge, Scouting.WhyNot(sim, world.HeroEntity, camp.Id));

        Reveal(sim);
        Assert.Null(Scouting.WhyNot(sim, lodge, camp.Id));
        Assert.Equal(laborer, Scouting.PickScout(sim, lodge)); // a laborer before the farmer, never the soldier
        Assert.False(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _));

        sim.Enqueue(new ScoutCommand(lodge, camp.Id));
        Run(sim, 1);
        ScoutTrip trip = Assert.Single(world.Scouting.Trips);
        Assert.Equal((laborer, lodge, camp.Id, (IntelRecord?)null), (trip.Scout, trip.Lodge, trip.Settlement, trip.Report));
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(laborer).State);
        Core.Buildings.Building b = world.Buildings.Get(lodge);
        long way = (long)AgentMovement.Distance(b.X + 1, b.Y + 1, camp.X, camp.Y) * Rules.TicksPerTile;
        Assert.Equal((sim.Tick + way + Rules.LookTicks, sim.Tick + way + Rules.LookTicks + way), (trip.WatchEndTick, trip.HomeTick));
        Assert.Equal(1, Scouting.OutOf(world, lodge));
        Assert.Equal(Scouting.AlreadyOut, Scouting.WhyNot(sim, lodge, camp.Id));

        Run(sim, (int)(trip.WatchEndTick - sim.Tick));
        IntelRecord report = Assert.IsType<IntelRecord>(Assert.Single(world.Scouting.Trips).Report);
        Assert.Equal((trip.WatchEndTick, true), (report.SeenTick, report.GarrisonKnown));
        Assert.False(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out _)); // told only once the scout is home

        Run(sim, (int)(trip.HomeTick - sim.Tick));
        Assert.True(world.Scouting.IsDefault);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(laborer).State);
        Assert.True(world.Factions.Intel.TryGet(FactionIds.Player, camp.Id, out IntelRecord known));
        Assert.Equal(report with { Looks = 1 }, known); // step 4, wave 4.15 (A3-04): the report is the first look at the camp
        Position at = sim.Positions.Get(laborer);
        Assert.True(AgentMovement.Distance(at.TileX, at.TileY, b.X, b.Y) <= sim.Content.Travel.PlaceRadiusTiles + 2, "the scout is back by its lodge");
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(soldier).State);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(farmer).State);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AScoutMayNotComeBackAndALodgeSendsNoMoreThanItsScouts()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sim.SimTestData.WithFile("balance/campaign.json", AllLost));
        GameWorld world = sim.World!;
        Reveal(sim);
        EntityId[] residents = [.. Enumerable.Range(0, Rules.ScoutsPerLodge + 1).Select(_ => JobTestWorld.SpawnIdle(sim, "farmer"))];
        SettlementRecord[] camps = [.. world.Factions.Settlements.Where(s => Scouting.IsKnownCamp(sim, s.Id)).Take(Rules.ScoutsPerLodge)];
        Assert.True(camps.Length == Rules.ScoutsPerLodge, "the map has enough camps");
        for (int i = 0; i < Rules.ScoutsPerLodge; i++)
        {
            sim.Enqueue(new ScoutCommand(lodge, camps[i].Id));
        }

        Run(sim, 1);
        Assert.Equal(Rules.ScoutsPerLodge, world.Scouting.Trips.Count);
        Assert.Equal(Scouting.LodgeBusy, Scouting.WhyNot(sim, lodge, camp.Id));
        sim.Enqueue(new ScoutCommand(lodge, camp.Id));
        Run(sim, 1);
        Assert.Equal(Rules.ScoutsPerLodge, world.Scouting.Trips.Count);
        Assert.Contains(world.CombatEvents, e => e.Kind == Core.Combat.CombatEventKind.CommandRejected && e.Reason == Scouting.LodgeBusy);

        ScoutTrip first = world.Scouting.Trips.MinBy(t => t.WatchEndTick)!;
        int population = Core.Buildings.Construction.SettlementPopulation(sim);
        Run(sim, (int)(first.WatchEndTick - sim.Tick) + 1);
        Assert.False(sim.Entities.IsAlive(first.Scout), "the scout did not come back");
        Assert.False(world.Scouting.TryGet(first.Scout, out _));
        Assert.Equal(population - 1, Core.Buildings.Construction.SettlementPopulation(sim));
        Assert.False(world.Factions.Intel.TryGet(FactionIds.Player, first.Settlement, out _));
        Assert.Contains(residents, r => sim.Entities.IsAlive(r));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheLossIsAFixedShareOfTheScoutsAndTheLookAtAStrategicCampCountsItsPoints()
    {
        (Simulation sim, _, SettlementRecord camp) = NewGame(Sim.SimTestData.Real);
        Assert.NotEqual(SettlementState.Active, camp.State);
        IntelRecord look = Assert.IsType<IntelRecord>(Scouting.Look(sim, camp));
        RaceDef race = FactionIds.RaceOf(sim.Content, camp.Faction);
        int fighters = SettlementMaterializer.ComposeGarrison(sim.Content, race, camp.Level, camp.Garrison).Units.Count;
        Assert.Equal((FactionIds.Player, camp.Id, fighters, fighters, sim.Tick), (look.Observer, look.Settlement, look.GarrisonLow, look.GarrisonHigh, look.SeenTick));

        // The real data's loss: about LossPermille of a thousand trips (a hash of the seed, the scout and the start).
        int lost = 0;
        for (int i = 0; i < 1000; i++)
        {
            lost += Scouting.Roll(sim, new ScoutTrip(new EntityId(i % 97, 1), EntityId.None, camp.Id, 0, i, i + 1, i + 2, null)) < Rules.LossPermille ? 1 : 0;
        }

        Assert.InRange(lost, Rules.LossPermille - 40, Rules.LossPermille + 40);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void NoScoutGoesInAnAlarmOrWithoutAResidentToSend()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sim.SimTestData.Real);
        GameWorld world = sim.World!;
        Reveal(sim);
        foreach (EntityId resident in world.Residents.Entities.ToArray())
        {
            sim.Enqueue(new DevKillCommand(resident));
        }

        Run(sim, 2);
        CombatTestWorld.Soldier(sim, "guard", CombatTestWorld.MeetingTile(sim).X, CombatTestWorld.MeetingTile(sim).Y);
        Assert.Equal(Scouting.NoScout, Scouting.WhyNot(sim, lodge, camp.Id)); // a soldier never scouts

        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Null(Scouting.WhyNot(sim, lodge, camp.Id));
        sim.Enqueue(new SetAlarmCommand(true));
        Run(sim, 1);
        Assert.Equal(Scouting.InAlarm, Scouting.WhyNot(sim, lodge, camp.Id));
    }

    // The v25 tail block (ADR 0007, 06_plan §1.7): written only while a scout is out, loaded alike, and the game goes on tick for tick.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheScoutingBlockIsSavedOnlyWhileAScoutIsOutAndTheGameGoesOnTickForTick()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sim.SimTestData.WithFile("balance/campaign.json", NoLoss));
        GameWorld world = sim.World!;
        Reveal(sim);
        Assert.Null(world.Scouting.Write(sim.Content));
        JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.SpawnIdle(sim, "farmer");
        SettlementRecord[] camps = [.. world.Factions.Settlements.Where(s => Scouting.IsKnownCamp(sim, s.Id)).OrderBy(s => s.Id).Take(2)];
        sim.Enqueue(new ScoutCommand(lodge, camps[0].Id));
        Run(sim, 1);
        ScoutTrip trip = world.Scouting.Trips[0];
        Run(sim, (int)(trip.WatchEndTick - sim.Tick) + 5); // its look is over: the report rides along
        sim.Enqueue(new ScoutCommand(lodge, camps[1].Id));
        Run(sim, 1);
        Assert.Equal(2, world.Scouting.Trips.Count);
        Assert.Contains(world.Scouting.Trips, t => t.Report is not null);

        Assert.NotNull(world.Scouting.Write(sim.Content));
        Simulation copy = SiegeWorksTests.RoundTrip(sim); // the save carries the block (SaveBodyDto.Scouting), byte for byte
        Assert.Equal(2, copy.World!.Scouting.Trips.Count);
        Assert.Equal(Hash(sim), Hash(copy));
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        long end = world.Scouting.Trips.Max(t => t.HomeTick) + 5;
        while (sim.Tick < end)
        {
            Run(sim, 1);
            Run(copy, 1);
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the load.");
            Assert.Equal(Hash(sim), Hash(copy));
        }

        Assert.True(copy.World!.Scouting.IsDefault);
        Assert.True(copy.World.Factions.Intel.TryGet(FactionIds.Player, camps[0].Id, out _));
        Assert.Null(ScoutingState.Read(copy, null));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenScoutingBlockIsRefusedAndLeavesNothing()
    {
        (Simulation sim, EntityId lodge, SettlementRecord camp) = NewGame(Sim.SimTestData.WithFile("balance/campaign.json", NoLoss));
        GameWorld world = sim.World!;
        Reveal(sim);
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        sim.Enqueue(new ScoutCommand(lodge, camp.Id));
        Run(sim, 3);
        ScoutTripDto good = Assert.Single(world.Scouting.Write(sim.Content)!);
        IntelRecordDto report = new(FactionIds.Player, camp.Id, sim.Tick, 3, 3, 0, 0, 0, 0, false, ["siege_catapult"], 0, sim.Tick);
        ScoutTripDto[][] broken =
        [
            [good with { ScoutIndex = lodge.Index, ScoutGeneration = lodge.Generation }], // no resident
            [good with { Settlement = 9999 }],
            [good with { FromTile = -1 }],
            [good with { HomeTick = sim.Tick }],
            [good with { WatchEndTick = good.StartTick }],
            [good with { Report = report }], // a report before its look ended
            [good with { WatchEndTick = sim.Tick, Report = report with { EnginesSeen = ["orc_warrior"] } }],
            [good with { WatchEndTick = sim.Tick, Report = report with { Settlement = camp.Id + 1 } }],
            [good, good],
        ];

        foreach (ScoutTripDto[] block in broken)
        {
            Assert.NotNull(ScoutingState.Read(sim, block));
            Assert.True(world.Scouting.IsDefault);
        }

        Assert.Null(ScoutingState.Read(sim, [good with { WatchEndTick = sim.Tick, Report = report }]));
        Assert.Equal(farmer, Assert.Single(world.Scouting.Trips).Scout);
    }

    private static string NoLoss(string json) => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)
        .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 0", StringComparison.Ordinal);

    private static string AllLost(string json) => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 1000", StringComparison.Ordinal)
        .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 1000", StringComparison.Ordinal);

    // A game on the shared 512² map with a campfire, a storage, a finished scout lodge and the first orc camp of the table.
    private static (Simulation Sim, EntityId Lodge, SettlementRecord Camp) NewGame(ContentCatalog content)
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(content),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 100);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 4, 4);
        EntityId lodge = SiegeTestWorld.Fort(sim, Rules.Building, x + 1, y + 1);
        SettlementRecord camp = sim.World!.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        return (sim, lodge, camp);
    }

    // The whole map seen once (the camps' marks known).
    private static void Reveal(Simulation sim)
    {
        sim.Enqueue(new RevealAllCommand());
        Run(sim, 1);
    }

    // Steps the simulation (the scouting's part runs in its travel system).
    private static void Run(Simulation sim, int ticks) => sim.Step(ticks);

    private static string Hash(Simulation sim)
    {
        var writer = new StateWriter();
        sim.World!.Scouting.WriteState(writer);
        return Convert.ToHexString(writer.ToArray());
    }
}
