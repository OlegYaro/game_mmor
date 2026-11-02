using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Game.World;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.World;

/// <summary>
/// The moments the living world reacts to (ADR 0018) on real simulations: a finished building at its place, a kill, a victory
/// and a new era, each once; the first look and a replaced simulation are quiet.
/// </summary>
public sealed class LifeEventsTests
{
    private static List<LifeEvent> Collect(LifeEvents events, Simulation sim)
    {
        var found = new List<LifeEvent>();
        events.Collect(sim, found);
        return found;
    }

    [Fact]
    public void AFinishedBuildingIsReportedOnceAtItsFootprint()
    {
        Simulation sim = NewGame();
        var events = new LifeEvents();
        Assert.Empty(Collect(events, sim));

        GiveCost(sim, "campfire", 1);
        (int x, int y) = FindSpot(sim, "campfire");
        Order(sim, new PlaceBuildingCommand("campfire", x, y));
        var found = new List<LifeEvent>();
        for (int i = 0; i < 5000 && !found.Any(e => e.Kind == LifeEventKind.BuildingDone); i++)
        {
            sim.Step();
            events.Collect(sim, found);
        }

        LifeEvent done = Assert.Single(found, e => e.Kind == LifeEventKind.BuildingDone);
        Assert.InRange(done.X, x, x + 2);
        Assert.InRange(done.Y, y, y + 2);
        Assert.True(sim.World!.Buildings.Has(done.Subject));
        sim.Step();
        Assert.DoesNotContain(Collect(events, sim), e => e.Kind == LifeEventKind.BuildingDone);
    }

    [Fact]
    public void KillsVictoriesAndANewEraAreReportedOnceEach()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        var events = new LifeEvents();
        Collect(events, sim);

        var victim = new EntityId(7, 1);
        world.AddCombatEvent(sim.Tick, CombatEventKind.ResidentKilled, victim, EntityId.None, "Ann", string.Empty, 3, 4);
        world.AddCombatEvent(sim.Tick, CombatEventKind.LadderPlaced, EntityId.None, EntityId.None, string.Empty, string.Empty, -1, -1);
        world.AddFactionEvent(sim.Tick, FactionEventKind.RaidDefeated, 1, 0, string.Empty, 0, 0, default, sim.Tick);
        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidEnded, 1, 0, "beaten", 0, 0, default, sim.Tick);
        sim.Step();

        List<LifeEvent> found = Collect(events, sim);
        Assert.Equal(new LifeEvent(LifeEventKind.Killed, victim, 3, 4), Assert.Single(found, e => e.Kind == LifeEventKind.Killed));
        Assert.Single(found, e => e.Kind == LifeEventKind.Victory);
        Assert.DoesNotContain(found, e => e.Kind == LifeEventKind.EraReached);

        // The same tick again reports nothing; the next one only what is new.
        Assert.Empty(Collect(events, sim));
        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidEnded, 1, 0, "plundered", 0, 0, default, sim.Tick);
        Core.Content.DefId current = world.ReachedEra;
        Core.Content.EraDef next = sim.Content.Eras.First(e => !sim.Content.TryGetId(e.Id, out Core.Content.DefId d) || d != current);
        Assert.True(sim.Content.TryGetId(next.Id, out Core.Content.DefId nextId));
        world.ReachedEra = nextId;
        sim.Step();
        found = Collect(events, sim);
        Assert.Single(found, e => e.Kind == LifeEventKind.Victory);
        Assert.Single(found, e => e.Kind == LifeEventKind.EraReached);
        Assert.DoesNotContain(found, e => e.Kind == LifeEventKind.Killed);
    }

    [Fact]
    public void AReplacedSimulationStartsQuietEvenWithOldEventsInItsLogs()
    {
        Simulation first = NewGame();
        Simulation second = NewGame();
        second.World!.AddCombatEvent(second.Tick, CombatEventKind.EnemyKilled, new EntityId(3, 1), EntityId.None, "orc_warrior", string.Empty, 1, 1);
        var events = new LifeEvents();
        Collect(events, first);

        Assert.Empty(Collect(events, second));
        second.Step();
        Assert.Empty(Collect(events, second));
    }
}
