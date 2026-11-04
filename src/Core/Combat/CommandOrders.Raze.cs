using Core.Entities;
using Core.Logging;
using Core.Raids;
using Core.Sim;

namespace Core.Combat;

/// <summary>The player's order of wave 5b-2: <c>command_raze</c> (07_critic_siege С13, С26: raze a hut of a hostile camp, no fire).</summary>
public static partial class CommandOrders
{
    /// <summary>Rejection of <c>command_raze</c>: the building is no hut of a hostile camp (<see cref="Content.CampaignBalanceDef.RazeBuildings"/>).</summary>
    public const string NotAHut = "not_a_hut";

    /// <summary>Rejection of <c>command_raze</c>: nobody of the selection can raze (the hero and the engines do not).</summary>
    public const string NoRazer = "no_razer";

    /// <summary>Rejection of <c>command_raze</c>: no free tile next to the hut.</summary>
    public const string NoWayToHut = "no_way_to_hut";

    /// <summary>
    /// Why <c>command_raze</c> on <paramref name="building"/> with <paramref name="units"/> would be turned down now, or null (read only:
    /// the game asks it for the cursor's hint; the order checks it again).
    /// </summary>
    public static string? WhyNotRaze(Simulation sim, UnitSelection units, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return NoWorld;
        }

        if (!RazeRules.IsRazable(sim, building))
        {
            return NotAHut;
        }

        EntityId razer = EntityId.None;
        foreach (EntityId unit in units)
        {
            razer = razer == EntityId.None && WhyNot(sim, world, unit) is null && !world.Heroes.Has(unit) && !IsEngineUnit(sim, world, unit) ? unit : razer;
        }

        if (razer == EntityId.None)
        {
            return NoRazer;
        }

        return RazeRules.StandTiles(sim, world, building, TileOf(sim, world, razer)).Count > 0 ? null : NoWayToHut;
    }

    /// <summary>
    /// Executes <see cref="CommandRazeCommand"/>: every fighter of the selection (the hero and the engines skipped) takes a
    /// <see cref="CombatOrderKind.Raze"/> order on <paramref name="building"/> and walks to a free tile next to it, each to its own while
    /// there are enough (<see cref="RazeRules"/> does the work). Returns how many took the order.
    /// </summary>
    internal static int Raze(Simulation sim, UnitSelection units, EntityId building)
    {
        const string Kind = CommandRazeCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        if (WhyNotRaze(sim, units, building) is { } why)
        {
            Reject(sim, world, Kind, why);
            return 0;
        }

        int given = 0;
        for (int i = 0; i < units.Count; i++)
        {
            EntityId unit = units[i];
            if (!Check(sim, world, Kind, units, i))
            {
                continue;
            }

            if (world.Heroes.Has(unit))
            {
                Skip(sim, world, Kind, unit, IsHero);
                continue;
            }

            if (IsEngineUnit(sim, world, unit))
            {
                Skip(sim, world, Kind, unit, Engine);
                continue;
            }

            // Each to a tile next to the hut it can reach, the next one round (a razer that cannot get there is skipped).
            List<int> stands = RazeRules.StandTiles(sim, world, building, TileOf(sim, world, unit));
            if (stands.Count == 0)
            {
                Skip(sim, world, Kind, unit, NoWayToHut);
                continue;
            }

            int stand = stands[given % stands.Count];
            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Raze, stand, building, CombatStance.Aggressive, sim.Tick, ByPlayer: true)))
            {
                given++;
            }
        }

        Buildings.Building b = world.Buildings.Get(building);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{kind} at {x},{y}", LogField.Of("kind", Kind), LogField.Of("x", b.X), LogField.Of("y", b.Y));
        return Done(sim, Kind, units, given);
    }

    private static int TileOf(Simulation sim, GameWorld world, EntityId unit)
    {
        Position p = sim.Positions.Get(unit);
        return (p.TileY * world.Size) + p.TileX;
    }
}
