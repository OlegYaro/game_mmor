using System.Globalization;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// The words of the campaign window (wave 5b-2, ADR 0029; 06_siege_research §3.5 «оценка сил словами», 07_critic_siege С19 «пока вас нет»):
/// before the march — the strength in words, the garrison as a range or counted, the walls, who goes and with how much food, who stays home,
/// whether a raid may come meanwhile and what would help; while out — the phase, the time to the next step, the food left. Godot-free (the
/// translation comes in as a function), so the tests read the same lines.
/// </summary>
public static class CampaignText
{
    /// <summary>The lines before the march on <paramref name="camp"/> with <paramref name="fighters"/>, translated by <paramref name="tr"/>.</summary>
    public static string Before(Simulation sim, SettlementRecord camp, IReadOnlyList<EntityId> fighters, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        ArgumentNullException.ThrowIfNull(tr);
        if (CampaignEstimate.Of(sim, camp.Id, fighters) is not { } e)
        {
            return string.Empty;
        }

        var lines = new List<string>
        {
            tr("ui.campaign.strength") + ": " + tr("ui.campaign.band." + BandName(e.Band)),
            e.Seen
                ? Format(tr("ui.campaign.garrison_seen"), e.GarrisonLow)
                : Format(tr("ui.campaign.garrison_guess"), e.GarrisonLow, e.GarrisonHigh),
            Defences(e, tr),
            Format(tr(e.Ram ? "ui.campaign.going_ram" : "ui.campaign.going"), e.Fighters, e.FoodDays),
            Format(tr("ui.campaign.stay_home"), e.StayHome) + " " + tr(e.RaidPossible ? "ui.campaign.raid_possible" : "ui.campaign.raid_unlikely"),
        };

        // «Что изменит» (06 §3.5): what would turn the words — a ram against a wall, more soldiers, the camp's war party away.
        var helps = new List<string>();
        if (e.Walled && !e.Ram)
        {
            helps.Add(tr("ui.campaign.help.ram"));
        }

        if (e.Band != StrengthBand.Advantage)
        {
            helps.Add(tr("ui.campaign.help.soldiers"));
        }

        helps.Add(tr(e.ArmyAway ? "ui.campaign.help.army_away_now" : "ui.campaign.help.army_away"));
        if (e.Razed)
        {
            helps.Add(tr("ui.campaign.help.razed"));
        }

        lines.Add(tr("ui.campaign.helps") + ": " + string.Join(", ", helps));

        // Wave 6: the third aim — what subjugating this camp gives (the tribute a day) and costs (the relation, the hold).
        lines.Add(FactionsText.SubjugateLine(sim, camp, tr));
        return string.Join('\n', lines);
    }

    /// <summary>The lines of the campaign <paramref name="party"/> out against <paramref name="camp"/>, translated by <paramref name="tr"/>.</summary>
    public static string Out(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord camp, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(tr);
        string phase = PhaseKey(sim, party);
        string line = tr(phase) + " — " + tr("ui.player_raid.mode." + FactionNames.AssaultModes[(int)camp.AssaultMode]);
        if (party.Phase == CampaignPhase.Withdraw && party.Outcome != CampaignOutcome.None)
        {
            line += " (" + tr("ui.campaign.outcome." + CampaignRules.NameOf(party.Outcome)) + ")";
        }

        long due = party.Phase == CampaignPhase.March && CampaignRules.IsOffMap(sim, party) ? party.ArriveTick
            : party.Phase == CampaignPhase.Withdraw && party.ReturnTick != FactionTable.Never ? party.ReturnTick
            : FactionTable.Never;
        if (due != FactionTable.Never)
        {
            line += " — " + Format(tr("ui.campaign.due"), Clock(sim, due - sim.Tick));
        }

        var lines = new List<string> { line };
        if (party.Phase != CampaignPhase.Muster)
        {
            int residents = RaidTactics.MembersOf(world, party.Id).Count(m => world.Residents.Has(m) && sim.Entities.IsAlive(m));
            long perDay = (long)residents * sim.Content.Campaign.FoodPerFighterPerDay;
            long food = CampaignRules.FoodLeft(sim.Content, party);
            lines.Add(party.HungryTick != FactionTable.Never ? tr("ui.campaign.hungry")
                : Format(tr("ui.campaign.food_left"), perDay <= 0 ? sim.Content.Campaign.SupplyDays : food / perDay, food));
        }

        if (party.Phase is CampaignPhase.Camp or CampaignPhase.March && CampaignEstimate.Of(sim, camp.Id, Living(sim, world, party)) is { } e)
        {
            lines.Add(tr("ui.campaign.strength") + ": " + tr("ui.campaign.band." + BandName(e.Band)));
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    /// Iteration 2 (Б9, Б10, 03_combat_design §4.3): what is known of the camp's garrison — counted while in sight, a range with the age of
    /// the intel («≈ 6–10, видели 3 дн. назад»), or «неизвестно» with the range usual for a camp of its level — and its gate's level.
    /// </summary>
    public static string Intel(Simulation sim, CampaignEstimate e, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tr);
        string garrison = e.Seen ? Format(tr("ui.campaign.garrison_seen"), e.GarrisonLow)
            : e.IntelAgeTicks < 0 ? Format(tr("ui.campaign.intel.unknown"), e.GarrisonLow, e.GarrisonHigh)
            : Format(tr("ui.campaign.intel.seen_days"), e.GarrisonLow, e.GarrisonHigh, e.IntelAgeTicks / Math.Max(1, sim.Calendar.TicksPerDay));
        string defences = Defences(e, tr);
        return garrison + "\n" + (e.GateLevel > 0 ? Format(tr("ui.campaign.intel.gate"), e.GateLevel) + ", " + defences : defences);
    }

    /// <summary>Iteration 2 (Б9): «что поможет» from the estimate's hints (<see cref="CampaignEstimate.Hints"/>), most useful first; empty without hints.</summary>
    public static string Hints(CampaignEstimate e, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tr);
        return e.Hints is { Count: > 0 } hints ? tr("ui.campaign.helps") + ": " + string.Join(", ", hints.Select(h => tr("ui.campaign.hint." + h))) : string.Empty;
    }

    /// <summary>Iteration 2 (Б9, 03 §4.3 «72 еды на 3 дня»): the food the campaign takes and for how many days.</summary>
    public static string Food(CampaignEstimate e, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.campaign.food_need"), e.FoodNeed, e.FoodDays);
    }

    /// <summary>
    /// Iteration 2 (Б9, 03 §4.3 «≈ 9 ч игры (5,6 мин на ×1)»): a span of <paramref name="ticks"/> in game hours and in real minutes at ×1, to a tenth.
    /// </summary>
    public static string Travel(Simulation sim, long ticks, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long hours = Math.Max(0, ticks + (perHour / 2)) / perHour;
        long tenths = Math.Max(0, ticks) * 10 / Math.Max(1, (long)sim.Content.Time.TicksPerSecond * 60);
        return Format(tr("ui.campaign.travel"), hours, string.Create(CultureInfo.InvariantCulture, $"{tenths / 10},{tenths % 10}"));
    }

    /// <summary>
    /// Iteration 2 (Б9, 03 §4.2): the muster at the banner — «Собрано 5 из 6, ждём «Имя» — 12 с», with the threat at home that holds it
    /// («выступим через 40 с» or «выступим, когда минует тревога»). <paramref name="nameOf"/> names a fighter that is late.
    /// </summary>
    public static string Muster(Simulation sim, CampaignMuster muster, Func<EntityId, string> nameOf, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(muster);
        ArgumentNullException.ThrowIfNull(nameOf);
        ArgumentNullException.ThrowIfNull(tr);
        int perSecond = Math.Max(1, sim.Content.Time.TicksPerSecond);
        string line = muster.Late.Count == 0 ? Format(tr("ui.army.muster.all"), muster.Gathered, muster.Total)
            : Format(tr("ui.army.muster.waiting"), muster.Gathered, muster.Total, nameOf(muster.Late[0]), (muster.TicksLeft + perSecond - 1) / perSecond);
        return muster.DepartsIn switch
        {
            0 => line,
            < 0 => line + "\n" + tr("ui.campaign.held.muster"),
            _ => line + "\n" + Format(tr("ui.army.muster.departs"), (muster.DepartsIn + perSecond - 1) / perSecond),
        };
    }

    /// <summary>
    /// Iteration 2 (Б11, 03 §4.2 «+4 ополченца: −4 работника на время похода, ≈ −180 зол. производства»): the price of the militia a campaign
    /// would take, or why none may go.
    /// </summary>
    public static string Militia(CampaignMilitia militia, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(militia);
        ArgumentNullException.ThrowIfNull(tr);
        if (militia.Refusal is not null && militia.Villagers.Count == 0)
        {
            return tr("ui.army.militia.none." + militia.Refusal);
        }

        return militia.Villagers.Count == 0 ? Format(tr("ui.army.militia.room"), militia.Room)
            : Format(tr("ui.army.militia.price"), militia.Villagers.Count, militia.WorkGold, militia.Room);
    }

    /// <summary>The translation key of the campaign's phase now.</summary>
    public static string PhaseKey(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        return party.Phase switch
        {
            CampaignPhase.Muster => "ui.campaign.phase.muster",
            CampaignPhase.March when CampaignRules.IsOffMap(sim, party) => "ui.campaign.phase.trip",
            CampaignPhase.March => "ui.campaign.phase.walk",
            CampaignPhase.Camp => "ui.campaign.phase.camp",
            CampaignPhase.Assault => "ui.campaign.phase.assault",
            CampaignPhase.Withdraw when party.ReturnTick != FactionTable.Never => "ui.campaign.phase.home",
            _ => "ui.campaign.phase.withdraw",
        };
    }

    /// <summary>The save-style name of a strength band (<c>hopeless</c>, <c>risky</c>, <c>even</c>, <c>advantage</c>).</summary>
    public static string BandName(StrengthBand band) => band switch
    {
        StrengthBand.Advantage => "advantage",
        StrengthBand.Even => "even",
        StrengthBand.Risky => "risky",
        _ => "hopeless",
    };

    // A game time span as h:mm.
    private static string Clock(Simulation sim, long ticks)
    {
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = Math.Max(0, ticks) * 60 / perHour;
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
    }

    private static string Defences(CampaignEstimate e, Func<string, string> tr)
    {
        var parts = new List<string> { tr(e.Walled ? "ui.campaign.walled" : "ui.campaign.open") };
        if (e.Towers > 0)
        {
            parts.Add(Format(tr("ui.campaign.towers"), e.Towers));
        }

        if (e.Cauldron)
        {
            parts.Add(tr("ui.campaign.cauldron"));
        }

        return string.Join(", ", parts);
    }

    private static List<EntityId> Living(Simulation sim, GameWorld world, PartyRecord party) =>
        [.. RaidTactics.MembersOf(world, party.Id).Where(m => m != world.HeroEntity && Core.Combat.CombatRules.IsAlive(sim, m))];

    private static string Format(string text, params object[] args) => string.Format(CultureInfo.InvariantCulture, text, args);
}
