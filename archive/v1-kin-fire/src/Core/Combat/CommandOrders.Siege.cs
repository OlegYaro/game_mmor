using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;
using Core.Siege;

namespace Core.Combat;

/// <summary>The player's siege orders of wave 5b-1: <c>command_ladder</c> and <c>command_breach</c> (06_siege_research §4.2).</summary>
public static partial class CommandOrders
{
    /// <summary>Rejection of <c>command_ladder</c>: the data gives the player no ladders (<see cref="SiegeBalanceDef.LadderCost"/>).</summary>
    public const string NoLadders = "no_ladders";

    /// <summary>Rejection of <c>command_ladder</c>: the tile is no wall or tower of an enemy settlement.</summary>
    public const string NotAnEnemyWall = "not_an_enemy_wall";

    /// <summary>Rejection of <c>command_ladder</c>: no free ground tile outside the wall to set a ladder from.</summary>
    public const string NoLadderFoot = "no_ladder_foot";

    /// <summary>Rejection of <c>command_ladder</c>: nobody of the selection sets ladders up (a melee soldier does).</summary>
    public const string NoLadderCarrier = "no_ladder_carrier";

    /// <summary>Rejection of <c>command_ladder</c> (and skip of the carrier at the foot): the storages do not hold a ladder's cost.</summary>
    public const string NoLadderWood = "no_ladder_wood";

    /// <summary>Rejection of <c>command_breach</c>: the building is no gate of an enemy settlement.</summary>
    public const string NotAnEnemyGate = "not_an_enemy_gate";

    /// <summary>Tiles from the ladder's foot, outwards, where the shooters of a ladder order stand to cover it.</summary>
    public const int LadderCoverTiles = 4;

    /// <summary>
    /// Why <c>command_ladder</c> on <paramref name="wallTile"/> with <paramref name="units"/> would be turned down now (a rejection
    /// above), or null. Read only: the game asks it for the cursor's hint; the order checks it again.
    /// </summary>
    public static string? WhyNotLadder(Simulation sim, UnitSelection units, int wallTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return NoWorld;
        }

        if (!sim.Content.Siege.PlayerLadders)
        {
            return NoLadders;
        }

        int size = world.Size;
        WallTile wall = wallTile >= 0 && wallTile < size * size ? world.Walls.Layer.At(wallTile) : default;
        if (wall.Kind is not (WallTileKind.Wall or WallTileKind.Tower) || wall.Raise < 2 || wall.Side == PathSide.Player)
        {
            return NotAnEnemyWall;
        }

        if (LadderOrders.LadderAt(world, wallTile) != EntityId.None)
        {
            return null; // a ladder stands (or goes up) there already: the fighters only climb it
        }

        if (LadderRules.FootTileOf(sim, wallTile) < 0)
        {
            return NoLadderFoot;
        }

        bool carrier = false;
        bool? train = null;
        foreach (EntityId unit in units)
        {
            bool carries = WhyNot(sim, world, unit) is null && world.Combatants.TryGet(unit, out Combatant c) && !world.Heroes.Has(unit)
                && sim.Content.Get(c.Unit) is UnitDef { PlacesLadders: true };
            carrier |= carries;

            // Step 4, wave 4.10 (A3-19): a carrier of a campaign with a wagon train pays out of the train's siege stock.
            train ??= carries ? Raids.WagonRules.TryPay(sim, unit, sim.Content.Siege.LadderCost!, spend: false) : null;
        }

        if (!carrier)
        {
            return NoLadderCarrier;
        }

        return (train ?? Construction.CanPay(sim, sim.Content.Siege.LadderCost!)) ? null : NoLadderWood;
    }

    /// <summary>
    /// Executes <see cref="CommandLadderCommand"/>: the melee fighters of the selection take a <see cref="CombatOrderKind.Ladder"/>
    /// order against <paramref name="wallTile"/> and walk to its foot (<see cref="LadderOrders"/> sets the ladder up and sends them up
    /// it); the shooters walk to cells <see cref="LadderCoverTiles"/> tiles out from the foot and cover it; the hero and the engines
    /// are skipped. Returns how many took the order.
    /// </summary>
    internal static int Ladder(Simulation sim, UnitSelection units, int wallTile)
    {
        const string Kind = CommandLadderCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        if (WhyNotLadder(sim, units, wallTile) is { } why)
        {
            Reject(sim, world, Kind, why);
            return 0;
        }

        int foot = LadderOrders.FootOf(sim, world, wallTile);
        int size = world.Size;
        var shooters = new List<EntityId>();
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

            if (sim.Content.Get<UnitDef>(world.Combatants.Get(unit).Unit).IsRanged)
            {
                shooters.Add(unit);
                continue;
            }

            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Ladder, wallTile, EntityId.None, CombatStance.Aggressive, sim.Tick, ByPlayer: true)))
            {
                world.Movers.Get(unit) = foot >= 0 && AgentMovement.TryPlan(sim, world, unit, foot, 0, sprint: false, out Mover planned) ? planned : Mover.Idle;
                given++;
            }
        }

        if (shooters.Count > 0 && foot >= 0)
        {
            int wx = wallTile % size;
            int wy = wallTile / size;
            int cx = Math.Clamp((foot % size) + ((foot % size) - wx) * LadderCoverTiles, 0, size - 1);
            int cy = Math.Clamp((foot / size) + ((foot / size) - wy) * LadderCoverTiles, 0, size - 1);
            given += MoveTo(sim, world, Kind, new UnitSelection(shooters), cx, cy, EntityId.None);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{kind} at {x},{y}", LogField.Of("kind", Kind), LogField.Of("x", wallTile % size), LogField.Of("y", wallTile / size));
        return Done(sim, Kind, units, given);
    }

    /// <summary>
    /// Why <c>command_breach</c> on <paramref name="gate"/> would be turned down now, or null (read only, for the game's hint): the
    /// building must be a finished gate of a settlement other than the player's.
    /// </summary>
    public static string? WhyNotBreach(Simulation sim, EntityId gate)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return NoWorld;
        }

        return world.Buildings.TryGet(gate, out Building b) && b.Settlement != Building.PlayerSettlement
            && SiegeHooks.WorkingLevel(sim.Content, b)?.Defense?.Kind == "gate" ? null : NotAnEnemyGate;
    }

    /// <summary>
    /// Executes <see cref="CommandBreachCommand"/>: every fighter of the selection (the hero skipped) takes an objective of the player
    /// on <paramref name="gate"/> — a ram walks up and strikes it, the others go with it, strike it and fight whoever comes out within
    /// contact range. Once the gate is broken (or gone) the order ends (<see cref="LadderOrders"/>). Returns how many took it.
    /// </summary>
    internal static int Breach(Simulation sim, UnitSelection units, EntityId gate)
    {
        const string Kind = CommandBreachCommand.KindName;
        if (!TryBegin(sim, Kind, units, out GameWorld world))
        {
            return 0;
        }

        if (WhyNotBreach(sim, gate) is { } why)
        {
            Reject(sim, world, Kind, why);
            return 0;
        }

        Building b = world.Buildings.Get(gate);
        int tile = (b.Y * world.Size) + b.X;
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

            if (CombatRules.SetOrder(sim, unit, new CombatOrder(CombatOrderKind.Objective, tile, gate, CombatStance.Aggressive, sim.Tick, ByPlayer: true)))
            {
                given++;
            }
        }

        return Done(sim, Kind, units, given);
    }
}
