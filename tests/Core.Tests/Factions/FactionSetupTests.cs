using Core.Determinism;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.WorldGen;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>The factions' table is set up at a new game and after loading an old save (M4 C1, ADR 0014 a, е).</summary>
public sealed class FactionSetupTests
{
    [Fact]
    [Trait("Req", "FR-FAC-01")]
    [Trait("Req", "FR-FAC-09")]
    public void TheThreeNearestSitesOfEachRaceAreNumberedByFactionDistanceRowColumn()
    {
        var start = new StartPoint(100, 100);
        SettlementSite[] sites =
        [
            new(Faction.Orc, 110, 110),  // d² 200
            new(Faction.Orc, 103, 104),  // d² 25, row 104
            new(Faction.Human, 100, 80), // d² 400
            new(Faction.Orc, 105, 100),  // d² 25, row 100, column 105
            new(Faction.Orc, 104, 103),  // d² 25, row 103
            new(Faction.Human, 90, 100), // d² 100
            new(Faction.Orc, 95, 100),   // d² 25, row 100, column 95
        ];

        List<SettlementRecord> placed = FactionRules.PlaceSettlements(Data, sites, start, 0);

        Assert.Equal(
            [(2, Human, 90, 100), (3, Human, 100, 80), (4, Orc, 95, 100), (5, Orc, 105, 100), (6, Orc, 104, 103)],
            placed.Select(s => (s.Id, s.Faction, s.X, s.Y)));
        Assert.All(placed, s => Assert.Equal((0, 0, SettlementState.Strategic, -1L, AssaultMode.None, -1L), (s.Level, s.Treasury, s.State, s.StateUntilTick, s.AssaultMode, s.PlunderEndTick)));
        Assert.Equal([300, 300, 240, 240, 240], placed.Select(s => s.Garrison));

        // The order of the sites in the map does not matter; a later day starts at that day's level with a full garrison.
        Assert.Equal(placed, FactionRules.PlaceSettlements(Data, sites.Reverse().ToArray(), start, 0));
        Assert.All(FactionRules.PlaceSettlements(Data, sites, start, 15), s => Assert.Equal(s.Faction == Orc ? (0, 240) : (1, 600), (s.Level, s.Garrison))); // wave 2: camps grow on day 32
        Assert.Empty(FactionRules.PlaceSettlements(Data, [], start, 0));
    }

    [Fact]
    [Trait("Req", "FR-FAC-01")]
    [Trait("Req", "NFR-04")]
    public void ANewGameSetsTheTableUpFromTheMapWithoutRandomNumbers()
    {
        Simulation sim = NewRealGame();
        FactionTable table = sim.World!.Factions;

        Assert.True(table.IsSetUp);
        Assert.Equal((10, 2, 10), (Data.Factions.GraceDays, Data.Factions.LoadGraceDays, Data.Factions.TreasuryCapDays));
        Assert.Equal(10L * TicksPerDay, table.GraceUntilTick);
        Assert.Equal([FactionState.Fresh(Human), FactionState.Fresh(Orc)], table.States);
        Assert.Equal([new RelationPair(0, Human, []), new RelationPair(0, Orc, [])], table.Relations);
        Assert.Equal(FactionRules.PlaceSettlements(Data, RealMap.SettlementSites, RealMap.Start, 0), table.Settlements);
        Assert.Equal(RealMap.SettlementSites.Count, table.Settlements.Count);
        Assert.Empty(table.Parties);
        Assert.Equal(FactionTable.FirstPartyId, table.NextPartyId);

        var fresh = new RngStreams(RealMap.Seed);
        Assert.All(Enum.GetValues<RngStreamId>(), id => Assert.Equal(fresh[id].GetState(), sim.Rng[id].GetState()));
    }

    [Fact]
    [Trait("Req", "FR-FAC-01")]
    public void AMapWithoutSitesOfARaidingRaceIsLogged()
    {
        var log = new SimLog();
        Simulation sim = NewSmallGame([new SettlementSite(Faction.Human, 10, 10)], log);

        Assert.Single(sim.World!.Factions.Settlements);
        LogEvent warning = Assert.Single(log.GetEvents(), e => e.Level == LogLevel.Warning && e.Category == "factions");
        Assert.Equal("orc", warning.Find("race")!.Value.ValueText);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-FAC-01")]
    public void AnOldSaveGetsItsTableAtLoadWithAShortGracePeriod()
    {
        Simulation late = NewRealGame();
        late.Step((30 * TicksPerDay) + 100);
        Simulation loaded = Simulation.Restore(Data, late.CaptureState() with
        {
            World = late.CaptureState().World! with { Factions = FactionTable.Empty },
        });
        FactionTable table = loaded.World!.Factions;

        Assert.Equal(late.Tick + (2L * TicksPerDay), table.GraceUntilTick);
        Assert.Equal(FactionRules.PlaceSettlements(Data, RealMap.SettlementSites, RealMap.Start, 30), table.Settlements);
        Assert.All(table.Settlements, s => Assert.Equal(s.Faction == Orc ? 0 : 2, s.Level)); // wave 2: the camp grows on day 32
        Assert.Equal([FactionState.Fresh(Human), FactionState.Fresh(Orc)], table.States);

        // Early in the game the grace period of a new game holds.
        Simulation early = NewRealGame();
        early.Step(100);
        Simulation earlyLoaded = Simulation.Restore(Data, early.CaptureState() with
        {
            World = early.CaptureState().World! with { Factions = FactionTable.Empty },
        });
        Assert.Equal(early.World!.Factions.CaptureState(), earlyLoaded.World!.Factions.CaptureState());

        // A set-up table loads as it is.
        Assert.Equal(late.World!.Factions.CaptureState(), Simulation.Restore(Data, late.CaptureState()).World!.Factions.CaptureState());
    }

    [Fact]
    [Trait("Req", "FR-FAC-01")]
    public void ACoreSimulationHasNoFactions()
    {
        var sim = new Simulation(7, Data);
        sim.Step(TicksPerHour * 2);

        Assert.Null(sim.World);
        Assert.Equal(-80, RelationRules.Get(sim, 0, Orc));
        Assert.False(RelationRules.Add(sim, 0, Orc, Id("trade"), 0));
        Assert.True(FactionRules.IsHostile(sim, 0, Orc));
    }
}
