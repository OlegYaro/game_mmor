using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;

namespace Core.Tests.War;

/// <summary>Helpers for the fight tests (slice C2) on the small real game of the job tests (64², a campfire and a storage).</summary>
internal static class CombatTestWorld
{
    /// <summary>The orcs' faction.</summary>
    public static byte Orc => FactionIds.TryOfRace(SimTestData.Real, "orc", out byte orc) ? orc : throw new InvalidOperationException("no orcs");

    public static DefId Id(Simulation sim, string id) => sim.Content.TryGetId(id, out DefId def) ? def : throw new KeyNotFoundException(id);

    /// <summary>The full health of <paramref name="unit"/> in the data (the balance changes it, the tests should not).</summary>
    public static int UnitHp(Simulation sim, string unit) => sim.Content.Get<UnitDef>(Id(sim, unit)).Hp;

    /// <summary>The Attack of <paramref name="unit"/> in the data, without weapon or skill.</summary>
    public static int UnitAttack(Simulation sim, string unit) => sim.Content.Get<UnitDef>(Id(sim, unit)).Attack;

    /// <summary>A quiet settlement (nobody arrives) with a campfire and a storage.</summary>
    public static Simulation NewSettlement() => JobTestWorld.NewSettlement().Sim;

    /// <summary>Puts <paramref name="boards"/> lumber into the settlement's first main storage.</summary>
    public static void StockArrows(Simulation sim, int boards)
    {
        GameWorld world = sim.World!;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (Construction.IsAvailableStorage(world, owners[i], buildings[i]) && !Outposts.IsOutpost(Construction.DefOf(sim.Content, buildings[i])))
            {
                Jobs.JobTestWorld.Fill(sim, owners[i], "lumber", boards);
                return;
            }
        }

        throw new InvalidOperationException("No storage for the arrows.");
    }

    /// <summary>A meeting tile next to the settlement center (passable, reachable from the settlement).</summary>
    public static (int X, int Y) MeetingTile(Simulation sim)
    {
        int tile = Core.Residents.Arrivals.MeetingTiles(sim)[0];
        return (tile % sim.World!.Size, tile / sim.World.Size);
    }

    /// <summary>
    /// Makes the settlement a village (the barracks needs it): idle farmers until there are four residents, then a town
    /// hall in place of the campfire.
    /// </summary>
    public static EntityId Village(Simulation sim)
    {
        while (Core.Buildings.Construction.SettlementPopulation(sim) < 4)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        EntityId hall = Core.Tests.Buildings.BuildingTestWorld.Build(sim, "town_hall", minDistance: 4);
        Assert.Equal("village", Core.Buildings.Construction.CurrentEra(sim).Id);
        return hall;
    }

    /// <summary>
    /// Puts <paramref name="count"/> of the soldiers' weapon (swords, 24.10.2026: a guard is recruited only with one) into
    /// the first finished storage of the player.
    /// </summary>
    public static void Arm(Simulation sim, int count)
    {
        GameWorld world = sim.World!;
        EntityId storage = world.Buildings.Entities.ToArray().First(b =>
            Core.Economy.Storages.IsAvailableStorage(sim, b) && world.Buildings.Get(b).Settlement == Core.Buildings.Building.PlayerSettlement);
        JobTestWorld.Fill(sim, storage, sim.Content.Combat.SoldierRules.WeaponFor("guard")!, count);
    }

    /// <summary>Puts <paramref name="count"/> bows (an archer is recruited with one, 25.10.2026) into the first finished storage of the player.</summary>
    public static void ArmBows(Simulation sim, int count)
    {
        GameWorld world = sim.World!;
        EntityId storage = world.Buildings.Entities.ToArray().First(b =>
            Core.Economy.Storages.IsAvailableStorage(sim, b) && world.Buildings.Get(b).Settlement == Core.Buildings.Building.PlayerSettlement);
        JobTestWorld.Fill(sim, storage, sim.Content.Combat.SoldierRules.WeaponFor("archer")!, count);
    }

    /// <summary>The passable tile nearest to (<paramref name="x"/>, <paramref name="y"/>), ring by ring, row by row.</summary>
    public static (int X, int Y) PassableNear(Simulation sim, int x, int y)
    {
        Core.Pathfinding.PassabilityGrid grid = sim.World!.Pathfinder.Grid;
        for (int r = 0; r < grid.Size; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.IsPassable(tx, ty))
                    {
                        return (tx, ty);
                    }
                }
            }
        }

        throw new InvalidOperationException($"nothing passable near {x},{y}");
    }

    /// <summary>A passable tile at Chebyshev distance <paramref name="distance"/> from (<paramref name="x"/>, <paramref name="y"/>) reachable from it.</summary>
    public static (int X, int Y) PassableAt(Simulation sim, int x, int y, int distance)
    {
        Core.Pathfinding.Pathfinder pathfinder = sim.World!.Pathfinder;
        Core.Pathfinding.PassabilityGrid grid = pathfinder.Grid;
        for (int ty = y - distance; ty <= y + distance; ty++)
        {
            for (int tx = x - distance; tx <= x + distance; tx++)
            {
                if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == distance && grid.IsPassable(tx, ty) && pathfinder.IsReachable(x, y, tx, ty))
                {
                    return (tx, ty);
                }
            }
        }

        throw new InvalidOperationException($"nothing passable {distance} tiles from {x},{y}");
    }

    /// <summary>Spawns a fighter of <paramref name="unit"/> for <paramref name="faction"/> on (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static EntityId Spawn(Simulation sim, string unit, byte faction, int x, int y)
    {
        EntityId entity = CombatRules.Spawn(sim, Id(sim, unit), faction, (y * sim.World!.Size) + x);
        Assert.NotEqual(EntityId.None, entity);
        return entity;
    }

    /// <summary>Puts <paramref name="entity"/> idle on the centre of (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static void Put(Simulation sim, EntityId entity, int x, int y)
    {
        sim.Positions.Get(entity) = Simulation.TileCenter(x, y);
        sim.World!.Movers.Get(entity) = Mover.Idle;
    }

    /// <summary>A resident of <paramref name="profession"/> that does no work (it stays where it is put).</summary>
    public static EntityId Soldier(Simulation sim, string profession, int x, int y)
    {
        EntityId resident = JobTestWorld.SpawnIdle(sim, profession);
        Put(sim, resident, x, y);
        return resident;
    }

    public static Combatant CombatantOf(Simulation sim, EntityId entity) => sim.World!.Combatants.Get(entity);

    public static (int X, int Y) TileOf(Simulation sim, EntityId entity)
    {
        Position p = sim.Positions.Get(entity);
        return (p.TileX, p.TileY);
    }

    /// <summary>Steps until <paramref name="done"/> (at most <paramref name="limit"/> ticks) and returns the ticks taken.</summary>
    public static int StepUntil(Simulation sim, Func<bool> done, int limit = 5000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done())
            {
                return i;
            }

            sim.Step();
        }

        Assert.Fail($"condition not met within {limit} ticks (tick {sim.Tick})");
        return limit;
    }
}
