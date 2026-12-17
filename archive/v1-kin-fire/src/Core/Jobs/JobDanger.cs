using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// Concept rework step 1 (AX23): the work places a fighter hostile to the player watches. A gatherer or a planter picks its node or
/// tile by itself; without this check the stonemasons of a town walked one by one to a quarry outside the walls where the guard of a
/// place of power stood, and died there without an alarm (a guard is no raid). A tile within
/// <see cref="EconomyBalanceDef.JobDangerTiles"/> (Chebyshev) of a hostile fighter that can fight is no work place, and the search
/// goes on to the next one. A fighter that flees or only breaks structures watches nothing. The fighters are collected once per
/// search, on its first candidate, from the map as it stands; nothing is saved, and a radius of 0 turns the check off.
/// </summary>
internal struct JobDanger
{
    private readonly Simulation _sim;
    private readonly GameWorld _world;
    private readonly int _radius;
    private readonly int _minX;
    private readonly int _minY;
    private readonly int _maxX;
    private readonly int _maxY;
    private List<(int X, int Y)>? _hostiles;
    private bool _collected;

    /// <summary>A check for the candidates of a search inside the box (<paramref name="minX"/>, <paramref name="minY"/>)–(<paramref name="maxX"/>, <paramref name="maxY"/>).</summary>
    public JobDanger(Simulation sim, GameWorld world, int minX, int minY, int maxX, int maxY)
    {
        _sim = sim;
        _world = world;
        _radius = sim.Content.Economy.JobDangerTiles;
        _minX = minX - _radius;
        _minY = minY - _radius;
        _maxX = maxX + _radius;
        _maxY = maxY + _radius;
        _hostiles = null;
        _collected = false;
    }

    /// <summary>True when a fighter hostile to the player stands within the danger radius of (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public bool Watches(int x, int y)
    {
        if (_radius <= 0)
        {
            return false;
        }

        if (!_collected)
        {
            _hostiles = Collect();
            _collected = true;
        }

        if (_hostiles is null)
        {
            return false;
        }

        foreach ((int hx, int hy) in _hostiles)
        {
            if (Math.Max(Math.Abs(hx - x), Math.Abs(hy - y)) <= _radius)
            {
                return true;
            }
        }

        return false;
    }

    // The tiles of the hostile fighters inside the grown box, in entity order; null when there is none.
    private readonly List<(int X, int Y)>? Collect()
    {
        List<(int X, int Y)>? found = null;
        ReadOnlySpan<EntityId> owners = _world.Combatants.Entities;
        Span<Combatant> values = _world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction == FactionIds.Player || !TargetIndex.CanFight(_world.Combatants, owners[i]) || !_sim.Positions.TryGet(owners[i], out Position p)
                || p.TileX < _minX || p.TileX > _maxX || p.TileY < _minY || p.TileY > _maxY)
            {
                continue;
            }

            UnitDef unit = _sim.Content.Get<UnitDef>(c.Unit);
            if (unit.Flees || unit.StructuresOnly || !FactionRules.IsHostile(_sim, FactionIds.Player, c.Faction))
            {
                continue;
            }

            found ??= [];
            found.Add((p.TileX, p.TileY));
        }

        return found;
    }
}
