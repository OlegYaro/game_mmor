using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// What the militia costs in numbers the player understands, before the call (iteration 2, Б11, 03_combat_design §5 п. 1, п. 3; крит. М5):
/// the work it leaves undone, its price on a campaign for the stands, and how many may go with a campaign. Pure and read only, nothing rolls;
/// kept out of the alarm's tactic files, which reach the residents only through the battle port.
/// </summary>
public static class MilitiaPrice
{
    private const int Permille = 1000;

    /// <summary>
    /// The gold of the work <paramref name="villagers"/> leave undone for <paramref name="ticks"/> — each one's day of work by its profession
    /// (<see cref="CampaignMilitiaDef.GoldPerDay"/>) times the ticks over a day, rounded down once; 0 without the data.
    /// </summary>
    public static long WorkGold(Simulation sim, IReadOnlyList<EntityId> villagers, long ticks)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(villagers);
        if (sim.World is not { } world || sim.Content.Campaign.Militia is not { } rules || ticks <= 0)
        {
            return 0;
        }

        long perDay = 0;
        foreach (EntityId villager in villagers)
        {
            perDay += world.Residents.TryGet(villager, out Resident resident) ? rules.GoldPerDay(sim.Content.Get(resident.Profession).Id) : rules.DefaultGoldPerDay;
        }

        return perDay * ticks / Math.Max(1, sim.Calendar.TicksPerDay);
    }

    /// <summary>
    /// The price of <paramref name="count"/> villagers of the militia on a campaign of <paramref name="days"/> days for the stands (крит. М5):
    /// <see cref="CampaignMilitiaDef.DefaultGoldPerDay"/> a day of work each plus <see cref="CampaignMilitiaDef.DeathGold"/> times the chance to
    /// fall (<paramref name="fallPermille"/>); 0 without the data.
    /// </summary>
    public static long OnCampaign(ContentCatalog content, int count, int days, int fallPermille)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Campaign.Militia is not { } rules || count <= 0)
        {
            return 0;
        }

        return ((long)count * rules.DefaultGoldPerDay * Math.Max(0, days)) + ((long)count * rules.DeathGold * Math.Clamp(fallPermille, 0, Permille) / Permille);
    }

    /// <summary>
    /// Most militia that may go with a campaign of <paramref name="soldiers"/> soldiers (03_combat_design §5 п. 3): at most
    /// <see cref="CampaignMilitiaDef.SharePermille"/> of all who go; 0 without the data.
    /// </summary>
    public static int CampaignRoom(ContentCatalog content, int soldiers)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Campaign.Militia is not { SharePermille: > 0 } rules || soldiers <= 0)
        {
            return 0;
        }

        // militia ≤ share × (soldiers + militia)  ⇔  militia ≤ soldiers × share / (1000 − share)
        return rules.SharePermille >= Permille ? int.MaxValue : (int)((long)soldiers * rules.SharePermille / (Permille - rules.SharePermille));
    }

    /// <summary>
    /// The fame of a deed done by <paramref name="fighters"/>, <paramref name="militia"/> of them villagers (03_combat_design §5 п. 3: «наград за
    /// славу половина»): each villager's share of <paramref name="fame"/> counts <see cref="CampaignMilitiaDef.FamePermille"/>, rounded down once;
    /// all of it without the data, without militia or fighters.
    /// </summary>
    public static int Fame(ContentCatalog content, int fame, int militia, int fighters)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Campaign.Militia is not { } rules || militia <= 0 || fighters <= 0)
        {
            return fame;
        }

        int villagers = Math.Min(militia, fighters);
        long weight = ((long)(fighters - villagers) * Permille) + ((long)villagers * rules.FamePermille);
        return (int)((long)fame * weight / ((long)fighters * Permille));
    }
}
