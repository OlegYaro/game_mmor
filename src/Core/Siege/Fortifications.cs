using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// Gates and halls that can be broken (ADR 0014 a, b; <c>docs/research/siege-walls.md</c>, «Ворота и пролом», «Прочность
/// после боя»; slice C4): their <see cref="Durability"/>, the blows of fighters stopped in front of a whole enemy gate, the
/// breach at 0 and the restoration after <see cref="SiegeBalanceDef.GateRestoreTicks"/> without damage.
/// </summary>
/// <remarks>
/// <para>Walls and towers were not damaged in the MVP (FR-WAR-12, question 12): only gates and a camp's hall had a
/// <see cref="Durability"/>. Wave 4a (Б14, 03_combat_design §6.2): with <see cref="SiegeBalanceDef.WallDurability"/> they keep one too, only
/// the catapult's stones harm them (<see cref="Engines.EngineRules"/>); at 0 a wall or a tower is a breach (<see cref="WallTileKind.Breach"/>)
/// for both sides and grows whole like a gate. A gate gets full health when its construction or upgrade is done. At 0 it is a breach:
/// passable for everyone (its path cost drops to the base) until restored. There are no siege engines: a ram is a
/// fighter that strikes only structures, with its counter against them.</para>
/// <para>A blow on a gate uses the fight's formula (<see cref="DamageFormula"/>, a roll of the <c>combat</c> stream) with the
/// gate's Defense and, since iteration 2 (Б19, ADR 0033), the counter of the unit's attack tag against
/// <see cref="CountersDef.StructureTag"/> inside the clamp (<c>combat.json counters</c>; 0: no harm). Restoration needs no work and no
/// materials (no wear and repair, P-12); a broken gate stands again only when nobody stands on its tiles.</para>
/// </remarks>
public static class Fortifications
{
    /// <summary>Log category of the fortifications.</summary>
    public const string LogCategory = "siege";

    /// <summary>
    /// The highest health of building <paramref name="building"/> (its working level's <see cref="DefenseDef.Hp"/>, with the charter's share for
    /// the player's walls and towers, <see cref="FullHp"/>); 0 when it has none.
    /// </summary>
    public static int MaxHp(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Buildings.TryGet(building, out Building b) && SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is { } defense
            ? FullHp(sim, b, defense)
            : 0;
    }

    /// <summary>
    /// The full health of <paramref name="building"/> with the fortification <paramref name="defense"/>: its <see cref="DefenseDef.Hp"/>, and for a
    /// wall or a tower of the player the thousandths of the charter in force on top (wave 4b, Г2, <see cref="Buildings.CharterRules"/>).
    /// </summary>
    public static int FullHp(Simulation sim, in Building building, DefenseDef defense)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(defense);
        string? kind = building.Settlement != Building.PlayerSettlement ? null
            : defense.Kind switch { "wall" => CharterEffects.WallHpPermille, "tower" => CharterEffects.TowerHpPermille, _ => null };
        int permille = kind is null ? 0 : Math.Max(0, Buildings.CharterRules.Effect(sim, kind));
        return defense.Hp + (int)((long)defense.Hp * permille / 1000);
    }

    /// <summary>
    /// Deals <paramref name="amount"/> damage to gate (or hall) <paramref name="building"/> and returns the damage dealt (at most
    /// the health left; 0 without a <see cref="Durability"/>). At 0 a gate is broken (<see cref="CombatEventKind.GateBroken"/>).
    /// </summary>
    public static int Damage(Simulation sim, EntityId building, int amount, EntityId source)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (amount <= 0 || sim.World is not { } world || !world.Durabilities.Has(building))
        {
            return 0;
        }

        ref Durability d = ref world.Durabilities.Get(building);
        int dealt = Math.Min(amount, d.Hp);
        d = d with { Hp = d.Hp - dealt, LastDamageTick = sim.Tick };
        if (dealt > 0 && d.Hp == 0)
        {
            Building b = world.Buildings.Get(building);
            BuildingDef def = Construction.DefOf(sim.Content, b);

            // Wave 5b-1: a gate of another settlement (broken by the player's storm) says so. Iteration 2 (Б14 contract, 3b-1): a wall or a
            // tower broken through, once the data gives them a durability, is a breach.
            CombatEventKind kind = def.Levels[0].Defense?.Kind is "wall" or "tower" ? CombatEventKind.WallBreached : CombatEventKind.GateBroken;
            if (kind == CombatEventKind.WallBreached)
            {
                world.Walls.MarkDirty(); // wave 4a: the breach is ground both sides walk through
            }

            world.AddCombatEvent(sim.Tick, kind, building, source, def.Id, b.Settlement == Building.PlayerSettlement ? string.Empty : "enemy", b.X, b.Y);
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{building} at {x},{y} is broken (by {source})",
                LogField.Of("building", building.ToString()), LogField.Of("x", b.X), LogField.Of("y", b.Y), LogField.Of("source", source.ToString()));
        }

        return dealt;
    }

    /// <summary>
    /// A fighter stopped in front of a whole gate of the other side (the next step of its path, or the gate its objective
    /// order names, next to it) strikes it when its cooldown allows. True when the fighter is at such a gate (it then neither
    /// chases nor walks back this tick), whether or not it struck.
    /// </summary>
    internal static bool TryStrikeGate(Simulation sim, GameWorld world, EntityId self, Span<Combatant> values, int slot, in FighterStats stats, int ownTile)
    {
        SiegeHooks hooks = world.Walls;
        WallLayer layer = hooks.Layer;
        if (stats.IsRanged)
        {
            return false;
        }

        Combatant c = values[slot];
        PathSide side = PathSides.Of(c.Faction);
        EntityId gate = layer.GateTiles == 0 ? EntityId.None : GateInFront(world, layer, self, side, ownTile);
        if (gate == EntityId.None && world.Durabilities.Count > 0)
        {
            // Slice C6: a camp's hall that the fighter's objective names is struck the same way.
            gate = Raids.PlunderRules.HallInFront(sim, world, self, side, ownTile);
        }

        if (gate == EntityId.None)
        {
            return false;
        }

        if (c.Cooldown > 0 || hooks.IsClimbing(self))
        {
            return true;
        }

        UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
        values[slot] = c with { Cooldown = stats.CooldownTicks };
        int counter = Engines.EngineRules.BuildingCounterPermille(sim.Content.Combat, unit, hooks.DefenseOf(gate)?.Kind); // wave 4a: a gate is the «gate» column
        if (counter <= 0)
        {
            return true; // Б19: the counters table says this blow does not harm a building (a wolf, a peasant's fist)
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Combat];
        int roll = DamageFormula.Roll(rng, stats.DamageMin, stats.DamageMax);
        int defense = hooks.DefenseOf(gate)?.Defense ?? 0;
        int dealt = Damage(sim, gate, DamageFormula.Damage(sim.Content.Combat, roll, stats.Attack, defense, counter), self);
        sim.CombatFeed.Write(new CombatHit(0, sim.Tick, unit.Engine == "ram" ? HitKind.Ram : HitKind.Melee, self, EntityId.None, gate, CombatRules.Short(dealt),
            CombatRules.Short(stats.DamageMin), CombatRules.Short(stats.DamageMax), dealt > 0 && !hooks.IsWhole(gate), ownTile, GateTileNear(world, layer, gate, ownTile), 0));
        return true;
    }

    /// <summary>
    /// The fighters of <paramref name="faction"/> that defend within <paramref name="radius"/> tiles (Chebyshev) of
    /// <paramref name="tile"/> (iteration 2, Б5, 03_combat_design §7.3 S8: «нет защитников» is counted at a front, not on the whole map;
    /// <c>assault.json frontDefenderTiles</c>): alive, on the map, not down or sheltered, a unit that neither flees nor only breaks
    /// buildings, a villager only when called to arms. The commander of the assault reads it per front.
    /// </summary>
    public static int DefendersNear(Simulation sim, int tile, byte faction, int radius) => DefendersNear(sim, tile, faction, radius, out _);

    /// <summary>
    /// <see cref="DefendersNear(Simulation, int, byte, int)"/> with their power (the sum of <see cref="UnitDef.Power"/>), which the commander
    /// of the assault weighs against its own (iteration 2, Б4, step 3a-2).
    /// </summary>
    public static int DefendersNear(Simulation sim, int tile, byte faction, int radius, out int power)
    {
        ArgumentNullException.ThrowIfNull(sim);
        power = 0;
        if (sim.World is not { } world || tile < 0 || tile >= world.Size * world.Size)
        {
            return 0;
        }

        int x = tile % world.Size;
        int y = tile / world.Size;
        int count = 0;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction == faction && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && sim.Positions.TryGet(owners[i], out Position p) && AgentMovement.Distance(x, y, p.TileX, p.TileY) <= radius
                && sim.Content.Get<UnitDef>(c.Unit) is { Flees: false, StructuresOnly: false }
                && (!Combatants.IsVillager(sim, owners[i]) || Battle.BattleRules.City(sim).IsCalledToArms(owners[i])))
            {
                count++;
                power += Assault.AssaultTactics.PowerOf(sim.Content, sim.Content.Get<UnitDef>(c.Unit));
            }
        }

        return count;
    }

    // The tile of `gate` next to `ownTile` (the one struck), or -1.
    private static int GateTileNear(GameWorld world, WallLayer layer, EntityId gate, int ownTile)
    {
        int size = world.Size;
        for (int d = 0; d < PassabilityGrid.DirectionCount; d++)
        {
            int x = (ownTile % size) + PassabilityGrid.DirectionX(d);
            int y = (ownTile / size) + PassabilityGrid.DirectionY(d);
            if ((uint)x < (uint)size && (uint)y < (uint)size && layer.TryGetGate((y * size) + x, out EntityId near, out _) && near == gate)
            {
                return (y * size) + x;
            }
        }

        return -1;
    }

    /// <summary>
    /// A gate whose construction or upgrade is done gets full health (gates and halls; also walls and towers when
    /// <see cref="SiegeBalanceDef.WallDurability"/> is on, frame K-2).
    /// </summary>
    internal static void OnCompleted(Simulation sim, GameWorld world, EntityId building, BuildingLevelDef level)
    {
        if (level.Defense is { Hp: > 0 } defense && KeepsDurability(sim.Content, defense))
        {
            world.Durabilities.Set(building, new Durability(FullHp(sim, world.Buildings.Get(building), defense), Durability.NeverDamaged));
        }
    }

    /// <summary>
    /// Gives the finished fortification <paramref name="building"/> the full health of its working level when it keeps one (a gate, a
    /// hall) and has none yet: for tools that put finished buildings straight into the world (the game's screenshots and smoke checks,
    /// wave 5b-1). True when it has one afterwards.
    /// </summary>
    public static bool EnsureDurability(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || SiegeHooks.WorkingLevel(sim.Content, b) is not { } level)
        {
            return false;
        }

        if (!world.Durabilities.Has(building))
        {
            OnCompleted(sim, world, building, level);
        }

        return world.Durabilities.Has(building);
    }

    /// <summary>
    /// Called after a load (frame K-2, 06_siege_research §6.2 п. 3): with <see cref="SiegeBalanceDef.WallDurability"/> on, every
    /// finished wall and tower without a durability (built while it was off, or before format v23) gets one at full health of
    /// its working level, in entity order. Nothing while it is off (today).
    /// </summary>
    internal static void AfterLoad(Simulation sim)
    {
        if (!sim.Content.Siege.WallDurability || sim.World is not { } world)
        {
            return;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (SiegeHooks.WorkingLevel(sim.Content, buildings[i])?.Defense is { Hp: > 0, Kind: "wall" or "tower" } defense && !world.Durabilities.Has(owners[i]))
            {
                world.Durabilities.Add(owners[i], new Durability(defense.Hp, Durability.NeverDamaged));
            }
        }
    }

    // Gates and halls always keep their health; walls and towers only with the data's wall durability (frame K-2).
    private static bool KeepsDurability(ContentCatalog content, DefenseDef defense) =>
        defense.Kind is "gate" or "hall" || (content.Siege.WallDurability && defense.Kind is "wall" or "tower");

    /// <summary>
    /// Restores every damaged gate whose last damage is <see cref="SiegeBalanceDef.GateRestoreTicks"/> ago (a broken one only
    /// when nobody stands on its tiles). Part of the construction system, every tick; nothing to do without gates.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Durabilities.Count == 0)
        {
            return;
        }

        int restoreTicks = sim.Content.Siege.GateRestoreTicks;
        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        Span<Durability> values = world.Durabilities.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Durability d = values[i];
            // Wave 4a (Б14): a wall or a tower broken by stones grows whole the same way (no repair, OD-A10).
            if (d.LastDamageTick == Durability.NeverDamaged || sim.Tick - d.LastDamageTick < restoreTicks
                || !world.Buildings.TryGet(owners[i], out Building b) || SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is not { Kind: "gate" or "wall" or "tower" } defense
                || d.Hp >= FullHp(sim, b, defense))
            {
                continue;
            }

            if ((d.Hp == 0 && IsStoodOn(sim, world, b)) || Raids.PlayerRaidRules.IsTargeted(world, b.Settlement))
            {
                continue; // slice C6: a camp's gate stays broken while the player's raid is at it
            }

            if (d.Hp == 0 && defense.Kind is "wall" or "tower")
            {
                world.Walls.MarkDirty(); // the breach is a wall again
            }

            values[i] = d with { Hp = FullHp(sim, b, defense) };
            world.AddCombatEvent(sim.Tick, CombatEventKind.GateRestored, owners[i], EntityId.None, Construction.DefOf(sim.Content, b).Id, string.Empty, b.X, b.Y);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{building} at {x},{y} is whole again",
                LogField.Of("building", owners[i].ToString()), LogField.Of("x", b.X), LogField.Of("y", b.Y));
        }
    }

    // The whole enemy gate a fighter stands in front of: the next tile of its path, else the gate of its objective order next to it.
    private static EntityId GateInFront(GameWorld world, WallLayer layer, EntityId self, PathSide side, int ownTile)
    {
        int size = world.Size;
        if (world.Movers.TryGet(self, out Mover mover) && mover.IsMoving && mover.StepProgress == 0)
        {
            int next = mover.NextTile;
            if (next >= 0 && layer.TryGetGate(next, out EntityId gate, out PathSide gateSide) && world.Walls.Bars(side, gate, gateSide))
            {
                return gate;
            }
        }

        if (world.CombatOrders.TryGet(self, out CombatOrder order) && order.Kind == CombatOrderKind.Objective && order.Tile >= 0
            && layer.TryGetGate(order.Tile, out EntityId target, out PathSide targetSide) && world.Walls.Bars(side, target, targetSide))
        {
            // Б1 (03 §16 п. 14, крит. М1): only from straight in front: a gate of two tiles has a front of two (one a tile), the
            // corners next to the wall do not strike it.
            for (int d = 0; d < 4; d++)
            {
                int x = (ownTile % size) + PassabilityGrid.DirectionX(d);
                int y = (ownTile / size) + PassabilityGrid.DirectionY(d);
                if ((uint)x < (uint)size && (uint)y < (uint)size && layer.TryGetGate((y * size) + x, out EntityId near, out _) && near == target)
                {
                    return target;
                }
            }
        }

        return EntityId.None;
    }

    // True when a walker or a fighter stands on a tile of the building's footprint.
    private static bool IsStoodOn(Simulation sim, GameWorld world, Building b)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        foreach (EntityId entity in world.Movers.Entities)
        {
            if (sim.Positions.TryGet(entity, out Position p) && p.TileX >= b.X && p.TileX < b.X + width && p.TileY >= b.Y && p.TileY < b.Y + height)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Placement rules of the fortifications (slice C4), part of <see cref="Construction.CheckPlacement"/>: wall stairs stand
/// next to a wall or a tower (a straight neighbour of the footprint), a gate continues a wall line (a wall or a tower at
/// one of its two ends along its length). Walls and towers may stand anywhere the common rules allow; a wall line is
/// placed tile by tile.
/// </summary>
internal static class FortificationPlacement
{
    /// <summary><see cref="BuildResult.Ok"/>, <see cref="BuildResult.NotNextToWall"/> or <see cref="BuildResult.NotInWallLine"/>.</summary>
    public static BuildResult Check(Simulation sim, BuildingDef def, int x, int y, int width, int height, EntityId moving)
    {
        string? kind = def.Levels[0].Defense?.Kind;
        if (kind is not ("stairs" or "gate"))
        {
            return BuildResult.Ok;
        }

        GameWorld world = sim.World!;
        if (kind == "stairs")
        {
            for (int ty = y; ty < y + height; ty++)
            {
                for (int tx = x; tx < x + width; tx++)
                {
                    for (int d = 0; d < 4; d++)
                    {
                        if (IsWallAt(sim, world, tx + PassabilityGrid.DirectionX(d), ty + PassabilityGrid.DirectionY(d), moving))
                        {
                            return BuildResult.Ok;
                        }
                    }
                }
            }

            return BuildResult.NotNextToWall;
        }

        bool horizontal = width >= height;
        for (int i = 0; i < (horizontal ? height : width); i++)
        {
            bool before = horizontal ? IsWallAt(sim, world, x - 1, y + i, moving) : IsWallAt(sim, world, x + i, y - 1, moving);
            bool after = horizontal ? IsWallAt(sim, world, x + width, y + i, moving) : IsWallAt(sim, world, x + i, y + height, moving);
            if (before || after)
            {
                return BuildResult.Ok;
            }
        }

        return BuildResult.NotInWallLine;
    }

    // True when (x, y) belongs to a wall or a tower of the player's settlement (in any state), other than the one moved.
    private static bool IsWallAt(Simulation sim, GameWorld world, int x, int y, EntityId moving)
    {
        if ((uint)x >= (uint)world.Size || (uint)y >= (uint)world.Size)
        {
            return false;
        }

        EntityId owner = world.Tiles.GetOccupant(x, y);
        return owner != EntityId.None && owner != moving && world.Buildings.TryGet(owner, out Building b) && b.Settlement == Building.PlayerSettlement
            && Construction.DefOf(sim.Content, b).Levels[0].Defense?.Kind is "wall" or "tower";
    }
}
