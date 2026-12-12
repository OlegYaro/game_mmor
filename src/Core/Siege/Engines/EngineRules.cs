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
/// <c>unit_order</c> attack, which the shooting engines take since wave 4a) goes first. The stone lands on the building
/// (<see cref="Fortifications.Damage"/>, with the counter against <c>gate</c> for a gate and <see cref="CountersDef.StructureTag"/> for the
/// rest) and splashes the fighters around (<see cref="UnitDef.SplashTiles"/>).</para>
/// <para>Integers only; the rolls are the <c>combat</c> stream's, in the order the fight visits the fighters.</para>
/// </remarks>
public static partial class EngineRules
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
    /// What one shot of the player's engine <paramref name="unitId"/> costs: its entry of <see cref="SiegeBalanceDef.Engines"/>, else (step 4, wave 4.12,
    /// A3-09) of the siege platform's engines; null for a free shot.
    /// </summary>
    public static IReadOnlyList<ItemAmountDef>? ShotCostOf(ContentCatalog content, string unitId)
    {
        ArgumentNullException.ThrowIfNull(content);
        return EngineOf(content, unitId)?.ShotCost ?? content.Siege.Platform?.EngineOf(unitId)?.ShotCost;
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

    /// <summary>
    /// Step 4, wave 4.7 (UX-40): why the siege engine <paramref name="engine"/> (a fighter) does or does not work now, as an ordered list of
    /// conditions — its crew, its set-up, the stones of a shot, a target and the least reach. Read only; a ✓ line says the condition holds.
    /// A fighter that is no living engine gives the one failing line <c>engine.gone</c>.
    /// </summary>
    public static IReadOnlyList<DiagnosisItem> Diagnose(Simulation sim, EntityId engine)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(engine, out Combatant c) || c.Hp <= 0 || sim.Content.Get(c.Unit) is not UnitDef { Engine: not null } unit)
        {
            return [new DiagnosisItem("engine.gone", DiagnosisState.Fail)];
        }

        var list = new List<DiagnosisItem>();
        if (unit.CrewMin > 0)
        {
            int crew = CrewNear(sim, world, engine);
            list.Add(new DiagnosisItem("engine.crew", crew >= unit.CrewMin ? DiagnosisState.Ok : DiagnosisState.Fail, crew >= unit.CrewMin ? null : "crew", crew, unit.CrewMin));
        }

        if (unit.PackTicks > 0)
        {
            DiagnosisState state = IsSetUp(sim, engine) ? DiagnosisState.Ok : DiagnosisState.Warn;
            list.Add(new DiagnosisItem("engine.set_up", state, null));
        }

        if (c.Faction == FactionIds.Player && ShotCostOf(sim.Content, unit.Id) is { Count: > 0 } cost)
        {
            bool paid = Raids.WagonRules.TryPay(sim, engine, cost, spend: false, ReserveOf(sim.Content, unit.Id)) ?? Construction.CanPay(sim, cost); // step 4, wave 4.10: the train's stock
            list.Add(new DiagnosisItem("engine.shot", paid ? DiagnosisState.Ok : DiagnosisState.Fail, paid ? null : "stock"));
        }

        if (unit.Engine is "ballista" or "catapult" or "trebuchet")
        {
            bool aimed = c.Target != EntityId.None && sim.Positions.TryGet(c.Target, out _);
            list.Add(new DiagnosisItem("engine.target", aimed ? DiagnosisState.Ok : DiagnosisState.Warn, aimed ? null : "order"));
            if (unit.MinRange > 0 && aimed && sim.Positions.TryGet(engine, out Position at) && sim.Positions.TryGet(c.Target, out Position goal))
            {
                int distance = AgentMovement.Distance(at.TileX, at.TileY, goal.TileX, goal.TileY);
                list.Add(new DiagnosisItem("engine.reach", distance >= unit.MinRange ? DiagnosisState.Ok : DiagnosisState.Fail, distance >= unit.MinRange ? null : "order", distance, unit.MinRange));
            }
        }

        return list;
    }

    /// <summary>
    /// What <paramref name="engine"/> costs the player now (step 4, wave 4.4, A3-06): its <see cref="EngineDef.Cost"/>, less
    /// <see cref="EngineDef.BlueprintDiscountPermille"/> of each amount (rounded so the player pays at least what is left, at least 1) once its
    /// blueprint is known.
    /// </summary>
    public static IReadOnlyList<ItemAmountDef> CostOf(Simulation sim, EngineDef engine)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(engine);
        if (engine.BlueprintDiscountPermille <= 0 || !KnowsBlueprint(sim, engine.Unit))
        {
            return engine.Cost;
        }

        const int Whole = 1000;
        int keep = Whole - engine.BlueprintDiscountPermille;
        return [.. engine.Cost.Select(c => c with { Count = Math.Max(1, (int)((((long)c.Count * keep) + Whole - 1) / Whole)) })];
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

        return HasAmmo(sim, world, self, unit);
    }

    /// <summary>
    /// Whether the engine <paramref name="self"/> of <paramref name="unit"/> can pay its next shot: a faction's always, the player's out of the
    /// train's siege stock (step 4, wave 4.10, A3-19) or, without a train, out of the storages.
    /// </summary>
    internal static bool HasAmmo(Simulation sim, GameWorld world, EntityId self, UnitDef unit) =>
        !world.Combatants.TryGet(self, out Combatant c) || c.Faction != FactionIds.Player || ShotCostOf(sim.Content, unit.Id) is not { Count: > 0 } cost
        || (Raids.WagonRules.TryPay(sim, self, cost, spend: false, ReserveOf(sim.Content, unit.Id)) ?? Construction.CanPay(sim, cost));

    // Step 4, wave 4.12 (A3-09): the units of the train's stock a gun of the siege platform leaves unshot (the storm's ladders); 0 for the others.
    private static int ReserveOf(ContentCatalog content, string unitId) =>
        content.Siege.Platform is { } platform && platform.EngineOf(unitId) is not null ? platform.ReserveStock : 0;

    /// <summary>An engine shot: the player's pays its <see cref="EngineDef.ShotCost"/>; an <see cref="CombatEventKind.EngineFired"/> event.</summary>
    internal static void OnShot(Simulation sim, GameWorld world, EntityId self, UnitDef unit, EntityId target)
    {
        if (unit.Engine is null)
        {
            return;
        }

        if (world.Combatants.TryGet(self, out Combatant c) && c.Faction == FactionIds.Player && ShotCostOf(sim.Content, unit.Id) is { Count: > 0 } cost
            && Raids.WagonRules.TryPay(sim, self, cost, spend: true, ReserveOf(sim.Content, unit.Id)) is null)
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
    /// Step 4, wave 4.11 (AX75): true when <paramref name="engine"/> of <paramref name="unit"/>, whose blow harms buildings, has a whole hostile
    /// wall, tower or gate within its reach (and not under its least reach) where it stands — the stones of <see cref="TryBombard"/> would keep it
    /// there. False for an engine whose blow harms no building.
    /// </summary>
    internal static bool HasStructureInReach(Simulation sim, GameWorld world, EntityId engine, UnitDef unit)
    {
        if (!world.Combatants.TryGet(engine, out Combatant c) || !sim.Positions.TryGet(engine, out Position p)
            || (BuildingCounterPermille(sim.Content.Combat, unit, WallKind) <= 0 && BuildingCounterPermille(sim.Content.Combat, unit, GateKind) <= 0))
        {
            return false;
        }

        return StructureTarget(sim, world, engine, c, unit, unit.Range, (p.TileY * world.Size) + p.TileX).Building != EntityId.None;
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

        // Step 4, wave 4.12 (A3-09): an engine of the siege platform with an aim of its own (the trebuchet: towers) takes the nearest of those in
        // reach first; every other engine, and it without one, the nearest.
        string? first = c.Faction == FactionIds.Player ? sim.Content.Siege.Platform?.EngineOf(unit.Id)?.AimFirst : null;
        EntityId best = EntityId.None;
        int bestAim = -1;
        int bestDistance = int.MaxValue;
        bool bestFirst = false;
        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!IsTarget(sim, world, owners[i], c.Faction, unit, out Building b))
            {
                continue;
            }

            (int aim, int distance) = Nearest(sim, b, ox, oy, size);
            bool isFirst = first is not null && SiegeHooks.WorkingLevel(sim.Content, b)?.Defense?.Kind == first;
            if (distance >= unit.MinRange && distance <= range && (isFirst && !bestFirst || (isFirst == bestFirst && distance < bestDistance)))
            {
                (best, bestAim, bestDistance, bestFirst) = (owners[i], aim, distance, isFirst);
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
