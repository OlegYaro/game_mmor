using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Core.Siege.Engines;

namespace Game.Battle;

/// <summary>What a siege engine is doing, as the battle HUD and the field gauges tell it (wave 4a, ADR 0035).</summary>
public enum EngineState
{
    /// <summary>Taken apart for the march (a ballista or catapult that is not set up and not being set up): it moves but does not shoot.</summary>
    Packed = 0,

    /// <summary>Being set up: it shoots once the bar is full.</summary>
    SettingUp = 1,

    /// <summary>Ready to work: set up (or an engine that needs none) and loaded.</summary>
    Ready = 2,

    /// <summary>Set up and reloading after a shot, or a ram or mantlet between blows.</summary>
    Reloading = 3,
}

/// <summary>
/// One siege engine as it is now (wave 4a, 04_ui_design «машины в режиме боя»): its health, its state with the progress of the set-up or
/// of the reload, its crew and its target. Read from Core, never written.
/// </summary>
/// <param name="Entity">The engine.</param>
/// <param name="Unit">Its unit definition.</param>
/// <param name="Hp">Its health now.</param>
/// <param name="MaxHp">Its health at most.</param>
/// <param name="State">What it is doing.</param>
/// <param name="ProgressPermille">How far the set-up or the reload has come, 0 to 1000; 1000 while ready.</param>
/// <param name="Crew">Fighters of its side beside it that work it.</param>
/// <param name="CrewMin">Fighters it needs to work (0: none).</param>
/// <param name="Target">The enemy it fights, or <see cref="EntityId.None"/>.</param>
public readonly record struct EngineReadout(EntityId Entity, UnitDef Unit, int Hp, int MaxHp, EngineState State, int ProgressPermille, int Crew, int CrewMin, EntityId Target)
{
    /// <summary>True when it lacks the crew it needs (a catapult without its three does not shoot).</summary>
    public bool ShortOfCrew => Crew < CrewMin;

    /// <summary>True when it is a shooter (a ballista or a catapult): a ram and a mantlet strike, they do not shoot.</summary>
    public bool Shoots => Unit.Engine is "ballista" or "catapult" or "trebuchet";
}

/// <summary>How far the set-up of a group of engines has come (the bar of readiness at an assault's approaches).</summary>
/// <param name="Total">Engines that must be set up to shoot.</param>
/// <param name="Ready">Of them, set up.</param>
/// <param name="ProgressPermille">The mean set-up progress of all of them, 0 to 1000.</param>
public readonly record struct EngineAssembly(int Total, int Ready, int ProgressPermille);

/// <summary>Reads the engines of the player for the battle mode, the army window and the gauges over the engines on the field.</summary>
public static class EngineReadouts
{
    private const int Full = 1000;

    /// <summary>The readout of <paramref name="entity"/>, or null when it is no living siege engine.</summary>
    public static EngineReadout? Of(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(entity, out Combatant c) || c.Hp <= 0 || sim.Content.Get(c.Unit) is not UnitDef { Engine: not null } unit)
        {
            return null;
        }

        int crew = unit.CrewMin > 0 ? EngineRules.CrewNear(sim, world, entity) : 0;
        (EngineState state, int progress) = StateOf(unit, c.Cooldown, EngineRules.SetUpTick(world, entity), sim.Tick, EngineRules.IsSetUp(sim, entity));
        return new EngineReadout(entity, unit, c.Hp, Math.Max(1, Combatants.MaxHp(sim, entity)), state, progress, crew, unit.CrewMin, c.Target);
    }

    /// <summary>
    /// The state of an engine of <paramref name="unit"/> with <paramref name="cooldown"/> ticks left to its next blow, whose set-up ends at
    /// <paramref name="setUpTick"/> (-1 while it is packed) at <paramref name="tick"/>: the state and the progress of what it is doing.
    /// </summary>
    public static (EngineState State, int ProgressPermille) StateOf(UnitDef unit, int cooldown, long setUpTick, long tick, bool setUp)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.PackTicks > 0 && !setUp)
        {
            if (setUpTick < 0)
            {
                return (EngineState.Packed, 0);
            }

            long left = Math.Clamp(setUpTick - tick, 0, unit.PackTicks);
            return (EngineState.SettingUp, (int)((unit.PackTicks - left) * Full / unit.PackTicks));
        }

        if (cooldown > 0 && unit.CooldownTicks > 0)
        {
            return (EngineState.Reloading, Math.Clamp(Full - (int)((long)cooldown * Full / unit.CooldownTicks), 0, Full));
        }

        return (EngineState.Ready, Full);
    }

    /// <summary>The living engines among <paramref name="entities"/>, in the order given.</summary>
    public static IReadOnlyList<EngineReadout> Among(Simulation sim, IEnumerable<EntityId> entities)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(entities);
        List<EngineReadout> engines = [];
        foreach (EntityId entity in entities)
        {
            if (Of(sim, entity) is { } readout)
            {
                engines.Add(readout);
            }
        }

        return engines;
    }

    /// <summary>The living engines of the player (a fighter of the player's faction whose unit has an engine), in entity order.</summary>
    public static IReadOnlyList<EngineReadout> OfPlayer(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        List<EntityId> owners = [];
        ReadOnlySpan<EntityId> entities = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            if (values[i].Faction == Core.Factions.FactionIds.Player && values[i].Hp > 0)
            {
                owners.Add(entities[i]);
            }
        }

        return Among(sim, owners);
    }

    /// <summary>
    /// The assembly of the engines among <paramref name="engines"/> that must be set up to shoot (the ballista and the catapult): how many
    /// stand ready and how far the rest have come; an empty one (<see cref="EngineAssembly.Total"/> 0) when none needs setting up.
    /// </summary>
    public static EngineAssembly AssemblyOf(IEnumerable<EngineReadout> engines)
    {
        ArgumentNullException.ThrowIfNull(engines);
        int total = 0;
        int ready = 0;
        long progress = 0;
        foreach (EngineReadout e in engines)
        {
            if (e.Unit.PackTicks <= 0)
            {
                continue;
            }

            total++;
            bool done = e.State is EngineState.Ready or EngineState.Reloading;
            ready += done ? 1 : 0;
            progress += done ? Full : e.ProgressPermille;
        }

        return new EngineAssembly(total, ready, total == 0 ? 0 : (int)(progress / total));
    }
}
