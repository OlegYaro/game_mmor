using System.Runtime.CompilerServices;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>
/// The mantlet (wave 4a, Б14, 03_combat_design §6.2, §16 п. 7, crit. В5): a shield on wheels. An arrow shot at a fighter standing in the arc
/// of <see cref="MantletDef.CoverArcTiles"/> tiles right behind a mantlet of its side (behind as seen from the shooter) strikes the shield
/// instead with the mantlet's <see cref="UnitDef.ArrowCoverPermille"/> (a roll of the <c>combat</c> stream): the mantlet takes the arrow.
/// Bolts and stones are not stopped. A fighter of its side next to a mantlet that walks pushes it and walks at
/// <see cref="MantletDef.PushSpeedPermille"/> of its pace.
/// </summary>
/// <remarks>
/// The mantlets of a tick are gathered once, at the first question of the tick, in entity order (derived, never saved): the first question
/// comes at the same point of the tick in a run and in a loaded copy of it, so both see the same mantlets.
/// </remarks>
public static class Mantlets
{
    /// <summary>The <see cref="UnitDef.Engine"/> kind of a mantlet.</summary>
    public const string Kind = "mantlet";

    // The eight neighbours clockwise from north (y grows southwards).
    private static readonly (int X, int Y)[] _ring = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)];

    private static readonly ConditionalWeakTable<GameWorld, Gathered> _gathered = [];

    /// <summary>
    /// The mantlet of <paramref name="target"/>'s side whose cover arc holds <paramref name="targetTile"/> against a shot from
    /// <paramref name="fromTile"/> (the first in entity order), or <see cref="EntityId.None"/>; none without mantlets in the data.
    /// </summary>
    public static EntityId CoverFor(Simulation sim, GameWorld world, EntityId target, int targetTile, int fromTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (sim.Content.Siege.Mantlet is not { } rules || targetTile < 0 || fromTile < 0 || !world.Combatants.TryGet(target, out Combatant t))
        {
            return EntityId.None;
        }

        List<(EntityId Entity, int Tile, byte Faction)> mantlets = Of(sim, world);
        int size = world.Size;
        foreach ((EntityId mantlet, int tile, byte faction) in mantlets)
        {
            if (mantlet != target && faction == t.Faction && CombatRules.IsAlive(sim, mantlet) && InArc(tile, targetTile, fromTile, size, rules.CoverArcTiles))
            {
                return mantlet;
            }
        }

        return EntityId.None;
    }

    /// <summary>
    /// True when tile <paramref name="tile"/> is in the arc of <paramref name="arcTiles"/> tiles right behind a mantlet on
    /// <paramref name="mantletTile"/>, as seen from <paramref name="fromTile"/>: the neighbour away from the shooter and the ones beside it.
    /// </summary>
    public static bool InArc(int mantletTile, int tile, int fromTile, int size, int arcTiles)
    {
        int mx = mantletTile % size;
        int my = mantletTile / size;
        int toShooterX = Math.Sign((fromTile % size) - mx);
        int toShooterY = Math.Sign((fromTile / size) - my);
        int dx = (tile % size) - mx;
        int dy = (tile / size) - my;
        if ((toShooterX == 0 && toShooterY == 0) || Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1)
        {
            return false;
        }

        int behind = Array.IndexOf(_ring, (-toShooterX, -toShooterY));
        int half = (arcTiles - 1) / 2;
        for (int k = -half; k <= arcTiles - 1 - half; k++)
        {
            if (_ring[(behind + k + _ring.Length) % _ring.Length] == (dx, dy))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The step ticks of <paramref name="entity"/> walking at <paramref name="stepTicks"/>: slower by <see cref="MantletDef.PushSpeedPermille"/>
    /// while it pushes a mantlet (a fighter of the mantlet's side, no engine, next to a mantlet that walks); unchanged otherwise.
    /// </summary>
    public static int PushStepTicks(Simulation sim, GameWorld world, EntityId entity, int stepTicks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (sim.Content.Siege.Mantlet is not { } rules || !world.Combatants.TryGet(entity, out Combatant c) || !sim.Positions.TryGet(entity, out Position at))
        {
            return stepTicks;
        }

        List<(EntityId Entity, int Tile, byte Faction)> mantlets = Of(sim, world);
        if (mantlets.Count == 0 || sim.Content.Get(c.Unit) is not UnitDef { Engine: null })
        {
            return stepTicks;
        }

        int size = world.Size;
        foreach ((EntityId mantlet, int tile, byte faction) in mantlets)
        {
            if (faction == c.Faction && AgentMovement.Distance(at.TileX, at.TileY, tile % size, tile / size) <= 1
                && world.Movers.TryGet(mantlet, out Mover mover) && mover.IsMoving)
            {
                return (int)Math.Min(int.MaxValue, ((long)stepTicks * 1000) / rules.PushSpeedPermille);
            }
        }

        return stepTicks;
    }

    // The living mantlets of this tick on the map (entity, tile, faction), in entity order.
    private static List<(EntityId Entity, int Tile, byte Faction)> Of(Simulation sim, GameWorld world)
    {
        Gathered gathered = _gathered.GetValue(world, _ => new Gathered());
        if (gathered.Tick == sim.Tick && gathered.Content == sim.Content)
        {
            return gathered.Mantlets;
        }

        gathered.Tick = sim.Tick;
        gathered.Content = sim.Content;
        gathered.Mantlets.Clear();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        int size = world.Size;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && sim.Content.Get(c.Unit) is UnitDef { Engine: Kind } && sim.Positions.TryGet(owners[i], out Position p)
                && (uint)p.TileX < (uint)size && (uint)p.TileY < (uint)size)
            {
                gathered.Mantlets.Add((owners[i], (p.TileY * size) + p.TileX, c.Faction));
            }
        }

        return gathered.Mantlets;
    }

    private sealed class Gathered
    {
        public long Tick { get; set; } = -1;

        public ContentCatalog? Content { get; set; }

        public List<(EntityId Entity, int Tile, byte Faction)> Mantlets { get; } = [];
    }
}
