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
/// (<see cref="CombatBalanceDef.ForgeBuilding"/>, level 1..3; 0 without one; wave 4: above the base tier only with the smith at
/// it), the hero's sword its fixed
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
    /// The weapon tier the best finished forge of <paramref name="settlement"/> gives, 0..<see cref="MaxTier"/>: an active or
    /// moving forge counts with its level, an upgrading one with the level it had, one under construction not at all. Wave 4
    /// (ECO-039, plan §2.G п. 4): a forge's level counts above <see cref="SpecialistWorkDef.BaseTier"/> only while the smith
    /// (<see cref="SpecialistWorkDef.Smith"/>) is in its crew; without one it gives at most the base tier.
    /// </summary>
    public static int ForgeLevel(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Content.TryGetId(sim.Content.Combat.ForgeBuilding, out DefId forge))
        {
            return 0;
        }

        int best = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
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
            if (sim.Content.Combat.Specialists is { } work && level > work.BaseTier && !HasSmith(sim, world, owners[i], work))
            {
                level = work.BaseTier;
            }

            best = Math.Max(best, level);
        }

        return Math.Min(best, MaxTier);
    }

    /// <summary>
    /// True when the smith (<see cref="SpecialistWorkDef.Smith"/>) works in the crew of forge <paramref name="forge"/> (alive,
    /// not leaving or away).
    /// </summary>
    public static bool HasSmith(Simulation sim, GameWorld world, EntityId forge, SpecialistWorkDef work)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(work);
        if (!sim.Content.TryGetId(work.Smith, out DefId smith))
        {
            return false;
        }

        foreach (EntityId worker in Jobs.WorkCrews.Of(world, forge))
        {
            if (world.Residents.TryGet(worker, out Resident resident) && resident.Profession == smith
                && resident.State is not (ResidentState.Leaving or ResidentState.Travelling))
            {
                return true;
            }
        }

        return false;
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
    /// skill (shooting for a shooter, melee otherwise) divided by <see cref="CombatBalanceDef.SkillDivisor"/>; a member of the
    /// militia (wave 2b) adds <see cref="MilitiaDef.AttackBonus"/> and <see cref="MilitiaDef.DefenseBonus"/>; a grumbling soldier
    /// (wave 3, <see cref="Economy.ArmyMorale"/>) loses <see cref="ArmyUpkeepDef.GrumbleAttackMalus"/> and
    /// <see cref="ArmyUpkeepDef.GrumbleDefenseMalus"/>.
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
                // Wave 5a: the chief's levels, talents and gear.
                Heroes.HeroBonus bonus = Heroes.ChiefRules.Bonus(sim);
                attack += hero.Attack + bonus.Attack;
                defense += hero.Defense + bonus.Defense;
            }
            else if (world.Residents.TryGet(entity, out Resident resident))
            {
                attack += SkillOf(resident, unit.IsRanged) / content.Combat.SkillDivisor;

                // Wave 2b: a villager of the militia fights with what comes to hand (pitchforks, axes, boards for shields); iteration 2
                // (Б11): on a campaign too.
                if (content.Combat.Militia is { } militia && Raids.AlarmRules.IsMilitia(sim, entity))
                {
                    attack += militia.AttackBonus + Heroes.ChiefRules.Effect(sim, TalentEffects.MilitiaAttack);
                    defense += militia.DefenseBonus + Heroes.ChiefRules.Effect(sim, TalentEffects.MilitiaDefense);
                }

                // Wave 5a: the chief's banner: the player's fighters near the hero fight harder.
                if (combatant.Faction == FactionIds.Player && sim.Positions.TryGet(entity, out Entities.Position at))
                {
                    (int bannerAttack, int bannerDefense) = Heroes.ChiefRules.BannerOf(sim, at.TileX, at.TileY);
                    attack += bannerAttack;
                    defense += bannerDefense;
                }

                // Wave 3 (К8, P-78): an unpaid or unfed soldier fights half-heartedly.
                if (content.Economy.Army is { } army && Economy.ArmyMorale.IsGrumblingSoldier(sim, entity))
                {
                    attack = Math.Max(0, attack - army.GrumbleAttackMalus);
                    defense = Math.Max(0, defense - army.GrumbleDefenseMalus);
                }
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
