using Core.Combat;
using Core.Determinism;
using Core.Entities;
using Core.Siege;

namespace Core.Sim;

/// <summary>
/// Wave 5b-1 (06_siege_research §4.2, ladders by right click): the <paramref name="Units"/> carry an assault ladder to the enemy
/// wall tile <paramref name="WallTile"/>; the first of them that stands at its foot and sets ladders up sets one there (its cost out
/// of the storages, <see cref="Content.SiegeBalanceDef.LadderCost"/>), the melee fighters climb it and fight on the wall, the
/// shooters cover it from around its foot (<see cref="LadderOrders"/>).
/// </summary>
/// <param name="Units">The fighters, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="WallTile">Tile index of a wall of an enemy settlement.</param>
public sealed record CommandLadderCommand(UnitSelection Units, int WallTile) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_ladder";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Ladder(sim, Units, WallTile);
    }

    /// <summary>Writes the fighters, then the wall tile.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        writer.WriteInt32(WallTile);
    }
}

/// <summary>
/// Wave 5b-1 (06_siege_research §4.2, «Таран → Ворота»): the <paramref name="Units"/> storm the enemy gate
/// <paramref name="Gate"/> — a ram walks up to it and strikes it, the others go for it with it and fight whoever comes out
/// (<see cref="CommandOrders.Breach"/>).
/// </summary>
/// <param name="Units">The fighters and engines, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="Gate">A whole gate of an enemy settlement.</param>
public sealed record CommandBreachCommand(UnitSelection Units, EntityId Gate) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_breach";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Breach(sim, Units, Gate);
    }

    /// <summary>Writes the fighters, then the gate.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        Gate.WriteState(writer);
    }
}

/// <summary>
/// Wave 5b-1 (06_siege_research §2.2 «Кипящее масло»): fits a cauldron of boiling oil to the player's gate <paramref name="Gate"/>
/// for <see cref="Content.OilDef.FitCost"/>; it pours once ready (<see cref="SiegeWorks"/>).
/// </summary>
/// <param name="Gate">The player's finished gate.</param>
public sealed record FitCauldronCommand(EntityId Gate) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "fit_cauldron";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        SiegeWorks.Fit(sim, Gate);
    }

    /// <summary>Writes the gate.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Gate.WriteState(writer);
    }
}

/// <summary>
/// Wave 5b-1 (06_siege_research §2.2 «Таран»; 07_critic_siege С2, С30): the player's building <paramref name="Building"/> (the
/// barracks) builds the siege engine <paramref name="Unit"/> for its cost (<see cref="Content.EngineDef"/>); it stands next to the
/// building when ready (<see cref="SiegeWorks"/>).
/// </summary>
/// <param name="Building">The building that builds it.</param>
/// <param name="Unit">The engine's unit id.</param>
public sealed record BuildEngineCommand(EntityId Building, string Unit) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "build_engine";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        SiegeWorks.OrderEngine(sim, Building, Unit);
    }

    /// <summary>Writes the building, then the unit id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteString(Unit ?? string.Empty);
    }
}
