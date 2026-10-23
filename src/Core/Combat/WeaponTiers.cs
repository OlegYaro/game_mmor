using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// What a fighter strikes with (ADR 0014 a, b; decision b2): Attack, Defense, damage, reach, pace and sight.
/// </summary>
/// <param name="Attack">Attack with the weapon's bonus, the hero's characteristic or the resident's skill.</param>
/// <param name="Defense">Defense (the hero adds its characteristic).</param>
/// <param name="DamageMin">Least damage of a blow or shot.</param>
/// <param name="DamageMax">Most damage of a blow or shot.</param>
/// <param name="Range">Reach in tiles (Chebyshev); 1 is melee.</param>
/// <param name="CooldownTicks">Ticks between two blows or shots.</param>
/// <param name="SightTiles">Radius within which it picks a target.</param>
/// <param name="ProjectileTicksPerTile">Flight ticks of its projectiles per tile (ranged only).</param>
public readonly record struct FighterStats(
    int Attack,
    int Defense,
    int DamageMin,
    int DamageMax,
    int Range,
    int CooldownTicks,
    int SightTiles,
    int ProjectileTicksPerTile)
{
    /// <summary>True for a shooter: it fires projectiles instead of striking.</summary>
    public bool IsRanged => Range > 1;
}

/// <summary>
/// Weapon tiers (decision b2): the player's fighters take the tier of the best finished forge of their settlement
/// (<see cref="CombatBalanceDef.ForgeBuilding"/>, level 1..3; 0 without one), the hero's sword its fixed
/// <see cref="UnitDef.WeaponTier"/>. Weapons are not items and are never used up. Fighters of the AI factions fight at tier 0
/// (their settlements live on the strategic layer, ADR 0014 a).
/// </summary>
public static class WeaponTiers
{
    /// <summary>The highest weapon tier.</summary>
    public const int MaxTier = WeaponDef.TierCount - 1;

    /// <summary>Flight ticks per tile of a shooter without a weapon of its own (ADR 0014 b: one tick per tile).</summary>
    public const int DefaultProjectileTicksPerTile = 1;

    private static readonly int _meleeSkill = IndexOfSkill("melee");
    private static readonly int _shootingSkill = IndexOfSkill("shooting");

    /// <summary>
    /// The level of the best finished forge of <paramref name="settlement"/>, 0..<see cref="MaxTier"/>: an active or moving
    /// forge counts with its level, an upgrading one with the level it had, one under construction not at all.
    /// </summary>
    public static int ForgeLevel(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Content.TryGetId(sim.Content.Combat.ForgeBuilding, out DefId forge))
        {
            return 0;
        }

        int best = 0;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = buildings[i];
            if (b.Def != forge || b.Settlement != settlement)
            {
                continue;
            }

            int level = b.State switch
            {
                BuildingState.Active or BuildingState.Moving => b.Level,
                BuildingState.Upgrading => b.Level - 1,
                _ => 0,
            };
            best = Math.Max(best, level);
        }

        return Math.Min(best, MaxTier);
    }

    /// <summary>The weapon tier of <paramref name="unit"/> fighting for <paramref name="faction"/> while the forge is at <paramref name="forgeLevel"/>.</summary>
    public static int TierOf(UnitDef unit, int faction, int forgeLevel)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.WeaponTier is { } fixedTier)
        {
            return fixedTier;
        }

        return faction == FactionIds.Player ? Math.Clamp(forgeLevel, 0, MaxTier) : 0;
    }

    /// <summary>
    /// The stats of <paramref name="entity"/> fighting as <paramref name="combatant"/>: the unit's numbers; a weapon replaces
    /// the damage with its tier's and adds its bonus; the hero adds its Attack and Defense; a resident adds its fighting
    /// skill (shooting for a shooter, melee otherwise) divided by <see cref="CombatBalanceDef.SkillDivisor"/>.
    /// </summary>
    public static FighterStats StatsOf(Simulation sim, EntityId entity, in Combatant combatant, int forgeLevel)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ContentCatalog content = sim.Content;
        UnitDef unit = content.Get<UnitDef>(combatant.Unit);
        int attack = unit.Attack;
        int defense = unit.Defense;
        int min = unit.DamageMin;
        int max = unit.DamageMax;
        int flight = DefaultProjectileTicksPerTile;
        if (unit.Weapon is { } weaponId && content.TryGet(weaponId, out WeaponDef weapon))
        {
            WeaponTierDef tier = weapon.Tiers[TierOf(unit, combatant.Faction, forgeLevel)];
            (min, max) = (tier.DamageMin, tier.DamageMax);
            attack += tier.AttackBonus;
            if (weapon.Ranged)
            {
                flight = weapon.ProjectileTicksPerTile;
            }
        }

        int range = unit.Range;
        if (sim.World is { } world)
        {
            if (range > 1)
            {
                range += world.SiegeHooks.RangeBonus(entity); // a shooter on a tower (slice C4)
            }

            if (world.Heroes.TryGet(entity, out Hero hero))
            {
                attack += hero.Attack;
                defense += hero.Defense;
            }
            else if (world.Residents.TryGet(entity, out Resident resident))
            {
                attack += SkillOf(resident, unit.IsRanged) / content.Combat.SkillDivisor;
            }
        }

        return new FighterStats(attack, defense, min, max, range, unit.CooldownTicks, unit.SightTiles, flight);
    }

    /// <summary>The fighting skill of <paramref name="resident"/>: shooting for a shooter, melee otherwise.</summary>
    public static int SkillOf(Resident resident, bool ranged) => resident.Skills.Get(ranged ? _shootingSkill : _meleeSkill);

    private static int IndexOfSkill(string name)
    {
        for (int i = 0; i < SkillNames.All.Count; i++)
        {
            if (string.Equals(SkillNames.All[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new InvalidOperationException($"Skill '{name}' is not a known skill.");
    }
}
