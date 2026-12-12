using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// Assault ladders (ADR 0014 a, <c>docs/research/siege-walls.md</c>, «Укрытие, высота, лестница»; slice C4). A ladder is an
/// entity with a <see cref="Position"/> on the ground tile at the wall's foot and a <see cref="Ladder"/>; while it stands
/// (<see cref="LadderState.Up"/>) that tile is raised one step, a ramp from the ground onto the wall top, for both sides.
/// </summary>
/// <remarks>
/// <para>Setting up: a fighter of a unit that <see cref="UnitDef.PlacesLadders"/> standing on a free ground tile next to an
/// enemy wall (<see cref="TryPlace"/>) starts a ladder; it stands after <see cref="SiegeBalanceDef.LadderPlaceTicks"/>.
/// Ladders keep <see cref="SiegeBalanceDef.LadderSpacingTiles"/> apart. On the foot tile a fighter climbs: the step costs
/// <see cref="SiegeBalanceDef.ClimbStepPermille"/> (×4), it does not strike and its Defense is lower
/// (<see cref="ISiegeHooks.IsClimbing"/>).</para>
/// <para>Pushing off: a defender (the other side) on a wall top next to the foot pushes while it stands there; it can start
/// only while nobody is on the ladder, and after <see cref="SiegeBalanceDef.PushTicks"/> ticks the ladder falls. A ladder
/// whose health reaches 0 (<see cref="Damage"/>) falls too. Whoever stands on the foot of a falling ladder takes
/// <see cref="SiegeBalanceDef.FallDamagePermille"/> of its maximum health. No random roll anywhere.</para>
/// <para>The countdowns run in the construction system (<see cref="Update"/>), every tick while ladders exist.</para>
/// </remarks>
public static class LadderRules
{
    /// <summary>
    /// The ground tile to set a ladder against wall tile <paramref name="wallTile"/> from: of the four straight neighbours,
    /// a free passable ground tile (no fortification, no ladder) farther from the settlement center
    /// (<paramref name="centerX"/>, <paramref name="centerY"/>) than the wall, whose ground lets a one-step ramp reach the wall
    /// top; the farthest (then the first of E, S, W, N). -1 when there is none.
    /// </summary>
    public static int FootTileOf(Simulation sim, int wallTile, int centerX, int centerY)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        int size = world.Size;
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        WallLayer layer = world.Walls.Layer;
        int wx = wallTile % size;
        int wy = wallTile / size;
        long wallDistance = Distance2(wx, wy, centerX, centerY);
        int best = -1;
        long bestDistance = -1;
        for (int d = 0; d < 4; d++)
        {
            int x = wx + PassabilityGrid.DirectionX(d);
            int y = wy + PassabilityGrid.DirectionY(d);
            if (!CanBeFoot(grid, layer, x, y, wx, wy))
            {
                continue;
            }

            long distance = Distance2(x, y, centerX, centerY);
            if (distance > wallDistance && distance > bestDistance)
            {
                best = (y * size) + x;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// <see cref="FootTileOf(Simulation, int, int, int)"/> with the center of the settlement the wall at
    /// <paramref name="wallTile"/> belongs to; -1 when the tile is no wall of a settlement with a center.
    /// </summary>
    public static int FootTileOf(Simulation sim, int wallTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        WallTile wall = world.Walls.Layer.At(wallTile);
        return wall.Kind is WallTileKind.Wall or WallTileKind.Tower
            && SiegeHooks.TryCenterOf(sim, world.Walls.SettlementOf(wall.Owner), out int cx, out int cy)
            ? FootTileOf(sim, wallTile, cx, cy)
            : -1;
    }

    /// <summary>
    /// <paramref name="carrier"/> starts setting up a ladder against wall tile <paramref name="wallTile"/> from the tile it
    /// stands on (see the class remarks) and the ladder entity is returned; at once, not through the buffer, so the caller
    /// must not be iterating the positions or the ladders. <see cref="EntityId.None"/> (logged) when the carrier cannot.
    /// </summary>
    public static EntityId TryPlace(Simulation sim, EntityId carrier, int wallTile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        string? refusal = CheckPlace(sim, carrier, wallTile, out int foot);
        if (refusal is not null)
        {
            sim.Log.Write(sim.Tick, LogLevel.Debug, Fortifications.LogCategory, "{carrier} sets no ladder at {wall}: {reason}",
                LogField.Of("carrier", carrier.ToString()), LogField.Of("wall", wallTile), LogField.Of("reason", refusal));
            return EntityId.None;
        }

        GameWorld world = sim.World!;
        int size = world.Size;
        int party = world.PartyMembers.TryGet(carrier, out PartyMember member) ? member.Party : 0;
        EntityId ladder = sim.Entities.Create();
        sim.Positions.Add(ladder, Simulation.TileCenter(foot % size, foot / size));
        world.Ladders.Add(ladder, new Ladder(wallTile, foot, sim.Content.Siege.LadderHp, party, LadderState.Placing, 0));
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "{carrier} sets up ladder {ladder} at {x},{y}",
            LogField.Of("carrier", carrier.ToString()), LogField.Of("ladder", ladder.ToString()), LogField.Of("x", foot % size), LogField.Of("y", foot / size));
        return ladder;
    }

    /// <summary>
    /// Step 4, wave 4.12 (A3-09): a siege tower of <paramref name="party"/> at <paramref name="foot"/> lays a ladder against <paramref name="wallTile"/>: it
    /// stands at once (no carrier, no set-up, no spacing); the caller refreshes the wall layer. At once, not through the buffer, as <see cref="TryPlace"/>.
    /// </summary>
    internal static EntityId RaiseBridge(Simulation sim, int wallTile, int foot, int party)
    {
        GameWorld world = sim.World!;
        int size = world.Size;
        EntityId ladder = sim.Entities.Create();
        sim.Positions.Add(ladder, Simulation.TileCenter(foot % size, foot / size));
        world.Ladders.Add(ladder, new Ladder(wallTile, foot, sim.Content.Siege.LadderHp, party, LadderState.Up, 0));
        world.AddCombatEvent(sim.Tick, CombatEventKind.LadderPlaced, ladder, EntityId.None, string.Empty, "player", foot % size, foot / size);
        return ladder;
    }

    /// <summary>Why <paramref name="carrier"/> cannot set a ladder against <paramref name="wallTile"/> now, or null when it can (<paramref name="foot"/> is then its tile).</summary>
    public static string? CheckPlace(Simulation sim, EntityId carrier, int wallTile, out int foot)
    {
        ArgumentNullException.ThrowIfNull(sim);
        foot = -1;
        if (sim.World is not { } world || !CombatRules.IsAlive(sim, carrier) || !sim.Positions.TryGet(carrier, out Position p))
        {
            return "no_fighter";
        }

        Combatant c = world.Combatants.Get(carrier);
        if (sim.Content.Get(c.Unit) is not UnitDef { PlacesLadders: true })
        {
            return "no_ladder_carrier";
        }

        int size = world.Size;
        if (wallTile < 0 || wallTile >= size * size || (uint)p.TileX >= (uint)size || (uint)p.TileY >= (uint)size)
        {
            return "off_map";
        }

        WallLayer layer = world.Walls.Layer;
        WallTile wall = layer.At(wallTile);
        if (wall.Kind is not (WallTileKind.Wall or WallTileKind.Tower) || wall.Raise < 2)
        {
            return "not_a_wall";
        }

        if (wall.Side == PathSides.Of(c.Faction))
        {
            return "own_wall";
        }

        int wx = wallTile % size;
        int wy = wallTile / size;
        if (Math.Abs(p.TileX - wx) + Math.Abs(p.TileY - wy) != 1)
        {
            return "not_at_the_wall";
        }

        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        if (!CanBeFoot(grid, layer, p.TileX, p.TileY, wx, wy))
        {
            return "no_ground";
        }

        int spacing = sim.Content.Siege.LadderSpacingTiles;
        foreach (Ladder other in world.Ladders.Values)
        {
            if (AgentMovement.Distance(other.FootTile % size, other.FootTile / size, p.TileX, p.TileY) < spacing)
            {
                return "too_close";
            }
        }

        foot = (p.TileY * size) + p.TileX;
        return null;
    }

    /// <summary>Deals <paramref name="amount"/> damage to ladder <paramref name="ladder"/>; at 0 it falls in the next construction tick. Returns the damage dealt.</summary>
    public static int Damage(Simulation sim, EntityId ladder, int amount)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (amount <= 0 || sim.World is not { } world || !world.Ladders.Has(ladder))
        {
            return 0;
        }

        ref Ladder l = ref world.Ladders.Get(ladder);
        int dealt = Math.Min(amount, l.Hp);
        l = l with { Hp = l.Hp - dealt };
        return dealt;
    }

    /// <summary>Placing counts up, standing ladders are pushed or fall (see the class remarks); in ladder entity order.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Ladders.Count == 0)
        {
            return;
        }

        SiegeBalanceDef balance = sim.Content.Siege;
        List<(EntityId Ladder, Ladder Value, CombatEventKind Kind)>? fallen = null;
        bool changed = false;
        ReadOnlySpan<EntityId> owners = world.Ladders.Entities;
        Span<Ladder> values = world.Ladders.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Ladder l = values[i];
            PathSide attackers = SideOf(world, l);
            if (l.Hp <= 0)
            {
                (fallen ??= []).Add((owners[i], l, CombatEventKind.LadderPushed));
                continue;
            }

            if (l.State == LadderState.Placing)
            {
                l = l.StateTicks + 1 >= balance.LadderPlaceTicks ? l with { State = LadderState.Up, StateTicks = 0 } : l with { StateTicks = l.StateTicks + 1 };
                values[i] = l;
                if (l.State == LadderState.Up)
                {
                    changed = true;
                    // Wave 5b-1: the player's own ladder says so (the game tells «наши лезут» from «враг у стен»).
                    world.AddCombatEvent(sim.Tick, CombatEventKind.LadderPlaced, owners[i], EntityId.None, string.Empty, attackers == PathSide.Player ? "player" : string.Empty,
                        l.FootTile % world.Size, l.FootTile / world.Size);
                }

                continue;
            }

            // Step 4, wave 4.12 (A3-09): a living siege tower's ladder is not pushed off.
            bool defender = HasDefenderNextTo(sim, world, l.FootTile, attackers) && !Raids.SiegePlatformRules.IsBridge(world, owners[i]);
            if (!defender || (l.StateTicks == 0 && IsOccupied(sim, world, l.FootTile)))
            {
                values[i] = l with { StateTicks = 0 };
                continue;
            }

            values[i] = l with { StateTicks = l.StateTicks + 1 };
            if (l.StateTicks + 1 >= balance.PushTicks)
            {
                (fallen ??= []).Add((owners[i], l, CombatEventKind.LadderPushed));
            }
        }

        if (fallen is not null)
        {
            foreach ((EntityId ladder, Ladder value, CombatEventKind kind) in fallen)
            {
                Fall(sim, world, ladder, value, kind, balance);
            }

            changed = true;
        }

        if (changed)
        {
            world.Walls.Refresh(sim);
        }
    }

    // The ladder goes: whoever stands on its foot falls, the entity is destroyed (the caller refreshes the layer).
    private static void Fall(Simulation sim, GameWorld world, EntityId ladder, Ladder value, CombatEventKind kind, SiegeBalanceDef balance)
    {
        int size = world.Size;
        int fx = value.FootTile % size;
        int fy = value.FootTile / size;
        var victims = new List<EntityId>();
        if (value.State == LadderState.Up)
        {
            ReadOnlySpan<EntityId> fighters = world.Combatants.Entities;
            for (int i = 0; i < fighters.Length; i++)
            {
                if (CombatRules.IsAlive(sim, fighters[i]) && sim.Positions.TryGet(fighters[i], out Position p) && p.TileX == fx && p.TileY == fy)
                {
                    victims.Add(fighters[i]);
                }
            }
        }

        sim.Entities.Destroy(ladder);
        world.AddCombatEvent(sim.Tick, kind, ladder, EntityId.None, string.Empty, value.Hp <= 0 ? "broken" : "pushed", fx, fy);
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "Ladder {ladder} at {x},{y} falls ({reason}), {count} fall with it",
            LogField.Of("ladder", ladder.ToString()), LogField.Of("x", fx), LogField.Of("y", fy), LogField.Of("reason", value.Hp <= 0 ? "broken" : "pushed"),
            LogField.Of("count", victims.Count));
        foreach (EntityId victim in victims)
        {
            int damage = Math.Max(1, (int)((long)Combatants.MaxHp(sim, victim) * balance.FallDamagePermille / DamageFormula.PermilleBase));
            CombatRules.Hit(sim, HitKind.Fall, EntityId.None, victim, damage, damage, damage, value.FootTile);
        }
    }

    // The side that set the ladder up: its party's faction; a ladder without a party (wave 5b-1: the player's fighters set ladders
    // outside a raid too) belongs to the side the wall is not of, else to the AI side.
    private static PathSide SideOf(GameWorld world, Ladder ladder)
    {
        foreach (Factions.PartyRecord party in world.Factions.Parties)
        {
            if (party.Id == ladder.Party)
            {
                return PathSides.Of(party.Faction);
            }
        }

        WallTile wall = world.Walls.Layer.At(ladder.WallTile);
        return wall.Kind is WallTileKind.Wall or WallTileKind.Tower && wall.Side == PathSide.Ai ? PathSide.Player : PathSide.Ai;
    }

    private static bool HasDefenderNextTo(Simulation sim, GameWorld world, int foot, PathSide attackers)
    {
        int size = world.Size;
        int fx = foot % size;
        int fy = foot / size;
        WallLayer layer = world.Walls.Layer;
        ReadOnlySpan<EntityId> fighters = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < fighters.Length; i++)
        {
            Combatant c = values[i];
            if (PathSides.Of(c.Faction) == attackers || c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
                || !sim.Positions.TryGet(fighters[i], out Position p) || AgentMovement.Distance(p.TileX, p.TileY, fx, fy) != 1
                || layer.RaiseAt(p.TileX, p.TileY) < 2)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool IsOccupied(Simulation sim, GameWorld world, int foot)
    {
        int size = world.Size;
        foreach (EntityId fighter in world.Combatants.Entities)
        {
            if (CombatRules.IsAlive(sim, fighter) && sim.Positions.TryGet(fighter, out Position p) && (p.TileY * size) + p.TileX == foot)
            {
                return true;
            }
        }

        return false;
    }

    // A free passable ground tile at (x, y) from which a one-step ramp reaches the top of the wall at (wx, wy).
    private static bool CanBeFoot(PassabilityGrid grid, WallLayer layer, int x, int y, int wx, int wy)
    {
        if (!grid.Contains(x, y) || !grid.IsPassable(x, y) || layer.At((y * grid.Size) + x).Kind != WallTileKind.None || grid.RaiseAt(x, y) != 0)
        {
            return false;
        }

        int top = grid.HeightAt(wx, wy);
        int ramp = grid.HeightAt(x, y) + 1;
        return top >= 0 && Math.Abs(top - ramp) <= PassabilityGrid.MaxClimb;
    }

    private static long Distance2(int ax, int ay, int bx, int by) => ((long)(ax - bx) * (ax - bx)) + ((long)(ay - by) * (ay - by));
}
