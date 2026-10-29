using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Pathfinding;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.War;
using Core.Trade;

namespace Core.Tests.Trade;

/// <summary>
/// Helpers for the human town tests (M5 slice C3): a town on the shared 512² map (campfire, storage with food) and the first
/// human settlement of the table whose center lies outside the player's territory, brought onto the map by the hero's rule
/// (the hero put 20 tiles in front of it).
/// </summary>
internal static class TownTestWorld
{
    /// <summary>The humans' faction.</summary>
    public static byte Human => RaidTestWorld.Human;

    /// <summary>
    /// A town with <paramref name="gold"/> gold in its storage and the human settlement abroad at level <paramref name="level"/>
    /// (0-based, full garrison) on the map; returns the game, the storage and the settlement's record.
    /// </summary>
    public static (Simulation Sim, EntityId Storage, SettlementRecord Town) NewTown(int gold = 500, int level = 0)
    {
        (Simulation sim, EntityId storage, _) = PlayerRaidTestWorld.NewGame();
        if (gold > 0)
        {
            JobTestWorld.Fill(sim, storage, "gold", gold);
        }

        SettlementRecord town = HumanAbroad(sim);
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int index = settlements.FindIndex(s => s.Id == town.Id);
        settlements[index] = town with { Level = level, Garrison = FactionIds.RaceOf(sim.Content, Human).SettlementLevels[level].Garrison };
        return (sim, storage, PlayerRaidTestWorld.Materialize(sim, settlements[index]));
    }

    /// <summary>The first human settlement of the table whose center lies outside the player's territory.</summary>
    public static SettlementRecord HumanAbroad(Simulation sim)
    {
        Territory territory = Construction.GetTerritory(sim)!.Value;
        return sim.World!.Factions.Settlements.First(s => s.Faction == Human && !territory.Contains(s.X, s.Y));
    }

    /// <summary>The record of settlement <paramref name="id"/> now.</summary>
    public static SettlementRecord Record(Simulation sim, int id)
    {
        Assert.True(StrategicSettlements.TryGet(sim.World!, id, out SettlementRecord record));
        return record;
    }

    /// <summary>The market building of the town on the map.</summary>
    public static EntityId Market(Simulation sim, SettlementRecord town) =>
        SettlementMaterializer.BuildingsOf(sim.World!, town.Id).Single(e => Construction.DefOf(sim.Content, sim.World!.Buildings.Get(e)).Id == "market");

    /// <summary>Puts the hero on a passable tile next to the town's market (the trade partner is the town then).</summary>
    public static void HeroAtMarket(Simulation sim, SettlementRecord town) => PutHero(sim, Market(sim, town), 1, 1);

    /// <summary>Puts the hero on a passable tile well away from the town's market (no town to trade with).</summary>
    public static void HeroAway(Simulation sim, SettlementRecord town) => PutHero(sim, Market(sim, town), sim.Content.Trade.MarketRadiusTiles + 3, 40);

    /// <summary>The peaceful figures of the town on the map.</summary>
    public static List<EntityId> Civilians(Simulation sim, SettlementRecord town) => SettlementMaterializer.CiviliansOf(sim, sim.World!, Record(sim, town.Id));

    /// <summary>The garrison of the town on the map.</summary>
    public static List<EntityId> Garrison(Simulation sim, SettlementRecord town) => SettlementMaterializer.GarrisonOf(sim, sim.World!, Record(sim, town.Id));

    // The hero on the first passable tile (nearest ring first, row by row) whose Chebyshev distance to the building's
    // footprint is from `min` to `max`.
    private static void PutHero(Simulation sim, EntityId building, int min, int max)
    {
        GameWorld world = sim.World!;
        Building b = world.Buildings.Get(building);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Player).Grid;
        for (int r = min; r <= max; r++)
        {
            for (int y = b.Y - r; y < b.Y + height + r; y++)
            {
                for (int x = b.X - r; x < b.X + width + r; x++)
                {
                    int dx = Math.Max(Math.Max(b.X - x, 0), x - (b.X + width - 1));
                    int dy = Math.Max(Math.Max(b.Y - y, 0), y - (b.Y + height - 1));
                    if (Math.Max(dx, dy) == r && grid.Contains(x, y) && grid.IsPassable(x, y) && world.SiegeHooks.RaiseAt(grid.Index(x, y)) == 0)
                    {
                        CombatTestWorld.Put(sim, world.HeroEntity, x, y);
                        return;
                    }
                }
            }
        }

        throw new InvalidOperationException("no tile for the hero");
    }
}
