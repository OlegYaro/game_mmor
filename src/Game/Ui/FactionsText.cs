using System.Globalization;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// The words of the factions window and of the subjugation in the campaign window (wave 6): the tiers «Друг» and «Союз» with what they
/// give, a subjugated camp with its tribute, the captives with their buttons' labels and refusals, the neighbour's order, the relation
/// reasons by name. Godot-free (the translation comes in as a function), so the unit tests read the same lines the window shows.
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

    /// <summary>
    /// What the tiers give, from the balance: «Друг (от +10): скидка 10% на товары города, 25% на переманивание. Союз (от +50): город присылает
    /// стражу на помощь против набега.»
    /// </summary>
    public static string Tiers(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        FactionBalanceDef f = sim.Content.Factions;
        return Format(tr("ui.factions.tier.friend"), Signed(f.FriendlyMin), PercentOf(f.FriendPerks.MarketDiscountPermille), PercentOf(f.FriendPerks.PoachDiscountPermille))
            + "\n" + Format(tr("ui.factions.tier.ally"), Signed(f.AllianceMin), f.AllyHelp.GuardCount);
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

    /// <summary>The line of the open order of a faction: what it asks, what the player has, the days left and the reward.</summary>
    public static string OrderLine(FactionOrderView o, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(tr);
        string reward = Format(tr("ui.factions.order.reward"), o.Gold, o.Glory, Signed(o.DoneShift));
        return o.Kind == "goods"
            ? Format(tr("ui.factions.order.goods"), o.Amount, tr(ItemKey(o.Item)), o.Have, o.Amount, o.DaysLeft) + "\n" + reward + " " + Format(tr("ui.factions.order.failure"), Signed(o.FailedShift))
            : Format(tr("ui.factions.order.lair"), tr(MomentLairKey(o.LairKind)), o.LairX, o.LairY, o.DaysLeft) + "\n" + reward + " " + Format(tr("ui.factions.order.failure"), Signed(o.FailedShift));
    }

    /// <summary>The text of the refusal of «Отдать» (the tooltip of the shut button); empty for none.</summary>
    public static string DeliverRefusal(string? why, Func<string, string> tr) => why is null ? string.Empty : tr(RefusalPrefix + why);

    /// <summary>The name of a relation reason, translated (<c>relation.&lt;id&gt;.name</c>).</summary>
    public static string ReasonKey(string reason) => "relation." + reason + ".name";

    /// <summary>The tooltip of the subjugation button of the campaign window: the tribute a day, the relation it costs and how long the hold takes.</summary>
    public static string SubjugateTip(Simulation sim, SettlementRecord camp, Func<string, string> tr) => Subjugation(sim, camp, tr, "ui.campaign.subjugate.tip");

    /// <summary>The short line of the campaign window's «what happens» about the subjugation (shown before the march).</summary>
    public static string SubjugateLine(Simulation sim, SettlementRecord camp, Func<string, string> tr) => Subjugation(sim, camp, tr, "ui.campaign.subjugate.line");

    private static string Subjugation(Simulation sim, SettlementRecord camp, Func<string, string> tr, string key)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        SubjugationDef rules = sim.Content.Factions.Subjugation;
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long hours = Math.Max(1, (rules.SubjugateTicks + ticksPerHour - 1) / ticksPerHour);
        return Format(tr(key), SubjugationRules.TributeOf(sim.Content, camp), Signed(ShiftOf(sim, rules.Reason)), hours);
    }

    private static string ItemKey(string itemId) => "item." + itemId + ".name";

    private static string MomentLairKey(string kindId) => "lair.kind." + (kindId.Length == 0 ? "farmstead" : kindId);

    private static int ShiftOf(Simulation sim, string reasonId) =>
        sim.Content.TryGetId(reasonId, out DefId reason) ? sim.Content.Get<RelationModifierDef>(reason).Delta : 0;

    private static string Signed(int value) => value.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static string Format(string text, params object[] args) => string.Format(CultureInfo.InvariantCulture, text, args);
}
