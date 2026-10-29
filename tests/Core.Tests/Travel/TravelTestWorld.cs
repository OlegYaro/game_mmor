using Core.Entities;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.War;
using Core.Travel;

namespace Core.Tests.Travel;

/// <summary>
/// Helpers for the travel tests (M5 slice C5): the quiet 64² settlement of the raid tests (campfire, storage, food, an orc camp in
/// the corner farthest from the center) with an idle farmer and an idle guard next to the hero and the whole map explored.
/// </summary>
internal static class TravelTestWorld
{
    /// <summary>The settlement, its farmer and its guard; the map is explored.</summary>
    public static (Simulation Sim, EntityId Farmer, EntityId Guard) NewTown()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 0);
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        EntityId guard = JobTestWorld.SpawnIdle(sim, "guard");
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        return (sim, farmer, guard);
    }

    /// <summary>The hero's tile.</summary>
    public static (int X, int Y) HeroTile(Simulation sim) => CombatTestWorld.TileOf(sim, sim.World!.HeroEntity);

    /// <summary>
    /// A passable tile reachable from the hero about <paramref name="distance"/> tiles away diagonally, on the side away from the
    /// orc camp (so the camp does not come onto the map at the target).
    /// </summary>
    public static (int X, int Y) Target(Simulation sim, int distance = 22)
    {
        GameWorld world = sim.World!;
        (int hx, int hy) = HeroTile(sim);
        (int cx, int cy) = Core.Buildings.Construction.GetTerritory(sim) is { } territory ? (territory.CenterX, territory.CenterY) : (hx, hy);
        int sx = cx < world.Size / 2 ? -1 : 1;
        int sy = cy < world.Size / 2 ? -1 : 1;
        int x = Math.Clamp(hx + (sx * distance), 2, world.Size - 3);
        int y = Math.Clamp(hy + (sy * distance), 2, world.Size - 3);
        for (int r = 0; r < 10; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && world.Pathfinder.Grid.IsPassable(tx, ty)
                        && world.Pathfinder.IsReachable(hx, hy, tx, ty))
                    {
                        return (tx, ty);
                    }
                }
            }
        }

        throw new InvalidOperationException($"no reachable target near {x},{y}");
    }

    /// <summary>The latest travel event.</summary>
    public static TravelEvent LastEvent(Simulation sim) => sim.World!.TravelEvents[^1];

    /// <summary>Queues the travel and runs its tick; asserts it started.</summary>
    public static TravelRecord Start(Simulation sim, (int X, int Y) target, params EntityId[] companions)
    {
        sim.Enqueue(new TravelCommand(target.X, target.Y, new UnitSelection(companions)));
        sim.Step();
        TravelEvent started = LastEvent(sim);
        Assert.True(started.Kind == TravelEventKind.Started, $"travel refused: {started.Reason}");
        return sim.World!.Factions.Travel!;
    }
}
