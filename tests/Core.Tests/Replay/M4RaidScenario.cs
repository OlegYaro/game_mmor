using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Replay;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Replay;

/// <summary>
/// The raid scenario of slice C3 (golden <c>scenario_m4_raid</c>, ADR 0014 ж): on a new 512² game whose map has an orc camp
/// the hero receives materials and places a campfire, a storage and two houses; three farmers and three guards are
/// spawned, food and wood go into the storage, and the console forces an orc raid of <see cref="RaidPoints"/> points. The
/// warning raises the alarm, the villagers and the hero take shelter, the guards take their posts, the orcs arrive from
/// the camp's side and fight; the scenario ends <see cref="TailTicks"/> after the alarm is over. The script decides from
/// the running simulation; the run must fit in <see cref="TickBudget"/>.
/// </summary>
internal static class M4RaidScenario
{
    /// <summary>Raid points of the forced raid (six to seven orcs).</summary>
    public const int RaidPoints = 200;

    /// <summary>The limit for the whole scenario: two game days.</summary>
    public const long TickBudget = 2 * 9000;

    /// <summary>Ticks recorded after the alarm ended.</summary>
    public const long TailTicks = 50;

    /// <summary>
    /// New-game parameters: the first seed from 0xFAC1 whose 512² map has a site of each race
    /// (<see cref="Factions.FactionTestWorld.RealMap"/>).
    /// </summary>
    public static NewGameOptions Options { get; } = new(0xFAC1, 512, Difficulty.Normal);

    /// <summary>Plays the script on a new game and records it.</summary>
    public static ReplayFile Record()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, Options);
        if (!sim.World!.Factions.Settlements.Any(s => FactionIds.RaceOf(sim.Content, s.Faction).Raids))
        {
            throw new InvalidOperationException("The scenario's map has no orc camp.");
        }

        var recorder = new ReplayRecorder(sim);
        void Order(ISimCommand command)
        {
            recorder.Enqueue(command);
            sim.Step();
        }

        Order(new GiveItemCommand("wood", 120));
        Order(new GiveItemCommand("stone", 20));
        Order(new GiveItemCommand("berries", 60));
        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        EntityId campfire = Place(sim, Order, "campfire", (hx, hy));
        Building center = sim.World.Buildings.Get(campfire);
        EntityId storage = Place(sim, Order, "storage", (center.X, center.Y));
        Place(sim, Order, "house", (center.X, center.Y));
        Place(sim, Order, "house", (center.X, center.Y));
        StepUntil(sim, () => sim.World.Buildings.Values.ToArray().All(b => b.State == BuildingState.Active));
        Order(M3aScenario.WalkNextTo(sim, storage));
        StepUntil(sim, () => !sim.World.Movers.Get(sim.World.HeroEntity).IsMoving);
        Order(new DepositHeroItemsCommand(storage));
        foreach (string profession in new[] { "farmer", "farmer", "farmer", "guard", "guard", "guard" })
        {
            Order(new SpawnResidentCommand(profession));
        }

        Order(new DevForceRaidCommand("orc", RaidPoints));
        StepUntil(sim, () => sim.World.Factions.Parties.All(p => p.State == PartyState.Returning) && !sim.World.Combat.Alarm.On);
        sim.Step((int)TailTicks);
        return recorder.ToReplay();
    }

    // Places `id` near `near` (the first free spot, as the bot does) and returns the new building.
    private static EntityId Place(Simulation sim, Action<ISimCommand> order, string id, (int X, int Y) near)
    {
        (int x, int y) = FindSpot(sim, id, minDistance: 2, near: near);
        order(new PlaceBuildingCommand(id, x, y));
        BuildingEvent placed = sim.World!.BuildingEvents[^1];
        if (placed.Result != BuildResult.Ok)
        {
            throw new InvalidOperationException($"{id} at {x},{y}: {placed.Result}");
        }

        return placed.Building;
    }

    private static void StepUntil(Simulation sim, Func<bool> done)
    {
        while (!done())
        {
            sim.Step();
            if (sim.Tick > TickBudget)
            {
                throw new InvalidOperationException($"The M4 raid scenario did not finish within {TickBudget} ticks.");
            }
        }
    }
}
