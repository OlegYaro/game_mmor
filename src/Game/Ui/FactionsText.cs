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
            FactionsView.Alliance => Format(tr("ui.factions.tier.friend"), Signed(f.FriendlyMin), PercentOf(f.FriendPerks.MarketDiscountPermille), PercentOf(f.FriendPerks.PoachDiscountPermille))
                + "\n" + Format(tr("ui.factions.tier.ally"), Signed(f.AllianceMin), f.AllyHelp.GuardCount),
            FactionsView.Friendly => Format(tr("ui.factions.tier.friend"), Signed(f.FriendlyMin), PercentOf(f.FriendPerks.MarketDiscountPermille), PercentOf(f.FriendPerks.PoachDiscountPermille))
                + "\n" + Format(tr("ui.factions.gives.next_ally"), Signed(f.AllianceMin)),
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
