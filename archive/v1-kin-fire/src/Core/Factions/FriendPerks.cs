using Core.Content;
using Core.Sim;

namespace Core.Factions;

/// <summary>
/// The perks of a friend (wave 6, plan «Замирить край» п. 5; <c>data/balance/factions.json</c>): an AI faction that is not hostile is a
/// friend from <see cref="FactionBalanceDef.FriendlyMin"/> on. A friend's caravan sells the player its goods for
/// <see cref="FriendPerksDef.MarketDiscountPermille"/> less (step 2 wave 2.4б, CUT-12: the town market is gone; what the player sells keeps
/// its price, so a deal never turns back into more gold, <see cref="ContentCatalog"/> checks the data for it). A pure function of the
/// relation now: no state of its own.
/// </summary>
public static class FriendPerks
{
    private const int Permille = 1000;

    /// <summary>True while <paramref name="faction"/> is an AI faction that is not hostile to the player and whose relation is at least <see cref="FactionBalanceDef.FriendlyMin"/>.</summary>
    public static bool IsFriend(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return FactionIds.IsAi(sim.Content, faction) && !FactionRules.IsHostile(sim, FactionIds.Player, faction)
            && RelationRules.Get(sim, FactionIds.Player, faction) >= sim.Content.Factions.FriendlyMin;
    }

    /// <summary>The discount on what the player buys from a caravan of <paramref name="faction"/> now, in thousandths (0 when it is no friend).</summary>
    public static int MarketDiscountPermille(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return IsFriend(sim, faction) ? sim.Content.Factions.FriendPerks.MarketDiscountPermille : 0;
    }

    /// <summary><paramref name="value"/> less <paramref name="permille"/> thousandths of it, rounded towards zero (the value itself at 0).</summary>
    public static long Discounted(long value, int permille) => permille == 0 ? value : value * (Permille - permille) / Permille;
}
