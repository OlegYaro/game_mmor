using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Siege;
using Core.Sim;

namespace Core.Tests.War;

/// <summary>
/// Helpers for the siege tests (slice C4): finished fortifications put straight into the world (the mechanics tests skip
/// the era and the building time), flat open ground for them, a ring of walls with a gate.
/// </summary>
internal static class SiegeTestWorld
{
    /// <summary>The settlement of the fight tests with the hero sent far away (out of every fighter's sight).</summary>
    public static Simulation NewSiege(ContentCatalog? content = null)
    {
        Simulation sim = Core.Tests.Jobs.JobTestWorld.NewSettlement(content).Sim;
        SendHeroAway(sim);
        return sim;
    }

    /// <summary>Puts the hero on a passable tile at least 30 tiles from where it stands (out of every fighter's sight).</summary>
    public static void SendHeroAway(Simulation sim)
    {
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.Pathfinder.Grid;
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        (int fx, int fy) = BuildingsTestFar(grid, hx, hy);
        CombatTestWorld.Put(sim, world.HeroEntity, fx, fy);
    }

    /// <summary>
    /// The top-left of a <paramref name="width"/>×<paramref name="height"/> area of passable, level, free ground with no
    /// resource and a free margin of one tile, nearest to the settlement's meeting tile.
    /// </summary>
    public static (int X, int Y) FlatArea(Simulation sim, int width, int height, bool level = true)
    {
        GameWorld world = sim.World!;
        (int cx, int cy) = CombatTestWorld.MeetingTile(sim);
        int size = world.Size;
        for (int ring = 0; ring < size; ring++)
        {
            for (int y = cy - ring; y <= cy + ring; y++)
            {
                for (int x = cx - ring; x <= cx + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) == ring && IsFlat(sim, x, y, width, height, level))
                    {
                        return (x, y);
                    }
                }
            }
        }

        throw new InvalidOperationException($"No flat {width}x{height} area.");
    }

    /// <summary>A finished fortification (or any building) of <paramref name="id"/> at level <paramref name="level"/>, put straight into the world.</summary>
    public static EntityId Fort(Simulation sim, string id, int x, int y, int rotation = 0, int level = 1)
    {
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGet(id, out BuildingDef def));
        Assert.True(sim.Content.TryGetId(id, out DefId defId));
        EntityId entity = sim.Entities.Create();
        (int width, int height) = Construction.FootprintOf(def, rotation);
        for (int ty = y; ty < y + height; ty++)
        {
            for (int tx = x; tx < x + width; tx++)
            {
                Assert.True(world.Tiles.TryOccupy(tx, ty, entity), $"tile {tx},{ty} is taken");
            }
        }

        world.Buildings.Add(entity, new Building(defId, level, BuildingState.Active, 0, x, y, rotation, Building.NoTarget, Building.NoTarget,
            Building.NoTarget, Building.PlayerSettlement));
        Fortifications.OnCompleted(sim, world, entity, def.Levels[level - 1]);
        world.Walls.Refresh(sim);
        return entity;
    }

    /// <summary>A horizontal line of wall tiles from (<paramref name="x0"/>, <paramref name="y"/>) to (<paramref name="x1"/>, <paramref name="y"/>).</summary>
    public static void WallLine(Simulation sim, int x0, int x1, int y, int level = 1)
    {
        for (int x = x0; x <= x1; x++)
        {
            Fort(sim, "wall", x, y, level: level);
        }
    }

    /// <summary>
    /// A square ring of walls with the corner (<paramref name="x0"/>, <paramref name="y0"/>) and side <paramref name="side"/>
    /// (odd numbers keep the gate centred): a 2×1 gate in the middle of the south side, stairs inside at the north-west
    /// corner. Returns the gate.
    /// </summary>
    public static EntityId Ring(Simulation sim, int x0, int y0, int side, int wallLevel = 1, int gateLevel = 1)
    {
        int x1 = x0 + side - 1;
        int y1 = y0 + side - 1;
        int gateX = x0 + (side / 2) - 1;
        for (int x = x0; x <= x1; x++)
        {
            Fort(sim, "wall", x, y0, level: wallLevel);
            if (x != gateX && x != gateX + 1)
            {
                Fort(sim, "wall", x, y1, level: wallLevel);
            }
        }

        for (int y = y0 + 1; y < y1; y++)
        {
            Fort(sim, "wall", x0, y, level: wallLevel);
            Fort(sim, "wall", x1, y, level: wallLevel);
        }

        Fort(sim, "wall_stairs", x0 + 1, y0 + 1);
        return Fort(sim, "gate", gateX, y1, level: gateLevel);
    }

    /// <summary>A fighter of the player that stays where it is put (a villager that is no resident, holding its tile).</summary>
    public static EntityId Dummy(Simulation sim, int x, int y)
    {
        EntityId dummy = CombatTestWorld.Spawn(sim, "unit_villager", Core.Factions.FactionIds.Player, x, y);
        Assert.True(Core.Combat.CombatRules.SetOrder(sim, dummy,
            new Core.Combat.CombatOrder(Core.Combat.CombatOrderKind.Hold, Tile(sim, x, y), EntityId.None, Core.Combat.CombatStance.Hold, sim.Tick)));
        return dummy;
    }

    public static int Tile(Simulation sim, int x, int y) => (y * sim.World!.Size) + x;

    /// <summary>A path of <paramref name="side"/> from tile to tile (asserted found).</summary>
    public static List<int> PathOf(Simulation sim, PathSide side, int fromX, int fromY, int toX, int toY)
    {
        var path = new List<int>();
        PathResult result = sim.World!.PathfinderFor(side).FindPath(Tile(sim, fromX, fromY), Tile(sim, toX, toY), path, 100_000);
        Assert.Equal(PathStatus.Found, result.Status);
        return path;
    }

    internal static bool IsFlat(Simulation sim, int x, int y, int width, int height, bool level)
    {
        GameWorld world = sim.World!;
        PassabilityGrid grid = world.Pathfinder.Grid;
        if (x < 1 || y < 1 || x + width + 1 > world.Size || y + height + 1 > world.Size)
        {
            return false;
        }

        int h = world.Map.Terrain.GetHeight(x, y);
        for (int ty = y - 1; ty <= y + height; ty++)
        {
            for (int tx = x - 1; tx <= x + width; tx++)
            {
                if (!grid.IsPassable(tx, ty) || (level && world.Map.Terrain.GetHeight(tx, ty) != h) || world.Map.Terrain.IsRiver(tx, ty)
                    || world.Tiles.IsOccupied(tx, ty))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // A passable tile at least 30 tiles from (x, y), reachable or not (the hero only has to be out of sight).
    private static (int X, int Y) BuildingsTestFar(PassabilityGrid grid, int x, int y)
    {
        for (int ty = 0; ty < grid.Size; ty++)
        {
            for (int tx = 0; tx < grid.Size; tx++)
            {
                if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) >= 30 && grid.IsPassable(tx, ty))
                {
                    return (tx, ty);
                }
            }
        }

        throw new InvalidOperationException("No far tile.");
    }

    /// <summary>The hero's mover is kept idle on its far tile (it has no order).</summary>
    public static Mover HeroMover(Simulation sim) => sim.World!.Movers.Get(sim.World.HeroEntity);
}
