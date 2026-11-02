using System.Text.Json.Serialization;
using Core.Content;
using Core.Raids;

namespace Game.Cinema;

/// <summary>How a text argument is shown.</summary>
public enum TextArgKind
{
    /// <summary>As it is (a name, a number).</summary>
    Plain = 0,

    /// <summary>A translation key.</summary>
    Key = 1,

    /// <summary>Translation keys separated by <c>|</c>, translated and joined with commas.</summary>
    KeyList = 2,
}

/// <summary>One argument of a localized line.</summary>
/// <param name="Value">The text, the key or the keys.</param>
/// <param name="Kind">How it is shown.</param>
public readonly record struct TextArg(string Value, TextArgKind Kind)
{
    /// <summary>A name or a number.</summary>
    public static TextArg Plain(string value) => new(value, TextArgKind.Plain);

    /// <summary>A translation key.</summary>
    public static TextArg Key(string key) => new(key, TextArgKind.Key);

    /// <summary>Several translation keys, shown as a list.</summary>
    public static TextArg Keys(IEnumerable<string> keys) => new(string.Join('|', keys), TextArgKind.KeyList);
}

/// <summary>A localized line: a key of <c>locale/strings.csv</c> and its <c>{0}</c>, <c>{1}</c>… arguments.</summary>
/// <param name="Key">The translation key.</param>
/// <param name="Args">The arguments.</param>
public sealed record TextLine(string Key, IReadOnlyList<TextArg> Args)
{
    /// <summary>A line with arguments.</summary>
    public static TextLine Of(string key, params TextArg[] args) => new(key, args);
}

/// <summary>The seal of a letter: its colour and its shape, so the kind of news reads without colour too.</summary>
public enum SealKind
{
    /// <summary>A red triangle: a threat.</summary>
    Threat = 0,

    /// <summary>A green circle: good news.</summary>
    Good = 1,

    /// <summary>A blue square: trade and neighbours.</summary>
    Diplomacy = 2,
}

/// <summary>Everything the director can show of a moment; the parts a moment has not are null.</summary>
/// <param name="Moment">The moment.</param>
/// <param name="Herald">The herald's line (level 1, or what a letter becomes with the cinema off).</param>
/// <param name="LetterTitle">The title of the letter.</param>
/// <param name="LetterBody">The text of the letter.</param>
/// <param name="Signature">Who wrote it.</param>
/// <param name="Seal">The seal of the letter.</param>
/// <param name="Title">The big title of the scene.</param>
/// <param name="Subtitle">The line under it.</param>
/// <param name="Chronicle">The chronicle entry.</param>
/// <param name="Mark">The margin mark of the chronicle entry (a piece of the interface atlas), or empty.</param>
public sealed record MomentCard(
    Moment Moment,
    TextLine? Herald,
    TextLine? LetterTitle,
    TextLine? LetterBody,
    TextLine? Signature,
    SealKind Seal,
    TextLine? Title,
    TextLine? Subtitle,
    TextLine? Chronicle,
    string Mark)
{
    /// <summary>True when the moment has a letter.</summary>
    [JsonIgnore]
    public bool HasLetter => LetterBody is not null;

    /// <summary>True when the moment has a scene title.</summary>
    [JsonIgnore]
    public bool HasTitle => Title is not null;
}

/// <summary>
/// The words of the moments (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §3): the herald speaks in the present («Купцы у
/// ворот!»), the chronicle in the past («Отбит набег»), letters address the ruler by the era's title («вождь», «староста»,
/// «господин», «государь»: <c>title.ruler.&lt;era&gt;</c>). Only keys and arguments are built here (Godot-free, tested); the
/// game translates them. Directions come in two forms: «с севера» (<c>cinema.from.*</c>) and «северной» (<c>cinema.road.*</c>).
/// </summary>
public static class MomentText
{
    private static readonly string[] _directions = ["north", "north_east", "east", "south_east", "south", "south_west", "west", "north_west"];

    /// <summary>The key of the ruler's title in <paramref name="eraId"/>.</summary>
    public static string RulerKey(string eraId) => "title.ruler." + eraId;

    /// <summary>The key of «from the north» for <paramref name="direction"/>.</summary>
    public static string FromKey(CompassDirection direction) => "cinema.from." + _directions[(int)direction];

    /// <summary>The key of the adjective «northern» (of a road) for <paramref name="direction"/>.</summary>
    public static string RoadKey(CompassDirection direction) => "cinema.road." + _directions[(int)direction];

    /// <summary>The key of a faction's name.</summary>
    public static string FactionKey(string faction) => "faction." + (faction.Length == 0 ? "orc" : faction) + ".name";

    /// <summary>
    /// The card of <paramref name="m"/>: <paramref name="rulerEra"/> is the era whose title addresses the ruler,
    /// <paramref name="ticksPerHour"/> turns arrival ticks into game hours, <paramref name="content"/> lists what a new era opens.
    /// </summary>
    public static MomentCard For(Moment m, string rulerEra, long ticksPerHour, ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(m);
        ArgumentNullException.ThrowIfNull(content);
        TextArg ruler = TextArg.Key(RulerKey(rulerEra));
        TextArg faction = TextArg.Key(FactionKey(m.Faction));
        TextArg fallen = TextArg.Plain(string.Join(", ", m.Fallen));
        switch (m.Kind)
        {
            case MomentKind.FirstDawn:
                return Card(m, chronicle: TextLine.Of("chronicle.first_dawn"), mark: "mark_fire") with
                {
                    Title = TextLine.Of("title.dawn"),
                    Subtitle = TextLine.Of("title.dawn.sub"),
                };
            case MomentKind.FireLit:
                return Card(m, herald: TextLine.Of("herald.fire_lit"), chronicle: TextLine.Of("chronicle.fire_lit"), mark: "mark_fire");
            case MomentKind.ResidentArrived:
                TextArg profession = TextArg.Key("profession." + (m.Profession.Length == 0 ? "builder" : m.Profession) + ".name");
                return Card(m, herald: TextLine.Of("herald.arrived", TextArg.Plain(m.Name), profession),
                    chronicle: TextLine.Of("chronicle.arrived", TextArg.Plain(m.Name), profession));
            case MomentKind.ResidentLeftHungry:
                return Card(m, herald: TextLine.Of("herald.left_hungry", TextArg.Plain(m.Name)), chronicle: TextLine.Of("chronicle.left_hungry", TextArg.Plain(m.Name)));
            case MomentKind.ResidentKilled:
                return Card(m, chronicle: TextLine.Of("chronicle.resident_killed", TextArg.Plain(m.Name)), mark: "mark_cross");
            case MomentKind.CaravanSetOut:
                return Card(m, herald: TextLine.Of("herald.caravan_set_out", faction, Hours(m.AtTick - m.Tick, ticksPerHour)));
            case MomentKind.CaravanArrived:
                return Card(m, herald: TextLine.Of("herald.caravan_arrived", faction), chronicle: TextLine.Of("chronicle.caravan_arrived", faction), mark: "mark_sack") with
                {
                    LetterTitle = TextLine.Of("letter.caravan.title"),
                    LetterBody = TextLine.Of("letter.caravan.body", ruler, faction),
                    Signature = TextLine.Of("letter.caravan.sign"),
                    Seal = SealKind.Diplomacy,
                };
            case MomentKind.RaidWarning:
                TextArg from = TextArg.Key(FromKey(m.Direction));
                TextArg hours = Hours(m.AtTick - m.Tick, ticksPerHour);
                return Card(m, herald: TextLine.Of("herald.raid_warning", faction, from, hours),
                    chronicle: TextLine.Of("chronicle.raid_warning", faction, from), mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of(m.Reason == "retaliation" ? "letter.retaliation.title" : "letter.raid_warning.title"),
                    LetterBody = TextLine.Of("letter.raid_warning.body", ruler, from, faction, hours),
                    Signature = m.Watchman.Length > 0 ? TextLine.Of("letter.raid_warning.sign", TextArg.Plain(m.Watchman)) : TextLine.Of("letter.raid_warning.sign_anon"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.RaidArrived:
                TextArg road = TextArg.Key(RoadKey(m.Direction));
                return Card(m, herald: TextLine.Of("herald.raid_arrived", faction, road), chronicle: TextLine.Of("chronicle.raid_arrived", faction, road), mark: "mark_sword") with
                {
                    Title = TextLine.Of("title.horde"),
                    Subtitle = TextLine.Of("title.horde.sub", faction, road),
                };
            case MomentKind.AlarmOn:
                return Card(m, herald: TextLine.Of("herald.alarm"));
            case MomentKind.GateBroken:
                return Card(m, herald: TextLine.Of("herald.gate_broken"), chronicle: TextLine.Of("chronicle.gate_broken"), mark: "mark_sword");
            case MomentKind.LadderPlaced:
                return Card(m, herald: TextLine.Of("herald.ladder"), chronicle: TextLine.Of("chronicle.ladder"));
            case MomentKind.HeroDowned:
                return Card(m, herald: TextLine.Of("herald.hero_downed", ruler), chronicle: TextLine.Of("chronicle.hero_downed", ruler), mark: "mark_cross");
            case MomentKind.RaidDefeated:
                bool none = m.Fallen.Count == 0;
                return Card(m, herald: TextLine.Of("herald.raid_defeated", faction),
                    chronicle: none ? TextLine.Of("chronicle.raid_defeated_none", faction) : TextLine.Of("chronicle.raid_defeated", faction, fallen), mark: "mark_crown") with
                {
                    Title = TextLine.Of("title.victory"),
                    Subtitle = none ? TextLine.Of("title.victory.sub_none") : TextLine.Of("title.victory.sub", fallen),
                    LetterTitle = TextLine.Of("letter.victory.title"),
                    LetterBody = none ? TextLine.Of("letter.victory.body_none", ruler, faction) : TextLine.Of("letter.victory.body", ruler, faction, fallen),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Good,
                };
            case MomentKind.RaidRetreated:
                TextArg carts = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.raid_retreated", faction, carts),
                    chronicle: TextLine.Of("chronicle.raid_retreated", faction, carts), mark: "mark_sack") with
                {
                    LetterTitle = TextLine.Of("letter.retreated.title"),
                    LetterBody = TextLine.Of(m.Fallen.Count == 0 ? "letter.retreated.body_none" : "letter.retreated.body", ruler, faction, carts, fallen),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.EraReached:
                (IReadOnlyList<string> buildings, IReadOnlyList<(string Building, int Level)> upgrades) = MomentWatcher.Unlocks(content, m.EraId);
                TextArg newRuler = TextArg.Key(RulerKey(m.EraId));
                TextArg built = TextArg.Keys(buildings.Select(BuildingKey));
                TextArg improved = TextArg.Keys(upgrades.Select(u => BuildingKey(u.Building)).Distinct());
                TextLine body = (buildings.Count > 0, upgrades.Count > 0) switch
                {
                    (true, true) => TextLine.Of("letter.era.body_upgrades", newRuler, built, improved),
                    (true, false) => TextLine.Of("letter.era.body", newRuler, built),
                    (false, true) => TextLine.Of("letter.era.body_upgrades_only", newRuler, improved),
                    _ => TextLine.Of("letter.era.body_none", newRuler),
                };
                return Card(m, herald: TextLine.Of("title.era." + m.EraId), chronicle: TextLine.Of("chronicle.era", TextArg.Key("title.era." + m.EraId), newRuler), mark: "mark_crown") with
                {
                    Title = TextLine.Of("title.era." + m.EraId),
                    Subtitle = TextLine.Of("title.era." + m.EraId + ".sub"),
                    LetterTitle = TextLine.Of("letter.era.title"),
                    LetterBody = body,
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Good,
                };
            case MomentKind.PlayerRaidStarted:
                return Card(m, herald: TextLine.Of("herald.player_raid", faction), chronicle: TextLine.Of("chronicle.player_raid", faction), mark: "mark_sword");
            case MomentKind.PlayerRaidEnded:
                string reason = m.Reason is "plundered" or "destroyed" or "beaten" ? m.Reason : "over";
                return Card(m, herald: TextLine.Of("herald.player_raid." + reason, faction), chronicle: TextLine.Of("chronicle.player_raid." + reason, faction),
                    mark: reason == "beaten" ? "mark_cross" : "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.player_raid.title"),
                    LetterBody = TextLine.Of("letter.player_raid." + reason, ruler, faction),
                    Signature = TextLine.Of("letter.sign.captain"),
                    Seal = reason == "beaten" ? SealKind.Threat : SealKind.Good,
                };
            case MomentKind.SettlementGrew:
                return Card(m, herald: TextLine.Of("herald.settlement_grew", faction), chronicle: TextLine.Of("chronicle.settlement_grew", faction));
            case MomentKind.FoodShortage:
                return Card(m, herald: TextLine.Of("herald.food_shortage"), chronicle: TextLine.Of("chronicle.food_shortage"), mark: "mark_sack");
            case MomentKind.Found:
                TextArg item = TextArg.Key(content.TryGet(m.Name, out ItemDef def) ? def.EffectiveNameKey : "item." + m.Name + ".name");
                return Card(m, chronicle: TextLine.Of("chronicle.found", item, TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture))), mark: "mark_sack");
            default:
                throw new ArgumentOutOfRangeException(nameof(m), m.Kind, "No words for this moment.");
        }
    }

    /// <summary>The key of a building's name.</summary>
    public static string BuildingKey(string buildingId) => "building." + buildingId.Replace(':', '.') + ".name";

    // Whole game hours, at least 1.
    private static TextArg Hours(long ticks, long ticksPerHour) =>
        TextArg.Plain(Math.Max(1, (ticks + Math.Max(1, ticksPerHour) - 1) / Math.Max(1, ticksPerHour)).ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static MomentCard Card(Moment m, TextLine? herald = null, TextLine? chronicle = null, string mark = "") =>
        new(m, herald, null, null, null, SealKind.Good, null, null, chronicle, mark);
}
