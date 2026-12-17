using System.Runtime.CompilerServices;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// The fight (ADR 0014 b, FR-WAR-01, FR-HERO-09, FR-NPC-09; slice C2): the <c>combat</c> system, spawning fighters, damage
/// and death, orders, the console's <c>spawn</c> and <c>kill</c>.
/// </summary>
/// <remarks>
/// <para>Every tick the system (1) gives each resident the unit of its profession, keeping its share of health; (2) raises
/// the downed hero when its time has come; (3) at the first tick of every game hour heals the fighters that took no damage
/// for <see cref="CombatBalanceDef.HealDelayTicks"/>; (4) counts the cooldowns down and looks which factions stand on the
/// map. Only while two hostile factions (<see cref="FactionRules.IsHostile"/>) are on the map or a projectile flies does it
/// fight: it rebuilds the <see cref="TargetIndex"/>, lands the projectiles due (<see cref="Projectiles"/>), then every
/// fighter in ascending entity order picks its target (once in <see cref="CombatBalanceDef.ThinkIntervalTicks"/> ticks,
/// offset by its entity index), walks to it or strikes or shoots it (<see cref="Stances"/>).</para>
/// <para>Every roll is from the <c>combat</c> stream (<see cref="RngStreamId.Combat"/>), in that order; nothing rolls in peace.
/// A blow or an arrow takes the health at once; a fighter at 0 dies at once (<see cref="IsAlive"/> is false) and is removed
/// through the entity command buffer after the system: a resident through <see cref="ResidentRules.Die"/>, the hero goes
/// down instead (<see cref="HeroRules.GoDown"/>).</para>
/// </remarks>
public static class CombatRules
{
    /// <summary>Log category of the fight.</summary>
    public const string LogCategory = "combat";

    private static readonly ConditionalWeakTable<GameWorld, CombatCache> _caches = [];

    /// <summary>The <c>combat</c> system (<see cref="CombatSystem"/>); see the class remarks.</summary>
    internal static void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        CombatCache cache = CacheOf(sim, world);
        SyncResidentUnits(sim, world, cache);
        Squads.Update(sim, world); // iteration 2 (Б7): the squads form and shed their fallen before the fight
        UpdateDowned(sim, world);
        TakeFalls(sim, world);
        int ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (sim.Tick % ticksPerHour == 0)
        {
            Heal(sim, world);
        }

        uint present = CountDown(sim, world);
        bool fighting = cache.UpdateHostility(sim, present);
        Morale.Update(sim, world, fighting); // iteration 2 (Б8): judged in peace too, so a broken squad rallies after the raid is gone
        bool orders = world.CombatOrders.Count > 0;
        if (!fighting && !orders && world.Combat.ProjectilesList.Count == 0)
        {
            ClearTargets(world);
            return;
        }

        int forge = WeaponTiers.ForgeLevel(sim, Buildings.Building.PlayerSettlement);
        BuildIndex(sim, world, cache.Index);
        Projectiles.Update(sim, world, forge);
        if (fighting || orders)
        {
            // Fighters with orders walk, hold and keep their posts in peace too (no target can be found then).
            cache.Occupancy.Build(sim, world);
            Fight(sim, world, cache, forge);
        }
    }

    /// <summary>
    /// Deals <paramref name="amount"/> like <see cref="Damage"/> and writes the hit to <see cref="Simulation.CombatFeed"/> (iteration
    /// 2, Б2): <paramref name="kind"/>, the roll's range, the tiles from and to. Returns the damage dealt. The feed is for the view
    /// only: what is written there changes nothing.
    /// </summary>
    internal static int Hit(Simulation sim, HitKind kind, EntityId attacker, EntityId target, int amount, int rollMin, int rollMax, int fromTile)
    {
        if (!IsAlive(sim, target))
        {
            return 0;
        }

        int toTile = sim.Positions.TryGet(target, out Position at) ? (at.TileY * sim.World!.Size) + at.TileX : -1;
        int dealt = Damage(sim, target, amount, attacker, kind);
        sim.CombatFeed.Write(new CombatHit(0, sim.Tick, kind, attacker, target, EntityId.None, Short(dealt), Short(rollMin), Short(rollMax),
            dealt > 0 && !IsAlive(sim, target), fromTile, toTile, 0));
        return dealt;
    }

    /// <summary><paramref name="value"/> as a <see cref="short"/> of the feed, held at its range.</summary>
    internal static short Short(int value) => (short)Math.Clamp(value, short.MinValue, short.MaxValue);

    // Iteration 2 (Б5): every fighter that landed from a jump down in this tick's movement takes its fall, in the order it landed.
    private static void TakeFalls(Simulation sim, GameWorld world)
    {
        List<EntityId> landed = AgentMovement.Landed(world);
        if (landed.Count == 0)
        {
            return;
        }

        int damage = AgentMovement.FallDamage(sim.Content.Siege);
        foreach (EntityId entity in landed)
        {
            int tile = sim.Positions.TryGet(entity, out Position p) ? (p.TileY * world.Size) + p.TileX : -1;
            Hit(sim, HitKind.Fall, EntityId.None, entity, damage, damage, damage, tile);
        }

        landed.Clear();
    }

    /// <summary>
    /// Creates a fighter of <paramref name="unit"/> for <paramref name="faction"/> on tile index <paramref name="tile"/>
    /// (position at the tile's centre, an idle mover, a fresh combatant at full health) and returns it; at once, not through
    /// the buffer, so the caller must not be iterating the stores. <see cref="EntityId.None"/> (logged) when the unit is not a
    /// unit with health of its own (the hero's), the faction is unknown or the tile is off the map.
    /// </summary>
    public static EntityId Spawn(Simulation sim, DefId unit, byte faction, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || unit.Value < 1 || unit.Value > sim.Content.Count || sim.Content.Get(unit) is not UnitDef def || def.Hp <= 0
            || !FactionIds.IsValid(sim.Content, faction) || tile < 0 || tile >= world.Size * world.Size)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "No fighter spawned: unit {unit}, faction {faction} or tile {tile} is invalid",
                LogField.Of("unit", unit.Value), LogField.Of("faction", faction), LogField.Of("tile", tile));
            return EntityId.None;
        }

        EntityId entity = sim.Entities.Create();
        sim.Positions.Add(entity, Simulation.TileCenter(tile % world.Size, tile / world.Size));
        world.Movers.Add(entity, Mover.Idle);
        world.Combatants.Add(entity, Combatant.Fresh(unit, faction, def.Hp));
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{unit} ({entity}) of {faction} appears at {x},{y}",
            LogField.Of("unit", def.Id), LogField.Of("entity", entity.ToString()), LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)),
            LogField.Of("x", tile % world.Size), LogField.Of("y", tile / world.Size));
        return entity;
    }

    /// <summary>
    /// Deals <paramref name="amount"/> damage from <paramref name="source"/> to <paramref name="target"/> by the common rules
    /// and returns the damage dealt (at most the health left; 0 when the target cannot be hurt). A fighter that is not
    /// fighting yet turns on its attacker (a villager too since 24.10.2026, though it strikes back only within reach; a unit
    /// that flees and a ram do not); one at 0 dies: a resident for good, an enemy is removed, the
    /// hero goes down (FR-HERO-09).
    /// </summary>
    public static int Damage(Simulation sim, EntityId target, int amount, EntityId source) => Damage(sim, target, amount, source, HitKind.Melee);

    /// <summary>
    /// <see cref="Damage(Simulation, EntityId, int, EntityId)"/> with the kind of hit, which the battle theatre writes as the cause when the
    /// target falls (iteration 2, Б21, <see cref="Battle.BattleRules.OnFell"/>).
    /// </summary>
    internal static int Damage(Simulation sim, EntityId target, int amount, EntityId source, HitKind cause)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (amount <= 0 || !IsAlive(sim, target))
        {
            return 0;
        }

        GameWorld world = sim.World!;
        ref Combatant c = ref world.Combatants.Get(target);
        int dealt = Math.Min(amount, c.Hp);
        c = c with { Hp = c.Hp - dealt, LastDamageTick = sim.Tick };
        if (c.Target == EntityId.None && source != target && world.Combatants.TryGet(source, out Combatant attacker)
            && attacker.Faction != c.Faction && sim.Content.Get(c.Unit) is UnitDef { Flees: false, StructuresOnly: false })
        {
            c = c with { Target = source };
        }

        if (c.Hp == 0)
        {
            Kill(sim, world, target, source, cause);
        }

        return dealt;
    }

    /// <summary>True when <paramref name="entity"/> is alive, a combatant, above 0 health and not down.</summary>
    public static bool IsAlive(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && sim.Entities.IsAlive(entity) && world.Combatants.TryGet(entity, out Combatant combatant)
            && combatant.Hp > 0 && (combatant.Flags & CombatantConditions.Downed) == 0;
    }

    /// <summary>
    /// Gives <paramref name="entity"/> <paramref name="order"/> (its <see cref="CombatOrder"/>, replacing an earlier one) and
    /// asks for a new path: a move, an objective and a retreat plan the way to <see cref="CombatOrder.Tile"/> at once, an attack
    /// takes <see cref="CombatOrder.Target"/> as the target. A resident leaves its job for it. False (nothing changes) when the
    /// entity cannot fight now or the order's tile is off the map.
    /// </summary>
    public static bool SetOrder(Simulation sim, EntityId entity, CombatOrder order)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!IsAlive(sim, entity) || !Enum.IsDefined(order.Kind) || !Enum.IsDefined(order.Stance))
        {
            return false;
        }

        GameWorld world = sim.World!;
        if (order.Tile < -1 || order.Tile >= world.Size * world.Size)
        {
            return false;
        }

        world.CombatOrders.Set(entity, order);
        if (order.Kind is CombatOrderKind.Move or CombatOrderKind.Objective or CombatOrderKind.Retreat && order.Tile >= 0
            && world.Movers.Has(entity) && sim.Positions.Has(entity))
        {
            world.Movers.Get(entity) = AgentMovement.TryPlan(sim, world, entity, order.Tile, 0, sprint: false, out Mover planned) ? planned : Mover.Idle;
        }

        ref Combatant c = ref world.Combatants.Get(entity);
        c = c with { Target = order.Kind == CombatOrderKind.Attack ? order.Target : EntityId.None };
        if (Battle.BattleRules.City(sim).IsResident(entity))
        {
            JobRules.HoldForCombat(sim, world, entity, sim.Tick + sim.Content.Combat.ThinkIntervalTicks);
        }

        return true;
    }

    /// <summary>Takes the order of <paramref name="entity"/> away: it goes back to the behaviour without an order. False when it had none.</summary>
    public static bool ClearOrder(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.CombatOrders.Remove(entity);
    }

    /// <summary>
    /// The Defense of <paramref name="target"/> against <paramref name="attacker"/>: its own (with the hero's characteristic),
    /// plus the height bonus against a melee blow, minus the penalty of climbing a ladder (slice C4 hooks).
    /// </summary>
    internal static int DefenseAgainst(Simulation sim, GameWorld world, EntityId attacker, EntityId target, int forgeLevel, bool melee)
    {
        Combatant c = world.Combatants.Get(target);
        int defense = WeaponTiers.StatsOf(sim, target, c, forgeLevel).Defense;
        if (melee)
        {
            defense += world.SiegeHooks.HeightDefenseBonus(attacker, target);
        }

        if (world.SiegeHooks.IsClimbing(target))
        {
            defense -= sim.Content.Siege.ClimbDefensePenalty;
        }

        return defense;
    }

    /// <summary>
    /// Executes <see cref="DevSpawnUnitCommand"/>: a fighter of <paramref name="unit"/> for <paramref name="faction"/> (empty:
    /// the race whose army fields the unit, else the player) on tile (<paramref name="x"/>, <paramref name="y"/>) or, when that
    /// tile cannot be stood on, the nearest passable tile within <see cref="DevSpawnSearchRadius"/> rings.
    /// </summary>
    internal static void DevSpawn(Simulation sim, string unit, string faction, int x, int y)
    {
        if (sim.World is not { } world)
        {
            DevRefuse(sim, DevSpawnUnitCommand.KindName, "the simulation has no world");
            return;
        }

        if (!sim.Content.TryGetId(unit, out DefId unitId) || sim.Content.Get(unitId) is not UnitDef def || def.Hp <= 0)
        {
            DevRefuse(sim, DevSpawnUnitCommand.KindName, $"'{unit}' is not a unit that can be spawned");
            return;
        }

        byte factionId;
        if (string.IsNullOrEmpty(faction))
        {
            factionId = DefaultFaction(sim.Content, def.Id);
        }
        else if (!FactionIds.TryParse(sim.Content, faction, out factionId))
        {
            DevRefuse(sim, DevSpawnUnitCommand.KindName, $"'{faction}' is not a faction");
            return;
        }

        int tile = FindStandingTile(world, x, y, DevSpawnSearchRadius);
        if (tile < 0)
        {
            DevRefuse(sim, DevSpawnUnitCommand.KindName, $"no tile to stand on at or near {x},{y}");
            return;
        }

        Spawn(sim, unitId, factionId, tile);
    }

    /// <summary>Executes <see cref="DevKillCommand"/>: <paramref name="entity"/> loses all its health (the hero goes down).</summary>
    internal static void DevKill(Simulation sim, EntityId entity)
    {
        if (!IsAlive(sim, entity))
        {
            DevRefuse(sim, DevKillCommand.KindName, $"{entity} is no fighter that is alive");
            return;
        }

        Damage(sim, entity, sim.World!.Combatants.Get(entity).Hp, EntityId.None);
    }

    /// <summary>Rings searched around the tile of <c>dev_spawn_unit</c> for a passable tile.</summary>
    internal const int DevSpawnSearchRadius = 4;

    /// <summary>The faction that fields <paramref name="unitId"/> by default: the first race whose army lists it, else the player.</summary>
    internal static byte DefaultFaction(ContentCatalog content, string unitId)
    {
        for (int r = 0; r < content.Races.Count; r++)
        {
            foreach (ArmyEntryDef entry in content.Races[r].Army)
            {
                if (string.Equals(entry.Unit, unitId, StringComparison.Ordinal) && FactionIds.TryOfRace(content, content.Races[r].Id, out byte faction))
                {
                    return faction;
                }
            }
        }

        return FactionIds.Player;
    }

    // The tile itself when passable, else the nearest passable tile ring by ring (row by row within a ring); -1 when none.
    internal static int FindStandingTile(GameWorld world, int x, int y, int radius)
    {
        Pathfinding.PassabilityGrid grid = world.Pathfinder.Grid;
        for (int r = 0; r <= radius; r++)
        {
            for (int ty = y - r; ty <= y + r; ty++)
            {
                for (int tx = x - r; tx <= x + r; tx++)
                {
                    if (Math.Max(Math.Abs(tx - x), Math.Abs(ty - y)) == r && grid.Contains(tx, ty) && grid.IsPassable(tx, ty))
                    {
                        return grid.Index(tx, ty);
                    }
                }
            }
        }

        return -1;
    }

    private static void DevRefuse(Simulation sim, string kind, string reason) =>
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{kind} ignored: {reason}", LogField.Of("kind", kind), LogField.Of("reason", reason));

    private static CombatCache CacheOf(Simulation sim, GameWorld world)
    {
        if (!_caches.TryGetValue(world, out CombatCache? cache) || !ReferenceEquals(cache.Content, sim.Content))
        {
            cache = new CombatCache(sim.Content, world.Size);
            _caches.AddOrUpdate(world, cache);
        }

        return cache;
    }

    // Each resident fights as the unit of its profession; a change keeps the share of health (ADR 0014 a).
    private static void SyncResidentUnits(Simulation sim, GameWorld world, CombatCache cache)
    {
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            DefId unit = cache.UnitOfProfession(residents[i].Profession);
            if (!world.Combatants.TryGet(owners[i], out Combatant c) || c.Unit == unit)
            {
                continue;
            }

            int oldMax = sim.Content.Get<UnitDef>(c.Unit).Hp;
            int newMax = sim.Content.Get<UnitDef>(unit).Hp;
            int hp = oldMax <= 0 ? newMax : (int)((long)c.Hp * newMax / oldMax);
            if (c.Hp > 0)
            {
                hp = Math.Clamp(hp, 1, newMax);
            }

            world.Combatants.Get(owners[i]) = c with { Unit = unit, Hp = hp };
        }
    }

    // The downed hero rises at the settlement center with full health once its time is up (FR-HERO-09).
    private static void UpdateDowned(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<EntityId> heroes = world.Heroes.Entities;
        for (int i = 0; i < heroes.Length; i++)
        {
            EntityId hero = heroes[i];
            if (!world.Combatants.TryGet(hero, out Combatant c) || (c.Flags & CombatantConditions.Downed) == 0
                || sim.Tick < c.LastDamageTick + sim.Content.Combat.HeroDownedTicks)
            {
                continue;
            }

            HeroRules.Revive(sim, world, hero);
            world.Combatants.Get(hero) = c with
            {
                Hp = Combatants.MaxHp(sim, hero),
                Flags = c.Flags & ~CombatantConditions.Downed,
                Cooldown = 0,
                Target = EntityId.None,
            };
            Report(sim, world, CombatEventKind.HeroRevived, hero, EntityId.None, string.Empty);
        }
    }

    // At the first tick of an hour: every fighter that took no damage for the heal delay regains a share of its maximum; a
    // resting one (Resting) RestHealPermille of that share; wave 4: one a healer stands by is treated on top (Healing).
    private static void Heal(Simulation sim, GameWorld world)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        var healers = new List<(EntityId Healer, int X, int Y)>();
        foreach (EntityId healer in Healing.Healers(sim))
        {
            Position at = sim.Positions.Get(healer);
            healers.Add((healer, at.TileX, at.TileY));
        }

        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (c.Hp <= 0 || (c.Flags & CombatantConditions.Downed) != 0
                || (c.LastDamageTick != Combatant.NeverDamaged && sim.Tick - c.LastDamageTick < balance.HealDelayTicks))
            {
                continue;
            }

            int max = Combatants.MaxHp(sim, owners[i]);
            if (c.Hp < max)
            {
                int treated = Healing.TreatPerHour(sim, owners[i], max, healers, out EntityId by);
                values[i] = c with { Hp = Math.Min(max, c.Hp + HealPerHour(sim, owners[i], c, max) + treated) };
                if (treated > 0 && sim.Positions.TryGet(owners[i], out Position treatedAt))
                {
                    world.AddCombatEvent(sim.Tick, CombatEventKind.Treated, owners[i], by, string.Empty,
                        treated.ToString(System.Globalization.CultureInfo.InvariantCulture), treatedAt.TileX, treatedAt.TileY);
                }
            }
        }
    }

    /// <summary>
    /// Health <paramref name="entity"/> (<paramref name="c"/>, maximum <paramref name="max"/>) regains in one hour without
    /// damage (24.10.2026): <see cref="CombatBalanceDef.HealPermillePerHour"/> of the maximum, times
    /// <see cref="CombatBalanceDef.RestHealPermille"/> / 1000 while it rests (<see cref="IsResting"/>); at least 1.
    /// </summary>
    internal static int HealPerHour(Simulation sim, EntityId entity, in Combatant c, int max)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        if (Raids.CampaignRules.HealsOnCampaign(sim, entity, max, out int campaignHeal))
        {
            return campaignHeal; // wave 5b-2 (С27): a soldier of the campaign heals only in its field camp, and only while there is food
        }

        long heal = (long)max * balance.HealPermillePerHour / DamageFormula.PermilleBase;
        if (IsResting(sim, entity, c))
        {
            heal = heal * balance.RestHealPermille / DamageFormula.PermilleBase;
        }

        return (int)Math.Max(1, heal);
    }

    /// <summary>
    /// True while <paramref name="entity"/> rests and heals faster (24.10.2026): in a shelter (<see cref="CombatantConditions.Sheltered"/>,
    /// the hero's too), or a resident within <see cref="CombatBalanceDef.RestRadiusTiles"/> (Chebyshev, to the footprint) of
    /// its home or of the garrison building it is assigned to (a soldier at its barracks).
    /// </summary>
    public static bool IsResting(Simulation sim, EntityId entity, in Combatant c)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if ((c.Flags & CombatantConditions.Sheltered) != 0)
        {
            return true;
        }

        if (sim.World is not { } world || !world.Residents.TryGet(entity, out Resident resident) || !sim.Positions.TryGet(entity, out Position p))
        {
            return false;
        }

        int radius = sim.Content.Combat.RestRadiusTiles;
        return IsNear(sim, world, resident.Home, p, radius) || IsNear(sim, world, WorkCrews.WorkplaceOf(world, entity), p, radius, garrisonOnly: true);
    }

    // True when `p` is within `radius` (Chebyshev) of the footprint of `building` (a garrison building only, when asked).
    private static bool IsNear(Simulation sim, GameWorld world, EntityId building, Position p, int radius, bool garrisonOnly = false)
    {
        if (building == EntityId.None || !world.Buildings.TryGet(building, out Buildings.Building b)
            || (garrisonOnly && !WorkCrews.TryGetGarrison(sim.Content, b, out _, out _)))
        {
            return false;
        }

        (int width, int height) = Buildings.Construction.FootprintOf(Buildings.Construction.DefOf(sim.Content, b), b.Rotation);
        int dx = Math.Max(Math.Max(b.X - p.TileX, 0), p.TileX - (b.X + width - 1));
        int dy = Math.Max(Math.Max(b.Y - p.TileY, 0), p.TileY - (b.Y + height - 1));
        return Math.Max(dx, dy) <= radius;
    }

    // Counts the cooldowns down and returns the factions standing on the map (one bit each) that can fight.
    private static uint CountDown(Simulation sim, GameWorld world)
    {
        uint present = 0;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            ref Combatant c = ref values[i];
            if (c.Cooldown > 0)
            {
                c = c with { Cooldown = c.Cooldown - 1 };
            }

            if (c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0 && c.Faction < 32
                && sim.Positions.Has(owners[i]))
            {
                present |= 1u << c.Faction;
            }
        }

        return present;
    }

    // In peace nobody keeps a target.
    private static void ClearTargets(GameWorld world)
    {
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i].Target != EntityId.None)
            {
                values[i] = values[i] with { Target = EntityId.None };
            }
        }
    }

    private static void BuildIndex(Simulation sim, GameWorld world, TargetIndex index)
    {
        index.Clear();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (TargetIndex.CanFight(world.Combatants, owners[i]) && sim.Positions.TryGet(owners[i], out Position p))
            {
                index.Add(owners[i], p.TileX, p.TileY, values[i].Faction);
            }
        }
    }

    // Every fighter, in ascending entity order: target, then a blow, a shot, a step towards the target or back to its post.
    private static void Fight(Simulation sim, GameWorld world, CombatCache cache, int forge)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        int size = world.Size;
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId self = owners[i];
            Combatant c = values[i];
            if (c.Hp <= 0 || (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0 || !sim.Positions.TryGet(self, out Position pos))
            {
                continue;
            }

            UnitDef unit = sim.Content.Get<UnitDef>(c.Unit);
            FighterStats stats = WeaponTiers.StatsOf(sim, self, c, forge);
            int ownTile = (pos.TileY * size) + pos.TileX;
            if (FinishMove(sim, world, self, ref ownTile, c, unit))
            {
                pos = sim.Positions.Get(self); // put up on its post on a wall or a tower
            }

            if (Squads.IsFleeing(c))
            {
                // Б8: a fighter of a broken squad fights nobody and runs to its rally point.
                values[i] = c with { Target = EntityId.None };
                Flee(sim, world, cache.Occupancy, self, values[i], ownTile);
                continue;
            }

            Conduct conduct = Stances.Of(sim, world, self, c, unit, stats.Range, stats.SightTiles, ownTile);
            if (Separate(sim, world, cache.Occupancy, self, c, conduct, ownTile))
            {
                // Б1: two stood on one tile; this one (the higher entity index) steps aside first and fights from there. Also one that
                // does not fight (a retreating raider, an engine waiting for its order).
                continue;
            }

            if (!conduct.Engages)
            {
                values[i] = c with { Target = EntityId.None };
                if (world.CombatOrders.Has(self) && Battle.BattleRules.City(sim).IsResident(self))
                {
                    JobRules.HoldForCombat(sim, world, self, sim.Tick + (2L * balance.ThinkIntervalTicks));
                }

                continue;
            }

            if (unit.Engine is not null && Siege.Engines.EngineRules.TryBombard(sim, world, self, values, i, stats, ownTile))
            {
                continue; // wave 4a (Б14): a catapult with a hostile wall, tower or gate in reach shoots at it
            }

            EntityId target = PickTarget(sim, world, cache, self, c, conduct, stats, pos, size, ownTile, out bool thought);
            c = c with
            {
                Target = target,
                NextThinkTick = thought ? sim.Tick + balance.ThinkIntervalTicks : c.NextThinkTick,
            };
            values[i] = c;
            if ((target != EntityId.None || world.CombatOrders.Has(self)) && Battle.BattleRules.City(sim).IsResident(self))
            {
                // A resident that fights or carries out an order leaves the job board alone.
                JobRules.HoldForCombat(sim, world, self, sim.Tick + (2L * balance.ThinkIntervalTicks));
            }

            if (target == EntityId.None)
            {
                // Slice C4: in front of a whole enemy gate the fighter strikes it instead of walking back.
                if (!Siege.Fortifications.TryStrikeGate(sim, world, self, values, i, stats, ownTile))
                {
                    GoBack(sim, world, cache.Occupancy, self, conduct, ownTile);
                }

                continue;
            }

            Position tpos = sim.Positions.Get(target);
            int distance = AgentMovement.Distance(pos.TileX, pos.TileY, tpos.TileX, tpos.TileY);
            int targetTile = (tpos.TileY * size) + tpos.TileX;
            bool inReach = distance <= stats.Range && (stats.IsRanged
                ? world.SiegeHooks.LineOfFire(ownTile, targetTile)
                : Math.Abs(world.SiegeHooks.RaiseAt(ownTile) - world.SiegeHooks.RaiseAt(targetTile)) <= Pathfinding.PassabilityGrid.MaxClimb);
            if (inReach && !stats.IsRanged && world.SiegeHooks.IsClimbing(self))
            {
                // Wave 5b-1: a climber cannot strike from the ladder; it keeps climbing towards its way (it used to stop on the rungs,
                // halted by the defender above, and wait there to die).
                GoBack(sim, world, cache.Occupancy, self, conduct, ownTile);
            }
            else if (inReach && !stats.IsRanged && Occupancy.IsMelee(sim, c) && !cache.Occupancy.TakePlace(self, target))
            {
                // Б1: the places at this target are taken (maxMeleePerTarget): look for another one at the next think.
                values[i] = c with { Target = EntityId.None, NextThinkTick = sim.Tick + 1 };
            }
            else if (inReach)
            {
                Attack(sim, world, self, target, ownTile, distance, stats, forge, i);
            }
            else if (Siege.Fortifications.TryStrikeGate(sim, world, self, values, i, stats, ownTile))
            {
                // Stopped in front of a whole enemy gate on the way to the target: strike the gate (slice C4).
            }
            else if (conduct.Chases)
            {
                Approach(sim, world, cache.Occupancy, self, target, ownTile, targetTile, stats, i);
            }
        }
    }

    // Б1: a fighter of the fight that stands on a tile another fighter (of a lower entity index) stands on walks to the nearest free
    // tile (ring by ring, towards its target or post) and claims it. True when it set off. The hero (the player's way), the
    // residents at their work (the job board moves them) and the climbers on a ladder stay.
    private static bool Separate(Simulation sim, GameWorld world, Occupancy occupancy, EntityId self, in Combatant c, in Conduct conduct, int ownTile)
    {
        if (world.Heroes.Has(self) || !Occupancy.TakesTile(sim, world, self, c) || !Occupancy.Stands(sim, world, self, out int tile)
            || (Battle.BattleRules.City(sim).IsResident(self) && !world.CombatOrders.Has(self)))
        {
            return false;
        }

        EntityId holder = occupancy.StandingAt(tile);
        if (holder == EntityId.None || holder == self)
        {
            return false;
        }

        int anchor = TargetIndex.CanFight(world.Combatants, c.Target) && sim.Positions.TryGet(c.Target, out Position t)
            ? (t.TileY * world.Size) + t.TileX
            : conduct.ReturnTile;
        AgentMovement.Route route = AgentMovement.RouteOf(sim, world, self);
        int free = occupancy.FreeTileNear(world, self, ownTile, anchor, SeparationRings, route.Pathfinder, route.Drops);
        if (free < 0 || !AgentMovement.TryPlan(sim, world, self, free, 0, sprint: false, out Mover planned) || !planned.IsMoving)
        {
            return false;
        }

        world.Movers.Get(self) = planned;
        occupancy.Claim(free, self);
        if (world.CombatOrders.TryGet(self, out CombatOrder order) && order.Kind == CombatOrderKind.Hold && order.Tile == tile)
        {
            world.CombatOrders.Get(self) = order with { Tile = free }; // the post moves with it, or it would walk back onto the taken tile
        }

        return true;
    }

    // Б8: a fighter of a broken squad steps off a tile another stands on first, as anyone; otherwise, away from its rally point
    // (Squads.RallyTile), it runs to a free tile there (the nearest within SeparationRings, claimed like a post), planning anew once in
    // ApproachRepathTicks (shifted by the entity index) or when it stands, at MoraleDef.FleeSpeedPermille of its pace (AgentMovement).
    // Without a rally point it stands where it is.
    private static void Flee(Simulation sim, GameWorld world, Occupancy occupancy, EntityId self, in Combatant c, int ownTile)
    {
        int rally = Morale.RallyTileOf(sim, world, self);
        if (Separate(sim, world, occupancy, self, c, new Conduct(false, -1, 0, false, rally), ownTile) || rally < 0
            || !world.Movers.TryGet(self, out Mover mover))
        {
            return;
        }

        int size = world.Size;
        int reach = sim.Content.Combat.MoraleRules.RallyReachTiles;
        bool homeward = mover.IsMoving
            && AgentMovement.Distance(mover.Goal % size, mover.Goal / size, rally % size, rally / size) <= reach + SeparationRings;
        if (AgentMovement.Distance(ownTile % size, ownTile / size, rally % size, rally / size) <= reach
            || (homeward && (sim.Tick + self.Index) % sim.Content.Combat.ApproachRepathTicks != 0))
        {
            return; // there, or on its way to the tile it claimed
        }

        // The way to the rally point ends on a tile next to it (the point may be a building's middle); a taken end gives the nearest free
        // tile around it. The way goes to that tile itself, so the others see it taken (a way to a goal with a range claims none).
        if (!AgentMovement.TryPlan(sim, world, self, rally, reach, sprint: false, out Mover planned) || !planned.IsMoving)
        {
            return;
        }

        int end = planned.Path[^1];
        if (AgentMovement.Distance(end % size, end / size, rally % size, rally / size) > reach)
        {
            // Wave 4.2 (AX65): the search ran out at its node limit and gave a part of the way. The fighter walks that part with the
            // rally point itself as its goal, so it counts as homeward and searches again every ApproachRepathTicks, not every tick.
            world.Movers.Get(self) = planned;
            return;
        }

        if (!occupancy.IsFree(end, self))
        {
            AgentMovement.Route route = AgentMovement.RouteOf(sim, world, self);
            end = occupancy.FreeTileNear(world, self, end, ownTile, SeparationRings, route.Pathfinder, route.Drops);
        }

        if (end >= 0 && end != ownTile && AgentMovement.TryPlan(sim, world, self, end, 0, sprint: false, out planned) && planned.IsMoving)
        {
            occupancy.Claim(end, self);
            world.Movers.Get(self) = planned;
        }
    }

    // Б1: whether the fighter may take the way `planned`: a way to stand at its end (range 0) needs that tile free, a way that waits
    // in front of a whole gate of the other side needs that tile free (the gate's front holds one fighter a tile: two at a gate of
    // two tiles). When it may, it claims both, and the next fighter looks elsewhere.
    private static bool AcceptPlan(GameWorld world, Occupancy occupancy, EntityId self, int ownTile, in Mover planned)
    {
        if (!planned.IsMoving)
        {
            return true;
        }

        int wait = GateWaitTile(world, self, planned);
        int stand = wait >= 0 ? wait : planned.GoalRange == 0 ? planned.Goal : -1;
        if (stand < 0)
        {
            return true;
        }

        if (stand != ownTile && !occupancy.IsFree(stand, self))
        {
            return false;
        }

        occupancy.Claim(stand, self);
        return true;
    }

    /// <summary>The tile of <paramref name="mover"/>'s way (from its step on) where it will wait in front of a whole gate of the other side, or -1.</summary>
    internal static int GateWaitTile(GameWorld world, EntityId self, in Mover mover)
    {
        Siege.WallLayer layer = world.Walls.Layer;
        if (layer.GateTiles == 0 || !mover.IsMoving)
        {
            return -1;
        }

        Pathfinding.PathSide side = AgentMovement.SideOf(world, self);
        IReadOnlyList<int> path = mover.Path;
        for (int i = mover.StepIndex; i + 1 < path.Count; i++)
        {
            if (layer.TryGetGate(path[i + 1], out EntityId gate, out Pathfinding.PathSide gateSide) && world.Walls.Bars(side, gate, gateSide)
                && !(layer.TryGetGate(path[i], out EntityId from, out _) && from == gate))
            {
                return path[i];
            }
        }

        return -1;
    }

    /// <summary>Rings around its tile a fighter looks through for a free tile to step aside to (Б1; a search bound, not balance).</summary>
    internal const int SeparationRings = 3;

    // The target this tick: the order's for an attack order; otherwise the current one while it can still be fought, and on a
    // think tick the nearest hostile fighter in the conduct's zone.
    // Iteration 2 (Б1, Б5): a melee fighter looks only for a target with a free place (maxMeleePerTarget) that it can get next to by
    // its own way (the gates by its GateMode, the jumps down); a shooter for any.
    private static EntityId PickTarget(Simulation sim, GameWorld world, CombatCache cache, EntityId self, in Combatant c, in Conduct conduct,
        in FighterStats stats, Position pos, int size, int ownTile, out bool thought)
    {
        thought = false;
        uint hostile = cache.HostileMask(c.Faction);
        if (world.CombatOrders.TryGet(self, out CombatOrder order) && order.Kind == CombatOrderKind.Attack)
        {
            // Б8: an attacked enemy that broke and ran out of reach counts as gone for anyone but a pursuer.
            if (TargetIndex.CanFight(world.Combatants, order.Target) && Squads.MayStrike(sim, world, self, order.Target))
            {
                return order.Target;
            }

            // The attacked enemy is gone: hold where it stands (command-mode.md). Wave 5b-1: an attack that remembers a post (a camp's
            // sortie, Raids.SortieRules) goes back to hold that post.
            world.CombatOrders.Get(self) = order.Tile >= 0 && !order.ByPlayer
                ? order with { Kind = CombatOrderKind.Hold, Target = EntityId.None, Stance = CombatStance.Defend }
                : order with { Kind = CombatOrderKind.Hold, Tile = (pos.TileY * size) + pos.TileX, Target = EntityId.None };
        }

        int anchorX = conduct.AnchorTile >= 0 ? conduct.AnchorTile % size : pos.TileX;
        int anchorY = conduct.AnchorTile >= 0 ? conduct.AnchorTile / size : pos.TileY;
        EntityId target = c.Target;
        if (target != EntityId.None && ((!IsFightable(sim, world, target, hostile, anchorX, anchorY, conduct.Radius)
            && (conduct.GuardTile < 0 || !IsFightable(sim, world, target, hostile, conduct.GuardTile % size, conduct.GuardTile / size, conduct.GuardRadius))
            && !IsShootingAt(sim, world, self, target, hostile, pos, conduct)) || !Squads.MayStrike(sim, world, self, target)))
        {
            target = EntityId.None;
        }

        int interval = sim.Content.Combat.ThinkIntervalTicks;
        if (conduct.Searches && ((sim.Tick + self.Index) % interval == 0 || (target == EntityId.None && c.NextThinkTick == sim.Tick)))
        {
            thought = true;
            bool melee = Occupancy.IsMelee(sim, c);

            // Wave 5-F1 (М12): an archer shoots the fighters in its reach before a ram whose roof stops its arrows (a wall's
            // archers spent the whole siege on the ram at the gate while the raid's archers shot them down); the roof only when nothing else.
            bool archer = !melee && sim.Content.Get<UnitDef>(c.Unit).Engine is null;
            int sight = archer && stats.IsRanged ? stats.Range : 0;
            var filter = new PlaceAndWay(sim, world, cache.Occupancy, self, melee, conduct.Chases, ownTile, roofless: archer, sight);
            EntityId nearest = FindNearest(world, cache, conduct, anchorX, anchorY, size, hostile, ref filter);
            if (nearest == EntityId.None && filter.SkippedRoof)
            {
                var any = new PlaceAndWay(sim, world, cache.Occupancy, self, melee, conduct.Chases, ownTile, roofless: false, sight);
                nearest = FindNearest(world, cache, conduct, anchorX, anchorY, size, hostile, ref any);
            }

            if (nearest != EntityId.None)
            {
                target = nearest;
            }
        }

        return target;
    }

    // The nearest target the filter accepts in the conduct's zone, else around its guard tile.
    private static EntityId FindNearest(GameWorld world, CombatCache cache, in Conduct conduct, int anchorX, int anchorY, int size, uint hostile,
        ref PlaceAndWay filter)
    {
        EntityId nearest = cache.Index.FindNearest(anchorX, anchorY, conduct.Radius, hostile, world.Combatants, ref filter, out _);
        if (nearest == EntityId.None && conduct.GuardTile >= 0)
        {
            nearest = cache.Index.FindNearest(conduct.GuardTile % size, conduct.GuardTile / size, conduct.GuardRadius, hostile, world.Combatants, ref filter, out _);
        }

        return nearest;
    }

    // 24.10.2026: a fighter that chases keeps a shooter on the ground that is shooting at it while the shooter stands within
    // its sight, even out of its order's zone (the contact of an objective, the leash of a post): otherwise a squad on an
    // objective stood still under the arrows of an archer one tile past the contact radius until it was dead (seen in the
    // M4 acceptance scenario). A shooter on a wall or tower is not chased; that is what walls are for.
    private static bool IsShootingAt(Simulation sim, GameWorld world, EntityId self, EntityId target, uint hostile, Position pos, in Conduct conduct)
    {
        if (!conduct.Chases || !world.Combatants.TryGet(target, out Combatant shooter) || shooter.Target != self
            || sim.Content.Get(shooter.Unit) is not UnitDef { IsRanged: true })
        {
            return false;
        }

        UnitDef own = sim.Content.Get<UnitDef>(world.Combatants.Get(self).Unit);
        return IsFightable(sim, world, target, hostile, pos.TileX, pos.TileY, own.SightTiles);
    }

    // True when `target` can be fought, is hostile and stands within `radius` of the anchor.
    private static bool IsFightable(Simulation sim, GameWorld world, EntityId target, uint hostile, int anchorX, int anchorY, int radius)
    {
        if (!world.Combatants.TryGet(target, out Combatant t) || t.Hp <= 0 || (t.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) != 0
            || t.Faction >= 32 || (hostile & (1u << t.Faction)) == 0 || !sim.Positions.TryGet(target, out Position p))
        {
            return false;
        }

        return AgentMovement.Distance(anchorX, anchorY, p.TileX, p.TileY) <= radius;
    }

    // In reach: stop walking (the hero keeps its player's way) and strike or shoot when the cooldown allows.
    private static void Attack(Simulation sim, GameWorld world, EntityId self, EntityId target, int ownTile, int distance, in FighterStats stats,
        int forge, int slot)
    {
        if (!world.Heroes.Has(self) && world.Movers.TryGet(self, out Mover mover) && mover.IsMoving)
        {
            world.Movers.Get(self) = mover.Halt();
        }

        Span<Combatant> values = world.Combatants.Values;
        if (values[slot].Cooldown > 0 || world.SiegeHooks.IsClimbing(self))
        {
            return;
        }

        if (stats.IsRanged)
        {
            // Wave 4a (Б14, Б15): an engine shoots set up, crewed and not too close; an archer that works a fitted ballista shoots no arrow.
            UnitDef shooter = sim.Content.Get<UnitDef>(values[slot].Unit);
            if (!Siege.Engines.EngineRules.MayShoot(sim, world, self, shooter, distance) || Siege.Engines.BallistaFits.IsCrewing(sim, world, self))
            {
                return;
            }

            if (Projectiles.TryFire(sim, world, self, target, ownTile, distance, stats))
            {
                values[slot] = values[slot] with { Cooldown = stats.CooldownTicks };
                Siege.Engines.EngineRules.OnShot(sim, world, self, shooter, target);
            }

            return;
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Combat];
        int defense = DefenseAgainst(sim, world, self, target, forge, melee: true);

        // Б19: the one counters table (attack tag × target tag) inside the clamp; neutral for every pair of fighters today.
        // Step 4 wave 4.6 (A3-28): every star of the attacker's regiment adds to it.
        // Step 4 wave 4.14 (A3-33): a stronghold's chief near strengthens the blows of his fighters.
        int counter = Factions.ChiefHallRules.Aura(sim, world, self, Veterans.Scale(sim, world, self, DamageFormula.CounterPermille(sim.Content.Combat,
            sim.Content.Get<UnitDef>(values[slot].Unit), sim.Content.Get<UnitDef>(world.Combatants.Get(target).Unit))));
        if (sim.Content.Siege.Stones is { Enabled: true } stones && world.SiegeHooks.RaiseAt(ownTile) >= 2 && world.SiegeHooks.IsClimbing(target))
        {
            // Wave 5b-1: from the wall a defender drops a stone on the climber below instead of a blow; the ladder suffers too.
            values[slot] = values[slot] with { Cooldown = stones.CooldownTicks };
            int stone = DamageFormula.Roll(rng, stones.DamageMin, stones.DamageMax);
            Position at = sim.Positions.Get(target);
            int foot = (at.TileY * world.Size) + at.TileX;
            world.AddCombatEvent(sim.Tick, CombatEventKind.StoneThrown, self, target, string.Empty, string.Empty, at.TileX, at.TileY);
            Hit(sim, HitKind.Stone, self, target, DamageFormula.Damage(sim.Content.Combat, stone, stats.Attack, defense, counter), stones.DamageMin, stones.DamageMax,
                ownTile);
            Siege.LadderRules.Damage(sim, world.Walls.Layer.LadderAt(foot), stones.LadderDamage);
            return;
        }

        values[slot] = values[slot] with { Cooldown = stats.CooldownTicks };
        int roll = DamageFormula.Roll(rng, stats.DamageMin, stats.DamageMax);

        // Б7, Б8: a blow from the side or the back of the target's squad hits harder and shakes it (a wavering attacker's less); a
        // rider's first blow after a run is a charge.
        int targetTile = sim.Positions.TryGet(target, out Position tp) ? (tp.TileY * world.Size) + tp.TileX : ownTile;
        int attack = Math.Max(0, stats.Attack + Morale.OnHit(sim, world, self, target, ownTile, targetTile));
        int damage = DamageFormula.Damage(sim.Content.Combat, roll, attack, defense, counter);
        if (Morale.TryCharge(sim, world, self, target))
        {
            damage = (int)((long)damage * sim.Content.Combat.SquadRules.ChargePermille / 1000);
        }

        Hit(sim, HitKind.Melee, self, target, damage, stats.DamageMin, stats.DamageMax, ownTile);
    }

    // Out of reach: walk towards the target, planning again at most once in ApproachRepathTicks (offset by the entity index)
    // unless standing still. A target that cannot be reached is dropped. Б1: a melee fighter takes a place at its target and
    // walks to a free tile next to it, the front first (the one nearest to it), at the target's height (onto a wall over a
    // ladder, the stairs or a gate, slice C4); with every place taken, or no free tile, it looks for another target.
    private static void Approach(Simulation sim, GameWorld world, Occupancy occupancy, EntityId self, EntityId target, int ownTile, int targetTile,
        in FighterStats stats, int slot)
    {
        if (!world.Movers.TryGet(self, out Mover mover) || world.Heroes.Has(self))
        {
            return;
        }

        if (mover.IsMoving && (sim.Tick + self.Index) % sim.Content.Combat.ApproachRepathTicks != 0)
        {
            return;
        }

        Span<Combatant> values = world.Combatants.Values;
        Mover planned;
        bool found;
        int size = world.Size;
        if (stats.IsRanged && sim.Content.Get<UnitDef>(values[slot].Unit).Engine is null
            && AgentMovement.Distance(ownTile % size, ownTile / size, targetTile % size, targetTile / size) <= stats.Range)
        {
            // Step 3b (wave 3б.2): in range but a wall between (else it would have shot): to the nearest tile it can get to that sees the target.
            int place = FiringPosition(sim, world, self, ownTile, targetTile, stats.Range);
            if (place >= 0 && mover.IsMoving && mover.Goal == place && mover.GoalRange == 0)
            {
                return; // on its way there already
            }

            planned = Mover.Idle;
            found = place >= 0 && AgentMovement.TryPlan(sim, world, self, place, 0, sprint: false, out planned);
        }
        else if (stats.IsRanged || !Occupancy.IsMelee(sim, values[slot]))
        {
            found = AgentMovement.TryPlan(sim, world, self, targetTile, stats.Range, sprint: false, out planned);
        }
        else
        {
            AgentMovement.Route route = AgentMovement.RouteOf(sim, world, self);
            int place = ChasesUpTheWall(world, self, targetTile) && occupancy.TakePlace(self, target)
                ? occupancy.FreePlaceNextTo(world, self, ownTile, targetTile, route.Pathfinder, route.Drops)
                : -1;
            if (place >= 0 && mover.IsMoving && mover.Goal == place && mover.GoalRange == 0)
            {
                return; // on its way to that place already
            }

            planned = Mover.Idle;
            found = place >= 0 && AgentMovement.TryPlan(sim, world, self, place, 0, sprint: false, out planned);
        }

        if (found && AcceptPlan(world, occupancy, self, ownTile, planned))
        {
            world.Movers.Get(self) = planned;
        }
        else if (found)
        {
            // Б1: the way waits in front of a gate where another stands already: wait here instead of crowding it.
            world.Movers.Get(self) = mover.IsMoving ? mover.Halt() : mover;
        }
        else
        {
            values[slot] = values[slot] with { Target = EntityId.None, NextThinkTick = sim.Tick + 1 };
            if (sim.Log.IsEnabled(LogLevel.Debug))
            {
                sim.Log.Write(sim.Tick, LogLevel.Debug, LogCategory, "{self} cannot reach {target}", LogField.Of("self", self.ToString()),
                    LogField.Of("target", target.ToString()));
            }
        }
    }

    /// <summary>
    /// Step 3b (wave 3б.2): the nearest tile to <paramref name="ownTile"/> (ring by ring, row by row) within <paramref name="range"/> of
    /// <paramref name="targetTile"/> that <paramref name="self"/> can get to by its own way (the gates by its side, the jumps down) and from
    /// which it has a line of fire on the target (<see cref="Siege.ISiegeHooks.LineOfFire"/>: over a wall only from its top), or -1. A
    /// shooter with a wall between it and its target stood within its range for ever, neither shooting nor walking (the plunder of a camp
    /// held by one warrior behind the palisade never began).
    /// </summary>
    internal static int FiringPosition(Simulation sim, GameWorld world, EntityId self, int ownTile, int targetTile, int range)
    {
        int size = world.Size;
        int ox = ownTile % size;
        int oy = ownTile / size;
        int tx = targetTile % size;
        int ty = targetTile / size;
        AgentMovement.Route route = AgentMovement.RouteOf(sim, world, self);
        int from = Posts.StandingTile(route.Pathfinder.Grid, ox, oy);
        if (from < 0 || range <= 0)
        {
            return -1;
        }

        int rings = range + AgentMovement.Distance(ox, oy, tx, ty);
        for (int r = 1; r <= rings; r++)
        {
            for (int y = Math.Max(0, oy - r); y <= Math.Min(size - 1, oy + r); y++)
            {
                for (int x = Math.Max(0, ox - r); x <= Math.Min(size - 1, ox + r); x++)
                {
                    int tile = (y * size) + x;
                    int toTarget = AgentMovement.Distance(x, y, tx, ty);
                    if (AgentMovement.Distance(x, y, ox, oy) == r && toTarget >= 1 && toTarget <= range
                        && route.Pathfinder.IsReachable(from, tile, route.Drops) && world.SiegeHooks.LineOfFire(tile, targetTile))
                    {
                        return tile;
                    }
                }
            }
        }

        return -1;
    }

    // Б1, Б5: the filter of a target search: a melee fighter takes only a target with a free place that it can get next to (a
    // tile at the target's height reachable by its way: the gates by its GateMode, the jumps down); a fighter that does not chase
    // only checks the place. Wave 5-F1: with `roofless` an archer passes over a target under a roof (UnitDef.ArrowCoverPermille of a ram; a
    // mantlet's cover is a shield for the fighters behind it, Mantlets) and remembers that it did, so the search can be repeated without it
    // when nothing else stands in reach. Step 3b (wave 3б.2): a shooter with `range` (an archer, not an engine) passes over a target within its
    // range that a wall hides from it, unless it chases and has a tile to get to from which it can shoot (FiringPosition).
    private struct PlaceAndWay(Simulation sim, GameWorld world, Occupancy occupancy, EntityId self, bool melee, bool chases, int ownTile, bool roofless,
        int range = 0)
        : ITargetFilter
    {
        private AgentMovement.Route _route;
        private int _from = -2;

        /// <summary>True once a target was passed over for its roof.</summary>
        public bool SkippedRoof { get; private set; }

        // In its reach with a line of fire, out of its reach (it walks up first), or behind a wall with a tile to shoot it from.
        private readonly bool CanShootSomeday(EntityId candidate)
        {
            if (!sim.Positions.TryGet(candidate, out Position t))
            {
                return true;
            }

            int size = world.Size;
            int targetTile = (t.TileY * size) + t.TileX;
            if (AgentMovement.Distance(ownTile % size, ownTile / size, t.TileX, t.TileY) > range || world.SiegeHooks.LineOfFire(ownTile, targetTile))
            {
                return true;
            }

            return chases && FiringPosition(sim, world, self, ownTile, targetTile, range) >= 0;
        }

        public bool Accepts(EntityId candidate)
        {
            // Б8: the fighters of a broken squad are let go, but by a pursuer or in passing.
            if (!Squads.MayStrike(sim, world, self, candidate))
            {
                return false;
            }

            if (roofless && sim.Content.Get<UnitDef>(world.Combatants.Get(candidate).Unit) is { ArrowCoverPermille: > 0 } roofed
                && roofed.Engine != Siege.Engines.Mantlets.Kind)
            {
                SkippedRoof = true;
                return false;
            }

            if (!melee)
            {
                return range <= 0 || CanShootSomeday(candidate);
            }

            if (!occupancy.HasPlace(self, candidate))
            {
                return false;
            }

            if (!chases || !sim.Positions.TryGet(candidate, out Position t))
            {
                return true;
            }

            int targetTile = (t.TileY * world.Size) + t.TileX;
            if (!ChasesUpTheWall(world, self, targetTile))
            {
                return false;
            }

            if (_from == -2)
            {
                _route = AgentMovement.RouteOf(sim, world, self);
                Pathfinding.PassabilityGrid grid = _route.Pathfinder.Grid;
                _from = Posts.StandingTile(grid, ownTile % world.Size, ownTile / world.Size);
            }

            return _from >= 0 && CanGetNextTo(world, _route, _from, targetTile);
        }
    }

    // Б5 (03 §7.3, S5): a melee fighter of the gate's role does not chase a defender up onto a wall or a tower: the way of its
    // tactic is the gate, not a ladder; it strikes the gate or what comes within its reach. Every other fighter may.
    private static bool ChasesUpTheWall(GameWorld world, EntityId self, int targetTile) =>
        world.SiegeHooks.RaiseAt(targetTile) <= Pathfinding.PassabilityGrid.MaxClimb || !AgentMovement.IsGateRole(world, self);

    // True when a walker on `from` can get onto a tile next to `target` at its height (one step at most), by `route`.
    internal static bool CanGetNextTo(GameWorld world, in AgentMovement.Route route, int from, int target)
    {
        Pathfinding.PassabilityGrid grid = route.Pathfinder.Grid;
        int size = world.Size;
        int raise = world.SiegeHooks.RaiseAt(target);
        for (int d = 0; d < Pathfinding.PassabilityGrid.DirectionCount; d++)
        {
            int x = (target % size) + Pathfinding.PassabilityGrid.DirectionX(d);
            int y = (target / size) + Pathfinding.PassabilityGrid.DirectionY(d);
            if (grid.Contains(x, y) && grid.IsPassable(x, y) && Math.Abs(world.SiegeHooks.RaiseAt((y * size) + x) - raise) <= Pathfinding.PassabilityGrid.MaxClimb
                && route.Pathfinder.IsReachable(from, (y * size) + x, route.Drops))
            {
                return true;
            }
        }

        return false;
    }

    // Without a target: walk back to the post (or the objective, or the hero) when standing elsewhere. Б1: a post another fighter
    // stands on is given up for the nearest free tile around it, and one standing near it already stays.
    private static void GoBack(Simulation sim, GameWorld world, Occupancy occupancy, EntityId self, in Conduct conduct, int ownTile)
    {
        if (conduct.ReturnTile < 0 || !world.Movers.TryGet(self, out Mover mover) || world.Heroes.Has(self))
        {
            return;
        }

        if (world.CombatOrders.TryGet(self, out CombatOrder follow) && follow.Kind == CombatOrderKind.Follow)
        {
            FollowHero(sim, world, self, follow, mover, conduct, ownTile);
            return;
        }

        if (mover.IsMoving)
        {
            return;
        }

        int size = world.Size;
        int distance = AgentMovement.Distance(ownTile % size, ownTile / size, conduct.ReturnTile % size, conduct.ReturnTile / size);
        if (distance <= conduct.ReturnRange)
        {
            return;
        }

        int goal = conduct.ReturnTile;
        if (conduct.ReturnRange == 0 && !occupancy.IsFree(goal, self))
        {
            if (distance <= SeparationRings && occupancy.IsFree(ownTile, self) && world.SiegeHooks.RaiseAt(ownTile) == world.SiegeHooks.RaiseAt(goal))
            {
                return; // as near to the taken post as it gets
            }

            AgentMovement.Route route = AgentMovement.RouteOf(sim, world, self);
            goal = occupancy.FreeTileNear(world, self, goal, ownTile, SeparationRings, route.Pathfinder, route.Drops);
            if (goal < 0)
            {
                return;
            }
        }

        if (AgentMovement.TryPlan(sim, world, self, goal, conduct.ReturnRange, sprint: false, out Mover planned)
            || (conduct.ReturnRange == 0 && world.CombatOrders.TryGet(self, out CombatOrder order) && order.ByPlayer
                && Posts.TryPlanTo(sim, world, self, goal, out planned)))
        {
            // 25.10.2026: back to a post on a wall or a tower that cannot be walked onto, over its foot.
            if (AcceptPlan(world, occupancy, self, ownTile, planned))
            {
                world.Movers.Get(self) = planned;
            }
        }
        else if (conduct.ReturnRange == 0 && world.CombatOrders.TryGet(self, out CombatOrder post) && post.ByPlayer && post.Tile == conduct.ReturnTile)
        {
            Posts.TryClimb(sim, world, self, ownTile, conduct.ReturnTile);
        }
    }

    // 27.10.2026: a follower without a target walks to its own cell around the hero (CommandOrders.FollowCell; the conduct's
    // return tile is the hero's) and picks it anew when the hero is more than FollowRepathTiles from the tile the cell was
    // picked around (kept as the order's tile), when it stands still and the hero has moved, and once in ApproachRepathTicks
    // (offset by the entity index) otherwise, which brings it back after a chase. Without a cell it walks to within
    // FollowTiles of the hero, as before.
    private static void FollowHero(Simulation sim, GameWorld world, EntityId self, CombatOrder order, Mover mover, in Conduct conduct, int ownTile)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        int size = world.Size;
        int hero = conduct.ReturnTile;
        int anchor = order.Tile;
        bool due = anchor < 0
            || AgentMovement.Distance(anchor % size, anchor / size, hero % size, hero / size) > balance.FollowRepathTiles
            || (!mover.IsMoving && anchor != hero)
            || (sim.Tick + self.Index) % balance.ApproachRepathTicks == 0;
        if (!due)
        {
            return;
        }

        if (anchor != hero)
        {
            world.CombatOrders.Get(self) = order with { Tile = hero };
        }

        int cell = CommandOrders.FollowCell(sim, world, self, hero);
        if (cell >= 0 && (mover.IsMoving ? mover.Goal == cell : ownTile == cell))
        {
            return;
        }

        Mover planned;
        if (cell >= 0 && AgentMovement.TryPlan(sim, world, self, cell, 0, sprint: false, out planned))
        {
            world.Movers.Get(self) = planned;
        }
        else if (AgentMovement.Distance(ownTile % size, ownTile / size, hero % size, hero / size) > conduct.ReturnRange
            && AgentMovement.TryPlan(sim, world, self, hero, conduct.ReturnRange, sprint: false, out planned))
        {
            world.Movers.Get(self) = planned;
        }
    }

    // A move order ends where the fighter stops: from then on it holds there (command-mode.md). 25.10.2026: a fighter of the
    // player that stopped next to its post on a wall or a tower is put on it first (true then; `ownTile` is the post); one
    // that stopped to fight back keeps its move and walks on afterwards; a melee fighter of the player holds its post on the
    // ground with the stance «defend» (it fights what comes within the leash and walks back), anybody else with «hold».
    private static bool FinishMove(Simulation sim, GameWorld world, EntityId self, ref int ownTile, in Combatant c, UnitDef unit)
    {
        if (!world.CombatOrders.TryGet(self, out CombatOrder order) || order.Kind != CombatOrderKind.Move
            || (world.Movers.TryGet(self, out Mover mover) && mover.IsMoving))
        {
            return false;
        }

        bool climbed = order.ByPlayer && Posts.TryClimb(sim, world, self, ownTile, order.Tile);
        if (climbed)
        {
            ownTile = order.Tile;
        }
        else if (ownTile != order.Tile && c.Target != EntityId.None && TargetIndex.CanFight(world.Combatants, c.Target))
        {
            return false;
        }

        bool defends = order.ByPlayer && !unit.IsRanged && world.SiegeHooks.RaiseAt(ownTile) == 0;
        world.CombatOrders.Get(self) = order with { Kind = CombatOrderKind.Hold, Tile = ownTile, Stance = defends ? CombatStance.Defend : CombatStance.Hold };
        return climbed;
    }

    // Health reached 0: the hero goes down, a resident dies for good, any other fighter is removed (its loot is lost). Step 4, wave 4.17 (A3-29):
    // a fighter of the player who falls in a battle may be carried off wounded instead — it leaves the field the same way, but rises again.
    private static void Kill(Simulation sim, GameWorld world, EntityId entity, EntityId killer, HitKind cause)
    {
        ref Combatant c = ref world.Combatants.Get(entity);
        c = c with { Hp = 0, Target = EntityId.None, Cooldown = 0 };
        bool wounded = Army.WoundedRules.WillCarry(sim, world, entity);
        Battle.BattleRules.OnFell(sim, entity, killer, cause, wounded); // iteration 2 (Б21): the theatre names the fallen while it is still in the stores
        Morale.OnKilled(sim, world, entity); // iteration 2 (Б8): its squad loses heart while it is still a member
        if (c.Faction != FactionIds.Player)
        {
            Veterans.OnKill(sim, world, killer, c.Unit); // step 4 wave 4.6 (A3-28): the killer's regiment counts it
        }

        if (world.Heroes.Has(entity))
        {
            c = c with { Flags = c.Flags | CombatantConditions.Downed };
            world.CombatOrders.Remove(entity);
            int lost = HeroRules.GoDown(sim, world, entity);
            Report(sim, world, CombatEventKind.HeroDowned, entity, killer, string.Empty);
            sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "The hero is down and lost {lost} stacks; it rises in {ticks} ticks",
                LogField.Of("lost", lost), LogField.Of("ticks", sim.Content.Combat.HeroDownedTicks));
            return;
        }

        Raids.CampaignRules.OnKilled(sim, world, entity, c.Faction, wounded); // wave 5b-2: the campaign counts its fallen and the enemies slain
        Factions.ChiefHallRules.OnKilled(sim, world, entity, c.Unit, c.Faction); // step 4, wave 4.14 (A3-33): a stronghold's chief fell
        if (wounded)
        {
            Army.WoundedRules.CarryOff(sim, world, entity, killer); // step 4, wave 4.17: the wounded record, the event, the entity leaves
            return;
        }

        Regiments.OnFell(sim, world, entity, killer); // step 4, wave 4.18 (A3-28): the chronicle names the regiment's fallen

        if (world.Residents.TryGet(entity, out Resident resident))
        {
            Raids.RaidTactics.OnResidentKilled(sim, world, killer, WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)));
            Report(sim, world, CombatEventKind.ResidentKilled, entity, killer, ResidentRules.NameOf(sim.Content, resident));
            ResidentRules.Die(sim, entity);
            return;
        }

        // Wave 5b-1: a siege engine is no enemy when it is the player's own; any engine's end is told apart.
        UnitDef dead = sim.Content.Get<UnitDef>(c.Unit);
        if (c.Faction != FactionIds.Player)
        {
            Report(sim, world, CombatEventKind.EnemyKilled, entity, killer, dead.Id);
        }

        if (dead.Engine is not null)
        {
            Position at = sim.Positions.TryGet(entity, out Position p) ? p : Position.FromTile(-1, -1);
            world.AddCombatEvent(sim.Tick, CombatEventKind.EngineDestroyed, entity, killer, dead.Id, c.Faction == FactionIds.Player ? "player" : "enemy",
                sim.Positions.Has(entity) ? at.TileX : -1, sim.Positions.Has(entity) ? at.TileY : -1);
        }

        Raids.RaidTactics.OnFighterKilled(sim, world, entity); // wave 2: a raider counts among its party's fallen, its loot goes back
        Loot.LairRules.OnFighterKilled(sim, world, entity); // wave 4: the last guard of a place of power hands it to the player
        sim.Buffer.Destroy(entity);
    }

    private static void Report(Simulation sim, GameWorld world, CombatEventKind kind, EntityId subject, EntityId other, string name)
    {
        Position p = sim.Positions.TryGet(subject, out Position position) ? position : Position.FromTile(-1, -1);
        int x = sim.Positions.Has(subject) ? p.TileX : -1;
        int y = sim.Positions.Has(subject) ? p.TileY : -1;
        world.AddCombatEvent(sim.Tick, kind, subject, other, name, string.Empty, x, y);
        sim.Log.Write(sim.Tick, kind == CombatEventKind.EnemyKilled ? LogLevel.Info : LogLevel.Warning, LogCategory,
            "{kind}: {subject} {name} at {x},{y} (by {other})", LogField.Of("kind", kind.ToString()), LogField.Of("subject", subject.ToString()),
            LogField.Of("name", name), LogField.Of("x", x), LogField.Of("y", y), LogField.Of("other", other.ToString()));
    }

    // Derived per-world state: the spatial index, the hostility of the factions this tick and the unit of each profession.
    private sealed class CombatCache
    {
        private readonly DefId[] _unitOfProfession;
        private readonly uint[] _hostile;

        public CombatCache(ContentCatalog content, int mapSize)
        {
            Content = content;
            Index = new TargetIndex(mapSize, content.Combat.BucketTiles);
            _unitOfProfession = new DefId[content.Count + 1];
            foreach (ProfessionDef profession in content.Professions)
            {
                if (content.TryGetId(profession.Id, out DefId id))
                {
                    _unitOfProfession[id.Value] = Combatants.UnitOfProfession(content, id);
                }
            }

            _hostile = new uint[Math.Min(32, FactionIds.Count(content))];
        }

        public ContentCatalog Content { get; }

        public TargetIndex Index { get; }

        // Б1: who stands where and the places at the targets, rebuilt every tick of the fight.
        public Occupancy Occupancy { get; } = new();

        public DefId UnitOfProfession(DefId profession) => _unitOfProfession[profession.Value];

        public uint HostileMask(byte faction) => faction < _hostile.Length ? _hostile[faction] : 0;

        // Recomputes which factions fight each other; true when two hostile factions are both on the map.
        public bool UpdateHostility(Simulation sim, uint present)
        {
            bool fighting = false;
            for (int a = 0; a < _hostile.Length; a++)
            {
                uint mask = 0;
                if ((present & (1u << a)) != 0)
                {
                    for (int b = 0; b < _hostile.Length; b++)
                    {
                        if ((present & (1u << b)) != 0 && FactionRules.IsHostile(sim, a, b))
                        {
                            mask |= 1u << b;
                        }
                    }
                }

                _hostile[a] = mask;
                fighting |= mask != 0;
            }

            return fighting;
        }
    }
}
