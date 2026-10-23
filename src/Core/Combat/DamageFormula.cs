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
    /// A uniform roll in [<paramref name="min"/>, <paramref name="max"/>] from <paramref name="rng"/>; always exactly one
    /// draw, so the number of draws does not depend on the data (a range of one value still draws).
    /// </summary>
    public static int Roll(Xoshiro256StarStar rng, int min, int max)
    {
        ArgumentNullException.ThrowIfNull(rng);
        return rng.NextInt(min, Math.Max(min, max) + 1);
    }
}
