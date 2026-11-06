using Core.Content;
using Core.Determinism;

namespace Core.Combat;

/// <summary>
/// The damage of one blow or shot (GDD 11.1, ADR 0014 b), in whole numbers: the multiplier is
/// <c>clamp(1000 + slope × (Attack − Defense), min, max)</c> thousandths, the damage <c>max(1, roll × multiplier / 1000)</c>
/// with the fraction dropped. There are no misses: Defense only lowers the multiplier.
/// </summary>
public static class DamageFormula
{
    /// <summary>One thousand: the multiplier of equal Attack and Defense.</summary>
    public const int PermilleBase = 1000;

    /// <summary>The damage multiplier in thousandths for <paramref name="attack"/> against <paramref name="defense"/>.</summary>
    public static int MultiplierPermille(CombatBalanceDef balance, int attack, int defense)
    {
        ArgumentNullException.ThrowIfNull(balance);
        long raw = PermilleBase + ((long)balance.AttackSlopePermille * ((long)attack - defense));
        return (int)Math.Clamp(raw, balance.MinMultiplierPermille, balance.MaxMultiplierPermille);
    }

    /// <summary>The damage of a blow that rolled <paramref name="roll"/>: at least 1, the fraction dropped.</summary>
    public static int Damage(CombatBalanceDef balance, int roll, int attack, int defense)
    {
        long scaled = (long)Math.Max(0, roll) * MultiplierPermille(balance, attack, defense) / PermilleBase;
        return (int)Math.Max(1, Math.Min(scaled, int.MaxValue));
    }

    /// <summary>
    /// The multiplier in thousandths of a blow with the counter <paramref name="counterPermille"/> (iteration 2, Б19, 03_combat_design
    /// §11.4 and §16 п. 4): <c>clamp((1000 + slope × (Attack − Defense)) × counter / 1000, min, max)</c>, so the [GDD] range 0.3–3.0
    /// holds for the product, not for each factor. 0 for a counter of 0 (the blow does not harm that target at all, no clamp).
    /// </summary>
    public static int MultiplierPermille(CombatBalanceDef balance, int attack, int defense, int counterPermille)
    {
        ArgumentNullException.ThrowIfNull(balance);
        if (counterPermille <= 0)
        {
            return 0;
        }

        long raw = (PermilleBase + ((long)balance.AttackSlopePermille * ((long)attack - defense))) * counterPermille / PermilleBase;
        return (int)Math.Clamp(raw, balance.MinMultiplierPermille, balance.MaxMultiplierPermille);
    }

    /// <summary>
    /// The damage of a blow that rolled <paramref name="roll"/> with the counter <paramref name="counterPermille"/> (Б19): at least 1
    /// with the fraction dropped, 0 when the counter is 0. With the neutral counter it is <see cref="Damage(CombatBalanceDef, int, int, int)"/>.
    /// </summary>
    public static int Damage(CombatBalanceDef balance, int roll, int attack, int defense, int counterPermille)
    {
        int multiplier = MultiplierPermille(balance, attack, defense, counterPermille);
        if (multiplier == 0)
        {
            return 0;
        }

        long scaled = (long)Math.Max(0, roll) * multiplier / PermilleBase;
        return (int)Math.Max(1, Math.Min(scaled, int.MaxValue));
    }

    /// <summary>The counter of a blow of <paramref name="attacker"/> on the fighter <paramref name="target"/> (combat.json counters, attack tag × target tag).</summary>
    public static int CounterPermille(CombatBalanceDef balance, UnitDef attacker, UnitDef target)
    {
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(target);
        return balance.Counters.Permille(attacker.AttackTag, target.TargetTag);
    }

    /// <summary>The counter of a blow of <paramref name="attacker"/> on a building (a gate, a hall): its attack tag × <see cref="CountersDef.StructureTag"/>.</summary>
    public static int StructureCounterPermille(CombatBalanceDef balance, UnitDef attacker)
    {
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(attacker);
        return balance.Counters.Permille(attacker.AttackTag, balance.Counters.StructureTag);
    }

    /// <summary>
    /// A uniform roll in [<paramref name="min"/>, <paramref name="max"/>] from <paramref name="rng"/>; always exactly one
    /// draw, so the number of draws does not depend on the data (a range of one value still draws).
    /// </summary>
    public static int Roll(Xoshiro256StarStar rng, int min, int max)
    {
        ArgumentNullException.ThrowIfNull(rng);
        return rng.NextInt(min, Math.Max(min, max) + 1);
    }
}
