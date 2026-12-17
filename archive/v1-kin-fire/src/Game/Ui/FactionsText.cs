using System.Globalization;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// The words of the factions window and of the subjugation in the campaign window (wave 6): the tier «Друг» with what it gives, a
/// subjugated camp with its tribute, the captives with their buttons' labels and refusals, the relation reasons by name. Godot-free (the translation comes in as a function), so the unit tests read the same lines the window shows.
/// </summary>
public static class FactionsText
{
    /// <summary>Key prefix of the refusal of a button (the window greys it out and shows this as its tooltip).</summary>
    public const string RefusalPrefix = "ui.factions.refused.";

    /// <summary>The label of a stance in the row of a faction (<c>ui.factions.stance.&lt;stance&gt;</c>).</summary>
    public static string StanceKey(string stance) => "ui.factions.stance." + stance;

    /// <summary>A share in thousandths as a percent: 100 → «10», 125 → «12,5» (the decimal comma of the locale is left to the format).</summary>
    public static string PercentOf(int permille) =>
        permille % 10 == 0 ? (permille / 10).ToString(CultureInfo.InvariantCulture) : (permille / 10.0m).ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>What the friend's tier gives, from the balance: «Друг (от +10): скидка 10% на товары города.»</summary>
    public static string Tiers(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        FactionBalanceDef f = sim.Content.Factions;
        return Format(tr("ui.factions.tier.friend"), Signed(f.FriendlyMin), PercentOf(f.FriendPerks.MarketDiscountPermille));
    }

    /// <summary>
    /// Step 4, wave 4.4 (A3-01): the line of the player's readiness for war on a camp's card — the number, its parts and the next step the camps
    /// answer: «Готовность к войне: 330 из 1000 (эпоха 250, жители 80, воины 0, стены и башни 0). Следующий шаг — таран, при 400.» Empty
    /// without the data block (<see cref="RaidBalanceDef.WarReadiness"/>).
    /// </summary>
    public static string ReadinessLine(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.Content.Raids.WarReadiness is null)
        {
            return string.Empty;
        }

        ReadinessParts parts = WarReadiness.PartsOf(sim);
        string line = Format(tr("ui.readiness.line"), parts.Total, WarReadiness.Max, parts.Era, parts.Residents, parts.Soldiers, parts.Walls + parts.Towers);
        return WarReadiness.NextStep(sim, parts.Total) is { } next
            ? line + " " + Format(tr("ui.readiness.next"), tr("ui.readiness.step." + next.Id), next.Readiness)
            : line + " " + tr("ui.readiness.all");
    }

    /// <summary>The state of a settlement after its level and place: «разграблено», «уничтожено», or «покорён, дань 30 золота в день».</summary>
    public static string SettlementState(FactionSettlementView s, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return s.State switch
        {
            "plundered" or "destroyed" => tr("ui.factions.state." + s.State),
            "subjugated" => Format(tr("ui.factions.state.subjugated"), s.TributePerDay),
            _ => string.Empty,
        };
    }

    /// <summary>The line of a subjugated settlement above its «Отпустить лагерь» button.</summary>
    public static string SubjugatedLine(FactionSettlementView s, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.factions.camp.line"), s.Id, tr("ui.factions.level." + s.LevelId), s.X, s.Y, s.TributePerDay);
    }

    /// <summary>The refusal of «Отпустить лагерь» (<see cref="SubjugationRules.WhyNotRelease"/>) as text; empty for none.</summary>
    public static string ReleaseRefusal(string? why, Func<string, string> tr) => why is null ? string.Empty : tr(RefusalPrefix + why);

    /// <summary>The line of a captive: its unit, the days held and the days left.</summary>
    public static string CaptiveLine(FactionCaptiveView c, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.factions.captive.line"), tr("unit." + c.Unit + ".name"), c.DaysHeld, c.DaysLeft);
    }

    /// <summary>The label of the ransom button: «Выкуп (20 золота)».</summary>
    public static string RansomLabel(FactionCaptiveView c, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.factions.captive.ransom"), c.Ransom);
    }

    /// <summary>The tooltip of the ransom button: what it brings, or why it is shut (<see cref="FactionCaptiveView.RansomRefusal"/>).</summary>
    public static string RansomTip(FactionCaptiveView c, Func<string, string> tr, Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(tr);
        ArgumentNullException.ThrowIfNull(sim);
        return c.RansomRefusal is { } why ? tr(RefusalPrefix + why) : Format(tr("ui.factions.captive.ransom.tip"), c.Ransom, ShiftOf(sim, sim.Content.Captives.RansomedReason));
    }

    /// <summary>The tooltip of the «Отпустить» button of a captive: the relation it brings.</summary>
    public static string ReleaseTip(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.factions.captive.release.tip"), Signed(ShiftOf(sim, sim.Content.Captives.ReleasedReason)));
    }

    /// <summary>
    /// Step 3b, wave 3б.6: the refusal of an order about a captive as text — a reason of the track in its own words (<see cref="TrackText.Reasons"/>),
    /// any other as <c>ui.factions.refused.&lt;why&gt;</c>; empty for none.
    /// </summary>
    public static string CaptiveRefusal(string? why, Func<string, string> tr) => CaptiveRefusalText(why, tr);

    /// <summary>
    /// Step 4, wave 4.18 (A3-30): the tip of «В ученики» — the captive stays as a master and teaches the next technology (named), without a ransom
    /// and without a change of the relation.
    /// </summary>
    public static string ApprenticeTip(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        string tech = Core.Heroes.WarTrophyRules.NextTech(sim)?.Id ?? "mine_shoring";
        return Format(tr("ui.factions.captive.apprentice.tip"), tr("ui.trophy.tech." + tech), tr("ui.trophy.tech." + tech + ".tip"));
    }

    private static string CaptiveRefusalText(string? why, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return why is null ? string.Empty : TrackText.Reasons.Contains(why) ? tr(TrackText.WhyKey(why)) : tr(RefusalPrefix + why);
    }

    /// <summary>
    /// Wave 3б.6 (A2-20): where the interrogation of captive <paramref name="captive"/> stands, for its line: «ответит через 5 ч», «уже допрошен
    /// (подкуп)», or empty while it was not asked.
    /// </summary>
    public static string AskStatus(Simulation sim, int captive, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (!CaptiveRules.TryGet(sim, captive, out CaptiveRecord c) || c.Way == InterrogationWay.None)
        {
            return string.Empty;
        }

        string way = tr("ui.factions.captive.way." + CaptiveOrderNames.Ways[(int)c.Way]);
        if (!c.Answering)
        {
            return Format(tr("ui.factions.captive.asked"), way);
        }

        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long hours = Math.Max(1, (c.AnswerTick - sim.Tick + perHour - 1) / perHour);
        return Format(tr("ui.factions.captive.answering"), way, hours);
    }

    /// <summary>The line of a captive with where its interrogation stands (<see cref="CaptiveLine"/>, <see cref="AskStatus"/>).</summary>
    public static string CaptiveLineWithTalk(Simulation sim, FactionCaptiveView c, Func<string, string> tr)
    {
        string status = AskStatus(sim, c.Id, tr);
        return status.Length == 0 ? CaptiveLine(c, tr) : CaptiveLine(c, tr) + " " + status;
    }

    /// <summary>The label of a way of asking: «Запугать», «Подкупить (30 золота)», «Накормить».</summary>
    public static string WayLabel(Simulation sim, InterrogationWay way, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.factions.captive.ask." + CaptiveOrderNames.Ways[(int)way]), sim.Content.Captives.BribeGold);
    }

    /// <summary>
    /// The tooltip of a way of asking captive <paramref name="captive"/>: why it is shut, or its price, its time, how true the answer is and what it
    /// does to the relation.
    /// </summary>
    public static string WayTip(Simulation sim, int captive, InterrogationWay way, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (Interrogation.WhyNot(sim, captive, way) is { } why)
        {
            return CaptiveRefusal(why, tr);
        }

        CaptivesBalanceDef rules = sim.Content.Captives;
        string accuracy = PercentOf(Interrogation.AccuracyOf(rules, way));
        return way switch
        {
            InterrogationWay.Intimidate => Format(tr("ui.factions.captive.ask.intimidate.tip"), accuracy, Signed(ShiftOf(sim, rules.IntimidatedReason))),
            InterrogationWay.Bribe => Format(tr("ui.factions.captive.ask.bribe.tip"), rules.BribeGold, rules.BribeHours, accuracy),
            _ => Format(tr("ui.factions.captive.ask.feed.tip"), rules.FeedDays, accuracy, Signed(ShiftOf(sim, rules.FedReason))),
        };
    }

    /// <summary>The tooltip of «Допросить»: what it opens, or why the captive cannot be asked (asked already, its answer to come).</summary>
    public static string AskTip(Simulation sim, int captive, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        return CanBeAsked(sim, captive) ? tr("ui.factions.captive.ask.tip") : AskStatus(sim, captive, tr) is { Length: > 0 } status ? status : CaptiveRefusal(CaptiveRules.NoCaptive, tr);
    }

    /// <summary>True while captive <paramref name="captive"/> is held and was not asked yet (its «Допросить» opens the ways).</summary>
    public static bool CanBeAsked(Simulation sim, int captive)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return CaptiveRules.TryGet(sim, captive, out CaptiveRecord c) && c.Way == InterrogationWay.None;
    }

    /// <summary>The tooltip of «Отпустить и проследить» (A2-21): why it is shut, or who follows and the relation it brings unless the captive notices him.</summary>
    public static string FollowTip(Simulation sim, int captive, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        return CaptiveFollow.WhyNot(sim, captive) is { } why
            ? CaptiveRefusal(why, tr)
            : Format(tr("ui.factions.captive.follow.tip"), TrackText.Who(sim, tr), Signed(ShiftOf(sim, sim.Content.Captives.ReleasedReason)));
    }

    /// <summary>The name of a relation reason, translated (<c>relation.&lt;id&gt;.name</c>).</summary>
    public static string ReasonKey(string reason) => "relation." + reason + ".name";

    /// <summary>
    /// The tooltip of «Взять» (step 4, wave 4.13, A3-21): the income a day, the relation it costs, how long the hold takes and when the clan comes
    /// to win the camp back.
    /// </summary>
    public static string TakeTip(Simulation sim, SettlementRecord camp, Func<string, string> tr) => Take(sim, camp, tr, "ui.campaign.take.tip");

    /// <summary>The short line of the campaign window's «what happens» about the take (shown before the march).</summary>
    public static string TakeLine(Simulation sim, SettlementRecord camp, Func<string, string> tr) => Take(sim, camp, tr, "ui.campaign.take.line");

    private static string Take(Simulation sim, SettlementRecord camp, Func<string, string> tr, string key)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        TakeDef rules = sim.Content.Factions.Take;
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long hours = Math.Max(1, (rules.TakeTicks + ticksPerHour - 1) / ticksPerHour);
        return Format(tr(key), TakeRules.IncomeOf(sim.Content, camp), Signed(ShiftOf(sim, rules.Reason)), hours, rules.RetakeMinDays, rules.RetakeMaxDays);
    }

    /// <summary>The relation (-100 to 100) as a share of the bar of a card, in thousandths.</summary>
    public static int RelationPermille(int relation) => Math.Clamp((relation + 100) * 5, 0, 1000);

    /// <summary>
    /// What the player knows of a faction's strength: how many of its settlements were seen and, from the counts of the player's own eyes and scouts
    /// (<see cref="Intel.GarrisonNow"/>, widened by the age of the news), the fighters they hold together as a range.
    /// </summary>
    /// <param name="Total">Settlements of the faction.</param>
    /// <param name="Explored">Settlements whose place the player has seen.</param>
    /// <param name="StrengthKnown">True when at least one garrison was counted.</param>
    /// <param name="Low">Fewest fighters in the counted garrisons together.</param>
    /// <param name="High">Most fighters in the counted garrisons together.</param>
    public readonly record struct FactionKnowledge(int Total, int Explored, bool StrengthKnown, int Low, int High);

    /// <summary>The knowledge of <paramref name="faction"/> (see <see cref="FactionKnowledge"/>).</summary>
    public static FactionKnowledge Knowledge(Simulation sim, FactionView faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(faction);
        int explored = 0;
        int low = 0;
        int high = 0;
        bool known = false;
        foreach (FactionSettlementView s in faction.Settlements)
        {
            if (!s.Explored)
            {
                continue;
            }

            explored++;
            if (GarrisonOf(sim, s) is { } range)
            {
                known = true;
                low += range.Low;
                high += range.High;
            }
        }

        return new FactionKnowledge(faction.Settlements.Count, explored, known, low, high);
    }

    /// <summary>The garrison range the player's eyes and scouts told of settlement <paramref name="s"/> now, or null while it was never counted.</summary>
    public static (int Low, int High)? GarrisonOf(Simulation sim, FactionSettlementView s)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.Intel.TryGet(FactionIds.Player, s.Id, out IntelRecord record) || !record.GarrisonKnown)
        {
            return null;
        }

        return Intel.GarrisonNow(sim, record);
    }

    /// <summary>A range of fighters: «6–10», or «8» when both ends are the same.</summary>
    public static string Range(int low, int high) =>
        low == high ? low.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{low}–{high}");

    /// <summary>The line of what is known: «Разведано поселений: 2 из 3».</summary>
    public static string KnownLine(FactionKnowledge k, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.factions.known"), k.Explored, k.Total);
    }

    /// <summary>The line of the strength: the range as counted, or that it is not known and what to do about it.</summary>
    public static string StrengthLine(FactionKnowledge k, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        return k.StrengthKnown ? Format(tr("ui.factions.strength"), Range(k.Low, k.High)) : tr("ui.factions.strength.unknown");
    }

    /// <summary>What the faction gives the player in its stance now: the tiers it reached, or what would open them.</summary>
    public static string Gives(Simulation sim, FactionView faction, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(faction);
        ArgumentNullException.ThrowIfNull(tr);
        FactionBalanceDef f = sim.Content.Factions;
        if (faction.Side == "evil")
        {
            return tr("ui.factions.gives.evil");
        }

        return faction.Stance switch
        {
            FactionsView.Hostile => tr("ui.factions.gives.hostile"),
            FactionsView.Alliance or FactionsView.Friendly =>
                Format(tr("ui.factions.tier.friend"), Signed(f.FriendlyMin), PercentOf(f.FriendPerks.MarketDiscountPermille)),
            _ => Format(tr("ui.factions.gives.next_friend"), Signed(f.FriendlyMin)),
        };
    }

    /// <summary>What the card of a faction says of the Great Horde.</summary>
    public enum HordeCardKind
    {
        /// <summary>The faction has no Horde to tell of.</summary>
        None = 0,

        /// <summary>Its chief declared the Horde; the camps gather.</summary>
        Gathering = 1,

        /// <summary>The Horde marches on the town.</summary>
        Marching = 2,

        /// <summary>The Horde of this faction was beaten off.</summary>
        Beaten = 3,
    }

    /// <summary>The Horde on a faction's card: what stage it is in for this faction, the line to show and how far the gathering is.</summary>
    /// <param name="Kind">The stage for this faction.</param>
    /// <param name="Text">The line (empty for none).</param>
    /// <param name="ReadinessPermille">How far the camps are from the march, 0 to 1000 (<see cref="HordeRules.ReadinessPermille"/>).</param>
    public readonly record struct HordeCardInfo(HordeCardKind Kind, string Text, int ReadinessPermille);

    /// <summary>The Horde of <paramref name="faction"/> for its card (<see cref="HordeCardKind.None"/> while another faction's chief, or nobody, has it).</summary>
    public static HordeCardInfo HordeOf(Simulation sim, FactionView faction, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(faction);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.World is not { } world || world.Factions.Horde.Faction != faction.Faction)
        {
            return default;
        }

        return HordeRules.Stage(sim) switch
        {
            HordeStage.Declared => new HordeCardInfo(HordeCardKind.Gathering, LadderText.HordeLine(tr, LadderText.Horde(sim)), HordeRules.ReadinessPermille(sim)),
            HordeStage.Marching => new HordeCardInfo(HordeCardKind.Marching, LadderText.HordeLine(tr, LadderText.Horde(sim)), 1000),
            HordeStage.Beaten => new HordeCardInfo(HordeCardKind.Beaten, tr("ui.factions.horde.beaten"), 1000),
            _ => default,
        };
    }

    private static string ItemKey(string itemId) => "item." + itemId + ".name";

    private static string MomentLairKey(string kindId) => "lair.kind." + (kindId.Length == 0 ? "farmstead" : kindId);

    private static int ShiftOf(Simulation sim, string reasonId) =>
        sim.Content.TryGetId(reasonId, out DefId reason) ? sim.Content.Get<RelationModifierDef>(reason).Delta : 0;

    private static string Signed(int value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static string Format(string text, params object[] args) => string.Format(CultureInfo.InvariantCulture, text, args);
}
