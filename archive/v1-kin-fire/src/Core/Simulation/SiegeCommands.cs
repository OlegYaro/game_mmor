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
/// building when ready (<see cref="SiegeWorks"/>). Step 4, wave 4.12 (A3-09): with no building and a <paramref name="Tile"/> it is a work of the siege
/// platform by the field camp of the player's campaign, paid from the train's stock (<see cref="Raids.SiegePlatformRules"/>).
/// </summary>
/// <param name="Building">The building that builds it; <see cref="EntityId.None"/> for the siege platform.</param>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="Tile">Step 4, wave 4.12: the platform's site; -1 (the default) for an engine of a building.</param>
public sealed record BuildEngineCommand(EntityId Building, string Unit, int Tile = -1) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "build_engine";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (Building == EntityId.None && Tile >= 0)
        {
            Raids.SiegePlatformRules.Order(sim, Unit, Tile);
            return;
        }

        SiegeWorks.OrderEngine(sim, Building, Unit);
    }

    /// <summary>Writes the building, then the unit id; the platform's tile only when it has one (a command of before hashes as before).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteString(Unit ?? string.Empty);
        if (Tile >= 0)
        {
            writer.WriteInt32(Tile);
        }
    }
}
