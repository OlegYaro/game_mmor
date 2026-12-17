using System.Globalization;
using System.Text;
using Core.Content;
using Core.Economy;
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
/// The hidden rules said in words (wave 1a, ONB-003, critic K1): when the next wanderers come and with what chance — the three
/// reasons of <see cref="Arrivals.ComputeOdds"/> (step 2, wave 2.3a) — and when the orcs come (<see cref="RaidForecast"/>). Shared by the goals
/// panel and the residents slot of the top bar; Core says the numbers, this only words them.
/// </summary>
public static class SettlementText
{
    /// <summary>
    /// The next wanderers (step 2, wave 2.3a): when, how many and with what chance, or which of the three reasons — a free place,
    /// food, quiet — keeps them away; the tooltip says each reason with its numbers.
    /// </summary>
    public static StateLine Arrival(Node owner, Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        long next = Arrivals.NextArrivalTick(sim);
        CalendarDate at = sim.Calendar.At(next);
        string time = string.Create(CultureInfo.InvariantCulture, $"{at.Hour:D2}:{at.Minute:D2}");
        string tip = BuildingText.Format(owner, "ui.arrival.rule", time) + "\n" + Reasons(owner, sim, odds);
        if (!odds.HasCenter)
        {
            return new StateLine(owner.Tr("ui.arrival.no_center"), tip, false);
        }

        if (odds.Population >= sim.Content.Economy.MaxResidents)
        {
            return new StateLine(owner.Tr("ui.arrival.full"), tip, false);
        }

        if (odds.People > 0)
        {
            string day = owner.Tr(at.Day == sim.Now.Day ? "ui.goals.today" : "ui.goals.tomorrow");
            return new StateLine(BuildingText.Format(owner, "ui.arrival.next", day, time, odds.People, odds.ChancePermille / 10), tip, false);
        }

        // The first reason that fails names the line: the place (the era's limit or a house), the food, the quiet.
        if (odds.Room == 0)
        {
            return odds.FreePlaces > 0
                ? new StateLine(BuildingText.Format(owner, "ui.arrival.wait.limit", odds.Limit, NextEraName(owner, sim)), tip, true)
                : new StateLine(owner.Tr("ui.arrival.wait.place"), tip, true);
        }

        return !odds.Fed
            ? new StateLine(owner.Tr("ui.arrival.wait.food"), tip, true)
            : new StateLine(owner.Tr(sim.Content.Economy.ArrivalQuietDays > 0 ? "ui.arrival.wait.quiet" : "ui.arrival.wait.raid"), tip, false);
    }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): the town's prosperity in a line («Достаток 412 · ратуше II нужно 450») and, in the tooltip, every part
    /// with its points and measure, what the next center level asks for, what lifts prosperity now (the advisor's fix) and what it gives.
    /// <see cref="StateLine.Warn"/> while prosperity alone keeps the next center level back.
    /// </summary>
    public static StateLine Prosperity(Node owner, Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        Core.Economy.ProsperityScore score = Core.Economy.Prosperity.Compute(sim);
        (long _, long need, bool alone) = Game.Advice.Advisor.ProsperityFor(sim);
        var tip = new StringBuilder(BuildingText.Format(owner, "ui.prosperity.total", score.Total, Core.Economy.Prosperity.Max));
        foreach (ProsperityTerm term in score.Terms)
        {
            string name = Core.Economy.Prosperity.NameOf(term.Part);
            long shown = term.Value;
            long full = term.Full;
            if (term.Part is ProsperityPart.Housing or ProsperityPart.Roads)
            {
                (shown, full) = (shown / 10, full / 10); // thousandths in Core, percent on the screen
            }

            tip.Append('\n').Append(BuildingText.Format(owner, "ui.prosperity.part." + name, term.Points, term.Max, shown, full));
        }

        if (Game.Advice.GrowthSheet.Next(sim) is { Paid: false } outlook && need > 0)
        {
            string center = owner.Tr(BuildingText.NameKey(outlook.Center)) + (outlook.Level > 1 ? " " + (outlook.Level == 2 ? "II" : "III") : string.Empty);
            tip.Append("\n\n").Append(BuildingText.Format(owner, score.Total >= need ? "ui.prosperity.need_ok" : "ui.prosperity.need", center, need));
        }

        tip.Append('\n').Append(LiftText(owner, sim, score));
        tip.Append("\n\n").Append(BuildingText.Format(owner, "ui.prosperity.rule", sim.Content.Economy.ArrivalProsperityChancePermille / 10));
        string text = need > 0 && score.Total < need
            ? BuildingText.Format(owner, "ui.prosperity.line_need", score.Total, need)
            : BuildingText.Format(owner, "ui.prosperity.line", score.Total);
        return new StateLine(text, tip.ToString(), alone && score.Total < need);
    }

    // «Что поднимет достаток»: the advisor's fix in words (a building to place, a road to lay), else the part that lacks the most points.
    private static string LiftText(Node owner, Simulation sim, ProsperityScore score)
    {
        Game.Advice.FixAction lift = Game.Advice.AdvisorFixes.LiftProsperity(sim);
        if (lift.Intent == Game.Advice.FixIntent.Place)
        {
            return BuildingText.Format(owner, "ui.prosperity.lift.build", owner.Tr(BuildingText.NameKey(lift.Id!)));
        }

        if (lift.Intent == Game.Advice.FixIntent.Command)
        {
            return owner.Tr("ui.prosperity.lift.road");
        }

        ProsperityTerm? worst = null;
        foreach (ProsperityTerm term in score.Terms)
        {
            worst = term.Missing > (worst?.Missing ?? 0) ? term : worst;
        }

        return worst is { } w ? owner.Tr("ui.prosperity.lift." + Core.Economy.Prosperity.NameOf(w.Part)) : owner.Tr("ui.prosperity.lift.none");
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

    // The three reasons as Core counts them, each with its numbers and whether it holds, then how many a morning brings.
    private static string Reasons(Node owner, Simulation sim, ArrivalOdds odds)
    {
        EconomyBalanceDef economy = sim.Content.Economy;
        var text = new StringBuilder();
        if (odds.Room > 0)
        {
            text.Append(BuildingText.Format(owner, "ui.arrival.place.ok", odds.Room, odds.Population, odds.Limit));
        }
        else if (odds.FreePlaces > 0)
        {
            text.Append(BuildingText.Format(owner, "ui.arrival.place.limit", odds.Limit, NextEraName(owner, sim)));
        }
        else
        {
            text.Append(owner.Tr("ui.arrival.place.none"));
        }

        if (economy.ArrivalFoodDays > 0)
        {
            text.Append('\n').Append(BuildingText.Format(owner, odds.Fed ? "ui.arrival.food.ok" : "ui.arrival.food.short",
                odds.FoodHave, odds.FoodNeeded, economy.ArrivalFoodDays, odds.Food, odds.Harvest));
        }

        // Wave 2.3b: with 0 quiet days the reason is only "no raid on the map now".
        text.Append('\n').Append(economy.ArrivalQuietDays > 0
            ? BuildingText.Format(owner, odds.Quiet ? "ui.arrival.quiet.ok" : "ui.arrival.quiet.raid", economy.ArrivalQuietDays)
            : owner.Tr(odds.Quiet ? "ui.arrival.quiet.none" : "ui.arrival.quiet.on_map"));

        text.Append('\n').Append(odds.Group > 1
            ? BuildingText.Format(owner, "ui.arrival.group", odds.Group, economy.ArrivalGroupBelowResidents)
            : owner.Tr("ui.arrival.single"));
        if (odds.EdictPeople != 0 || odds.TalentPeople != 0)
        {
            text.Append('\n').Append(BuildingText.Format(owner, "ui.arrival.bonus", odds.EdictPeople, odds.TalentPeople));
        }

        // Step 3a, wave 3а.3 (A1-09): the fourth, small reason — the town's prosperity makes the morning a little likelier.
        if (economy.ArrivalProsperityChancePermille > 0)
        {
            text.Append('\n').Append(BuildingText.Format(owner, "ui.arrival.prosperity", odds.Prosperity, odds.ProsperityChancePermille / 10,
                economy.ArrivalProsperityChancePermille / 10));
        }

        text.Append('\n').Append(odds.People > 0
            ? BuildingText.Format(owner, "ui.arrival.chance", odds.People, odds.ChancePermille / 10)
            : owner.Tr("ui.arrival.nobody"));
        return text.ToString();
    }

    // The name of the era after the current one (empty at the last era): its center lifts the residents' limit.
    private static string NextEraName(Node owner, Simulation sim)
    {
        EraDef era = Core.Buildings.Construction.CurrentEra(sim);
        EraDef? nextEra = sim.Content.Eras.FirstOrDefault(e => e.Order == era.Order + 1);
        return nextEra is null ? string.Empty : owner.Tr(BuildingText.EraKey(nextEra.Id));
    }
}
