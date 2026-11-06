using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Logging;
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
internal static class Projectiles
{
    /// <summary>
    /// Fires a projectile of <paramref name="shooter"/> from tile <paramref name="fromTile"/> at <paramref name="target"/>,
    /// <paramref name="distance"/> tiles away; false (nothing fired) while the limit of projectiles in flight is reached.
    /// </summary>
    public static bool TryFire(Simulation sim, GameWorld world, EntityId shooter, EntityId target, int fromTile, int distance, in FighterStats stats)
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
        int toTile = sim.Positions.TryGet(target, out Position at) ? (at.TileY * world.Size) + at.TileX : -1;
        sim.CombatFeed.Write(new CombatHit(0, sim.Tick, HitKind.Arrow, shooter, target, EntityId.None, 0, CombatRules.Short(stats.DamageMin),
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

    private static void Land(Simulation sim, GameWorld world, Projectile p, int forgeLevel)
    {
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

        // Wave 5b-1: a roof over the target (a ram's, UnitDef.ArrowCoverPermille) stops that share of the arrows; a roll only then.
        UnitDef struck = sim.Content.Get<UnitDef>(world.Combatants.Get(p.Target).Unit);
        int roof = struck.ArrowCoverPermille;
        if (roof > 0 && rng.ChancePermille(roof))
        {
            Covered(sim, world, p);
            return;
        }

        // Б19: the counter of the shooter's attack tag on the target; a shooter that died in flight shoots neutral (the projectile keeps
        // no tag of its own until the save format of 3b), which is what every arrow does today.
        int counter = world.Combatants.TryGet(p.Shooter, out Combatant shooter) && sim.Entities.IsAlive(p.Shooter)
            ? DamageFormula.CounterPermille(sim.Content.Combat, sim.Content.Get<UnitDef>(shooter.Unit), struck)
            : CountersDef.Neutral;
        int defense = CombatRules.DefenseAgainst(sim, world, p.Shooter, p.Target, forgeLevel, melee: false);
        int roll = DamageFormula.Roll(rng, p.DamageMin, p.DamageMax);
        CombatRules.Hit(sim, HitKind.Arrow, p.Shooter, p.Target, DamageFormula.Damage(sim.Content.Combat, roll, p.Attack, defense, counter), p.DamageMin,
            p.DamageMax, p.FromTile);
    }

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
