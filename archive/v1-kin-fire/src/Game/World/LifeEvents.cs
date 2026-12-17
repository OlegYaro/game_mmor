using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;

namespace Game.World;

/// <summary>What a <see cref="LifeEvent"/> reports (ADR 0018).</summary>
public enum LifeEventKind : byte
{
    /// <summary>A building of the player's settlement was finished or upgraded (at its footprint centre).</summary>
    BuildingDone = 0,

    /// <summary>The settlement reached a new era.</summary>
    EraReached = 1,

    /// <summary>A raid on the settlement was beaten off, or the player's raid won.</summary>
    Victory = 2,

    /// <summary>A resident or an enemy fighter was killed (<see cref="LifeEvent.Subject"/>).</summary>
    Killed = 3,
}

/// <summary>A moment the living world reacts to: residents cheer, a finished house pops, a body falls (ADR 0018).</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Subject">The building or the killed creature; <see cref="EntityId.None"/> for the others.</param>
/// <param name="X">Tile column, or -1.</param>
/// <param name="Y">Tile row, or -1.</param>
public readonly record struct LifeEvent(LifeEventKind Kind, EntityId Subject, int X = -1, int Y = -1);

/// <summary>
/// Finds the moments the view reacts to (ADR 0018) in the simulation, the way the sound router does (ADR 0017): the event logs
/// of Core by <c>Sequence</c> (each once) and snapshot comparisons for what has no event (a finished building, a new era). The
/// first call on a simulation only takes its state, so a loaded game does not cheer for old victories. Core is only read.
/// Without Godot: the tests drive it on real simulations.
/// </summary>
public sealed class LifeEvents
{
    private readonly Dictionary<EntityId, BuildingState> _sites = [];
    private Simulation? _seen;
    private long _lastCombat;
    private long _lastFaction;
    private long _lastTick = -1;
    private DefId _era;

    /// <summary>Appends what happened in <paramref name="sim"/> since the last call (nothing on the first call or within the same tick).</summary>
    public void Collect(Simulation sim, List<LifeEvent> events)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(events);
        if (sim.World is not { } world)
        {
            return;
        }

        if (!ReferenceEquals(sim, _seen))
        {
            Reset(sim, world);
            return;
        }

        if (sim.Tick == _lastTick)
        {
            return;
        }

        _lastTick = sim.Tick;
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence > _lastCombat && e.Kind is CombatEventKind.ResidentKilled or CombatEventKind.EnemyKilled)
            {
                events.Add(new LifeEvent(LifeEventKind.Killed, e.Subject, e.X, e.Y));
            }
        }

        _lastCombat = world.LastCombatEventSequence;
        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence > _lastFaction && (e.Kind == FactionEventKind.RaidDefeated
                || (e.Kind == FactionEventKind.PlayerRaidEnded && e.Reason is "plundered" or "destroyed")))
            {
                events.Add(new LifeEvent(LifeEventKind.Victory, EntityId.None));
            }
        }

        _lastFaction = world.LastFactionEventSequence;
        if (world.ReachedEra != _era)
        {
            _era = world.ReachedEra;
            events.Add(new LifeEvent(LifeEventKind.EraReached, EntityId.None));
        }

        CompareBuildings(sim, world, events);
    }

    private void Reset(Simulation sim, GameWorld world)
    {
        _seen = sim;
        _lastTick = sim.Tick;
        _lastCombat = world.LastCombatEventSequence;
        _lastFaction = world.LastFactionEventSequence;
        _era = world.ReachedEra;
        _sites.Clear();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            _sites[owners[i]] = buildings[i].State;
        }
    }

    // A building of the player's settlement that was being built or upgraded and is active now is done.
    private void CompareBuildings(Simulation sim, GameWorld world, List<LifeEvent> events)
    {
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        if (owners.Length < _sites.Count)
        {
            var alive = new HashSet<EntityId>(owners.ToArray());
            foreach (EntityId gone in _sites.Keys.Where(k => !alive.Contains(k)).ToList())
            {
                _sites.Remove(gone);
            }
        }

        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (_sites.TryGetValue(owners[i], out BuildingState before) && before is BuildingState.Constructing or BuildingState.Upgrading
                && building.State == BuildingState.Active && building.Settlement == Building.PlayerSettlement)
            {
                (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
                events.Add(new LifeEvent(LifeEventKind.BuildingDone, owners[i], building.X + (width / 2), building.Y + (height / 2)));
            }

            _sites[owners[i]] = building.State;
        }
    }
}
