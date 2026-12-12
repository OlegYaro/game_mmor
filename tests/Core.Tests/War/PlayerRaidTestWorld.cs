using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Helpers for the player's raid tests (slice C6): a town on the shared 512² map with a generated orc camp site (cleared,
/// at least 240 tiles from the start), the hero put next to the camp so it comes onto the map, fighters of the player.
/// </summary>
internal static class PlayerRaidTestWorld
{
    /// <summary>A new game on the shared 512² map with a campfire, a storage with food and the first orc camp of the table.</summary>
    public static (Simulation Sim, EntityId Storage, SettlementRecord Camp) NewGame()
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 100);
        SettlementRecord camp = sim.World!.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        return (sim, storage, camp);
    }

    /// <summary>The record of settlement <paramref name="id"/> now.</summary>
    public static SettlementRecord Record(Simulation sim, int id)
    {
        Assert.True(StrategicSettlements.TryGet(sim.World!, id, out SettlementRecord record));
        return record;
    }

    /// <summary>
    /// A passable tile about <paramref name="distance"/> tiles from the camp center on the straight line towards the player's
    /// center (in front of the gate), reachable from the hero's side.
    /// </summary>
    public static (int X, int Y) InFront(Simulation sim, SettlementRecord camp, int distance)
    {
        Territory territory = Construction.GetTerritory(sim)!.Value;
        long dx = territory.CenterX - camp.X;
        long dy = territory.CenterY - camp.Y;
        long length = Core.Raids.RaidParty.ISqrt((dx * dx) + (dy * dy));
        int x = (int)(camp.X + (dx * distance / length));
        int y = (int)(camp.Y + (dy * distance / length));
        PassabilityGrid grid = sim.World!.PathfinderFor(PathSide.Player).Grid;
        for (int r = 0; r < 16; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty)
                        && sim.World.SiegeHooks.RaiseAt(grid.Index(tx, ty)) == 0)
                    {
                        return (tx, ty);
                    }
                }
            }
        }

        throw new InvalidOperationException($"nothing passable near {x},{y}");
    }

    /// <summary>Puts the hero <paramref name="distance"/> tiles in front of the camp and steps once: the camp is on the map.</summary>
    public static SettlementRecord Materialize(Simulation sim, SettlementRecord camp, int distance = 20)
    {
        (int x, int y) = InFront(sim, camp, distance);
        CombatTestWorld.Put(sim, sim.World!.HeroEntity, x, y);
        sim.Step();
        SettlementRecord now = Record(sim, camp.Id);
        Assert.Equal(SettlementState.Active, now.State);
        return now;
    }

    /// <summary>The hero back at the settlement center (inside the territory, far from the camp).</summary>
    public static void HeroHome(Simulation sim)
    {
        (int x, int y) = CombatTestWorld.MeetingTile(sim);
        CombatTestWorld.Put(sim, sim.World!.HeroEntity, x, y);
    }

    /// <summary>The garrison of the camp on the map now.</summary>
    public static List<EntityId> Garrison(Simulation sim, int camp) => SettlementMaterializer.GarrisonOf(sim, sim.World!, Record(sim, camp));

    /// <summary>Kills the garrison by console commands (one tick).</summary>
    public static void KillGarrison(Simulation sim, int camp)
    {
        foreach (EntityId fighter in Garrison(sim, camp))
        {
            sim.Enqueue(new DevKillCommand(fighter));
        }

        sim.Step();
        Assert.Empty(Garrison(sim, camp));
    }

    /// <summary>
    /// <paramref name="count"/> guards of the player (fighters that are no residents) around the hero, ordered to follow it
    /// (one tick).
    /// </summary>
    public static List<EntityId> Followers(Simulation sim, int count, string unit = "unit_guard")
    {
        GameWorld world = sim.World!;
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Player).Grid;
        var fighters = new List<EntityId>();
        for (int r = 1; r < 8 && fighters.Count < count; r++)
        {
            for (int y = hy - r; y <= hy + r && fighters.Count < count; y++)
            {
                for (int x = hx - r; x <= hx + r && fighters.Count < count; x++)
                {
                    if (Math.Max(Math.Abs(x - hx), Math.Abs(y - hy)) == r && grid.Contains(x, y) && grid.IsPassable(x, y)
                        && world.SiegeHooks.RaiseAt(grid.Index(x, y)) == 0 && world.PathfinderFor(PathSide.Player).IsReachable(hx, hy, x, y))
                    {
                        fighters.Add(CombatTestWorld.Spawn(sim, unit, FactionIds.Player, x, y));
                    }
                }
            }
        }

        Assert.Equal(count, fighters.Count);
        sim.Enqueue(UnitOrderCommand.Follow(new UnitSelection(fighters)));
        sim.Step();
        return fighters;
    }

    /// <summary>
    /// Step 4, wave 4.13 (A3-21): the aim «destroy» of before — <paramref name="camp"/> is made to recover from a plunder (a day ahead, unless it
    /// does already) and the raid aims «Разорить», which burns it (<see cref="Core.Raids.PlunderRules.Burns"/>). One tick.
    /// </summary>
    public static void Burn(Simulation sim, int camp)
    {
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == camp);
        if (!Core.Raids.PlunderRules.Recovering(sim, settlements[index]))
        {
            settlements[index] = settlements[index] with { StateUntilTick = sim.Tick + sim.Calendar.TicksPerDay };
        }

        Aim(sim, camp, "plunder");
    }

    /// <summary>Sets the raid's aim on <paramref name="camp"/> by the command (one tick; step 4 wave 4.13: <c>campaign_set</c> with the hero's raid).</summary>
    public static void Aim(Simulation sim, int camp, string mode)
    {
        sim.Enqueue(CampaignSetCommand.Raid(camp, mode));
        sim.Step();
    }
}
