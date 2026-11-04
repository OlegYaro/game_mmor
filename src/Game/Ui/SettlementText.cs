using System.Globalization;
using System.Text;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Godot;

namespace Game.Ui;

/// <summary>A line of the settlement's state with its tooltip (the chain of reasons) and how loud it is.</summary>
/// <param name="Text">The short line.</param>
/// <param name="Tooltip">Why, step by step.</param>
/// <param name="Warn">True when the player should act (amber).</param>
public readonly record struct StateLine(string Text, string Tooltip, bool Warn);

/// <summary>
/// The hidden rules said in words (wave 1a, ONB-003, critic K1): when the next wanderer comes and with what chance — the formula of
/// <see cref="Arrivals.ComputeOdds"/> term by term — and when the orcs come (<see cref="RaidForecast"/>). Shared by the goals
/// panel and the residents slot of the top bar; Core says the numbers, this only words them.
/// </summary>
public static class SettlementText
{
    /// <summary>The next wanderer: when, with what chance, or why nobody comes; the tooltip lists every term of the chance.</summary>
    public static StateLine Arrival(Node owner, Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        EconomyBalanceDef economy = sim.Content.Economy;
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        string chain = Chain(owner, sim, odds);
        if (!odds.HasCenter)
        {
            return new StateLine(owner.Tr("ui.goals.arrival.no_center"), owner.Tr("ui.goals.arrival.rule") + "\n" + chain, false);
        }

        if (odds.Population >= economy.MaxResidents)
        {
            return new StateLine(owner.Tr("ui.goals.arrival.max"), chain, false);
        }

        // Wave 5a (К9): the era holds the growth until the next center stands (its title, its fame gate).
        if (odds.Gate == ArrivalGate.EraCap)
        {
            EraDef era = Core.Buildings.Construction.CurrentEra(sim);
            EraDef? nextEra = sim.Content.Eras.FirstOrDefault(e => e.Order == era.Order + 1);
            string nextName = nextEra is null ? string.Empty : owner.Tr(BuildingText.EraKey(nextEra.Id));
            return new StateLine(BuildingText.Format(owner, "ui.goals.arrival.era_cap", Core.Buildings.Construction.PopulationLimit(sim), nextName),
                BuildingText.Format(owner, "ui.goals.arrival.era_cap_tip", owner.Tr(BuildingText.EraKey(era.Id)), nextName) + "\n" + chain, true);
        }

        if (odds.FreePlaces == 0)
        {
            return new StateLine(owner.Tr("ui.goals.arrival.no_places"), owner.Tr("ui.goals.arrival.rule") + "\n" + chain, true);
        }

        long next = Arrivals.NextArrivalTick(sim);
        CalendarDate at = sim.Calendar.At(next);
        string day = owner.Tr(at.Day == sim.Now.Day ? "ui.goals.today" : "ui.goals.tomorrow");
        string time = string.Create(CultureInfo.InvariantCulture, $"{at.Hour:D2}:{at.Minute:D2}");
        int percent = odds.ChancePermille / 10;
        return new StateLine(BuildingText.Format(owner, "ui.goals.arrival.next", day, time, percent),
            owner.Tr("ui.goals.arrival.rule") + "\n" + chain, false);
    }

    /// <summary>The orcs: calm, not yet, about when, coming, at the walls; the tooltip says what makes them come sooner.</summary>
    public static StateLine Threat(Node owner, Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        RaidForecast forecast = RaidForecast.Of(sim);
        string tip = owner.Tr("ui.goals.threat.rule");
        string faction = forecast.Faction == 0 ? string.Empty : owner.Tr("faction." + FactionIds.NameOf(sim.Content, forecast.Faction) + ".name");
        switch (forecast.Outlook)
        {
            case RaidOutlook.OnMap:
                return new StateLine(BuildingText.Format(owner, "ui.goals.threat.on_map", faction), tip, true);
            case RaidOutlook.Coming:
                return new StateLine(BuildingText.Format(owner, "ui.goals.threat.coming", faction, Until(owner, sim, forecast.ArrivalTick)), tip, true);
            case RaidOutlook.Brewing:
                return new StateLine(BuildingText.Format(owner, "ui.goals.threat.brewing", faction, Until(owner, sim, forecast.ArrivalTick),
                    forecast.AngerPermille / 10), tip, forecast.ArrivalTick - sim.Tick <= 2L * sim.Calendar.TicksPerDay);
            case RaidOutlook.Grace when forecast.ResidentsNeeded > 0:
                return new StateLine(BuildingText.Format(owner, "ui.goals.threat.small", faction, forecast.ResidentsNeeded), tip, false);
            case RaidOutlook.Grace:
                return new StateLine(BuildingText.Format(owner, "ui.goals.threat.grace", faction, Until(owner, sim, forecast.ArrivalTick)), tip, false);
            default:
                return new StateLine(owner.Tr(sim.Content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille == 0 ? "ui.goals.threat.peaceful" : "ui.goals.threat.calm"), tip, false);
        }
    }

    /// <summary>"in 3 days", "in 5 h" from now to <paramref name="tick"/> (rounded up; at least an hour).</summary>
    public static string Until(Node owner, Simulation sim, long tick)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        long ticks = Math.Max(0, tick - sim.Tick);
        long perDay = sim.Calendar.TicksPerDay;
        long perHour = Math.Max(1, perDay / Core.Sim.Calendar.HoursPerDay);
        return ticks >= perDay
            ? BuildingText.Format(owner, "ui.goals.in_days", (ticks + perDay - 1) / perDay)
            : BuildingText.Format(owner, "ui.goals.in_hours", Math.Max(1, (ticks + perHour - 1) / perHour));
    }

    // Every term of the newcomer's chance, as Core counts it.
    private static string Chain(Node owner, Simulation sim, ArrivalOdds odds)
    {
        EconomyBalanceDef economy = sim.Content.Economy;
        var text = new StringBuilder();
        text.Append(BuildingText.Format(owner, "ui.goals.arrival.places", Signed(odds.SlotPoints), odds.FreePlaces, economy.ArrivalMaxSlots)).Append('\n');
        text.Append(BuildingText.Format(owner, "ui.goals.arrival.food", Signed(odds.FoodPoints), odds.Food, odds.FoodNeeded, economy.ArrivalFoodDays)).Append('\n');
        text.Append(BuildingText.Format(owner, "ui.goals.arrival.no_raids", Signed(odds.NoRaidPoints), economy.ArrivalNoRaidDays)).Append('\n');
        text.Append(BuildingText.Format(owner, "ui.goals.arrival.era", Signed(odds.EraPoints))).Append('\n');
        if (odds.FamePoints != 0)
        {
            text.Append(BuildingText.Format(owner, "ui.goals.arrival.fame", Signed(odds.FamePoints), Core.Heroes.ChiefRules.Fame(sim))).Append('\n'); // wave 5a
        }
        if (odds.LuxuryPoints + odds.FeastPoints != 0)
        {
            text.Append(BuildingText.Format(owner, "ui.goals.arrival.luxury", Signed(odds.LuxuryPoints + odds.FeastPoints))).Append('\n');
        }

        if (odds.PlacePoints != 0)
        {
            text.Append(BuildingText.Format(owner, "ui.goals.arrival.lairs", Signed(odds.PlacePoints))).Append('\n'); // wave 4
        }

        if (odds.EdictPoints != 0)
        {
            text.Append(BuildingText.Format(owner, "ui.goals.arrival.edicts", Signed(odds.EdictPoints))).Append('\n'); // wave 5b
        }

        text.Append(BuildingText.Format(owner, "ui.goals.arrival.total", odds.Points, odds.ChancePermille / 10, economy.ArrivalChanceCapPermille / 10));
        return text.ToString();
    }

    private static string Signed(int value) => value.ToString("+0;−0;0", CultureInfo.InvariantCulture);
}
