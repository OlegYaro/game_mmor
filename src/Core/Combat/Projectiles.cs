using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Siege.Engines;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// Arrows and bolts (ADR 0014 b, GDD 11.1): a shot is a <see cref="Projectile"/> in <see cref="CombatState.Projectiles"/>
/// that flies one tick per tile of Chebyshev distance (the weapon's <see cref="WeaponDef.ProjectileTicksPerTile"/>) and
/// homes in on its target: it never misses, unless the target is gone when it arrives or the battlements in front of the
/// target catch it (<see cref="Siege.ISiegeHooks.CoverPermille"/>, a roll of the <c>combat</c> stream) or a roof over it does (wave 5b-1:
/// a ram's <see cref="UnitDef.ArrowCoverPermille"/>, another roll, only at such a target). The damage is rolled
/// on impact with the Attack the shooter had when it shot. At most <see cref="CombatBalanceDef.MaxProjectiles"/> fly at
/// once; a shooter waits while the limit is reached. There is no friendly fire.
/// </summary>
/// <remarks>
/// Wave 4a (Б14, Б15): an engine's bolt or stone flies the same way. A roof and a mantlet stop only arrows (a shot of no engine,
/// 03_combat_design §6.2): an arrow at a fighter in the cover arc of a mantlet of its side strikes the mantlet with its
/// <see cref="UnitDef.ArrowCoverPermille"/> (<see cref="Mantlets"/>). A stone may fly at a wall, a tower or a gate (its target is the
/// building): it lands on the footprint tile nearest to where it was shot from (<see cref="Siege.Fortifications.Damage"/>, the counter of
/// <see cref="EngineRules.BuildingCounterPermille"/>). A shot with <see cref="UnitDef.SplashTiles"/> also strikes every hostile fighter
/// within that many tiles of where it lands, each with its own roll and counter. A ballista fitted to a tower shoots with the tower as its
/// shooter and the numbers of <see cref="BallistaFitDef.Unit"/>.
/// </remarks>
internal static class Projectiles
{
    /// <summary>
    /// Fires a projectile of <paramref name="shooter"/> from tile <paramref name="fromTile"/> at <paramref name="target"/>,
    /// <paramref name="distance"/> tiles away; false (nothing fired) while the limit of projectiles in flight is reached.
    /// </summary>
    public static bool TryFire(Simulation sim, GameWorld world, EntityId shooter, EntityId target, int fromTile, int distance, in FighterStats stats)
    {
        int toTile = sim.Positions.TryGet(target, out Position at) ? (at.TileY * world.Size) + at.TileX : -1;
        return TryFireAt(sim, world, shooter, target, fromTile, toTile, distance, stats);
    }

    /// <summary>
    /// <see cref="TryFire"/> with the tile the shot flies to given (<paramref name="toTile"/>, for the view only): a stone at a building,
    /// which has no position of its own (wave 4a).
    /// </summary>
    public static bool TryFireAt(Simulation sim, GameWorld world, EntityId shooter, EntityId target, int fromTile, int toTile, int distance, in FighterStats stats)
    {
        CombatState state = world.Combat;
        if (state.ProjectilesList.Count >= sim.Content.Combat.MaxProjectiles)
        {
            return false;
        }

        long flight = Math.Max(1L, (long)Math.Max(1, distance) * Math.Max(1, stats.ProjectileTicksPerTile));
        int id = state.NextProjectileId;
        state.ProjectilesList.Add(new Projectile(id, shooter, target, fromTile, sim.Tick + flight, stats.Attack, stats.DamageMin, stats.DamageMax));
        state.NextProjectileId = id + 1;

        // Б2: the shot leaves for the view (no damage yet; the landing is written by Land).
        sim.CombatFeed.Write(new CombatHit(0, sim.Tick, KindOf(ShooterUnit(sim, world, shooter)), shooter, target, EntityId.None, 0, CombatRules.Short(stats.DamageMin),
            CombatRules.Short(stats.DamageMax), false, fromTile, toTile, (byte)Math.Min(byte.MaxValue, flight)));
        return true;
    }

    /// <summary>
    /// Every projectile whose impact tick has come lands, in number order: on a target that can still be hurt it rolls the
    /// cover, then the damage; on a target that is gone it is lost. The landed ones leave the list.
    /// </summary>
    public static void Update(Simulation sim, GameWorld world, int forgeLevel)
    {
        List<Projectile> flying = world.Combat.ProjectilesList;
        if (flying.Count == 0)
        {
            return;
        }

        int kept = 0;
        for (int i = 0; i < flying.Count; i++)
        {
            Projectile p = flying[i];
            if (p.ImpactTick > sim.Tick)
            {
                flying[kept++] = p;
                continue;
            }

            Land(sim, world, p, forgeLevel);
        }

        flying.RemoveRange(kept, flying.Count - kept);
    }

    /// <summary>
    /// The unit whose numbers and tags a shot of <paramref name="shooter"/> carries: a living fighter's own unit, the
    /// <see cref="BallistaFitDef.Unit"/> of a tower with a fitted ballista; null for a shooter that is gone.
    /// </summary>
    internal static UnitDef? ShooterUnit(Simulation sim, GameWorld world, EntityId shooter)
    {
        if (world.Combatants.TryGet(shooter, out Combatant c) && sim.Entities.IsAlive(shooter))
        {
            return sim.Content.Get<UnitDef>(c.Unit);
        }

        return world.Buildings.Has(shooter) && world.Engines.TryGetFit(shooter, out _) && sim.Content.Siege.BallistaFit is { } fit
            && sim.Content.TryGet(fit.Unit, out UnitDef unit) ? unit : null;
    }

    private static void Land(Simulation sim, GameWorld world, Projectile p, int forgeLevel)
    {
        UnitDef? shooterUnit = ShooterUnit(sim, world, p.Shooter);
        if (world.Buildings.TryGet(p.Target, out Building building))
        {
            LandOnBuilding(sim, world, p, building, shooterUnit, forgeLevel);
            return;
        }

        if (!CombatRules.IsAlive(sim, p.Target) || IsSheltered(world, p.Target))
        {
            return; // the target died in flight, took shelter or left the map (audit C-6, 30.10.2026): the arrow falls
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Combat];
        int cover = world.SiegeHooks.CoverPermille(p.Shooter, p.Target);
        if (cover > 0 && rng.ChancePermille(cover))
        {
            if (sim.Log.IsEnabled(LogLevel.Debug))
            {
                sim.Log.Write(sim.Tick, LogLevel.Debug, CombatRules.LogCategory, "Projectile {id} hit the battlements in front of {target}",
                    LogField.Of("id", p.Id), LogField.Of("target", p.Target.ToString()));
            }

            Covered(sim, world, p);
            return;
        }

        // Wave 5b-1: a roof over the target (a ram's, UnitDef.ArrowCoverPermille) stops that share of the arrows; a roll only then. Wave 4a:
        // only arrows (no engine's bolt or stone); a mantlet of the target's side in front of it takes the arrow on its shield.
        bool arrow = shooterUnit?.Engine is null;
        EntityId struckEntity = p.Target;
        UnitDef struck = sim.Content.Get<UnitDef>(world.Combatants.Get(p.Target).Unit);
        int roof = arrow ? struck.ArrowCoverPermille : 0;
        if (roof > 0 && rng.ChancePermille(roof))
        {
            Covered(sim, world, p);
            return;
        }

        int targetTile = TileOf(sim, world, p.Target);
        if (arrow && struck.Engine is null && Mantlets.CoverFor(sim, world, p.Target, targetTile, p.FromTile) is var mantlet && mantlet != EntityId.None)
        {
            UnitDef shield = sim.Content.Get<UnitDef>(world.Combatants.Get(mantlet).Unit);
            if (shield.ArrowCoverPermille > 0 && rng.ChancePermille(shield.ArrowCoverPermille))
            {
                (struckEntity, struck) = (mantlet, shield);
            }
        }

        // Б19: the counter of the shooter's attack tag on the target; a shooter that died in flight shoots neutral (the projectile keeps
        // no tag of its own until the save format of 3b), which is what every arrow does today.
        // Step 4 wave 4.6 (A3-28): the stars of the shooter's regiment, while it is in one, add to it.
        int counter = shooterUnit is not null
            ? Factions.ChiefHallRules.Aura(sim, world, p.Shooter, Veterans.Scale(sim, world, p.Shooter, DamageFormula.CounterPermille(sim.Content.Combat, shooterUnit, struck)))
            : CountersDef.Neutral;
        int defense = CombatRules.DefenseAgainst(sim, world, p.Shooter, struckEntity, forgeLevel, melee: false);
        int roll = DamageFormula.Roll(rng, p.DamageMin, p.DamageMax);
        CombatRules.Hit(sim, KindOf(shooterUnit), p.Shooter, struckEntity, DamageFormula.Damage(sim.Content.Combat, roll, p.Attack, defense, counter), p.DamageMin,
            p.DamageMax, p.FromTile);
        Splash(sim, world, p, shooterUnit, targetTile, p.Target, forgeLevel);
    }

    // Wave 4a: a stone on a wall, a tower or a gate (a building with health left): the building's Defense and the counter on it, then the
    // splash around the footprint tile struck. A shot whose shooter is gone has no tag and falls.
    private static void LandOnBuilding(Simulation sim, GameWorld world, Projectile p, Building building, UnitDef? shooterUnit, int forgeLevel)
    {
        if (shooterUnit is null || !world.Durabilities.TryGet(p.Target, out Siege.Durability durability) || durability.Hp <= 0)
        {
            return;
        }

        DefenseDef? defense = Siege.SiegeHooks.WorkingLevel(sim.Content, building)?.Defense;
        int counter = EngineRules.BuildingCounterPermille(sim.Content.Combat, shooterUnit, defense?.Kind);
        int size = world.Size;
        int aim = EngineRules.Nearest(sim, building, p.FromTile % size, p.FromTile / size, size).Tile;
        if (counter > 0)
        {
            int roll = DamageFormula.Roll(sim.Rng[RngStreamId.Combat], p.DamageMin, p.DamageMax);
            int dealt = Siege.Fortifications.Damage(sim, p.Target, DamageFormula.Damage(sim.Content.Combat, roll, p.Attack, defense?.Defense ?? 0, counter), p.Shooter);
            sim.CombatFeed.Write(new CombatHit(0, sim.Tick, KindOf(shooterUnit), p.Shooter, EntityId.None, p.Target, CombatRules.Short(dealt), CombatRules.Short(p.DamageMin),
                CombatRules.Short(p.DamageMax), dealt > 0 && !world.Walls.IsWhole(p.Target), p.FromTile, aim, 0));
        }

        Splash(sim, world, p, shooterUnit, aim, EntityId.None, forgeLevel);
    }

    // Wave 4a: every hostile fighter (alive, not down or sheltered) within the shooter's SplashTiles of `center`, but `struck`, takes a roll
    // with its own Defense and counter, in entity order.
    private static void Splash(Simulation sim, GameWorld world, Projectile p, UnitDef? shooterUnit, int center, EntityId struck, int forgeLevel)
    {
        if (shooterUnit is not { SplashTiles: > 0 } || center < 0 || FactionOf(world, p.Shooter) is not { } faction)
        {
            return;
        }

        int size = world.Size;
        int cx = center % size;
        int cy = center / size;
        var victims = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        Span<Combatant> values = world.Combatants.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Combatant c = values[i];
            if (owners[i] != struck && c.Hp > 0 && (c.Flags & (CombatantConditions.Downed | CombatantConditions.Sheltered)) == 0
                && sim.Positions.TryGet(owners[i], out Position at) && AgentMovement.Distance(cx, cy, at.TileX, at.TileY) <= shooterUnit.SplashTiles
                && FactionRules.IsHostile(sim, faction, c.Faction))
            {
                victims.Add(owners[i]);
            }
        }

        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Combat];
        foreach (EntityId victim in victims)
        {
            if (!CombatRules.IsAlive(sim, victim))
            {
                continue;
            }

            int counter = DamageFormula.CounterPermille(sim.Content.Combat, shooterUnit, sim.Content.Get<UnitDef>(world.Combatants.Get(victim).Unit));
            int defense = CombatRules.DefenseAgainst(sim, world, p.Shooter, victim, forgeLevel, melee: false);
            int roll = DamageFormula.Roll(rng, p.DamageMin, p.DamageMax);
            CombatRules.Hit(sim, KindOf(shooterUnit), p.Shooter, victim, DamageFormula.Damage(sim.Content.Combat, roll, p.Attack, defense, counter), p.DamageMin, p.DamageMax,
                p.FromTile);
        }
    }

    // The faction of a shooter: a fighter's, a fitted tower's owner; null when it is gone.
    private static byte? FactionOf(GameWorld world, EntityId shooter)
    {
        if (world.Combatants.TryGet(shooter, out Combatant c))
        {
            return c.Faction;
        }

        if (world.Buildings.TryGet(shooter, out Building b) && EngineRules.OwnerOf(world, b) is var owner && owner != byte.MaxValue)
        {
            return owner;
        }

        return null;
    }

    // The feed's kind of a shot: a ballista's bolt, a catapult's stone, an arrow for every other shooter.
    private static HitKind KindOf(UnitDef? shooter) => shooter?.Engine switch
    {
        "ballista" => HitKind.Bolt,
        "catapult" or "trebuchet" => HitKind.Stone, // step 4, wave 4.12 (A3-09): the trebuchet's stone
        _ => HitKind.Arrow,
    };

    private static int TileOf(Simulation sim, GameWorld world, EntityId entity) =>
        sim.Positions.TryGet(entity, out Position at) && (uint)at.TileX < (uint)world.Size && (uint)at.TileY < (uint)world.Size ? (at.TileY * world.Size) + at.TileX : -1;

    // Б2: the arrow struck the battlements or a roof: no damage, for the view only.
    private static void Covered(Simulation sim, GameWorld world, Projectile p)
    {
        int toTile = sim.Positions.TryGet(p.Target, out Position at) ? (at.TileY * world.Size) + at.TileX : -1;
        sim.CombatFeed.Write(new CombatHit(0, sim.Tick, HitKind.Covered, p.Shooter, p.Target, EntityId.None, 0, CombatRules.Short(p.DamageMin),
            CombatRules.Short(p.DamageMax), false, p.FromTile, toTile, 0));
    }

    /// <summary>
    /// Drops every projectile in flight at <paramref name="target"/> (a member of the travelling party leaving the map, audit
    /// C-6, 30.10.2026); the others keep their order.
    /// </summary>
    public static void DropAimedAt(GameWorld world, EntityId target) =>
        world.Combat.ProjectilesList.RemoveAll(p => p.Target == target);

    // In a shelter or off the map (CombatantConditions.Sheltered): nothing hurts it there.
    private static bool IsSheltered(GameWorld world, EntityId target) =>
        world.Combatants.TryGet(target, out Combatant c) && (c.Flags & CombatantConditions.Sheltered) != 0;
}
