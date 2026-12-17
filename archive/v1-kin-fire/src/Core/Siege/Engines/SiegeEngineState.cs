using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>
/// How far a siege engine that is taken apart for the march (<see cref="UnitDef.PackTicks"/> above 0: the ballista, the catapult) is set
/// up (wave 4a, Б14). An engine without a record is packed: it marches but does not shoot.
/// </summary>
/// <param name="Engine">The engine (a fighter whose unit has an <see cref="UnitDef.Engine"/>).</param>
/// <param name="ReadyTick">The tick its setting up ends; from then on it is set up and shoots.</param>
public readonly record struct EngineSetup(EntityId Engine, long ReadyTick)
{
    /// <summary>True when it is set up at <paramref name="tick"/>.</summary>
    public bool IsSetUp(long tick) => tick >= ReadyTick;

    /// <summary>Writes the engine and the tick.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Engine.WriteState(writer);
        writer.WriteInt64(ReadyTick);
    }
}

/// <summary>A ballista fitted to a tower of the player (wave 4a, Б15; <see cref="BallistaFitDef"/>).</summary>
/// <param name="Tower">The tower building.</param>
/// <param name="ReadyTick">The tick the fit is ready to shoot.</param>
/// <param name="LastShotTick">The tick of its last bolt; <see cref="NeverShot"/> before the first.</param>
public readonly record struct BallistaFitRecord(EntityId Tower, long ReadyTick, long LastShotTick)
{
    /// <summary>Value of <see cref="LastShotTick"/> before the first bolt.</summary>
    public const long NeverShot = -1;

    /// <summary>Writes the tower and both ticks.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Tower.WriteState(writer);
        writer.WriteInt64(ReadyTick);
        writer.WriteInt64(LastShotTick);
    }
}

/// <summary>Save block of one <see cref="EngineSetup"/>.</summary>
/// <param name="Index">The engine's entity index.</param>
/// <param name="Generation">The engine's entity generation.</param>
/// <param name="ReadyTick">See <see cref="EngineSetup.ReadyTick"/>.</param>
public sealed record EngineSetupDto(int Index, int Generation, long ReadyTick);

/// <summary>Save block of one <see cref="BallistaFitRecord"/>.</summary>
/// <param name="Index">The tower's entity index.</param>
/// <param name="Generation">The tower's entity generation.</param>
/// <param name="ReadyTick">See <see cref="BallistaFitRecord.ReadyTick"/>.</param>
/// <param name="LastShotTick">See <see cref="BallistaFitRecord.LastShotTick"/>.</param>
public sealed record BallistaFitDto(int Index, int Generation, long ReadyTick, long LastShotTick);

/// <summary>The v25 tail block of the siege engines (wave 4a): the set-up engines, the fitted ballistas and the known engine blueprints.</summary>
/// <param name="Setups">The engines being set up or set up, by entity index.</param>
/// <param name="Fits">The fitted ballistas, by tower entity index.</param>
/// <param name="Blueprints">The engine units whose blueprint the player knows, by definition id order.</param>
public sealed record SiegeEnginesDto(IReadOnlyList<EngineSetupDto> Setups, IReadOnlyList<BallistaFitDto> Fits, IReadOnlyList<string> Blueprints);

/// <summary>
/// The state of the siege engines of wave 4a (Б13–Б15): which packed engines are set up (<see cref="EngineSetup"/>), the ballistas fitted to
/// the player's towers (<see cref="BallistaFitRecord"/>) and the engine blueprints the player knows (<see cref="EngineBlueprintDef"/>). Part
/// of the <c>combat</c> hash after <see cref="CombatState"/>, only while not <see cref="IsDefault"/>, and saved as a tail block of format v25
/// (<see cref="Write"/>, <see cref="Read"/>) whose natural default is «nothing set up, nothing fitted, nothing known»: a file without it is a
/// game from before the wave and goes on tick for tick.
/// </summary>
public sealed class SiegeEngineState : IStateHashable
{
    /// <summary>Marks the block in the <c>combat</c> hash.</summary>
    public const int HashMarker = -440;

    private readonly List<EngineSetup> _setups = [];
    private readonly List<BallistaFitRecord> _fits = [];
    private readonly List<DefId> _blueprints = [];

    /// <summary>The engines being set up or set up, by entity index.</summary>
    public IReadOnlyList<EngineSetup> Setups => _setups;

    /// <summary>The fitted ballistas, by tower entity index.</summary>
    public IReadOnlyList<BallistaFitRecord> Fits => _fits;

    /// <summary>The engine units whose blueprint the player knows, ascending.</summary>
    public IReadOnlyList<DefId> Blueprints => _blueprints;

    /// <summary>True while nothing is set up, fitted or known: the state of every game before wave 4a.</summary>
    public bool IsDefault => _setups.Count == 0 && _fits.Count == 0 && _blueprints.Count == 0;

    internal List<EngineSetup> SetupList => _setups;

    internal List<BallistaFitRecord> FitList => _fits;

    /// <summary>Writes <see cref="HashMarker"/> and the three lists; nothing while <see cref="IsDefault"/>.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(_setups.Count);
        foreach (EngineSetup setup in _setups)
        {
            setup.WriteState(writer);
        }

        writer.WriteInt32(_fits.Count);
        foreach (BallistaFitRecord fit in _fits)
        {
            fit.WriteState(writer);
        }

        writer.WriteInt32(_blueprints.Count);
        foreach (DefId blueprint in _blueprints)
        {
            writer.WriteInt32(blueprint.Value);
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public SiegeEnginesDto? Write(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsDefault
            ? null
            : new SiegeEnginesDto(
                [.. _setups.Select(s => new EngineSetupDto(s.Engine.Index, s.Engine.Generation, s.ReadyTick))],
                [.. _fits.Select(f => new BallistaFitDto(f.Tower.Index, f.Tower.Generation, f.ReadyTick, f.LastShotTick))],
                [.. _blueprints.Select(b => content.Get(b).Id)]);
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the engine state of <paramref name="sim"/>, after its world is restored; null for
    /// none. Refused, with the state left empty, when a set-up record names no living engine with a set-up time, a fit names no tower of
    /// the data's fit, a blueprint names no engine unit, or a list is out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Simulation sim, SiegeEnginesDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "siege engines in a simulation without a world";
        }

        SiegeEngineState state = world.Engines;
        state._setups.Clear();
        state._fits.Clear();
        state._blueprints.Clear();
        if (dto is null)
        {
            return null;
        }

        var setups = new List<EngineSetup>();
        foreach (EngineSetupDto s in dto.Setups ?? [])
        {
            // An engine that fell in the tick of the save keeps its record until the next tick drops it (EngineRules.Update), alike in both runs.
            var engine = new EntityId(s?.Index ?? -1, s?.Generation ?? -1);
            if (s is null || engine.Index < 0 || engine.Generation < 0 || (setups.Count > 0 && setups[^1].Engine.Index >= engine.Index))
            {
                return $"engine set-up of {engine}: no entity, or out of order";
            }

            setups.Add(new EngineSetup(engine, s.ReadyTick));
        }

        // A tower pulled down in the tick of the save keeps its fit until the next tick drops it (BallistaFits.Update), alike in both runs.
        var fits = new List<BallistaFitRecord>();
        foreach (BallistaFitDto f in dto.Fits ?? [])
        {
            var tower = new EntityId(f?.Index ?? -1, f?.Generation ?? -1);
            if (f is null || sim.Content.Siege.BallistaFit is null || tower.Index < 0 || tower.Generation < 0
                || f.ReadyTick < 0 || f.LastShotTick < BallistaFitRecord.NeverShot || (fits.Count > 0 && fits[^1].Tower.Index >= tower.Index))
            {
                return $"ballista fit on {tower}: no fits in the data, no entity, or out of order";
            }

            fits.Add(new BallistaFitRecord(tower, f.ReadyTick, f.LastShotTick));
        }

        var blueprints = new List<DefId>();
        foreach (string id in dto.Blueprints ?? [])
        {
            if (!sim.Content.TryGetId(id ?? string.Empty, out DefId unit) || sim.Content.Get(unit) is not UnitDef { Engine: not null }
                || (blueprints.Count > 0 && blueprints[^1].Value >= unit.Value))
            {
                return $"engine blueprint '{id}': no engine, or out of order";
            }

            blueprints.Add(unit);
        }

        state._setups.AddRange(setups);
        state._fits.AddRange(fits);
        state._blueprints.AddRange(blueprints);
        return null;
    }

    /// <summary>Learns the blueprint of <paramref name="unit"/>; false when it was known.</summary>
    internal bool Learn(DefId unit)
    {
        int at = _blueprints.FindIndex(b => b.Value >= unit.Value);
        if (at >= 0 && _blueprints[at] == unit)
        {
            return false;
        }

        _blueprints.Insert(at < 0 ? _blueprints.Count : at, unit);
        return true;
    }

    /// <summary>The set-up record of <paramref name="engine"/>, or false (packed).</summary>
    internal bool TryGetSetup(EntityId engine, out EngineSetup setup)
    {
        int at = IndexOfSetup(engine);
        setup = at >= 0 ? _setups[at] : default;
        return at >= 0;
    }

    /// <summary>Puts the set-up record of <paramref name="setup"/>'s engine in its place.</summary>
    internal void SetSetup(EngineSetup setup)
    {
        int at = IndexOfSetup(setup.Engine);
        if (at >= 0)
        {
            _setups[at] = setup;
            return;
        }

        int insert = _setups.FindIndex(s => s.Engine.Index > setup.Engine.Index);
        _setups.Insert(insert < 0 ? _setups.Count : insert, setup);
    }

    /// <summary>The fit of <paramref name="tower"/>, or false.</summary>
    internal bool TryGetFit(EntityId tower, out BallistaFitRecord fit)
    {
        int at = _fits.FindIndex(f => f.Tower == tower);
        fit = at >= 0 ? _fits[at] : default;
        return at >= 0;
    }

    /// <summary>Puts <paramref name="fit"/> in its place, replacing the tower's.</summary>
    internal void SetFit(BallistaFitRecord fit)
    {
        int at = _fits.FindIndex(f => f.Tower == fit.Tower);
        if (at >= 0)
        {
            _fits[at] = fit;
            return;
        }

        int insert = _fits.FindIndex(f => f.Tower.Index > fit.Tower.Index);
        _fits.Insert(insert < 0 ? _fits.Count : insert, fit);
    }

    private int IndexOfSetup(EntityId engine) => _setups.FindIndex(s => s.Engine == engine);
}
