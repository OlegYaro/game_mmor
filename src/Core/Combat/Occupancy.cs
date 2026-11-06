using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// Who stands where in the fight (iteration 2, Б1, 03_combat_design §3.2 пп. 1–2, ADR 0033): one standing fighter per tile and at
/// most <see cref="CombatBalanceDef.MaxMeleePerTarget"/> melee fighters at one target. Derived state, rebuilt by the fight every tick
/// in ascending entity order; never saved or hashed (everything here follows from the positions, the movers and the targets).
/// </summary>
/// <remarks>
/// <para><b>Standing.</b> A fighter stands on its tile when its mover is idle or waits there (a step not begun: in front of a gate,
/// a ladder held from above). Walking through a tile is free; only standing is one to a tile, and the tile belongs to the
/// standing fighter of the lowest entity index (a siege engine before any fighter; a carrier setting up its ladder keeps the
/// ladder's foot). A fighter that walks to a tile to stand on it (its way's goal, range 0) claims
/// it, and so does one whose way waits in front of a whole gate of the other side (the gate's front: one a tile, two at a gate
/// of two tiles); the next one looks for another tile. Civilians (a villager not called to arms), the climbers on a ladder's foot (one rung
/// at a time, they queue) and the dead take no tile.</para>
/// <para><b>Places at a target.</b> A melee fighter takes a place at its target when it stands within reach of it (first, in
/// entity order) or walks to a tile next to it (then, in entity order), up to the limit; the others look for another target.</para>
/// </remarks>
internal sealed class Occupancy
{
    private readonly Dictionary<int, EntityId> _standing = [];
    private readonly Dictionary<int, EntityId> _claimed = [];
    private readonly Dictionary<EntityId, int> _places = [];
    private readonly Dictionary<EntityId, EntityId> _placeOf = [];
    private int _maxMelee = 1;

    /// <summary>Tiles some fighter stands on (tests and the invariant).</summary>
    public int StandingCount => _standing.Count;

    /// <summary>
    /// True when <paramref name="entity"/> takes a tile in the fight: alive, not down or sheltered, on the map, no civilian (a villager
    /// only when called to arms or under an order), not climbing a ladder.
    /// </summary>
    public static bool TakesTile(Simulation sim, GameWorld world, EntityId entity, in Combatant c)
    {
        if (c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0 || !sim.Positions.TryGet(entity, out Position p)
            || (uint)p.TileX >= (uint)world.Size || (uint)p.TileY >= (uint)world.Size || sim.Content.Get<UnitDef>(c.Unit).Flees)
        {
            return false;
        }

        if (Combatants.IsVillager(sim, entity) && !world.CombatOrders.Has(entity) && world.Residents.Get(entity).State != ResidentState.Defending)
        {
            return false;
        }

        return !world.SiegeHooks.IsClimbing(entity);
    }

    /// <summary>
    /// True when <paramref name="entity"/> stands on its tile: an idle mover, or one that waits before a step it may not take now
    /// (a whole gate of the other side, a ladder held from above); a way just planned, about to set off, does not stand.
    /// </summary>
    public static bool Stands(Simulation sim, GameWorld world, EntityId entity, out int tile)
    {
        Position p = sim.Positions.Get(entity);
        tile = (p.TileY * world.Size) + p.TileX;
        if (!world.Movers.TryGet(entity, out Mover mover) || !mover.IsMoving)
        {
            return true;
        }

        return mover.StepProgress == 0 && mover.CurrentTile == tile && mover.NextTile >= 0 && p == Simulation.TileCenter(p.TileX, p.TileY)
            && !world.SiegeHooks.CanEnter(AgentMovement.SideOf(world, entity), tile, mover.NextTile);
    }

    /// <summary>Rebuilds the index from the state of the tick (see the class remarks).</summary>
    public void Build(Simulation sim, GameWorld world)
    {
        _standing.Clear();
        _claimed.Clear();
        _places.Clear();
        _placeOf.Clear();
        _maxMelee = sim.Content.Combat.MaxMeleePerTarget;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;

        // The engines first (a ram is what breaks a gate: its front is the ram's before the escort's), then everyone else.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < owners.Length; i++)
            {
                EntityId entity = owners[i];
                if ((sim.Content.Get<UnitDef>(values[i].Unit).StructuresOnly ? 0 : 1) != pass || !TakesTile(sim, world, entity, values[i]))
                {
                    continue;
                }

                if (Stands(sim, world, entity, out int tile))
                {
                    _standing.TryAdd(tile, entity);
                }

                if (world.Movers.TryGet(entity, out Mover mover) && mover.IsMoving)
                {
                    // Where it will stand: in front of the gate its way waits at, else its goal.
                    int wait = CombatRules.GateWaitTile(world, entity, mover);
                    if (wait >= 0)
                    {
                        _claimed.TryAdd(wait, entity);
                    }
                    else if (mover.GoalRange == 0)
                    {
                        _claimed.TryAdd(mover.Goal, entity);
                    }
                }
            }
        }

        // A carrier setting up its ladder keeps the foot, whoever came there after it (it would leave the ladder half set).
        ReadOnlySpan<Siege.Ladder> ladders = world.Ladders.Values;
        for (int l = 0; l < ladders.Length; l++)
        {
            if (ladders[l].State == Siege.LadderState.Placing && _standing.ContainsKey(ladders[l].FootTile))
            {
                EntityId carrier = Carrier(sim, world, ladders[l].FootTile);
                if (carrier != EntityId.None)
                {
                    _standing[ladders[l].FootTile] = carrier;
                }
            }
        }

        // The places at the targets: first who strikes from where it stands, then who walks next to its target.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < owners.Length; i++)
            {
                Combatant c = values[i];
                if (c.Target == EntityId.None || !IsMelee(sim, c) || !TakesTile(sim, world, owners[i], c) || !TargetIndex.CanFight(world.Combatants, c.Target)
                    || !sim.Positions.TryGet(c.Target, out Position t))
                {
                    continue;
                }

                bool stands = Stands(sim, world, owners[i], out int tile);
                int size = world.Size;
                if (pass == 0 && stands && AgentMovement.Distance(tile % size, tile / size, t.TileX, t.TileY) <= 1)
                {
                    TakePlace(owners[i], c.Target);
                }
                else if (pass == 1 && world.Movers.TryGet(owners[i], out Mover mover) && mover.IsMoving && mover.GoalRange == 0
                    && AgentMovement.Distance(mover.Goal % size, mover.Goal / size, t.TileX, t.TileY) <= 1)
                {
                    TakePlace(owners[i], c.Target);
                }
            }
        }
    }

    // The carrier standing on `foot` (a raid's ladder carrier or a fighter under a ladder order, lowest entity index), or None.
    private static EntityId Carrier(Simulation sim, GameWorld world, int foot)
    {
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            bool carries = (world.PartyMembers.TryGet(entity, out PartyMember member) && member.Role == PartyRole.LadderCarrier)
                || (world.CombatOrders.TryGet(entity, out CombatOrder order) && order.Kind == CombatOrderKind.Ladder);
            if (carries && TakesTile(sim, world, entity, values[i]) && Stands(sim, world, entity, out int tile) && tile == foot)
            {
                return entity;
            }
        }

        return EntityId.None;
    }

    /// <summary>The fighter standing on <paramref name="tile"/> (the lowest entity index), or <see cref="EntityId.None"/>.</summary>
    public EntityId StandingAt(int tile) => _standing.TryGetValue(tile, out EntityId entity) ? entity : EntityId.None;

    /// <summary>True when <paramref name="self"/> may stand on <paramref name="tile"/>: nobody else stands on it or walks to it.</summary>
    public bool IsFree(int tile, EntityId self) =>
        (!_standing.TryGetValue(tile, out EntityId standing) || standing == self) && (!_claimed.TryGetValue(tile, out EntityId claimant) || claimant == self);

    /// <summary><paramref name="self"/> walks to <paramref name="tile"/> to stand there: the next fighter looks for another tile.</summary>
    public void Claim(int tile, EntityId self) => _claimed[tile] = self;

    /// <summary>True when <paramref name="self"/> holds a place at <paramref name="target"/> or one is still free there.</summary>
    public bool HasPlace(EntityId self, EntityId target) =>
        (_placeOf.TryGetValue(self, out EntityId at) && at == target) || (_places.TryGetValue(target, out int taken) ? taken : 0) < _maxMelee;

    /// <summary>
    /// <paramref name="self"/> takes a place at <paramref name="target"/> (leaving the one it held at another target); false when the
    /// places there are taken.
    /// </summary>
    public bool TakePlace(EntityId self, EntityId target)
    {
        if (_placeOf.TryGetValue(self, out EntityId at))
        {
            if (at == target)
            {
                return true;
            }

            _places[at]--;
            _placeOf.Remove(self);
        }

        int taken = _places.TryGetValue(target, out int count) ? count : 0;
        if (taken >= _maxMelee)
        {
            return false;
        }

        _places[target] = taken + 1;
        _placeOf[self] = target;
        return true;
    }

    /// <summary>Melee fighters holding a place at <paramref name="target"/>.</summary>
    public int PlacesTaken(EntityId target) => _places.TryGetValue(target, out int taken) ? taken : 0;

    /// <summary>True for a fighter that strikes with a blow: not a shooter, not an engine.</summary>
    public static bool IsMelee(Simulation sim, in Combatant c) => sim.Content.Get<UnitDef>(c.Unit) is { IsRanged: false, StructuresOnly: false };

    /// <summary>
    /// The free tile next to <paramref name="targetTile"/> where <paramref name="self"/> (on <paramref name="ownTile"/>) goes to strike:
    /// passable, no ladder's foot, nobody standing on it or walking to it, reachable by <paramref name="pathfinder"/> with
    /// <paramref name="drops"/>; next to a target on a raised tile (a wall, a tower) only at its height, one step at most (a blow
    /// does not reach up or down a wall, slice C4); next to a target on the ground any height (a defender on the wall next to a
    /// raider below keeps the wall, as before). The front first: the nearest to <paramref name="ownTile"/> (Chebyshev, then squared
    /// distance), then the lower index; <paramref name="ownTile"/> itself when it is such a tile. -1 when there is none.
    /// </summary>
    public int FreePlaceNextTo(GameWorld world, EntityId self, int ownTile, int targetTile, Pathfinder pathfinder, in DropRule drops)
    {
        PassabilityGrid grid = pathfinder.Grid;
        int size = world.Size;
        int ox = ownTile % size;
        int oy = ownTile / size;
        int targetRaise = world.SiegeHooks.RaiseAt(targetTile);
        if (AgentMovement.Distance(ox, oy, targetTile % size, targetTile / size) == 1 && targetRaise == 0 && IsFree(ownTile, self))
        {
            return ownTile;
        }

        int best = -1;
        (int Chebyshev, long Squared) bestKey = (int.MaxValue, long.MaxValue);
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            int x = (targetTile % size) + PassabilityGrid.DirectionX(d);
            int y = (targetTile / size) + PassabilityGrid.DirectionY(d);
            if (!grid.Contains(x, y) || !grid.IsPassable(x, y))
            {
                continue;
            }

            int tile = (y * size) + x;
            if ((targetRaise > 0 && Math.Abs(world.SiegeHooks.RaiseAt(tile) - targetRaise) > PassabilityGrid.MaxClimb) || world.Walls.Layer.LadderAt(tile) != EntityId.None
                || !IsFree(tile, self))
            {
                continue;
            }

            (int, long) key = (AgentMovement.Distance(ox, oy, x, y), ((long)(x - ox) * (x - ox)) + ((long)(y - oy) * (y - oy)));
            if ((key.CompareTo(bestKey) < 0 || (key == bestKey && tile < best)) && (tile == ownTile || pathfinder.IsReachable(ownTile, tile, drops)))
            {
                (best, bestKey) = (tile, key);
            }
        }

        return best;
    }

    /// <summary>
    /// The free tile within <paramref name="rings"/> of <paramref name="tile"/> nearest to it (ring by ring) where <paramref name="self"/>
    /// can stand instead: passable, at the same height (a defender on the wall stays on the wall top, not the stairs), no ladder's foot, nobody standing on it or walking to it,
    /// reachable; within a ring the nearest to <paramref name="anchor"/> (its target or its post: towards its side of the fight), then
    /// the lower index. -1 when there is none.
    /// </summary>
    public int FreeTileNear(GameWorld world, EntityId self, int tile, int anchor, int rings, Pathfinder pathfinder, in DropRule drops)
    {
        PassabilityGrid grid = pathfinder.Grid;
        int size = world.Size;
        int cx = tile % size;
        int cy = tile / size;
        int ax = anchor >= 0 ? anchor % size : cx;
        int ay = anchor >= 0 ? anchor / size : cy;
        int raise = world.SiegeHooks.RaiseAt(tile);
        for (int r = 1; r <= rings; r++)
        {
            int best = -1;
            long bestDistance = long.MaxValue;
            for (int y = cy - r; y <= cy + r; y++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) != r || !grid.Contains(x, y) || !grid.IsPassable(x, y))
                    {
                        continue;
                    }

                    int candidate = (y * size) + x;
                    long distance = ((long)(x - ax) * (x - ax)) + ((long)(y - ay) * (y - ay));
                    if (distance > bestDistance || (distance == bestDistance && candidate > best)
                        || world.SiegeHooks.RaiseAt(candidate) != raise || world.Walls.Layer.LadderAt(candidate) != EntityId.None
                        || !IsFree(candidate, self) || !pathfinder.IsReachable(tile, candidate, drops))
                    {
                        continue;
                    }

                    (best, bestDistance) = (candidate, distance);
                }
            }

            if (best >= 0)
            {
                return best;
            }
        }

        return -1;
    }
}
