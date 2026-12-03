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

    /// <summary>
    /// A clause (concept rework step 1): translation keys separated by <c>|</c>, the first one the clause's text, the others translated into its
    /// <c>{0}</c>, <c>{1}</c>… (a sentence a line takes or leaves out as a whole, like the name of a clan).
    /// </summary>
    Clause = 3,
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

    /// <summary>A clause: the text of <paramref name="key"/> with the translations of <paramref name="keys"/> as its arguments.</summary>
    public static TextArg Clause(string key, params string[] keys) => new(string.Join('|', [key, .. keys]), TextArgKind.Clause);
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
    /// Concept rework step 1 (A2-37): <see cref="Moment.Reason"/> of a <see cref="MomentKind.RaidDefeated"/> for a raid the player broke while
    /// some of it fled (<see cref="Moment.Numbers"/>: the enemy fallen, the fled).
    /// </summary>
    public const string BrokenReason = "broken";

    /// <summary>
    /// Concept rework step 1 (Р5): the prefix of <see cref="Moment.Reason"/> of a <see cref="MomentKind.CampaignReport"/> that tells a step on the
    /// last raid's track (the step after it: <c>set_out</c>, <c>lost_trail</c>, <c>found</c>, <c>scout_lost</c>, <c>nothing</c>, <c>cooling</c>,
    /// <c>hunters</c>). The letter of the track goes as a report: <c>data/ui/cinema.json</c> has no moment of its own for it yet.
    /// </summary>
    public const string TrackPrefix = "track:";

    // Concept rework step 1 (A2-15): the force of a raid in words by its count — a handful up to this many, a band up to the next.
    private const int HandfulAtMost = 4;
    private const int BandAtMost = 9;

    /// <summary>The key of a clan's name (A2-15): <c>clan.&lt;id&gt;.name</c>.</summary>
    public static string ClanKey(string clan) => "clan." + clan.ToLowerInvariant() + ".name";

    /// <summary>The key of a clan chief's name (A2-15): <c>clan.chief.&lt;id&gt;</c>.</summary>
    public static string ChiefKey(string chief) => "clan.chief." + chief.ToLowerInvariant();

    /// <summary>The words for a raid of <paramref name="count"/> fighters (A2-15: «горстка», «отряд», «их много»; 0 when it was not counted).</summary>
    public static string SizeKey(int count) => count switch
    {
        <= 0 => "cinema.raid_size.many",
        <= HandfulAtMost => "cinema.raid_size.handful",
        <= BandAtMost => "cinema.raid_size.band",
        _ => "cinema.raid_size.many",
    };

    /// <summary>True for a step of the track (<see cref="TrackPrefix"/>).</summary>
    public static bool IsTrack(Moment m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Kind == MomentKind.CampaignReport && m.Reason.StartsWith(TrackPrefix, StringComparison.Ordinal);
    }

    /// <summary>True for a letter that offers «Пойти по следу» besides the end of a raid: the scout did not come back, the track cools.</summary>
    public static bool OffersTrack(Moment m) =>
        IsTrack(m) && m.Reason[TrackPrefix.Length..] is Core.Raids.Scouting.TrackScoutLost or Core.Raids.Scouting.TrackCooling;

    // «Это клан «Чёрный Брод», вождь Гхаш Одноухий. » when the moment names a clan, else nothing.
    private static TextArg ClanClause(Moment m) =>
        m.Clan.Length > 0 && m.Chief.Length > 0 ? TextArg.Clause("cinema.clan.line", ClanKey(m.Clan), ChiefKey(m.Chief)) : TextArg.Plain(string.Empty);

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

                    // Concept rework step 1 (A2-15): «их много» only when they are many (the count of the force), and the clan by name.
                    LetterBody = TextLine.Of("letter.raid_warning.body", ruler, from, faction, hours, m.Force.Count > 0 ? TextArg.Keys(m.Force) : TextArg.Key("cinema.force.unknown"),
                        TextArg.Key("cinema.habit." + (m.Habit.Length == 0 ? "none" : m.Habit)), TextArg.Key(SizeKey(m.Amount)), ClanClause(m)),
                    Signature = m.Watchman.Length > 0 ? TextLine.Of("letter.raid_warning.sign", TextArg.Plain(m.Watchman)) : TextLine.Of("letter.raid_warning.sign_anon"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.RaidRumour:
                TextArg days = Days(m.AtTick - m.Tick, ticksPerHour);
                return Card(m, herald: TextLine.Of("herald.raid_rumour", faction, days), chronicle: TextLine.Of("chronicle.raid_rumour", faction), mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.raid_rumour.title"),
                    LetterBody = TextLine.Of("letter.raid_rumour.body", ruler, faction, days),
                    Signature = TextLine.Of("letter.raid_rumour.sign"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.RaidArrived:
                TextArg road = TextArg.Key(RoadKey(m.Direction));
                bool counted = m.Force.Count > 0;
                TextArg force = counted ? TextArg.Keys(m.Force) : TextArg.Key("cinema.force.unknown");
                TextArg habit = TextArg.Key("cinema.habit." + (m.Habit.Length == 0 ? "none" : m.Habit));
                return Card(m, herald: TextLine.Of("herald.raid_arrived", faction, road),
                    chronicle: counted ? TextLine.Of("chronicle.raid_arrived_force", faction, road, force) : TextLine.Of("chronicle.raid_arrived", faction, road),
                    mark: "mark_sword") with
                {
                    Title = TextLine.Of("title.horde"),

                    // Wave 2b: the scene says what comes, in words (the composition and the habit), not only from where.
                    Subtitle = counted ? TextLine.Of("title.horde.sub_force", faction, road, force, habit) : TextLine.Of("title.horde.sub", faction, road),
                };
            case MomentKind.MilitiaCalled:
                TextArg called = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.militia_called", called, Hours(m.AtTick - m.Tick, ticksPerHour)),
                    chronicle: TextLine.Of("chronicle.militia_called", called), mark: "mark_sword");
            case MomentKind.MilitiaDismissed:
                TextArg back = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                TextArg of = TextArg.Plain(m.Name.Length == 0 ? "0" : m.Name);
                return Card(m, herald: TextLine.Of(m.Name == m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture) ? "herald.militia_home_all" : "herald.militia_home", back, of),
                    chronicle: TextLine.Of("chronicle.militia_home", back, of));
            case MomentKind.AlarmOn:
                return Card(m, herald: TextLine.Of("herald.alarm"));
            case MomentKind.GateBroken:
                return Card(m, herald: TextLine.Of("herald.gate_broken"), chronicle: TextLine.Of("chronicle.gate_broken"), mark: "mark_sword");
            case MomentKind.LadderPlaced:
                return Card(m, herald: TextLine.Of("herald.ladder"), chronicle: TextLine.Of("chronicle.ladder"));
            case MomentKind.OwnLadder:
                return Card(m, herald: TextLine.Of("herald.own_ladder"), chronicle: TextLine.Of("chronicle.own_ladder"), mark: "mark_sword");
            case MomentKind.EnemyGateBroken:
                return Card(m, herald: TextLine.Of("herald.enemy_gate_broken"), chronicle: TextLine.Of("chronicle.enemy_gate_broken"), mark: "mark_sword");
            case MomentKind.OilPoured:
                return Card(m, herald: TextLine.Of("herald.oil_poured"), chronicle: TextLine.Of("chronicle.oil_poured"));
            case MomentKind.EngineBuilt:
                TextArg engine = TextArg.Key("unit." + (m.Name.Length == 0 ? "orc_ram" : m.Name) + ".name");
                return m.Reason == "cancelled"
                    ? Card(m, herald: TextLine.Of("herald.engine_cancelled", engine), chronicle: TextLine.Of("chronicle.engine_cancelled", engine))
                    : Card(m, herald: TextLine.Of("herald.engine_built", engine), chronicle: TextLine.Of("chronicle.engine_built", engine), mark: "mark_hammer");
            case MomentKind.EngineDestroyed:
                TextArg lost = TextArg.Key("unit." + (m.Name.Length == 0 ? "orc_ram" : m.Name) + ".name");
                return m.Reason == "player"
                    ? Card(m, herald: TextLine.Of("herald.engine_lost", lost), chronicle: TextLine.Of("chronicle.engine_lost", lost), mark: "mark_cross")
                    : Card(m, herald: TextLine.Of("herald.enemy_engine_lost", lost), chronicle: TextLine.Of("chronicle.enemy_engine_lost", lost), mark: "mark_sword");
            case MomentKind.Sortie:
                return Card(m, herald: TextLine.Of("herald.sortie"), chronicle: TextLine.Of("chronicle.sortie"));
            case MomentKind.CauldronReady:
                return Card(m, herald: TextLine.Of("herald.cauldron_ready"), chronicle: TextLine.Of("chronicle.cauldron_ready"));
            case MomentKind.CampaignSetOut:
                return Card(m, herald: TextLine.Of("herald.campaign_set_out", faction, Number(m.Amount)), chronicle: TextLine.Of("chronicle.campaign_set_out", faction),
                    mark: "mark_sword");
            case MomentKind.CampaignCamped:
                return CampedCard(m, ruler, faction);
            case MomentKind.CampaignAssault:
                return Card(m, herald: TextLine.Of("herald.campaign_assault", faction), chronicle: TextLine.Of("chronicle.campaign_assault", faction), mark: "mark_sword");
            case MomentKind.CampaignWithdraw:
                TextArg why = TextArg.Key("cinema.campaign.outcome." + (m.Reason.Length == 0 ? "withdrew" : m.Reason));
                return Card(m, herald: TextLine.Of("herald.campaign_withdraw", why), chronicle: TextLine.Of("chronicle.campaign_withdraw", faction, why));
            case MomentKind.CampaignReport when IsTrack(m):
                return TrackCard(m, ruler, faction, ticksPerHour);
            case MomentKind.CampaignReport:
                return ReportCard(m, ruler, faction);
            case MomentKind.CampaignHomeThreat:
                TextArg arrive = Hours(m.AtTick - m.Tick, ticksPerHour);
                return Card(m, herald: TextLine.Of("herald.campaign_home_threat", faction, arrive), chronicle: TextLine.Of("chronicle.campaign_home_threat", faction),
                    mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.campaign_home_threat.title"),
                    LetterBody = TextLine.Of("letter.campaign_home_threat.body", ruler, faction, arrive),
                    Signature = TextLine.Of("letter.campaign_home_threat.sign"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.CampaignHungry:
                return Card(m, herald: TextLine.Of("herald.campaign_hungry"), chronicle: TextLine.Of("chronicle.campaign_hungry"), mark: "mark_sack");
            case MomentKind.HutRazed:
                return Card(m, herald: TextLine.Of(m.Reason == CampaignRules.Slowed ? "herald.hut_razed_slowed" : "herald.hut_razed", faction),
                    chronicle: TextLine.Of("chronicle.hut_razed", faction), mark: "mark_hammer");
            case MomentKind.SubjugationStarted:
                return Card(m, herald: TextLine.Of("herald.subjugation_started", faction, Hours(m.AtTick - m.Tick, ticksPerHour)),
                    chronicle: TextLine.Of("chronicle.subjugation_started", faction), mark: "mark_sword");
            case MomentKind.CampSubjugated:
            case MomentKind.TributePaid:
            case MomentKind.CampReleased:
            case MomentKind.CaptivesTaken:
            case MomentKind.CaptiveReleased:
            case MomentKind.CaptiveRansomed:
            case MomentKind.CaptiveLetGo:
            case MomentKind.OrderGiven:
            case MomentKind.OrderDone:
            case MomentKind.OrderFailed:
            case MomentKind.AllyHelpSent:
            case MomentKind.AllyArrived:
            case MomentKind.AllyLeft:
                return PacificationCard(m, ruler, faction, ticksPerHour, content);
            case MomentKind.HeroDowned:
                return Card(m, herald: TextLine.Of("herald.hero_downed", ruler), chronicle: TextLine.Of("chronicle.hero_downed", ruler), mark: "mark_cross");
            case MomentKind.RaidDefeated when m.Reason == BrokenReason:
                return BrokenCard(m, ruler, faction, fallen);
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

                // Wave 4b-4: the era of the charters says that the town hall may take one now.
                TextArg note = string.Equals(m.EraId, content.Charters.Era, StringComparison.Ordinal) ? TextArg.Key("letter.era.note.charter") : TextArg.Plain(string.Empty);
                TextLine body = (buildings.Count > 0, upgrades.Count > 0) switch
                {
                    (true, true) => TextLine.Of("letter.era.body_upgrades", newRuler, built, improved, note),
                    (true, false) => TextLine.Of("letter.era.body", newRuler, built, note),
                    (false, true) => TextLine.Of("letter.era.body_upgrades_only", newRuler, improved, note),
                    _ => TextLine.Of("letter.era.body_none", newRuler, note),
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
                string reason = m.Reason is "plundered" or "destroyed" or "beaten" or "subjugated" ? m.Reason : "over";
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
            case MomentKind.WinterCame:
                TextArg winterDays = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.winter", winterDays), chronicle: TextLine.Of("chronicle.winter"), mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.winter.title"),
                    LetterBody = TextLine.Of("letter.winter.body", ruler, winterDays),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.SpringCame:
                return Card(m, herald: TextLine.Of("herald.spring"), chronicle: TextLine.Of("chronicle.spring"));
            case MomentKind.Feast:
                TextArg hall = TextArg.Key(BuildingKey(m.Reason.Length == 0 ? "tavern" : m.Reason));
                TextArg spent = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.feast", hall, spent), chronicle: TextLine.Of("chronicle.feast", hall), mark: "mark_crown");
            case MomentKind.Grumbling:
                TextArg grumblers = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.grumbling", grumblers), chronicle: TextLine.Of("chronicle.grumbling", grumblers), mark: "mark_cross");
            case MomentKind.ColdHouses:
                return Card(m, herald: TextLine.Of("herald.cold"));
            case MomentKind.Found:
                TextArg item = TextArg.Key(content.TryGet(m.Name, out ItemDef def) ? def.EffectiveNameKey : "item." + m.Name + ".name");
                TextArg count = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.found", item, count), chronicle: TextLine.Of("chronicle.found", item, count), mark: "mark_sack");
            case MomentKind.LairTaken:
                TextArg taken = TextArg.Key(LairKey(content, m.Name));
                TextArg income = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.lair_taken", taken, income), chronicle: TextLine.Of("chronicle.lair_taken", taken), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.lair_taken.title", taken),
                    LetterBody = TextLine.Of(m.Name == "grove" ? "letter.lair_taken.body_grove" : "letter.lair_taken.body", ruler, taken, income),
                    Signature = TextLine.Of("letter.lair_taken.sign"),
                    Seal = SealKind.Good,
                };
            case MomentKind.LairCaptive:
                TextArg who = TextArg.Key("profession." + (m.Profession.Length == 0 ? "builder" : m.Profession) + ".name");
                TextArg where = TextArg.Key(LairKey(content, m.Name));
                return m.Reason == "freed"
                    ? Card(m, herald: TextLine.Of("herald.lair_captive_freed", who, where), chronicle: TextLine.Of("chronicle.lair_captive_freed", who, where), mark: "mark_crown")
                    : Card(m, herald: TextLine.Of("herald.lair_captive_left", who), chronicle: TextLine.Of("chronicle.lair_captive_left", who, where));
            case MomentKind.LairThreat:
                TextArg threatened = TextArg.Key(LairKey(content, m.Name));
                TextArg band = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return m.Reason == "warned"
                    ? Card(m, herald: TextLine.Of("herald.lair_warned", threatened, Hours(m.AtTick - m.Tick, ticksPerHour), band), mark: "mark_sword")
                    : Card(m, herald: TextLine.Of("herald.lair_attacked", threatened, band), chronicle: TextLine.Of("chronicle.lair_attacked", threatened), mark: "mark_sword");
            case MomentKind.ChiefRose:
                TextArg rank = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.chief_rose", ruler, rank), chronicle: TextLine.Of("chronicle.chief_rose", rank), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.chief_rose.title", ruler),
                    LetterBody = TextLine.Of("letter.chief_rose.body", ruler, rank),
                    Signature = TextLine.Of("letter.chief_rose.sign"),
                    Seal = SealKind.Good,
                };
            case MomentKind.TalentChosen:
                TextArg talent = TextArg.Key("talent." + m.Name + ".name");
                return Card(m, chronicle: TextLine.Of("chronicle.talent_chosen", talent), mark: "mark_crown");
            case MomentKind.GearFound:
                TextArg gear = TextArg.Key("gear." + m.Name + ".name");
                return Card(m, herald: TextLine.Of(m.Amount == 1 ? "herald.gear_worn" : "herald.gear_armory", ruler, gear), chronicle: TextLine.Of("chronicle.gear_found", gear),
                    mark: "mark_sword");
            case MomentKind.BlueprintFound:
                if (m.Amount > 0)
                {
                    // Iteration 2 (I5): every blueprint of the place is known, the find pays gold.
                    TextArg paid = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    return Card(m, herald: TextLine.Of("herald.blueprint_gold", paid), chronicle: TextLine.Of("chronicle.blueprint_gold", paid), mark: "mark_sack");
                }

                TextArg plan = TextArg.Key("gear." + m.Name + ".name");
                return Card(m, herald: TextLine.Of("herald.blueprint_found", plan), chronicle: TextLine.Of("chronicle.blueprint_found", plan), mark: "mark_sack");
            case MomentKind.LairDefended:
                TextArg kept = TextArg.Key(LairKey(content, m.Name));
                return Card(m, herald: TextLine.Of("herald.lair_defended", kept), chronicle: TextLine.Of("chronicle.lair_defended", kept), mark: "mark_crown");
            case MomentKind.LairPlundered:
                TextArg robbed = TextArg.Key(LairKey(content, m.Name));
                TextArg gold = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.lair_plundered", robbed, gold), chronicle: TextLine.Of("chronicle.lair_plundered", robbed, gold), mark: "mark_cross");
            case MomentKind.EdictIssued:
                TextArg edict = TextArg.Key("edict." + m.Name + ".name");
                return Card(m, herald: TextLine.Of("herald.edict_issued", ruler, edict), chronicle: TextLine.Of("chronicle.edict_issued", edict), mark: "mark_crown");
            case MomentKind.EdictEnded:
                return Card(m, herald: TextLine.Of("herald.edict_ended", TextArg.Key("edict." + m.Name + ".name")));
            case MomentKind.GoalChosen:
                return Card(m, chronicle: TextLine.Of("chronicle.goal_chosen", TextArg.Key("goal.party." + m.Name + ".title")), mark: "mark_crown");
            case MomentKind.MilestoneReached:
                return MilestoneCard(m, ruler, content);
            case MomentKind.PartyWon:
                TextArg won = TextArg.Key("goal.party." + m.Name + ".title");
                return Card(m, herald: TextLine.Of("herald.party_won", won), chronicle: TextLine.Of("chronicle.party_won", won), mark: "mark_crown");
            case MomentKind.PartyLost:
                return Card(m, herald: TextLine.Of("herald.party_lost"), chronicle: TextLine.Of("chronicle.party_lost"), mark: "mark_cross");
            case MomentKind.Setback:
                TextArg lostItems = TextArg.Plain(m.Reason);
                TextArg lostGold = TextArg.Plain(m.Name);
                TextArg razed = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                TextArg ruinDays = TextArg.Plain(content.Chief.Defeat.RuinDays.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.setback", lostItems, lostGold, razed), chronicle: TextLine.Of("chronicle.setback", razed), mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.setback.title"),
                    LetterBody = TextLine.Of("letter.setback.body", ruler, lostItems, lostGold, razed, ruinDays),
                    Signature = TextLine.Of("letter.setback.sign"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.Deserted:
                TextArg left = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.deserted", left), chronicle: TextLine.Of("chronicle.deserted"), mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.deserted.title"),
                    LetterBody = TextLine.Of("letter.deserted.body", ruler, left),
                    Signature = TextLine.Of("letter.deserted.sign"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.CharterChosen:
            case MomentKind.CharterInForce:
            case MomentKind.RumourBought:
            case MomentKind.VeteranHired:
            case MomentKind.HordeDeclared:
            case MomentKind.HordeMarched:
            case MomentKind.HordeBeaten:
            case MomentKind.HordeNotBeaten:
                return LadderCard(m, ruler, faction, content);
            default:
                throw new ArgumentOutOfRangeException(nameof(m), m.Kind, "No words for this moment.");
        }
    }

    // Wave 4b-4: the development ladder. A charter chosen has the letter «Что открылось» (what it opens, when it starts, what it cost); the
    // Horde's declaration and its defeat have letters (the days it gives, the days the stronghold stays weak); the rest is told by the herald
    // and the chronicle.
    private static MomentCard LadderCard(Moment m, TextArg ruler, TextArg faction, ContentCatalog content)
    {
        TextArg amount = Number(m.Amount);
        switch (m.Kind)
        {
            case MomentKind.CharterChosen:
                TextArg charter = TextArg.Key("charter." + m.Name + ".name");
                TextArg opens = TextArg.Key("charter." + m.Name + ".opens");
                bool later = m.Reason == "later";
                return Card(m, herald: TextLine.Of("herald.charter_chosen", charter), chronicle: TextLine.Of("chronicle.charter_chosen", charter), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.charter.title", charter),
                    LetterBody = later
                        ? TextLine.Of("letter.charter.body_later", ruler, charter, opens, Number(content.Charters.DelayDays), amount)
                        : TextLine.Of("letter.charter.body_now", ruler, charter, opens, amount),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Good,
                };
            case MomentKind.CharterInForce:
                TextArg started = TextArg.Key("charter." + m.Name + ".name");
                return Card(m, herald: TextLine.Of("herald.charter_in_force", started), chronicle: TextLine.Of("chronicle.charter_in_force", started), mark: "mark_crown");
            case MomentKind.RumourBought:
                return Card(m, herald: TextLine.Of("herald.rumour_bought", amount), chronicle: TextLine.Of("chronicle.rumour_bought"), mark: "mark_sack");
            case MomentKind.VeteranHired:
                TextArg trade = TextArg.Key("profession." + (m.Profession.Length == 0 ? "guard" : m.Profession) + ".name");
                return Card(m, herald: TextLine.Of("herald.veteran_hired", trade, amount), chronicle: TextLine.Of("chronicle.veteran_hired", trade), mark: "mark_sword");
            case MomentKind.HordeDeclared:
                return Card(m, herald: TextLine.Of("herald.horde_declared", faction, amount), chronicle: TextLine.Of("chronicle.horde_declared", faction), mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.horde_declared.title"),
                    LetterBody = TextLine.Of("letter.horde_declared.body", ruler, faction, amount),
                    Signature = TextLine.Of("letter.horde_declared.sign"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.HordeMarched:
                return Card(m, herald: TextLine.Of("herald.horde_marched", faction, amount), chronicle: TextLine.Of("chronicle.horde_marched", faction, amount), mark: "mark_sword");
            case MomentKind.HordeBeaten:
                return Card(m, herald: TextLine.Of("herald.horde_beaten", faction), chronicle: TextLine.Of("chronicle.horde_beaten", faction), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.horde_beaten.title"),
                    LetterBody = TextLine.Of("letter.horde_beaten.body", ruler, faction, amount),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Good,
                };
            default:
                return Card(m, herald: TextLine.Of("herald.horde_not_beaten", faction), chronicle: TextLine.Of("chronicle.horde_not_beaten", faction), mark: "mark_cross");
        }
    }

    // Wave 5b: a milestone of the goal (Name the milestone, Reason the goal, Amount its number): the letter says what is done, how
    // many are left and which is next; the last one has no letter (the outcome screen is its letter), and one overtaken in its tick by
    // a later one (Quiet) keeps only its chronicle entry.
    private static MomentCard MilestoneCard(Moment m, TextArg ruler, ContentCatalog content)
    {
        TextArg done = TextArg.Key("goal." + m.Name + ".done");
        TextArg goal = TextArg.Key("goal.party." + m.Reason + ".title");
        IReadOnlyList<MilestoneDef> milestones = content.Chief.GoalOf(m.Reason)?.Milestones ?? [];
        TextLine chronicle = TextLine.Of("chronicle.milestone", goal, done);
        if (m.Quiet)
        {
            return Card(m, chronicle: chronicle, mark: "mark_crown");
        }

        MomentCard card = Card(m, herald: TextLine.Of("herald.milestone", done), chronicle: chronicle, mark: "mark_crown");
        if (m.Amount >= milestones.Count)
        {
            return card;
        }

        TextArg left = TextArg.Plain((milestones.Count - m.Amount).ToString(System.Globalization.CultureInfo.InvariantCulture));
        TextArg next = TextArg.Key("goal." + milestones[m.Amount].Id + ".title");
        return card with
        {
            LetterTitle = TextLine.Of("letter.milestone.title", done),
            LetterBody = TextLine.Of("letter.milestone.body", ruler, done, goal, left, next),
            Signature = TextLine.Of("letter.milestone.sign"),
            Seal = SealKind.Good,
        };
    }

    // Wave 5b-2: the field camp is pitched: the captain writes how the camp looks — the strength in words and the garrison as a range (or
    // counted, when seen) — with no exact ratio (06_siege_research §3.5).
    private static MomentCard CampedCard(Moment m, TextArg ruler, TextArg faction)
    {
        string band = m.Reason.Length == 0 ? "even" : m.Reason;
        long low = m.Numbers.Count > 0 ? m.Numbers[0] : 0;
        long high = m.Numbers.Count > 1 ? m.Numbers[1] : low;
        bool seen = m.Numbers.Count > 2 && m.Numbers[2] == 1;
        TextArg words = TextArg.Key("cinema.campaign.band." + band);
        return Card(m, herald: TextLine.Of("herald.campaign_camped", faction, words), chronicle: TextLine.Of("chronicle.campaign_camped", faction), mark: "mark_sword") with
        {
            LetterTitle = TextLine.Of("letter.campaign_camped.title"),
            LetterBody = seen
                ? TextLine.Of("letter.campaign_camped.body_seen", ruler, faction, words, Number(low))
                : TextLine.Of("letter.campaign_camped.body_guess", ruler, faction, words, Number(low), Number(high)),
            Signature = TextLine.Of("letter.sign.captain"),
            Seal = band is "advantage" or "even" ? SealKind.Good : SealKind.Threat,
        };
    }

    // Concept rework step 1 (A2-37): a raid broken while some of it fled is a victory: the scene of the victory, the enemy fallen and fled, where
    // they came from (the fled show the way, «Пойти по следу»), the clan, our fallen.
    private static MomentCard BrokenCard(Moment m, TextArg ruler, TextArg faction, TextArg fallen)
    {
        long N(int i) => i < m.Numbers.Count ? m.Numbers[i] : 0;
        TextArg slain = Number(N(0));
        TextArg fled = Number(N(1));
        TextArg from = TextArg.Key(FromKey(m.Direction));
        bool none = m.Fallen.Count == 0;
        return Card(m, herald: TextLine.Of("herald.raid_broken", faction, fled), chronicle: TextLine.Of("chronicle.raid_broken", faction, slain, fled), mark: "mark_crown") with
        {
            Title = TextLine.Of("title.victory"),
            Subtitle = TextLine.Of("title.victory.sub_broken", fled),
            LetterTitle = TextLine.Of("letter.broken.title"),
            LetterBody = none
                ? TextLine.Of("letter.broken.body_none", ruler, faction, slain, fled, from, ClanClause(m))
                : TextLine.Of("letter.broken.body", ruler, faction, slain, fled, from, ClanClause(m), fallen),
            Signature = TextLine.Of("letter.sign.scribe"),
            Seal = SealKind.Good,
        };
    }

    // Concept rework step 1 (Р5): a step on the last raid's track (TrackPrefix). Name is the scout (empty for the hunters and the reminder),
    // Amount 1 for a lodge's scout and 0 for a resident on his own, AtTick when he is back (or the hunters' word), the clan when it is found.
    private static MomentCard TrackCard(Moment m, TextArg ruler, TextArg faction, long ticksPerHour)
    {
        string step = m.Reason[TrackPrefix.Length..];
        TextArg who = TextArg.Plain(m.Name.Length == 0 ? "?" : m.Name);
        TextArg from = TextArg.Key(FromKey(m.Direction));
        TextArg hours = Hours(m.AtTick - m.Tick, ticksPerHour);
        TextLine sign = m.Name.Length == 0 ? TextLine.Of("letter.track.sign_anon")
            : TextLine.Of(m.Amount > 0 ? "letter.track.sign_scout" : "letter.track.sign_alone", who);
        switch (step)
        {
            case Core.Raids.Scouting.TrackSetOut:
                return Card(m, herald: TextLine.Of("herald.track.set_out", who, hours), chronicle: TextLine.Of("chronicle.track.set_out", who, faction), mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.track.title"),
                    LetterBody = TextLine.Of(m.Amount > 0 ? "letter.track.set_out" : "letter.track.set_out_alone", ruler, from, hours),
                    Signature = sign,
                    Seal = SealKind.Good,
                };
            case Core.Raids.Scouting.TrackLostTrail:
                return Card(m, herald: TextLine.Of("herald.track.lost_trail", who, hours), chronicle: TextLine.Of("chronicle.track.lost_trail", who)) with
                {
                    LetterTitle = TextLine.Of("letter.track.title"),
                    LetterBody = TextLine.Of("letter.track.lost_trail", ruler, hours),
                    Signature = sign,
                    Seal = SealKind.Threat,
                };
            case Core.Raids.Scouting.TrackFound:
                return Card(m, herald: TextLine.Of("herald.track.found", who, faction), chronicle: TextLine.Of("chronicle.track.found", who, faction), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.track.found.title"),
                    LetterBody = TextLine.Of("letter.track.found", ruler, faction, ClanClause(m)),
                    Signature = sign,
                    Seal = SealKind.Good,
                };
            case Core.Raids.Scouting.TrackScoutLost:
                return Card(m, herald: TextLine.Of("herald.track.scout_lost", who), chronicle: TextLine.Of("chronicle.track.scout_lost", who), mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.track.title"),
                    LetterBody = TextLine.Of("letter.track.scout_lost", ruler, who),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            case Core.Raids.Scouting.TrackCooling:
                return Card(m, herald: TextLine.Of("herald.track.cooling")) with
                {
                    LetterTitle = TextLine.Of("letter.track.cooling.title"),
                    LetterBody = TextLine.Of("letter.track.cooling", ruler, from, hours),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            case Core.Raids.Scouting.TrackHunters:
                return Card(m, herald: TextLine.Of("herald.track.hunters", faction), chronicle: TextLine.Of("chronicle.track.hunters", faction), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.track.hunters.title"),
                    LetterBody = TextLine.Of("letter.track.hunters", ruler, faction, ClanClause(m)),
                    Signature = TextLine.Of("letter.raid_rumour.sign"),
                    Seal = SealKind.Good,
                };
            default:
                return Card(m, herald: TextLine.Of("herald.track.nothing", who), chronicle: TextLine.Of("chronicle.track.nothing", who));
        }
    }

    // Wave 5b-2: the campaign is home — the report (06 §3.7): how it ended, who went and who fell, the foes slain, the huts razed, the
    // plunder, the food eaten, the hours out.
    private static MomentCard ReportCard(Moment m, TextArg ruler, TextArg faction)
    {
        string outcome = m.Reason.Length == 0 ? "withdrew" : m.Reason;
        long N(int i) => i < m.Numbers.Count ? m.Numbers[i] : 0;
        bool won = outcome is "plundered" or "destroyed" or "subjugated";
        TextArg how = TextArg.Key("cinema.campaign.outcome." + outcome);
        return Card(m, herald: TextLine.Of(won ? "herald.campaign_home_won" : "herald.campaign_home", faction, how),
            chronicle: TextLine.Of("chronicle.campaign_home", faction, how), mark: won ? "mark_crown" : N(1) > 0 ? "mark_cross" : "mark_sword") with
        {
            LetterTitle = TextLine.Of(won ? "letter.campaign_report.title_won" : "letter.campaign_report.title"),
            LetterBody = TextLine.Of("letter.campaign_report.body", ruler, faction, how, Number(N(0)), Number(N(1)), Number(N(2)), Number(N(3)), Number(N(4)),
                Number(N(5)), Number(N(6)), Number(N(7))),
            Signature = TextLine.Of("letter.sign.captain"),
            Seal = won ? SealKind.Good : SealKind.Threat,
        };
    }

    // Wave 6: the living world. A camp subjugated and an order given have a letter; the rest is told by the herald and the chronicle.
    private static MomentCard PacificationCard(Moment m, TextArg ruler, TextArg faction, long ticksPerHour, ContentCatalog content)
    {
        long N(int i) => i < m.Numbers.Count ? m.Numbers[i] : 0;
        TextArg amount = Number(m.Amount);
        switch (m.Kind)
        {
            case MomentKind.CampSubjugated:
                TextArg tribute = Number(N(0));
                TextArg shift = TextArg.Plain(N(1).ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.camp_subjugated", faction, tribute), chronicle: TextLine.Of("chronicle.camp_subjugated", faction, tribute),
                    mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.camp_subjugated.title"),
                    LetterBody = TextLine.Of("letter.camp_subjugated.body", ruler, faction, tribute, shift),
                    Signature = TextLine.Of("letter.sign.captain"),
                    Seal = SealKind.Good,
                };
            case MomentKind.TributePaid:
                return Card(m, herald: TextLine.Of("herald.tribute_paid", amount, Number(N(1))), mark: "mark_sack");
            case MomentKind.CampReleased:
                return Card(m, herald: TextLine.Of("herald.camp_released", faction), chronicle: TextLine.Of("chronicle.camp_released", faction, amount));
            case MomentKind.CaptivesTaken:
                return Card(m, herald: TextLine.Of("herald.captives_taken", amount, faction), chronicle: TextLine.Of("chronicle.captives_taken", amount, faction),
                    mark: "mark_sword");
            case MomentKind.CaptiveReleased:
                return Card(m, herald: TextLine.Of("herald.captive_released", faction), chronicle: TextLine.Of("chronicle.captive_released", faction), mark: "mark_crown");
            case MomentKind.CaptiveRansomed:
                TextArg ransom = Number(N(0));
                return Card(m, herald: TextLine.Of("herald.captive_ransomed", faction, ransom), chronicle: TextLine.Of("chronicle.captive_ransomed", faction, ransom),
                    mark: "mark_sack");
            case MomentKind.CaptiveLetGo:
                return Card(m, chronicle: TextLine.Of("chronicle.captive_let_go", faction, amount));
            case MomentKind.OrderGiven:
                bool lair = m.Reason == "clear_lair";
                TextArg days = Number(N(1));
                TextArg gold = Number(N(2));
                TextArg glory = Number(N(3));
                TextArg what = lair ? TextArg.Key(LairKey(content, m.Name)) : TextArg.Key(content.TryGet(m.Name, out ItemDef def) ? def.EffectiveNameKey : "item." + m.Name + ".name");
                return Card(m, herald: TextLine.Of(lair ? "herald.order_lair" : "herald.order_goods", faction, what), chronicle: TextLine.Of("chronicle.order_given", faction),
                    mark: "mark_sack") with
                {
                    LetterTitle = TextLine.Of("letter.order.title", faction),
                    LetterBody = lair
                        ? TextLine.Of("letter.order.body_lair", ruler, faction, what, days, gold, glory)
                        : TextLine.Of("letter.order.body_goods", ruler, faction, Number(N(0)), what, days, gold, glory),
                    Signature = TextLine.Of("letter.order.sign", faction),
                    Seal = SealKind.Diplomacy,
                };
            case MomentKind.OrderDone:
                return Card(m, herald: TextLine.Of("herald.order_done", faction, Number(N(0))), chronicle: TextLine.Of("chronicle.order_done", faction), mark: "mark_crown");
            case MomentKind.OrderFailed:
                return Card(m, herald: TextLine.Of("herald.order_failed", faction), chronicle: TextLine.Of("chronicle.order_failed", faction), mark: "mark_cross");
            case MomentKind.AllyHelpSent:
                TextArg from = TextArg.Key(FromKey(m.Direction));
                return Card(m, herald: TextLine.Of("herald.ally_sent", faction, amount, from, Hours(m.AtTick - m.Tick, ticksPerHour)),
                    chronicle: TextLine.Of("chronicle.ally_sent", faction, amount), mark: "mark_sword");
            case MomentKind.AllyArrived:
                return Card(m, herald: TextLine.Of("herald.ally_arrived", faction, amount, TextArg.Key(FromKey(m.Direction))), mark: "mark_sword");
            default:
                bool home = m.Reason == Core.Raids.AllyHelpRules.WentHome;
                return Card(m, herald: TextLine.Of(home ? "herald.ally_home" : "herald.ally_turned_back", faction, Number(N(0))),
                    chronicle: TextLine.Of(home ? "chronicle.ally_home" : "chronicle.ally_turned_back", faction, Number(N(1))));
        }
    }

    private static TextArg Number(long value) => TextArg.Plain(value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The key of a place of power's name (wave 4): <c>lair.kind.&lt;id&gt;</c>.</summary>
    public static string LairKey(string kindId) => "lair.kind." + (kindId.Length == 0 ? "farmstead" : kindId);

    // The key of the place of a moment: its kind when the content knows it, else the place without a resource (the fallback kind).
    private static string LairKey(ContentCatalog content, string kindId) =>
        LairKey(content.Loot.Lairs is { } lairs && !lairs.Kinds.Any(k => k.Id == kindId) ? lairs.Kinds[^1].Id : kindId);

    /// <summary>The key of a building's name.</summary>
    public static string BuildingKey(string buildingId) => "building." + buildingId.Replace(':', '.') + ".name";

    // Whole game days, rounded up, at least 1.
    private static TextArg Days(long ticks, long ticksPerHour)
    {
        long perDay = Math.Max(1, ticksPerHour) * Core.Sim.Calendar.HoursPerDay;
        return TextArg.Plain(Math.Max(1, (ticks + perDay - 1) / perDay).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // Whole game hours, at least 1.
    private static TextArg Hours(long ticks, long ticksPerHour) =>
        TextArg.Plain(Math.Max(1, (ticks + Math.Max(1, ticksPerHour) - 1) / Math.Max(1, ticksPerHour)).ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static MomentCard Card(Moment m, TextLine? herald = null, TextLine? chronicle = null, string mark = "") =>
        new(m, herald, null, null, null, SealKind.Good, null, null, chronicle, mark);
}
