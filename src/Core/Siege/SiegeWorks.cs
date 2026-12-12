using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Siege;

/// <summary>
/// The siege works of wave 5b-1 (06_siege_research §2.2; 07_critic_siege С2, С30): the cauldrons of boiling oil over the gates and
/// the siege engines the player builds. Their state is <see cref="CombatState.Cauldrons"/> and <see cref="CombatState.EngineOrders"/>
/// (v24 fields with natural defaults); the numbers are <see cref="SiegeBalanceDef.Oil"/> and <see cref="SiegeBalanceDef.Engines"/>.
/// </summary>
/// <remarks>
/// <para><b>Cauldron.</b> <see cref="FitCauldronCommand"/> fits one to a finished gate of the player for
/// <see cref="OilDef.FitCost"/> (out of the storages at once); it is ready <see cref="OilDef.FitTicks"/> later. A camp whose layout
/// says <see cref="SettlementTemplateDef.GateCauldrons"/> has a ready one over every gate while it is on the map. A ready cauldron
/// pours once in <see cref="OilDef.CooldownTicks"/> when a fighter of the gate's side stands on a wall or tower top within
/// <see cref="OilDef.CrewRadiusTiles"/> of the gate and an enemy stands on <see cref="PourTiles"/>: every enemy there takes a roll
/// of the <c>combat</c> stream (no Defense), an engine <see cref="OilDef.RamPermille"/> of it. The player's pour burns
/// <see cref="OilDef.PourCost"/> and does not happen without it. Cauldrons are visited in gate order, the targets in entity order.</para>
/// <para><b>Engines.</b> <see cref="BuildEngineCommand"/> orders an engine of <see cref="SiegeBalanceDef.Engines"/> at a finished
/// building of the player that builds it, one at a time per building, at most <see cref="EngineDef.MaxCount"/> of the unit standing
/// and on order; the cost leaves the storages at once. When ready the engine (a fighter of the player's faction that is no resident)
/// stands on the nearest free ground tile around the building; a building gone in the meantime gives the cost back.</para>
/// <para>Both run in the construction system after the ladders (<see cref="Update"/>), every tick while any exists.</para>
/// </remarks>
public static class SiegeWorks
{
    /// <summary>Refusal: the data has no cauldrons (<see cref="SiegeBalanceDef.Oil"/> omitted).</summary>
    public const string NoOil = "no_oil";

    /// <summary>Refusal: the building is not a finished gate of the player.</summary>
    public const string NotAGate = "not_a_gate";

    /// <summary>Refusal: the gate has a cauldron already.</summary>
    public const string HasCauldron = "has_cauldron";

    /// <summary>Refusal: the storages do not hold the cost.</summary>
    public const string NoMaterials = "no_materials";

    /// <summary>Refusal: the building is no finished building of the player that builds this engine.</summary>
    public const string NotAnEngineSite = "not_an_engine_site";

    /// <summary>Refusal: the building is building an engine already.</summary>
    public const string EngineBusy = "engine_busy";

    /// <summary>Refusal: the player has as many of the engine as <see cref="EngineDef.MaxCount"/> allows.</summary>
    public const string EngineLimit = "engine_limit";

    /// <summary>Rings searched around a building for the ground tile a finished engine stands on (a search bound, not balance).</summary>
    public const int SpawnSearchRings = 6;

    /// <summary>True when <paramref name="entity"/> is a living siege engine (a fighter whose unit has an <see cref="UnitDef.Engine"/>).</summary>
    public static bool IsEngine(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Combatants.TryGet(entity, out Combatant c) && c.Unit.IsValid && c.Unit.Value <= sim.Content.Count
            && sim.Content.Get(c.Unit) is UnitDef { Engine: not null };
    }

    /// <summary>The cauldron over <paramref name="gate"/>, or false.</summary>
    public static bool TryGetCauldron(GameWorld world, EntityId gate, out CauldronRecord cauldron)
    {
        ArgumentNullException.ThrowIfNull(world);
        int i = IndexOfCauldron(world.Combat.CauldronsList, gate);
        cauldron = i >= 0 ? world.Combat.CauldronsList[i] : default;
        return i >= 0;
    }

    /// <summary>True when <paramref name="gate"/> has a cauldron that is ready to pour at <paramref name="tick"/>.</summary>
    public static bool HasReadyCauldron(GameWorld world, EntityId gate, long tick) => TryGetCauldron(world, gate, out CauldronRecord c) && tick >= c.ReadyTick;

    /// <summary>Why <see cref="FitCauldronCommand"/> on <paramref name="gate"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNotFit(Simulation sim, EntityId gate)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.Content.Siege.Oil is not { } oil)
        {
            return NoOil;
        }

        if (sim.World is not { } world || !world.Buildings.TryGet(gate, out Building b) || b.Settlement != Building.PlayerSettlement
            || b.State is not (BuildingState.Active or BuildingState.Upgrading) || SiegeHooks.WorkingLevel(sim.Content, b)?.Defense?.Kind != "gate")
        {
            return NotAGate;
        }

        if (TryGetCauldron(world, gate, out _))
        {
            return HasCauldron;
        }

        return Construction.CanPay(sim, oil.FitCost) ? null : NoMaterials;
    }

    /// <summary>Executes <see cref="FitCauldronCommand"/> (see the class remarks).</summary>
    internal static void Fit(Simulation sim, EntityId gate)
    {
        if (WhyNotFit(sim, gate) is { } why)
        {
            Refuse(sim, FitCauldronCommand.KindName, why);
            return;
        }

        GameWorld world = sim.World!;
        OilDef oil = sim.Content.Siege.Oil!;
        BuildingRules.Spend(sim, oil.FitCost);
        Insert(world.Combat.CauldronsList, new CauldronRecord(gate, sim.Tick + oil.FitTicks, CauldronRecord.NeverPoured));
        Building b = world.Buildings.Get(gate);
        world.AddCombatEvent(sim.Tick, CombatEventKind.CauldronFitted, gate, EntityId.None, oil.FitTicks == 0 ? "ready" : "ordered", string.Empty, b.X, b.Y);
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "A cauldron is fitted to gate {gate} at {x},{y}, ready at {tick}",
            LogField.Of("gate", gate.ToString()), LogField.Of("x", b.X), LogField.Of("y", b.Y), LogField.Of("tick", sim.Tick + oil.FitTicks));
    }

    /// <summary>A camp's gate gets a ready cauldron (its layout's <see cref="SettlementTemplateDef.GateCauldrons"/>); nothing without oil in the data.</summary>
    internal static void AddCampCauldron(Simulation sim, GameWorld world, EntityId gate)
    {
        if (sim.Content.Siege.Oil is null || TryGetCauldron(world, gate, out _))
        {
            return;
        }

        Insert(world.Combat.CauldronsList, new CauldronRecord(gate, sim.Tick, CauldronRecord.NeverPoured));
    }

    /// <summary>
    /// The tiles in front of the gate <paramref name="gate"/> the oil reaches (see <see cref="OilDef"/>): <see cref="OilDef.DepthTiles"/>
    /// rows on the side away from its settlement's center, one tile wider than the gate on each side, row by row; empty without oil, for
    /// anything but a gate, or for a settlement without a center.
    /// </summary>
    public static IReadOnlyList<int> PourTiles(Simulation sim, EntityId gate)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var tiles = new List<int>();
        if (sim.Content.Siege.Oil is not { } oil || sim.World is not { } world || !world.Buildings.TryGet(gate, out Building b)
            || Construction.DefOf(sim.Content, b).Levels[0].Defense?.Kind != "gate" || !SiegeHooks.TryCenterOf(sim, b.Settlement, out int cx, out int cy))
        {
            return tiles;
        }

        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int size = world.Size;
        bool horizontal = width >= height;
        int x0;
        int x1;
        int y0;
        int y1;
        if (horizontal)
        {
            (x0, x1) = (b.X - 1, b.X + width);
            (y0, y1) = b.Y + ((height - 1) / 2) >= cy ? (b.Y + height, b.Y + height + oil.DepthTiles - 1) : (b.Y - oil.DepthTiles, b.Y - 1);
        }
        else
        {
            (y0, y1) = (b.Y - 1, b.Y + height);
            (x0, x1) = b.X + ((width - 1) / 2) >= cx ? (b.X + width, b.X + width + oil.DepthTiles - 1) : (b.X - oil.DepthTiles, b.X - 1);
        }

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if ((uint)x < (uint)size && (uint)y < (uint)size)
                {
                    tiles.Add((y * size) + x);
                }
            }
        }

        return tiles;
    }

    /// <summary>The engines <paramref name="building"/> can build (its definition's entries of <see cref="SiegeBalanceDef.Engines"/>), in data order.</summary>
    public static IReadOnlyList<EngineDef> EnginesOf(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b))
        {
            return [];
        }

        string id = Construction.DefOf(sim.Content, b).Id;
        return sim.Content.Siege.EngineList.Where(e => string.Equals(e.Building, id, StringComparison.Ordinal)).ToArray();
    }

    /// <summary>The engine on order at <paramref name="building"/>, or false.</summary>
    public static bool TryGetOrder(GameWorld world, EntityId building, out EngineOrder order)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (EngineOrder o in world.Combat.EnginesList)
        {
            if (o.Building == building)
            {
                order = o;
                return true;
            }
        }

        order = default;
        return false;
    }

    /// <summary>How many engines of <paramref name="unit"/> the player has: standing (alive) and on order.</summary>
    public static int CountEngines(Simulation sim, DefId unit)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int count = world.Combat.EnginesList.Count(o => o.Unit == unit);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Faction == FactionIds.Player && values[i].Unit == unit && values[i].Hp > 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Why <see cref="BuildEngineCommand"/> for <paramref name="unitId"/> at <paramref name="building"/> would be refused now, or null.</summary>
    public static string? WhyNotBuild(Simulation sim, EntityId building, string unitId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement
            || b.State is not (BuildingState.Active or BuildingState.Upgrading) || !sim.Content.TryGetId(unitId ?? string.Empty, out DefId unit)
            || EnginesOf(sim, building).FirstOrDefault(e => string.Equals(e.Unit, unitId, StringComparison.Ordinal)) is not { } engine)
        {
            return NotAnEngineSite;
        }

        if (TryGetOrder(world, building, out _))
        {
            return EngineBusy;
        }

        if (CountEngines(sim, unit) >= engine.MaxCount)
        {
            return EngineLimit;
        }

        // Wave 4a (Б13, Б14): an engine needs its era (and its blueprint where the data asks for one; the catapult's only halves its price, A3-06).
        if (Engines.EngineRules.WhyNotOrder(sim, engine) is { } why)
        {
            return why;
        }

        // Step 4 (A3-06): the blueprint's discount; wave 4.18 (A3-30): an engine of the arsenal costs nothing.
        return Heroes.WarTrophyRules.FreeEngines(sim, unit) > 0 || Construction.CanPay(sim, Engines.EngineRules.CostOf(sim, engine)) ? null : NoMaterials;
    }

    /// <summary>Executes <see cref="BuildEngineCommand"/> (see the class remarks).</summary>
    internal static void OrderEngine(Simulation sim, EntityId building, string unitId)
    {
        if (WhyNotBuild(sim, building, unitId) is { } why)
        {
            Refuse(sim, BuildEngineCommand.KindName, why);
            return;
        }

        GameWorld world = sim.World!;
        EngineDef engine = EnginesOf(sim, building).First(e => string.Equals(e.Unit, unitId, StringComparison.Ordinal));
        sim.Content.TryGetId(unitId, out DefId unit);

        // Step 4, wave 4.18 (A3-30): an engine of the arsenal is free and stands at once; any other is paid and built.
        bool free = Heroes.WarTrophyRules.TryUseFreeEngine(sim, world, unit);
        if (!free)
        {
            BuildingRules.Spend(sim, Engines.EngineRules.CostOf(sim, engine));
        }

        long ready = free ? sim.Tick : sim.Tick + engine.BuildTicks;
        List<EngineOrder> orders = world.Combat.EnginesList;
        int at = 0;
        while (at < orders.Count && orders[at].Building.Index < building.Index)
        {
            at++;
        }

        orders.Insert(at, new EngineOrder(building, unit, ready));
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "{building} builds a {unit}, ready at {tick}", LogField.Of("building", building.ToString()),
            LogField.Of("unit", unitId), LogField.Of("tick", ready));
    }

    /// <summary>The cauldrons pour, the engines on order are finished (see the class remarks); part of the construction system.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Combat.EnginesList.Count > 0)
        {
            FinishEngines(sim, world);
        }

        // Wave 4a (Б14, Б15): the engines set up or packed, the fitted ballistas shoot.
        if (world.Engines.Setups.Count > 0)
        {
            Engines.EngineRules.Update(sim, world);
        }

        if (world.Engines.Fits.Count > 0)
        {
            Engines.BallistaFits.Update(sim, world);
        }

        List<CauldronRecord> cauldrons = world.Combat.CauldronsList;
        if (cauldrons.Count == 0 || sim.Content.Siege.Oil is not { } oil)
        {
            return;
        }

        for (int i = 0; i < cauldrons.Count;)
        {
            CauldronRecord c = cauldrons[i];
            if (!world.Buildings.TryGet(c.Gate, out Building b) || Construction.DefOf(sim.Content, b).Levels[0].Defense?.Kind != "gate")
            {
                cauldrons.RemoveAt(i); // the gate is gone (demolished, the camp left the map)
                continue;
            }

            if (c.ReadyTick == sim.Tick && b.Settlement == Building.PlayerSettlement && c.LastPourTick == CauldronRecord.NeverPoured && oil.FitTicks > 0)
            {
                world.AddCombatEvent(sim.Tick, CombatEventKind.CauldronFitted, c.Gate, EntityId.None, "ready", string.Empty, b.X, b.Y);
            }

            if (sim.Tick >= c.ReadyTick && (c.LastPourTick == CauldronRecord.NeverPoured || sim.Tick - c.LastPourTick >= oil.CooldownTicks)
                && SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is { Kind: "gate" } && TryPour(sim, world, c.Gate, b, oil))
            {
                cauldrons[i] = c with { LastPourTick = sim.Tick };
            }

            i++;
        }
    }

    // Pours over the gate when a defender works it and an enemy stands in front; true when it poured.
    private static bool TryPour(Simulation sim, GameWorld world, EntityId gate, Building b, OilDef oil)
    {
        byte owner = OwnerOf(world, b);
        if (owner == byte.MaxValue)
        {
            return false;
        }

        EntityId crew = Crew(sim, world, b, owner, oil.CrewRadiusTiles);
        if (crew == EntityId.None)
        {
            return false;
        }

        IReadOnlyList<int> tiles = PourTiles(sim, gate);
        if (tiles.Count == 0)
        {
            return false;
        }

        var area = new HashSet<int>(tiles);
        int size = world.Size;
        var victims = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && FactionRules.IsHostile(sim, owner, c.Faction)
                && sim.Positions.TryGet(owners[i], out Position p) && (uint)p.TileX < (uint)size && (uint)p.TileY < (uint)size && area.Contains((p.TileY * size) + p.TileX))
            {
                victims.Add(owners[i]);
            }
        }

        if (victims.Count == 0)
        {
            return false;
        }

        if (owner == FactionIds.Player && oil.PourCost.Count > 0)
        {
            if (!Construction.CanPay(sim, oil.PourCost))
            {
                return false;
            }

            BuildingRules.Spend(sim, oil.PourCost);
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Combat];
        foreach (EntityId victim in victims)
        {
            int damage = DamageFormula.Roll(rng, oil.DamageMin, oil.DamageMax);
            if (IsEngine(sim, victim))
            {
                damage = Math.Max(1, (int)((long)damage * oil.RamPermille / DamageFormula.PermilleBase));
            }

            CombatRules.Hit(sim, HitKind.Oil, crew, victim, damage, oil.DamageMin, oil.DamageMax, -1); // Б2: the feed shows the pour
        }

        int middle = tiles[tiles.Count / 2];
        world.AddCombatEvent(sim.Tick, CombatEventKind.OilPoured, gate, crew, string.Empty, victims.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            middle % size, middle / size);
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "Gate {gate} pours boiling oil on {count} enemies", LogField.Of("gate", gate.ToString()),
            LogField.Of("count", victims.Count));
        return true;
    }

    // The first fighter (entity order) of the gate's side on a wall or tower top within `radius` of the gate's footprint: alive, not
    // down or sheltered, a unit that fights (no fleeing figure, no engine, no villager outside the militia).
    private static EntityId Crew(Simulation sim, GameWorld world, Building b, byte owner, int radius)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Faction != owner || c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
                || !sim.Positions.TryGet(owners[i], out Position p) || world.SiegeHooks.RaiseAt((p.TileY * world.Size) + p.TileX) < 2)
            {
                continue;
            }

            int dx = p.TileX < b.X ? b.X - p.TileX : p.TileX >= b.X + width ? p.TileX - (b.X + width - 1) : 0;
            int dy = p.TileY < b.Y ? b.Y - p.TileY : p.TileY >= b.Y + height ? p.TileY - (b.Y + height - 1) : 0;
            if (Math.Max(dx, dy) > radius || sim.Content.Get(c.Unit) is not UnitDef { Flees: false, StructuresOnly: false }
                || (Combatants.IsVillager(sim, owners[i]) && !Raids.AlarmRules.IsMilitia(world, owners[i])))
            {
                continue;
            }

            return owners[i];
        }

        return EntityId.None;
    }

    // The faction whose gate it is: the player for the player's settlement, the settlement's faction for a faction camp; byte.MaxValue
    // for a settlement that is not in the table.
    private static byte OwnerOf(GameWorld world, Building b) =>
        b.Settlement == Building.PlayerSettlement ? FactionIds.Player
        : StrategicSettlements.TryGet(world, b.Settlement, out SettlementRecord record) ? record.Faction : byte.MaxValue;

    // Engines whose time has come stand next to their building (or the cost comes back when it is gone).
    private static void FinishEngines(Simulation sim, GameWorld world)
    {
        List<EngineOrder> orders = world.Combat.EnginesList;
        for (int i = 0; i < orders.Count;)
        {
            EngineOrder order = orders[i];
            if (order.ReadyTick > sim.Tick)
            {
                i++;
                continue;
            }

            string unitId = sim.Content.Get(order.Unit).Id;
            if (!world.Buildings.TryGet(order.Building, out Building b))
            {
                orders.RemoveAt(i);
                if (sim.Content.Siege.EngineList.FirstOrDefault(e => string.Equals(e.Unit, unitId, StringComparison.Ordinal)) is { } engine)
                {
                    BuildingRules.Deliver(sim, Engines.EngineRules.CostOf(sim, engine)); // step 4 (A3-06): the price now (a blueprint found since gives back less)
                }

                world.AddCombatEvent(sim.Tick, CombatEventKind.EngineBuilt, EntityId.None, order.Building, unitId, "cancelled", -1, -1);
                continue;
            }

            int tile = GroundTileNear(sim, world, b);
            if (tile < 0)
            {
                i++; // nowhere to stand yet (walkers all around): next tick
                continue;
            }

            orders.RemoveAt(i);
            EntityId engineEntity = CombatRules.Spawn(sim, order.Unit, FactionIds.Player, tile);
            world.AddCombatEvent(sim.Tick, CombatEventKind.EngineBuilt, engineEntity, order.Building, unitId, string.Empty, tile % world.Size, tile / world.Size);
        }
    }

    // The nearest passable ground tile (no wall, tower or ladder) around the building's footprint, ring by ring from its middle; -1.
    internal static int GroundTileNear(Simulation sim, GameWorld world, Building b)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        int cx = b.X + (width / 2);
        int cy = b.Y + (height / 2);
        int first = Math.Max(width, height) / 2;
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        for (int r = first; r <= first + SpawnSearchRings; r++)
        {
            for (int y = cy - r; y <= cy + r; y++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) == r && grid.Contains(x, y) && grid.IsPassable(x, y)
                        && world.SiegeHooks.RaiseAt(grid.Index(x, y)) == 0 && world.Tiles.GetOccupant(x, y) == EntityId.None)
                    {
                        return grid.Index(x, y);
                    }
                }
            }
        }

        return -1;
    }

    private static void Insert(List<CauldronRecord> list, CauldronRecord record)
    {
        int at = 0;
        while (at < list.Count && list[at].Gate.Index < record.Gate.Index)
        {
            at++;
        }

        list.Insert(at, record);
    }

    private static int IndexOfCauldron(List<CauldronRecord> list, EntityId gate)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Gate == gate)
            {
                return i;
            }
        }

        return -1;
    }

    private static void Refuse(Simulation sim, string kind, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, Fortifications.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", kind), LogField.Of("why", why));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, why, -1, -1);
    }
}
