using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.4 (A3-01, CUT-22; ADR 0043): the player's readiness for war — a pure function of the era, the residents, the
/// soldiers, the stone walls and the towers — gates the camps' levels by points, holds the calendar at one level above it, keeps the rams,
/// mantlets and wolves back until the player's town, and tells each step once in a letter that goes through the save.
/// </summary>
public sealed class WarReadinessTests
{
    private static readonly int[] _edges = [0, 349, 350, 649, 650];

    private static WarReadinessDef Def(Simulation sim) => sim.Content.Raids.WarReadiness!;

    private static void Reach(Simulation sim, string era) =>
        sim.World!.ReachedEra = sim.Content.TryGetId(era, out DefId id) ? id : throw new KeyNotFoundException(era);

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-09")]
    public void TheDataWeighsTheEraTheTownAndItsWallsAndGatesTheCampsLevelsAndEngines()
    {
        WarReadinessDef def = Data.Raids.WarReadiness!;
        Assert.Equal([("camp", 0), ("village", 100), ("town", 250), ("fortress", 450)], def.Eras.Select(e => (e.Era, e.Points)));
        Assert.Equal((5, 40, 10, 15, 100, 25, 4), (def.PerResident, def.MaxResidents, def.PerSoldier, def.MaxSoldiers, def.StoneWalls, def.PerTower, def.MaxTowers));
        Assert.Equal([("warcamp", 350), ("ram", 400), ("envoy", 650)], def.Steps.Select(s => (s.Id, s.Readiness)));

        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.Equal([0, 350, 650], orc.SettlementLevels.Select(l => l.MinReadiness));
        Assert.Equal([32, 55], orc.SettlementLevels.Skip(1).Select(l => l.FromDay)); // the calendar stays the insurance
        TechOrderDef Tech(string id) => orc.TechOrderList.Single(t => t.Id == id);
        Assert.Equal(("town", 400), (Tech("siege_ram").MinPlayerEra, Tech("siege_ram").MinReadiness));
        Assert.Equal(("town", 0), (Tech("siege_mantlet").MinPlayerEra, Tech("siege_mantlet").MinReadiness));
        Assert.Equal(("town", 0), (Tech("wolf_riders").MinPlayerEra, Tech("wolf_riders").MinReadiness));
        Assert.Equal(("fortress", 650), (Tech("siege_catapult").MinPlayerEra, Tech("siege_catapult").MinReadiness));

        // Levels by readiness, and the calendar one above them.
        Assert.Equal([0, 0, 1, 1, 2], _edges.Select(r => WarReadiness.LevelOf(orc, r)));
        Assert.Equal([1, 1, 2, 2, 2], _edges.Select(r => WarReadiness.CalendarCap(orc, r)));
        Assert.Equal(WarReadiness.Max, new ReadinessParts(450, 200, 150, 100, 100).Total);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheReadinessIsTheSumOfItsPartsAndFollowsTheEraAndTheResidents()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        WarReadinessDef def = Def(sim);
        ReadinessParts parts = WarReadiness.PartsOf(sim);
        string era = Construction.CurrentEra(sim).Id;
        Assert.Equal(def.Eras.Single(e => e.Era == era).Points, parts.Era);
        Assert.Equal(Math.Min(def.MaxResidents, Construction.SettlementPopulation(sim)) * def.PerResident, parts.Residents);
        Assert.Equal(Math.Min(def.MaxSoldiers, Core.Economy.FoodSupply.Soldiers(sim)) * def.PerSoldier, parts.Soldiers);
        Assert.Equal((0, 0), (parts.Walls, parts.Towers)); // no wall yet
        Assert.Equal(parts.Era + parts.Residents + parts.Soldiers, WarReadiness.Of(sim));
        Assert.True(WarReadiness.Of(sim) < def.Steps[0].Readiness, $"{WarReadiness.Of(sim)}"); // a small first settlement is no war camp's reason

        Reach(sim, "town");
        Assert.Equal(250 + parts.Residents + parts.Soldiers, WarReadiness.Of(sim));
        Reach(sim, "fortress");
        Assert.Equal(450 + parts.Residents + parts.Soldiers, WarReadiness.Of(sim));
        Assert.Equal("envoy", WarReadiness.NextStep(sim, WarReadiness.Of(sim))?.Id);
        Assert.Null(WarReadiness.NextStep(sim, WarReadiness.Max));

        // Without the data block the player is always ready (the gates are off).
        Simulation free = NewSmallGame(content: Sim.SimTestData.WarReady);
        Assert.Equal((WarReadiness.Max, default(ReadinessParts)), (WarReadiness.Of(free), WarReadiness.PartsOf(free)));
        Assert.Null(WarReadiness.NextStep(free, 0));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheEnginesAndWolvesWaitForThePlayersTownAndTheRamForItsReadiness()
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.False(WarReadiness.Allows(Data, orc, "siege_ram", 2, WarReadiness.Max)); // a village, however ready
        Assert.False(WarReadiness.Allows(Data, orc, "siege_ram", 3, 399));
        Assert.True(WarReadiness.Allows(Data, orc, "siege_ram", 3, 400));
        Assert.False(WarReadiness.Allows(Data, orc, "wolf_riders", 2, 0));
        Assert.True(WarReadiness.Allows(Data, orc, "wolf_riders", 3, 0));
        Assert.False(WarReadiness.Allows(Data, orc, "siege_catapult", 3, WarReadiness.Max)); // the enemy's catapult waits for the fortress
        Assert.False(WarReadiness.Allows(Data, orc, "siege_catapult", 4, 649));
        Assert.True(WarReadiness.Allows(Data, orc, "siege_catapult", 4, 650));
        Assert.True(WarReadiness.Allows(Data, orc, "flying_carpet", 1, 0)); // a tag outside the order is no technology to gate

        // The raid's plan: a stronghold that knows the ram brings none for a whole gate before the town and its readiness.
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        int stronghold = orc.SettlementLevels.Count - 1;
        Assert.True(sim.Content.TryGetId("orc_ram", out DefId ram));
        Assert.True(sim.Content.TryGetId("wolf_rider", out DefId wolf));
        Reach(sim, "village");
        Assert.DoesNotContain(RaidParty.Compose(sim, orc, stronghold, 900, wholeGate: true), c => c.Unit == ram);
        Assert.DoesNotContain(RaidParty.Compose(sim, orc, stronghold, 900, wholeGate: true), c => c.Unit == wolf);
        Reach(sim, "town");
        Assert.True(WarReadiness.Of(sim) < 400, $"{WarReadiness.Of(sim)}");
        Assert.DoesNotContain(RaidParty.Compose(sim, orc, stronghold, 900, wholeGate: true), c => c.Unit == ram);
        Reach(sim, "fortress");
        Assert.Equal(1, RaidParty.Compose(sim, orc, stronghold, 900, wholeGate: true).Where(c => c.Unit == ram).Sum(c => c.Count));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-09")]
    public void TheCampDoesNotGrowNorLearnTheRamAheadOfTheReadiness()
    {
        // A village (100): 21 days of points (210) bring no war camp and no ram.
        Simulation village = NewSmallGame();
        Reach(village, "village");
        StepTo(village, 21L * TicksPerDay);
        RaceDef orc = FactionIds.RaceOf(village.Content, Orc);
        Assert.All(village.World!.Factions.Settlements.Where(s => s.Faction == Orc), s =>
        {
            Assert.Equal(0, s.Level);
            Assert.False(CampGrowth.Knows(village, s.Id, orc, 1, "siege_ram"));
        });

        // A fortress (450 and more): the war camp on its points (day 20) and the ram with it, no stronghold before 650.
        Simulation fortress = NewSmallGame();
        Reach(fortress, "fortress");
        int readiness = WarReadiness.Of(fortress);
        Assert.InRange(readiness, 400, 649);
        StepTo(fortress, 21L * TicksPerDay);
        Assert.All(fortress.World!.Factions.Settlements.Where(s => s.Faction == Orc), s =>
        {
            Assert.Equal(1, s.Level);
            Assert.True(CampGrowth.Knows(fortress, s.Id, orc, s.Level, "siege_ram"));
        });
        StepTo(fortress, 45L * TicksPerDay); // 600 points by day 40, the calendar's 55 not yet: still the war camp
        Assert.All(fortress.World.Factions.Settlements.Where(s => s.Faction == Orc), s => Assert.Equal(1, s.Level));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-SAVE-04")]
    public void EachStepIsToldOnceAndTheToldStepGoesThroughTheSave()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        GameWorld world = sim.World!;
        Assert.True(world.Factions.Readiness.IsDefault);
        Assert.Null(world.Factions.Readiness.Write(sim));
        sim.Step(TicksPerHour + 1);
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.WarReadinessStep);

        // The fortress jumps two steps at once: one letter, of the highest step reached.
        Reach(sim, "fortress");
        sim.Step(TicksPerHour);
        FactionEvent told = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.WarReadinessStep);
        Assert.Equal(("ram", 2, WarReadiness.Of(sim), Orc), (told.Reason, told.Shift, told.Total, (int)told.Faction));
        Assert.Equal(2, world.Factions.Readiness.Told);
        sim.Step(3 * TicksPerHour);
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.WarReadinessStep);

        // Through the save: the told step, the same bytes and hash.
        Assert.Equal(new WarReadinessDto("ram"), world.Factions.Readiness.Write(sim));
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(2, copy.World!.Factions.Readiness.Told);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        copy.Step(2 * TicksPerHour);
        sim.Step(2 * TicksPerHour);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.DoesNotContain(copy.World.FactionEvents, e => e.Kind == FactionEventKind.WarReadinessStep && e.Tick > told.Tick); // not told again

        // The told step changes the hash; a wrong step does not load and leaves it untold.
        ulong hash = sim.ComputeHashes().Combined;
        Assert.Null(WarReadinessState.Read(sim, null));
        Assert.NotEqual(hash, sim.ComputeHashes().Combined);
        Assert.Contains("unknown", WarReadinessState.Read(sim, new WarReadinessDto("parade")), StringComparison.Ordinal);
        Assert.True(world.Factions.Readiness.IsDefault);
        Assert.Null(WarReadinessState.Read(sim, new WarReadinessDto("ram")));
        Assert.Equal(hash, sim.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AReadinessThatFallsBackTellsNothingAndTheNextStepIsToldOnItsOwn()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        GameWorld world = sim.World!;
        Assert.True(world.Factions.Readiness is { } state && state.IsDefault);
        world.Factions.Readiness.Tell(1); // the war camp's step told earlier
        Reach(sim, "fortress");
        sim.Step(TicksPerHour + 1);
        Assert.Equal(["ram"], world.FactionEvents.Where(e => e.Kind == FactionEventKind.WarReadinessStep).Select(e => e.Reason));
        Reach(sim, "camp"); // the era reached never falls in the game; the told step would stay anyway
        sim.Step(2 * TicksPerHour);
        Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.WarReadinessStep);
        Assert.Equal(2, world.Factions.Readiness.Told);
    }
}
