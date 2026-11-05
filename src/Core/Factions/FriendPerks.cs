using Core.Content;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// The thresholds of a relation (wave 6, plan «Замирить край» п. 5; <c>data/balance/factions.json</c>): an AI faction that is not hostile is
/// a friend from <see cref="FactionBalanceDef.FriendlyMin"/> on and an ally from <see cref="FactionBalanceDef.AllianceMin"/> on. A friend's
/// town sells the player its goods for <see cref="FriendPerksDef.MarketDiscountPermille"/> less (what the player sells there keeps its price,
/// so a deal never turns back into more gold, <see cref="ContentCatalog"/> checks the data for it) and lets its specialists be poached for
/// <see cref="FriendPerksDef.PoachDiscountPermille"/> less; an ally sends guards against a raid (<see cref="Raids.AllyHelpRules"/>). Both are
/// pure functions of the relation now: no state of their own.
/// </summary>
public static class FriendPerks
{
    private const int Permille = 1000;

    /// <summary>True while <paramref name="faction"/> is an AI faction that is not hostile to the player and whose relation is at least <see cref="FactionBalanceDef.FriendlyMin"/>.</summary>
    public static bool IsFriend(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Reaches(sim, faction, sim.Content.Factions.FriendlyMin);
    }

    /// <summary>True while <paramref name="faction"/> is an AI faction that is not hostile to the player and whose relation is at least <see cref="FactionBalanceDef.AllianceMin"/>.</summary>
    public static bool IsAlly(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Reaches(sim, faction, sim.Content.Factions.AllianceMin);
    }

    /// <summary>The discount on what the player buys at the market of a town of <paramref name="faction"/> now, in thousandths (0 when it is no friend).</summary>
    public static int MarketDiscountPermille(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return IsFriend(sim, faction) ? sim.Content.Factions.FriendPerks.MarketDiscountPermille : 0;
    }

    /// <summary>The discount on poaching a specialist of <paramref name="faction"/> now, in thousandths (0 when it is no friend).</summary>
    public static int PoachDiscountPermille(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return IsFriend(sim, faction) ? sim.Content.Factions.FriendPerks.PoachDiscountPermille : 0;
    }

    /// <summary><paramref name="value"/> less <paramref name="permille"/> thousandths of it, rounded towards zero (the value itself at 0).</summary>
    public static long Discounted(long value, int permille) => permille == 0 ? value : value * (Permille - permille) / Permille;

    private static bool Reaches(Simulation sim, int faction, int threshold) =>
        FactionIds.IsAi(sim.Content, faction) && !FactionRules.IsHostile(sim, FactionIds.Player, faction)
        && RelationRules.Get(sim, FactionIds.Player, faction) >= threshold;
}
