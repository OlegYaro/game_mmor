using Core.Content;
using Core.Entities;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The fight (ADR 0014 b, FR-WAR-01, FR-HERO-09, FR-NPC-09). Slice C2 carries it out: the <c>combat</c> system, spawning
/// fighters, damage and death, orders, the console's <c>spawn</c>. In this build nobody is hurt: the system does nothing,
/// no fighter can be spawned, damage is not applied and orders are not written.
/// </summary>
public static class CombatRules
{
    /// <summary>The <c>combat</c> system (<see cref="CombatSystem"/>); slice C2. Nothing in this build.</summary>
    internal static void Update(Simulation sim) => ArgumentNullException.ThrowIfNull(sim);

    /// <summary>
    /// Creates a fighter of <paramref name="unit"/> for <paramref name="faction"/> on tile index <paramref name="tile"/>
    /// (position, mover, combatant) and returns it. Slice C2; in this build none is created (a warning is logged) and the
    /// result is <see cref="EntityId.None"/>.
    /// </summary>
    public static EntityId Spawn(Simulation sim, DefId unit, byte faction, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        sim.Log.Write(sim.Tick, Logging.LogLevel.Warning, "combat", "No fighter spawned on tile {tile}: fighters arrive with slice C2",
            Logging.LogField.Of("tile", tile));
        return EntityId.None;
    }

    /// <summary>
    /// Deals <paramref name="amount"/> damage from <paramref name="source"/> to <paramref name="target"/> by the common rules
    /// (death, the hero going down) and returns the damage dealt. Slice C2; in this build nothing is dealt (0).
    /// </summary>
    public static int Damage(Simulation sim, EntityId target, int amount, EntityId source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return 0;
    }

    /// <summary>True when <paramref name="entity"/> is alive, a combatant, above 0 health and not down.</summary>
    public static bool IsAlive(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && sim.Entities.IsAlive(entity) && world.Combatants.TryGet(entity, out Combatant combatant)
            && combatant.Hp > 0 && (combatant.Flags & CombatantConditions.Downed) == 0;
    }

    /// <summary>
    /// Gives <paramref name="entity"/> <paramref name="order"/> (its <see cref="CombatOrder"/>) and asks for a new path;
    /// true when it took it. Slice C2; in this build no order is taken (false).
    /// </summary>
    public static bool SetOrder(Simulation sim, EntityId entity, CombatOrder order)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return false;
    }

    /// <summary>Executes <see cref="DevSpawnUnitCommand"/> (slice C2).</summary>
    internal static void DevSpawn(Simulation sim, string unit, string faction, int x, int y) =>
        M4CommandOutcome.NotYet(sim, DevSpawnUnitCommand.KindName, "C2", $"{unit} {faction} {x},{y}");
}
