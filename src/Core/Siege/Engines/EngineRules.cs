using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>
/// The siege engines of wave 4a in the fight (Б14, 03_combat_design §6.2, §16 п. 5–7): the set-up of the engines that march taken apart,
/// their crew, the least reach and the shot's cost, and the catapult's stones on walls, towers and gates.
/// </summary>
/// <remarks>
/// <para><b>Set-up.</b> An engine with a <see cref="UnitDef.PackTicks"/> (the ballista, the catapult) marches packed and shoots only set up.
/// It starts setting up when it would shoot (a target in reach, its crew beside it) and stands; it is set up <see cref="UnitDef.PackTicks"/>
/// later (<see cref="CombatEventKind.EngineAssembled"/>). The moment it walks again it is packed (<see cref="CombatEventKind.EnginePacked"/>).
/// The state is <see cref="SiegeEngineState.Setups"/>.</para>
/// <para><b>Crew.</b> It shoots (and sets up) only while at least <see cref="UnitDef.CrewMin"/> fighters of its side stand next to it (Chebyshev
/// 1): alive, not down or sheltered, no engine, a unit that fights. The crew are ordinary fighters: killing them stops the engine.</para>
/// <para><b>Reach and cost.</b> It does not shoot closer than <see cref="UnitDef.MinRange"/>. A shot of the player's engine takes its
/// <see cref="EngineDef.ShotCost"/> out of the storages (the catapult's stone) and does not happen without it; a faction's engine shoots free.</para>
/// <para><b>Stones on the walls.</b> An engine whose blow harms buildings by the counters table (the catapult's <c>stone</c>; the ballista's
/// <c>bolt</c> does not) prefers a whole wall, tower or gate of a hostile settlement within its reach to any fighter
/// (<see cref="TryBombard"/>): the one its objective names, else the nearest; an attack order on a fighter (the player's
/// <c>command_attack</c>, which the shooting engines take since wave 4a) goes first. The stone lands on the building
/// (<see cref="Fortifications.Damage"/>, with the counter against <c>gate</c> for a gate and <see cref="CountersDef.StructureTag"/> for the
/// rest) and splashes the fighters around (<see cref="UnitDef.SplashTiles"/>).</para>
/// <para>Integers only; the rolls are the <c>combat</c> stream's, in the order the fight visits the fighters.</para>
/// </remarks>
public static class EngineRules
{
    /// <summary>Refusal: the engine needs its blueprint (<see cref="EngineDef.RequiresBlueprint"/>) and the player does not know it.</summary>
    public const string NoBlueprint = "no_blueprint";

    /// <summary>Refusal: the settlement has not reached the engine's <see cref="EngineDef.Era"/>.</summary>
    public const string EraTooLow = "era_too_low";

    /// <summary>The counters table's target tag of a gate (iteration 2, В4: the stone breaks walls three times as fast as gates).</summary>
    public const string GateTag = "gate";

    // The defense kinds a stone may strike (the hall is struck by the fighters of a raid that destroys the camp).
    private const string WallKind = "wall";
    private const string TowerKind = "tower";
    private const string GateKind = "gate";

    /// <summary>True when <paramref name="engine"/> is set up now: an engine without a set-up time always, a packing one once its set-up ended.</summary>
    public static bool IsSetUp(Simulation sim, EntityId engine)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(engine, out Combatant c) || sim.Content.Get(c.Unit) is not UnitDef unit)
        {
            return false;
        }

        return unit.PackTicks <= 0 || (world.Engines.TryGetSetup(engine, out EngineSetup setup) && setup.IsSetUp(sim.Tick));
    }

    /// <summary>The tick <paramref name="engine"/>'s set-up ends (the view's bar of readiness), or -1 while it is packed.</summary>
    public static long SetUpTick(GameWorld world, EntityId engine)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Engines.TryGetSetup(engine, out EngineSetup setup) ? setup.ReadyTick : -1;
    }

    /// <summary>
    /// The fighters of <paramref name="engine"/>'s side next to it (Chebyshev 1) that crew it: alive, not down or sheltered, no engine, a
    /// unit that fights.
    /// </summary>
    public static int CrewNear(Simulation sim, GameWorld world, EntityId engine)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Combatants.TryGet(engine, out Combatant self) || !sim.Positions.TryGet(engine, out Position at))
        {
            return 0;
        }

        int crew = 0;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (owners[i] != engine && c.Faction == self.Faction && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && sim.Positions.TryGet(owners[i], out Position p) && AgentMovement.Distance(at.TileX, at.TileY, p.TileX, p.TileY) <= 1
                && sim.Content.Get(c.Unit) is UnitDef { Engine: null, Flees: false, StructuresOnly: false })
            {
                crew++;
            }
        }

        return crew;
    }

    /// <summary>The engine entry of <paramref name="unitId"/> in <see cref="SiegeBalanceDef.Engines"/> (the first), or null.</summary>
    public static EngineDef? EngineOf(ContentCatalog content, string unitId)
    {
        ArgumentNullException.ThrowIfNull(content);
        foreach (EngineDef engine in content.Siege.EngineList)
        {
            if (string.Equals(engine.Unit, unitId, StringComparison.Ordinal))
            {
                return engine;
            }
        }

        return null;
    }

    /// <summary>
    /// Why the player may not order <paramref name="engine"/> now beyond the building's own checks (<see cref="SiegeWorks.WhyNotBuild"/>):
    /// <see cref="EraTooLow"/> or <see cref="NoBlueprint"/>; null when nothing stops it.
    /// </summary>
    public static string? WhyNotOrder(Simulation sim, EngineDef engine)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(engine);
        if (engine.Era is { } eraId && sim.Content.TryGet(eraId, out EraDef era) && Construction.CurrentEra(sim).Order < era.Order)
        {
            return EraTooLow;
        }

        return engine.RequiresBlueprint && !KnowsBlueprint(sim, engine.Unit) ? NoBlueprint : null;
    }

    /// <summary>True when the player knows the blueprint of the engine <paramref name="unitId"/> (<see cref="SiegeEngineState.Blueprints"/>).</summary>
    public static bool KnowsBlueprint(Simulation sim, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && sim.Content.TryGetId(unitId ?? string.Empty, out DefId unit) && world.Engines.Blueprints.Contains(unit);
    }

    /// <summary>
    /// The counter of <paramref name="attacker"/>'s blow on a building whose working level defends as <paramref name="defenseKind"/>: a gate
    /// is the <see cref="GateTag"/> column when the table has it (iteration 2, В4), everything else <see cref="CountersDef.StructureTag"/>.
    /// </summary>
    public static int BuildingCounterPermille(CombatBalanceDef balance, UnitDef attacker, string? defenseKind)
    {
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(attacker);
        CountersDef counters = balance.Counters;
        string column = string.Equals(defenseKind, GateKind, StringComparison.Ordinal) && counters.TargetTags.Contains(GateTag, StringComparer.Ordinal)
            ? GateTag
            : counters.StructureTag;
        return counters.Permille(attacker.AttackTag, column);
    }

    /// <summary>
    /// Whether the engine <paramref name="self"/> of <paramref name="unit"/> may shoot at a target <paramref name="distance"/> tiles away now
    /// (see the class remarks); a fighter that is no engine always may. Starts the set-up of a packed engine that stands with its crew.
    /// </summary>
    internal static bool MayShoot(Simulation sim, GameWorld world, EntityId self, UnitDef unit, int distance)
    {
        if (unit.Engine is null)
        {
            return true;
        }

        if (distance < unit.MinRange || (unit.CrewMin > 0 && CrewNear(sim, world, self) < unit.CrewMin))
        {
            return false;
        }

        if (unit.PackTicks > 0)
        {
            if (!world.Engines.TryGetSetup(self, out EngineSetup setup))
            {
                if (world.Movers.TryGet(self, out Mover mover) && mover.IsMoving)
                {
                    return false;
                }

                setup = new EngineSetup(self, sim.Tick + unit.PackTicks);
                world.Engines.SetSetup(setup);
                sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "{engine} sets up, ready at {tick}", LogField.Of("engine", self.ToString()),
                    LogField.Of("tick", setup.ReadyTick));
            }

            if (!setup.IsSetUp(sim.Tick))
            {
                return false;
            }
        }

        return !world.Combatants.TryGet(self, out Combatant c) || c.Faction != FactionIds.Player || EngineOf(sim.Content, unit.Id)?.ShotCost is not { Count: > 0 } cost
            || Construction.CanPay(sim, cost);
    }

    /// <summary>An engine shot: the player's pays its <see cref="EngineDef.ShotCost"/>; an <see cref="CombatEventKind.EngineFired"/> event.</summary>
    internal static void OnShot(Simulation sim, GameWorld world, EntityId self, UnitDef unit, EntityId target)
    {
        if (unit.Engine is null)
        {
            return;
        }

        if (world.Combatants.TryGet(self, out Combatant c) && c.Faction == FactionIds.Player && EngineOf(sim.Content, unit.Id)?.ShotCost is { Count: > 0 } cost)
        {
            BuildingRules.Spend(sim, cost);
        }

        Position at = sim.Positions.TryGet(self, out Position p) ? p : Position.FromTile(-1, -1);
        world.AddCombatEvent(sim.Tick, CombatEventKind.EngineFired, self, target, unit.Id, string.Empty, at.TileX, at.TileY);
    }

    /// <summary>
    /// The stones of an engine whose blow harms buildings (see the class remarks): with a whole hostile wall, tower or gate within its reach
    /// it stops, sets up and shoots at it when it may, and the fight leaves it there this tick (true); false for every other fighter or
    /// with no such building in reach.
    /// </summary>
    internal static bool TryBombard(Simulation sim, GameWorld world, EntityId self, Span<Combatant> values, int slot, in FighterStats stats, int ownTile)
    {
        // An attack order on a fighter (the player's target for the engine) goes before the walls.
        Combatant c = values[slot];
        if (!stats.IsRanged || sim.Content.Get(c.Unit) is not UnitDef { Engine: not null } unit
            || (BuildingCounterPermille(sim.Content.Combat, unit, WallKind) <= 0 && BuildingCounterPermille(sim.Content.Combat, unit, GateKind) <= 0)
            || (world.CombatOrders.TryGet(self, out CombatOrder order) && order.Kind == CombatOrderKind.Attack))
        {
            return false;
        }

        (EntityId building, int aim, int distance) = StructureTarget(sim, world, self, c, unit, stats.Range, ownTile);
        if (building == EntityId.None)
        {
            return false;
        }

        if (world.Movers.TryGet(self, out Mover mover) && mover.IsMoving)
        {
            world.Movers.Get(self) = mover.Halt();
        }

        values[slot] = c with { Target = EntityId.None };
        if (c.Cooldown > 0 || !MayShoot(sim, world, self, unit, distance))
        {
            return true;
        }

        if (Projectiles.TryFireAt(sim, world, self, building, ownTile, aim, distance, stats))
        {
            values[slot] = values[slot] with { Cooldown = stats.CooldownTicks };
            OnShot(sim, world, self, unit, building);
        }

        return true;
    }

    /// <summary>
    /// The packed engines that walk again lose their set-up (<see cref="CombatEventKind.EnginePacked"/>), the ones whose set-up ends now say
    /// so (<see cref="CombatEventKind.EngineAssembled"/>), the fallen leave the list. Part of the construction system, every tick while any
    /// engine is set up.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<EngineSetup> setups = world.Engines.SetupList;
        for (int i = 0; i < setups.Count;)
        {
            EngineSetup setup = setups[i];
            if (!sim.Entities.IsAlive(setup.Engine) || !world.Combatants.TryGet(setup.Engine, out Combatant c) || c.Hp <= 0)
            {
                setups.RemoveAt(i);
                continue;
            }

            Position at = sim.Positions.TryGet(setup.Engine, out Position p) ? p : Position.FromTile(-1, -1);
            string unitId = sim.Content.Get(c.Unit).Id;
            if ((world.Movers.TryGet(setup.Engine, out Mover mover) && mover.IsMoving) || (c.Flags & CombatantConditions.Sheltered) != 0)
            {
                setups.RemoveAt(i);
                world.AddCombatEvent(sim.Tick, CombatEventKind.EnginePacked, setup.Engine, EntityId.None, unitId, string.Empty, at.TileX, at.TileY);
                continue;
            }

            if (setup.ReadyTick == sim.Tick)
            {
                world.AddCombatEvent(sim.Tick, CombatEventKind.EngineAssembled, setup.Engine, EntityId.None, unitId, string.Empty, at.TileX, at.TileY);
            }

            i++;
        }
    }

    /// <summary>The faction whose building <paramref name="b"/> is: the player's for the player's settlement, the camp's faction; byte.MaxValue for none.</summary>
    internal static byte OwnerOf(GameWorld world, Building b) =>
        b.Settlement == Building.PlayerSettlement ? FactionIds.Player
        : StrategicSettlements.TryGet(world, b.Settlement, out SettlementRecord record) ? record.Faction : byte.MaxValue;

    // The building the engine's stone goes for, the footprint tile it aims at and the distance: the whole hostile wall, tower or gate its
    // objective names when in reach, else the nearest one in reach (ties: entity order). None without one.
    private static (EntityId Building, int Aim, int Distance) StructureTarget(Simulation sim, GameWorld world, EntityId self, in Combatant c, UnitDef unit, int range,
        int ownTile)
    {
        int size = world.Size;
        int ox = ownTile % size;
        int oy = ownTile / size;
        if (world.CombatOrders.TryGet(self, out CombatOrder order) && order.Kind == CombatOrderKind.Objective)
        {
            EntityId named = order.Target != EntityId.None ? order.Target
                : order.Tile >= 0 && order.Tile < size * size ? world.Tiles.GetOccupant(order.Tile % size, order.Tile / size) : EntityId.None;
            if (named != EntityId.None && IsTarget(sim, world, named, c.Faction, unit, out Building nb))
            {
                (int aim, int distance) = Nearest(sim, nb, ox, oy, size);
                if (distance >= unit.MinRange && distance <= range)
                {
                    return (named, aim, distance);
                }
            }
        }

        EntityId best = EntityId.None;
        int bestAim = -1;
        int bestDistance = int.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!IsTarget(sim, world, owners[i], c.Faction, unit, out Building b))
            {
                continue;
            }

            (int aim, int distance) = Nearest(sim, b, ox, oy, size);
            if (distance >= unit.MinRange && distance <= range && distance < bestDistance)
            {
                (best, bestAim, bestDistance) = (owners[i], aim, distance);
            }
        }

        return (best, bestAim, bestDistance);
    }

    // A whole (health above 0) wall, tower or gate of a settlement hostile to `faction` that the unit's blow harms.
    private static bool IsTarget(Simulation sim, GameWorld world, EntityId building, byte faction, UnitDef unit, out Building b)
    {
        if (!world.Buildings.TryGet(building, out b) || !world.Durabilities.TryGet(building, out Durability d) || d.Hp <= 0
            || SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is not { Kind: WallKind or TowerKind or GateKind } defense
            || BuildingCounterPermille(sim.Content.Combat, unit, defense.Kind) <= 0)
        {
            return false;
        }

        byte owner = OwnerOf(world, b);
        return owner != byte.MaxValue && FactionRules.IsHostile(sim, faction, owner);
    }

    // The footprint tile of `b` nearest to (x, y) (Chebyshev; ties: row by row) and its distance.
    internal static (int Tile, int Distance) Nearest(Simulation sim, Building b, int x, int y, int size)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int best = -1;
        int bestDistance = int.MaxValue;
        for (int ty = b.Y; ty < b.Y + height; ty++)
        {
            for (int tx = b.X; tx < b.X + width; tx++)
            {
                int distance = AgentMovement.Distance(x, y, tx, ty);
                if (distance < bestDistance)
                {
                    (best, bestDistance) = ((ty * size) + tx, distance);
                }
            }
        }

        return (best, bestDistance);
    }
}
