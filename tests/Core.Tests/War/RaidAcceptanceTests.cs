using Core.Buildings;
using Core.Combat;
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
/// Acceptance of slice C3 (ADR 0014 ж): on a real 512² map with a generated orc camp the orcs come after the warning from
/// the camp's side; a town without walls beats a small raid with its guards and loses stacks to a strong one.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class RaidAcceptanceTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    [Trait("Req", "FR-NPC-10")]
    public void OrcsComeAfterTheWarningFromTheCampsSideAndGuardsBeatThem()
    {
        (Simulation sim, EntityId storage) = NewTown(guards: 4);
        GameWorld world = sim.World!;
        SettlementRecord camp = world.Factions.Settlements.First(s => s.Faction == RaidTestWorld.Orc);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        JobTestWorld.Fill(sim, storage, "wood", 100);

        sim.Enqueue(new DevForceRaidCommand("orc", 90));
        sim.Step();
        PartyRecord party = RaidTestWorld.Party(sim);
        Assert.Equal(camp.Id, party.Source);
        CompassDirection campSide = RaidParty.DirectionOf(camp.X - territory.CenterX, camp.Y - territory.CenterY);
        RaidTestWorld.StepUntil(sim, PartyState.Engaged, 10_000);
        FactionEvent warning = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning);
        FactionEvent arrival = Assert.Single(world.FactionEvents, e => e.Kind == FactionEventKind.RaidArrived);
        output.WriteLine($"camp {camp.X},{camp.Y} ({campSide}), center {territory.CenterX},{territory.CenterY}, entry {party.EntryTile % 512},{party.EntryTile / 512}, "
            + $"warned {warning.Tick} from the {warning.Direction}, arrived {arrival.Tick}");
        Assert.Equal(campSide, warning.Direction);
        Assert.Equal(sim.Content.Raids.WarningTicks, arrival.Tick - warning.Tick);

        // The fighters appear on the camp's side, beyond the territory.
        foreach (EntityId member in RaidTestWorld.Members(sim, RaidTestWorld.Party(sim)))
        {
            Position p = sim.Positions.Get(member);
            Assert.False(territory.Contains(p.TileX, p.TileY));
            Assert.Equal(campSide, RaidParty.DirectionOf(p.TileX - territory.CenterX, p.TileY - territory.CenterY));
        }

        // Three orcs against four guards at their posts: the raid is beaten or turns back, and the villagers stayed sheltered.
        RaidTestWorld.StepUntil(sim, null, 10_000);
        Assert.Contains(world.FactionEvents, e => e.Kind is FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.EnemyKilled);
        Assert.Equal(4, world.Residents.Values.ToArray().Count(r => sim.Content.Get(r.Profession).Id == "farmer"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ATownWithoutWallsAndOneGuardLosesStacksToAStrongRaid()
    {
        (Simulation sim, EntityId storage) = NewTown(guards: 1);
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "wood", 300);
        JobTestWorld.Fill(sim, storage, "stone", 200);
        sim.Enqueue(new DevForceRaidCommand("orc", 300));
        sim.Step();
        RaidTestWorld.StepUntil(sim, null, 15_000);

        FactionEvent end = Assert.Single(world.FactionEvents, e => e.Kind is FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated);
        int stacks = world.CombatEvents.Count(e => e.Kind == CombatEventKind.LootTaken);
        output.WriteLine($"{end.Kind}: {stacks} stacks carried off, {world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled)} orcs killed");
        Assert.Equal(FactionEventKind.RaidRetreated, end.Kind);
        Assert.True(stacks > 0);
        Assert.Equal(stacks, end.Total);
    }

    // A town on the shared 512² map with a camp of each race: a campfire, a storage, two houses, four farmers and
    // `guards` guards, set up by commands (the hero builds next to itself).
    private static (Simulation Sim, EntityId Storage) NewTown(int guards)
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Build(sim, "house");
        Build(sim, "house");
        JobTestWorld.Fill(sim, storage, "berries", 200);
        for (int i = 0; i < 4; i++)
        {
            JobTestWorld.Spawn(sim, "farmer");
        }

        for (int i = 0; i < guards; i++)
        {
            JobTestWorld.Spawn(sim, "guard");
        }

        Assert.Contains(sim.World!.Factions.Settlements, s => s.Faction == RaidTestWorld.Orc);
        return (sim, storage);
    }
}
