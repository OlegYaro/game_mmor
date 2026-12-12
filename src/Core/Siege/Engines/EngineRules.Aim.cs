using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>Where the reach of a shooting engine stands against a target at a given distance (step 4, wave 4.16, VIS-23).</summary>
public enum EngineReachState
{
    /// <summary>The target is closer than the engine's least reach (<see cref="UnitDef.MinRange"/>): it does not shoot.</summary>
    TooClose = 0,

    /// <summary>The target is within the least and the greatest reach.</summary>
    InReach = 1,

    /// <summary>The target is further than the greatest reach (<see cref="UnitDef.Range"/>).</summary>
    TooFar = 2,
}

/// <summary>The least and the greatest reach of an engine in tiles (Chebyshev), as its unit has them.</summary>
/// <param name="Min">Least reach (0: none).</param>
/// <param name="Max">Greatest reach.</param>
public readonly record struct EngineReach(int Min, int Max)
{
    /// <summary>Where a target <paramref name="distance"/> tiles away stands against this reach.</summary>
    public EngineReachState StateAt(int distance) => distance < Min ? EngineReachState.TooClose : distance > Max ? EngineReachState.TooFar : EngineReachState.InReach;
}

/// <summary>Where an engine's shot goes now: the target, the tile it lands on and the distance to it.</summary>
/// <param name="Target">The fighter or building it is aimed at.</param>
/// <param name="Tile">The tile the shot flies to (a fighter's tile, the nearest tile of a building's footprint).</param>
/// <param name="Distance">Tiles (Chebyshev) from the engine to <paramref name="Tile"/>.</param>
public readonly record struct EngineAimPoint(EntityId Target, int Tile, int Distance);

public static partial class EngineRules
{
    private const int Certain = 1000;

    /// <summary>
    /// Step 4, wave 4.16 (VIS-23): the least and the greatest reach of <paramref name="unit"/> from the numbers it already has
    /// (<see cref="UnitDef.MinRange"/>, <see cref="UnitDef.Range"/>). A pure function: nothing is written to the world.
    /// </summary>
    public static EngineReach Reach(UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return new EngineReach(unit.MinRange, unit.Range);
    }

    /// <summary>
    /// Step 4, wave 4.16 (VIS-23): how many tiles around the struck tile a shot of <paramref name="unit"/> also hits
    /// (<see cref="UnitDef.SplashTiles"/>; 0: only the target). A pure function.
    /// </summary>
    public static int Spread(UnitDef unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return unit.SplashTiles;
    }

    /// <summary>
    /// Step 4, wave 4.16 (VIS-23): the share, in thousandths, of the shots of <paramref name="engine"/> that land on <paramref name="target"/>
    /// where it stands now: 0 when the target is out of the engine's reach (too close, too far, or gone), else everything the battlements
    /// in front of a fighter do not catch (1000 less <see cref="Siege.ISiegeHooks.CoverPermille"/>, the roll <c>Projectiles.Land</c> makes);
    /// a stone at a wall, a tower or a gate has no roll and always lands (1000). Read only; the engine need not be set up, crewed or loaded.
    /// </summary>
    public static int HitChance(Simulation sim, EntityId engine, EntityId target)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(engine, out Combatant c) || c.Hp <= 0 || sim.Content.Get(c.Unit) is not UnitDef { Engine: not null } unit
            || !sim.Positions.TryGet(engine, out Position at) || DistanceTo(sim, world, at, target) is not { } distance
            || Reach(unit).StateAt(distance) != EngineReachState.InReach)
        {
            return 0;
        }

        if (world.Buildings.Has(target))
        {
            return Certain;
        }

        return Math.Clamp(Certain - world.SiegeHooks.CoverPermille(engine, target), 0, Certain);
    }

    /// <summary>
    /// Step 4, wave 4.16 (VIS-23): where the shot of <paramref name="engine"/> goes now, or null when it is aimed at nothing: an attack
    /// order on a fighter first, else the whole wall, tower or gate its stones would go for (<see cref="TryBombard"/>'s choice), else the fighter
    /// it fights. Read only.
    /// </summary>
    public static EngineAimPoint? AimOf(Simulation sim, EntityId engine)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(engine, out Combatant c) || c.Hp <= 0 || sim.Content.Get(c.Unit) is not UnitDef { Engine: not null } unit
            || !sim.Positions.TryGet(engine, out Position at))
        {
            return null;
        }

        bool ordered = world.CombatOrders.TryGet(engine, out CombatOrder order) && order.Kind == CombatOrderKind.Attack && c.Target != EntityId.None;
        if (!ordered && (BuildingCounterPermille(sim.Content.Combat, unit, WallKind) > 0 || BuildingCounterPermille(sim.Content.Combat, unit, GateKind) > 0))
        {
            (EntityId building, int aim, int distance) = StructureTarget(sim, world, engine, c, unit, unit.Range, (at.TileY * world.Size) + at.TileX);
            if (building != EntityId.None)
            {
                return new EngineAimPoint(building, aim, distance);
            }
        }

        if (c.Target != EntityId.None && sim.Positions.TryGet(c.Target, out Position goal))
        {
            return new EngineAimPoint(c.Target, (goal.TileY * world.Size) + goal.TileX, AgentMovement.Distance(at.TileX, at.TileY, goal.TileX, goal.TileY));
        }

        return null;
    }

    // Chebyshev distance from `at` to a fighter's tile or the nearest tile of a building's footprint; null for a target that is gone.
    private static int? DistanceTo(Simulation sim, GameWorld world, Position at, EntityId target)
    {
        if (world.Buildings.TryGet(target, out Building b))
        {
            return Nearest(sim, b, at.TileX, at.TileY, world.Size).Distance;
        }

        return sim.Positions.TryGet(target, out Position goal) ? AgentMovement.Distance(at.TileX, at.TileY, goal.TileX, goal.TileY) : null;
    }
}
