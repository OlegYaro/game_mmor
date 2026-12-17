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

    /// <summary>Step 4, wave 4.3 (A2-28): clauses (each as <see cref="Clause"/>) separated by <see cref="TextArg.ClauseSeparator"/>, joined with commas.</summary>
    ClauseList = 4,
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

    /// <summary>Step 4, wave 4.3: what separates the clauses of a <see cref="TextArgKind.ClauseList"/>.</summary>
    public const char ClauseSeparator = '\u001E';

    /// <summary>Step 4, wave 4.3 (A2-28): several clauses, each a key with its arguments, shown as a list.</summary>
    public static TextArg Clauses(IEnumerable<TextArg> clauses) =>
        new(string.Join(ClauseSeparator, clauses.Select(c => c.Value)), TextArgKind.ClauseList);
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

    /// <summary>
    /// Step 4, wave 4.3 (A2-28): the clauses of the first raid's lesson letter (<see cref="MomentKind.FirstRaidLesson"/>) — what worked («колокол собрал
    /// 4 на посты», «ополчение вышло: 3», «склад за частоколом», «пало врагов: 2») and what to mend (no two guards nor militia, the bell not rung, the
    /// storage outside a palisade, the loads carried off).
    /// </summary>
    public static (IReadOnlyList<TextArg> Worked, IReadOnlyList<TextArg> Mend) LessonClauses(Moment m)
    {
        ArgumentNullException.ThrowIfNull(m);
        long At(int i) => m.Numbers.Count > i ? m.Numbers[i] : 0;
        string N(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        long soldiers = At(0);
        long militia = At(1);
        bool bell = At(2) > 0;
        bool walled = At(3) > 0;
        long fallen = At(4);
        long loads = At(5);
        var worked = new List<TextArg>();
        var mend = new List<TextArg>();
        if (bell && soldiers + militia > 0)
        {
            worked.Add(TextArg.Clause("letter.first_raid.worked.bell", N(soldiers + militia)));
        }
        else if (!bell)
        {
            mend.Add(TextArg.Clause("letter.first_raid.mend.bell"));
        }

        if (militia > 0)
        {
            worked.Add(TextArg.Clause("letter.first_raid.worked.militia", N(militia)));
        }
        else if (soldiers < 2)
        {
            mend.Add(TextArg.Clause("letter.first_raid.mend.defenders"));
        }

        if (walled)
        {
            worked.Add(TextArg.Clause("letter.first_raid.worked.walled"));
        }
        else
        {
            mend.Add(TextArg.Clause("letter.first_raid.mend.walled"));
        }

        if (fallen > 0)
        {
            worked.Add(TextArg.Clause("letter.first_raid.worked.fallen", N(fallen)));
        }

        if (loads > 0)
        {
            mend.Add(TextArg.Clause("letter.first_raid.mend.loads", N(loads)));
        }

        return (worked, mend);
    }

    /// <summary>The key of the ruler's title in <paramref name="eraId"/>.</summary>
    public static string RulerKey(string eraId) => "title.ruler." + eraId;

    /// <summary>The key of «from the north» for <paramref name="direction"/>.</summary>
    public static string FromKey(CompassDirection direction) => "cinema.from." + _directions[(int)direction];

    /// <summary>The key of the adjective «northern» (of a road) for <paramref name="direction"/>.</summary>
    public static string RoadKey(CompassDirection direction) => "cinema.road." + _directions[(int)direction];

    /// <summary>Step 3b, wave 3б.14 (A2-07): the key of «to the north» (where a way leads) for <paramref name="direction"/>.</summary>
    public static string ToKey(CompassDirection direction) => "cinema.to." + _directions[(int)direction];

    /// <summary>
    /// Step 3b, wave 3б.14 (A2-07): the ways of a fork letter (<see cref="Moment.Numbers"/>: per way its answer, direction, walkers and packs), in the
    /// letter's order.
    /// </summary>
    public static IReadOnlyList<(int Way, CompassDirection Direction, int Walkers, bool Packs)> ForkWays(Moment m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var ways = new List<(int, CompassDirection, int, bool)>();
        for (int i = 0; i + 3 < m.Numbers.Count; i += 4)
        {
            ways.Add(((int)m.Numbers[i], (CompassDirection)Math.Clamp(m.Numbers[i + 1], 0, _directions.Length - 1), (int)m.Numbers[i + 2], m.Numbers[i + 3] != 0));
        }

        return ways;
    }

    /// <summary>Step 3b, wave 3б.14 (A2-07): true for the letter of a scout waiting at a fork (it offers the ways and «Решай сам»).</summary>
    public static bool IsFork(Moment m) => IsTrack(m) && m.Reason[TrackPrefix.Length..] == Core.Raids.TrackFork.ForkReached;

    /// <summary>Step 3b, wave 3б.7 (A2-26): the key of the letter title of a raid on step <paramref name="tier"/> of the ladder of threats.</summary>
    public static string TierTitleKey(string tier) => "letter.raid_tier." + tier + ".title";

    /// <summary>Step 3b, wave 3б.7 (A2-26): the key of the one lesson a raid on step <paramref name="tier"/> teaches (a sentence of its letter).</summary>
    public static string TierHintKey(string tier) => "cinema.raid_tier." + tier + ".hint";

    /// <summary>The key of a faction's name.</summary>
    public static string FactionKey(string faction) => "faction." + (faction.Length == 0 ? "orc" : faction) + ".name";

    /// <summary>
    /// Concept rework step 1 (A2-37): <see cref="Moment.Reason"/> of a <see cref="MomentKind.RaidDefeated"/> for a raid the player broke while
    /// some of it fled (<see cref="Moment.Numbers"/>: the enemy fallen, the fled).
    /// </summary>
    public const string BrokenReason = "broken";

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-24): <see cref="Moment.Reason"/> of a <see cref="MomentKind.RaidWatched"/> for a found clan's raid foreseen on its road
    /// (<see cref="Core.Factions.FactionEventKind.RaidForeseen"/>), not seen by a watch.
    /// </summary>
    public const string ForeseenReason = "foreseen";

    /// <summary>
    /// Concept rework step 1 (Р5): the prefix of <see cref="Moment.Reason"/> of a <see cref="MomentKind.CampaignReport"/> that tells a step on the
    /// last raid's track (the step after it: <c>set_out</c>, <c>lost_trail</c>, <c>found</c>, <c>scout_lost</c>, <c>wounded</c>, <c>nothing</c>,
    /// <c>cooling</c>, <c>hunters</c>). The letter of the track goes as a report: <c>data/ui/cinema.json</c> has no moment of its own for it yet.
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

    /// <summary>
    /// Step 3b wave 3б.17 (VIS-31): true for the word that the scout found the raiders' camp (<see cref="Moment.Numbers"/>[0] the camp's number):
    /// the scene «Лагерь найден» and its letter.
    /// </summary>
    public static bool IsCampFound(Moment m) => IsTrack(m) && m.Reason[TrackPrefix.Length..] == Core.Raids.Scouting.TrackFound;

    /// <summary>
    /// True for a letter that offers «Пойти по следу» besides the end of a raid: the scout did not come back, lost the trail or was wounded
    /// (step 3b: the next one goes on from where he stopped), the track cools, a captive he followed led him astray (wave 3б.6).
    /// </summary>
    public static bool OffersTrack(Moment m) =>
        IsTrack(m) && m.Reason[TrackPrefix.Length..] is Core.Raids.Scouting.TrackScoutLost or Core.Raids.Scouting.TrackLostTrail
            or Core.Raids.Scouting.TrackWounded or Core.Raids.Scouting.TrackCooling or Core.Raids.Scouting.TrackDeceived;

    // «Это клан «Чёрный Брод», вождь Гхаш Одноухий. » when the moment names a clan, else nothing.
    // Step 3b, wave 3б.18 (VIS-26): with `sign`, the clause also names the sign on the clan's shields (the watchman's letter of a raid warned).
    private static TextArg ClanClause(Moment m, bool sign = false) =>
        m.Clan.Length > 0 && m.Chief.Length > 0
            ? sign && m.Sign.Length > 0
                ? TextArg.Clause("cinema.clan.line_sign", ClanKey(m.Clan), ChiefKey(m.Chief), "clan.sign." + m.Sign)
                : TextArg.Clause("cinema.clan.line", ClanKey(m.Clan), ChiefKey(m.Chief))
            : TextArg.Plain(string.Empty);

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
                bool tiered = m.Tier.Length > 0 && m.Reason != "retaliation";
                TextArg[] warned =
                [
                    ruler, from, faction, hours, m.Force.Count > 0 ? TextArg.Keys(m.Force) : TextArg.Key("cinema.force.unknown"),
                    TextArg.Key("cinema.habit." + (m.Habit.Length == 0 ? "none" : m.Habit)), TextArg.Key(SizeKey(m.Amount)), ClanClause(m, sign: true),
                ];
                return Card(m, herald: TextLine.Of("herald.raid_warning", faction, from, hours),
                    chronicle: TextLine.Of("chronicle.raid_warning", faction, from), mark: "mark_sword") with
                {
                    // Step 3b, wave 3б.7 (A2-26): a raid on the ladder of threats is named by its step («Воры у полей», «Налёт на склад»…).
                    LetterTitle = TextLine.Of(m.Reason == "retaliation" ? "letter.retaliation.title" : tiered ? TierTitleKey(m.Tier) : "letter.raid_warning.title"),

                    // Concept rework step 1 (A2-15): «их много» only when they are many (the count of the force), and the clan by name; step 3b
                    // (A2-26): the step's one lesson, and the way they storm only for a step that goes for the center (thieves and a foray go for
                    // what they would take, not the gate).
                    LetterBody = !tiered
                        ? TextLine.Of("letter.raid_warning.body", warned)
                        : RaidTiers.ObjectiveOf(content, RaidTiers.NumberOf(content, m.Tier)) == RaidObjective.Center
                            ? TextLine.Of("letter.raid_warning.body_tier", [.. warned, TextArg.Key(TierHintKey(m.Tier))])
                            : TextLine.Of("letter.raid_warning.body_tier_target", [.. warned, TextArg.Key(TierHintKey(m.Tier))]),
                    Signature = m.Watchman.Length > 0 ? TextLine.Of("letter.raid_warning.sign", TextArg.Plain(m.Watchman)) : TextLine.Of("letter.raid_warning.sign_anon"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.RaidRumour when m.Reason == MomentWatcher.LessonReason:
                // Step 4, wave 4.3 (A2-28): the first raid's lesson — the hunter saw them a day ahead: the side, how many, the hour, the storage at the
                // edge, and the three things to do (the guards or the militia, the bell at the watchman's word, a palisade round the storage).
                TextArg lessonSide = TextArg.Key(FromKey(m.Direction));
                TextArg lessonSeen = m.Force.Count > 0 ? TextArg.Keys(m.Force) : TextArg.Key("cinema.force.unknown");
                TextArg lessonAt = TextArg.Plain(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(m.Numbers.Count > 1 ? m.Numbers[1] : 0):D2}:00"));
                return Card(m, herald: TextLine.Of("herald.raid_rumour_first", faction, lessonSide, lessonAt), chronicle: TextLine.Of("chronicle.raid_rumour", faction),
                    mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.raid_rumour.first_title"),
                    LetterBody = TextLine.Of("letter.raid_rumour.first_body", ruler, faction, lessonSide, lessonSeen, Hours(m.AtTick - m.Tick, ticksPerHour), lessonAt),
                    Signature = TextLine.Of("letter.raid_rumour.sign"),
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
                return PacificationCard(m, ruler, faction);
            case MomentKind.RetakePlanned: // step 4, wave 4.13 (A3-21)
                return Card(m, herald: TextLine.Of("herald.retake_planned", faction, Days(m.AtTick - m.Tick, ticksPerHour)),
                    chronicle: TextLine.Of("chronicle.retake_planned", faction), mark: "mark_sword");
            case MomentKind.CampRetaken:
                return Card(m, herald: TextLine.Of("herald.camp_retaken", faction), chronicle: TextLine.Of("chronicle.camp_retaken", faction, Number(m.Amount)),
                    mark: "mark_fire");
            case MomentKind.RetakeRepelled:
                return Card(m, herald: TextLine.Of("herald.retake_repelled", faction), chronicle: TextLine.Of("chronicle.retake_repelled", faction), mark: "mark_crown");
            case MomentKind.ChiefDuel: // step 4, wave 4.14 (A3-33)
                string duel = m.Reason == Core.Factions.ChiefHallRules.WonReason ? "won" : "lost";
                return Card(m, herald: TextLine.Of("herald.chief_duel_" + duel, Number(m.Amount / 10)), chronicle: TextLine.Of("chronicle.chief_duel_" + duel, faction,
                    Number(m.Amount / 10)), mark: duel == "won" ? "mark_crown" : "mark_cross") with
                {
                    Title = TextLine.Of("title.chief_duel"),
                    Subtitle = TextLine.Of("subtitle.chief_duel_" + duel, Number(m.Amount / 10)),
                };
            case MomentKind.CampaignStage: // step 4, wave 4.15 (A3-04)
                TextArg stage = TextArg.Key("ui.stage." + (m.Reason.Length == 0 ? "scouting" : m.Reason));
                return Card(m, herald: TextLine.Of("herald.stage_met", stage, Number(m.Amount)), chronicle: TextLine.Of("chronicle.stage_met", faction, stage,
                    Number(m.Amount)), mark: "mark_crown");
            case MomentKind.RegimentTitled: // step 4, wave 4.18 (A3-28)
                TextArg title = TextArg.Key("ui.regiment.title." + (m.Name.Length == 0 ? "wolf_pelts" : m.Name));
                return Card(m, herald: TextLine.Of("herald.regiment_titled", title, Number(m.Amount)), chronicle: TextLine.Of("chronicle.regiment_titled", title,
                    Number(m.Amount)), mark: "mark_crown");
            case MomentKind.RegimentBannerLost:
                return Card(m, herald: TextLine.Of("herald.regiment_banner_lost", Number(m.Amount)), chronicle: TextLine.Of("chronicle.regiment_banner_lost",
                    Number(m.Amount)), mark: "mark_cross");
            case MomentKind.RegimentFallen:
                return Card(m, chronicle: TextLine.Of("chronicle.regiment_fallen", TextArg.Plain(m.Name.Length == 0 ? "?" : m.Name), Number(m.Amount)), mark: "mark_cross");
            case MomentKind.TrophyTaken: // step 4, wave 4.18 (A3-30)
                return TrophyCard(m);
            case MomentKind.CaptiveAnswered:
                return AnsweredCard(m, ruler, faction);
            case MomentKind.StandFound:
            case MomentKind.StandTaken:
                return StandCard(m, ruler);
            case MomentKind.ResidentSeized:
            case MomentKind.ResidentAbducted:
            case MomentKind.ResidentFreed:
                return AbductionCard(m, ruler);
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
                    // Step 3b wave 3б.17 (VIS-27): the scene of the clues — the title over the footprints, the direction they lead.
                    Title = TextLine.Of("title.clues"),
                    Subtitle = TextLine.Of("title.clues.sub", TextArg.Key(ToKey(m.Direction))),
                    LetterTitle = TextLine.Of("letter.retreated.title"),
                    // Step 3b, wave 3б.13 (A2-18): «след тяжёлый» when the raid carries loads its source will hold (Numbers [the loads]).
                    LetterBody = TextLine.Of(m.Fallen.Count == 0 ? "letter.retreated.body_none" : "letter.retreated.body", ruler, faction, carts, fallen,
                        m.Numbers.Count > 0 && m.Numbers[0] > 0 ? TextArg.Clause("letter.retreated.heavy") : TextArg.Plain(string.Empty)),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.FirstRaidLesson:
                // Step 4, wave 4.3 (A2-28): what worked against the first raid and what to mend before the next one.
                (IReadOnlyList<TextArg> worked, IReadOnlyList<TextArg> mend) = LessonClauses(m);
                TextArg workedArg = worked.Count > 0 ? TextArg.Clauses(worked) : TextArg.Key("letter.first_raid.worked_none");
                TextArg mendArg = mend.Count > 0 ? TextArg.Clauses(mend) : TextArg.Key("letter.first_raid.mend_none");
                return Card(m, herald: TextLine.Of("herald.first_raid_lesson"), chronicle: TextLine.Of("chronicle.first_raid_lesson", faction), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.first_raid.title"),
                    LetterBody = TextLine.Of(m.Reason == "held" ? "letter.first_raid.body_held" : "letter.first_raid.body_carried", ruler, faction, workedArg, mendArg),
                    Signature = TextLine.Of("letter.sign.captain"),
                    Seal = m.Reason == "held" ? SealKind.Good : SealKind.Threat,
                };
            case MomentKind.WarReadiness:
                // Step 4, wave 4.4 (A3-01, CUT-22): the camps answer the player's readiness for war — a rumour of the war camp, the ram hewn at the
                // camp, the chief's envoy. Text only: nothing to answer.
                string step = "readiness." + (m.Reason is "ram" or "envoy" ? m.Reason : "warcamp");
                return Card(m, herald: TextLine.Of("herald." + step, faction), chronicle: TextLine.Of("chronicle." + step, faction), mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter." + step + ".title"),
                    LetterBody = TextLine.Of("letter." + step + ".body", ruler, faction),
                    Signature = TextLine.Of("letter." + step + ".sign"),
                    Seal = SealKind.Threat,
                };
            case MomentKind.LootRecovered:
                // Step 3b, wave 3б.13 (A2-18): the loads its raid carried off are back.
                TextArg loads = Number(m.Amount);
                TextArg goods = Number(m.Numbers.Count > 1 ? m.Numbers[1] : 0);
                return Card(m, herald: TextLine.Of("herald.loot_recovered", loads), chronicle: TextLine.Of("chronicle.loot_recovered", loads, ClanClause(m)), mark: "mark_sack") with
                {
                    LetterTitle = TextLine.Of("letter.loot_recovered.title"),
                    LetterBody = TextLine.Of("letter.loot_recovered.body", ruler, loads, goods, ClanClause(m)),
                    Signature = TextLine.Of("letter.sign.captain"),
                    Seal = SealKind.Good,
                };
            case MomentKind.RaidWatched:
                // Step 3b, wave 3б.13 (A2-24): the watch saw a raid gather, or a found clan's raid is foreseen on its road (Reason ForeseenReason) — its
                // force and side before the messenger.
                string watchedKey = m.Reason == ForeseenReason ? "raid_foreseen" : "raid_watched";
                TextArg side = TextArg.Key(FromKey(m.Direction));
                TextArg comes = Hours(m.AtTick - m.Tick, ticksPerHour);
                TextArg band = m.Force.Count > 0 ? TextArg.Keys(m.Force) : TextArg.Key("cinema.force.unknown");
                return Card(m, herald: TextLine.Of("herald." + watchedKey, faction, side, comes), chronicle: TextLine.Of("chronicle." + watchedKey, faction, ClanClause(m)),
                    mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter." + watchedKey + ".title"),
                    LetterBody = TextLine.Of("letter." + watchedKey + ".body", ruler, faction, side, comes, band, TextArg.Key(SizeKey(m.Amount)), ClanClause(m)),
                    Signature = TextLine.Of("letter." + watchedKey + ".sign"),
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
            case MomentKind.ArmyDebt:
                TextArg unpaid = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.army_debt", unpaid), chronicle: TextLine.Of("chronicle.army_debt", unpaid), mark: "mark_cross");
            case MomentKind.ColdHouses:
                return Card(m, herald: TextLine.Of("herald.cold"));
            case MomentKind.Found:
                TextArg item = TextArg.Key(content.TryGet(m.Name, out ItemDef def) ? def.EffectiveNameKey : "item." + m.Name + ".name");
                TextArg count = TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return Card(m, herald: TextLine.Of("herald.found", item, count), chronicle: TextLine.Of("chronicle.found", item, count), mark: "mark_sack");
            case MomentKind.LairTaken:
                // Step 2, wave 2.4a (CUT-25): a one-time find — the letter tells the cache, not an income.
                TextArg taken = TextArg.Key(LairKey(content, m.Name));
                return Card(m, herald: TextLine.Of("herald.lair_taken", taken), chronicle: TextLine.Of("chronicle.lair_taken", taken), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of("letter.lair_taken.title", taken),
                    LetterBody = TextLine.Of("letter.lair_taken.body", ruler, taken),
                    Signature = TextLine.Of("letter.lair_taken.sign"),
                    Seal = SealKind.Good,
                };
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
                // Wave 4a (Б14): the blueprint of a siege engine (the gear's blueprints went with the forge in step 2, CUT-09).
                TextArg plan = TextArg.Key("unit." + m.Name + ".name");
                return Card(m, herald: TextLine.Of("herald.blueprint_found", plan), chronicle: TextLine.Of("chronicle.blueprint_found", plan), mark: "mark_sack");
            case MomentKind.EdictIssued:
                TextArg edict = TextArg.Key("edict." + m.Name + ".name");
                return Card(m, herald: TextLine.Of("herald.edict_issued", ruler, edict), chronicle: TextLine.Of("chronicle.edict_issued", edict), mark: "mark_crown");
            case MomentKind.EdictEnded:
                // Step 2 wave 2.4b: a decree the treasury could not pay says so.
                return Card(m, herald: TextLine.Of(m.Reason == Core.Heroes.EdictRules.UnpaidReason ? "herald.edict_unpaid" : "herald.edict_ended",
                    TextArg.Key("edict." + m.Name + ".name")));
            case MomentKind.MilestoneReached:
                return MilestoneCard(m, ruler, content);
            case MomentKind.PartyWon:
                TextArg won = TextArg.Key("arc.title");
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
            case MomentKind.HordeDeclared:
            case MomentKind.HordeMarched:
            case MomentKind.HordeBeaten:
            case MomentKind.HordeNotBeaten:
                return LadderCard(m, ruler, faction);
            case MomentKind.StewardReport:
                // Step 3a, wave 3а.6 (UX-09): the steward's day in one chronicle line — the course, the hands sent to the laborers, the holds set.
                return Card(m, chronicle: TextLine.Of("chronicle.steward", TextArg.Key("steward.course." + m.Name),
                    TextArg.Plain(m.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    TextArg.Plain((m.Numbers.Count > 0 ? m.Numbers[0] : 0).ToString(System.Globalization.CultureInfo.InvariantCulture))), mark: "mark_hammer");
            case MomentKind.Investigation:
                return SearchChapter(m, ticksPerHour);
            default:
                throw new ArgumentOutOfRangeException(nameof(m), m.Kind, "No words for this moment.");
        }
    }

    // Step 3b wave 3б.5 (A2-04): the end of an investigation, one chapter of the chronicle: «Розыск клана «Чёрный Брод»: Рэй нашёл лагерь за 31 ч.»
    // (Name the scout who found the camp, when there was one; AtTick the tick the investigation opened). A camp not named has the raid's day.
    private static MomentCard SearchChapter(Moment m, long ticksPerHour)
    {
        string suffix = m.Clan.Length > 0 ? string.Empty : "_plain";
        TextArg day = Number((m.AtTick / (Math.Max(1, ticksPerHour) * Core.Sim.Calendar.HoursPerDay)) + 1);
        TextArg head = m.Clan.Length > 0 ? TextArg.Key(ClanKey(m.Clan)) : day;
        TextArg took = Hours(m.Tick - m.AtTick, ticksPerHour);
        TextArg who = TextArg.Plain(m.Name);
        switch (m.Reason)
        {
            case Core.Raids.SearchRules.ClosedHunters:
                return Card(m, chronicle: TextLine.Of("chronicle.search.hunters" + suffix, head, took), mark: "mark_crown");
            case Core.Raids.SearchRules.ClosedGone:
                return Card(m, chronicle: TextLine.Of("chronicle.search.gone", day), mark: "mark_cross");
            case Core.Raids.SearchRules.ClosedSuperseded:
                return Card(m, chronicle: TextLine.Of("chronicle.search.superseded", day));
            default:
                return m.Name.Length > 0
                    ? Card(m, chronicle: TextLine.Of("chronicle.search.found_scout" + suffix, head, who, took), mark: "mark_crown")
                    : Card(m, chronicle: TextLine.Of("chronicle.search.found" + suffix, head, took), mark: "mark_crown");
        }
    }

    // Wave 4b-4: the development ladder. The Horde's declaration and its defeat have letters (the days it gives, the days the stronghold
    // stays weak); the rest is told by the herald and the chronicle.
    private static MomentCard LadderCard(Moment m, TextArg ruler, TextArg faction)
    {
        TextArg amount = Number(m.Amount);
        switch (m.Kind)
        {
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

    // Wave 5b (step 2 wave 2.5: the arc): a milestone (Name the milestone, Reason its act, Amount its number in the arc): the letter says
    // what is done, how many are left and which is next; the last one has no letter (the outcome screen is its letter: the arc of a
    // peaceful party ends with its first act, a victory in the same tick), and one overtaken in its tick by a later one (Quiet) keeps only
    // its chronicle entry.
    private static MomentCard MilestoneCard(Moment m, TextArg ruler, ContentCatalog content)
    {
        TextArg done = TextArg.Key("goal." + m.Name + ".done");
        TextArg goal = TextArg.Key("arc.act." + m.Reason + ".title");
        List<MilestoneDef> milestones = [.. content.Chief.Arc.SelectMany(a => a.Milestones)];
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
                // Step 3b (A2-06): the direction is the side where the trail broke off; the next one sent goes on from there.
                return Card(m, herald: TextLine.Of("herald.track.lost_trail", who, hours), chronicle: TextLine.Of("chronicle.track.lost_trail", who)) with
                {
                    LetterTitle = TextLine.Of("letter.track.title"),
                    LetterBody = TextLine.Of("letter.track.lost_trail", ruler, TextArg.Key(RoadKey(m.Direction)), hours),
                    Signature = sign,
                    Seal = SealKind.Threat,
                };
            case Core.Raids.Scouting.TrackWounded:
                return Card(m, herald: TextLine.Of("herald.track.wounded", who), chronicle: TextLine.Of("chronicle.track.wounded", who), mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.track.title"),
                    LetterBody = TextLine.Of("letter.track.wounded", ruler, who, hours),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            case Core.Raids.Scouting.TrackFound:
                return Card(m, herald: TextLine.Of("herald.track.found", who, faction), chronicle: TextLine.Of("chronicle.track.found", who, faction), mark: "mark_crown") with
                {
                    // Step 3b wave 3б.17 (VIS-31): the scene «Лагерь найден».
                    Title = TextLine.Of("title.found"),
                    Subtitle = TextLine.Of("title.found.sub", who, faction),
                    LetterTitle = TextLine.Of("letter.track.found.title"),
                    // Step 4 wave 4.1 (P-324): a stand is no camp — the letter names what the scout found (MomentWatcher puts 1 after a stand's number).
                    LetterBody = TextLine.Of(m.Numbers is [_, 1, ..] ? "letter.track.found_stand" : "letter.track.found", ruler, faction, ClanClause(m)),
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
            case Core.Raids.Scouting.TrackFollow:
                // Step 3b, wave 3б.6 (A2-21): a captive set free, the scout behind it.
                return Card(m, herald: TextLine.Of("herald.track.follow", who, hours), chronicle: TextLine.Of("chronicle.track.follow", who, faction), mark: "mark_sword") with
                {
                    LetterTitle = TextLine.Of("letter.track.title"),
                    LetterBody = TextLine.Of("letter.track.follow", ruler, hours),
                    Signature = sign,
                    Seal = SealKind.Good,
                };
            case Core.Raids.Scouting.TrackDeceived:
                // Wave 3б.6 (A2-21): the captive noticed the tail and led him to an empty place; the direction is that place's.
                return Card(m, herald: TextLine.Of("herald.track.deceived", who), chronicle: TextLine.Of("chronicle.track.deceived", who)) with
                {
                    LetterTitle = TextLine.Of("letter.track.deceived.title"),
                    LetterBody = TextLine.Of("letter.track.deceived", ruler, TextArg.Key(RoadKey(m.Direction)), hours),
                    Signature = sign,
                    Seal = SealKind.Threat,
                };
            case Core.Raids.Scouting.TrackRecalled:
                // Wave 3б.6 (A2-05): «Вернуть» — he walks home with what he read.
                return Card(m, herald: TextLine.Of("herald.track.recalled", who, hours), chronicle: TextLine.Of("chronicle.track.recalled", who));
            case Core.Raids.TrackFork.ForkReached:
                return ForkCard(m, ruler, who, sign, hours);
            case Core.Raids.TrackFork.ForkTaken:
                // Wave 3б.14 (A2-07): no word came; the direction is the side of the town the way he took leads to.
                return Card(m, herald: TextLine.Of("herald.track.fork_taken", who, TextArg.Key(ToKey(m.Direction))),
                    chronicle: TextLine.Of("chronicle.track.fork_taken", who, TextArg.Key(ToKey(m.Direction))));
            case Core.Raids.TrackFork.ForkAstraySite or Core.Raids.TrackFork.ForkAstrayCamp:
                // Wave 3б.14: the side way led to an abandoned site or to the clan's camp; AtTick is when he is back at the fork.
                string astray = step == Core.Raids.TrackFork.ForkAstraySite ? "site" : "camp";
                return Card(m, herald: TextLine.Of("herald.track.fork_" + astray, who), chronicle: TextLine.Of("chronicle.track.fork_" + astray, who)) with
                {
                    LetterTitle = TextLine.Of("letter.track.fork_astray.title"),
                    LetterBody = TextLine.Of("letter.track.fork_" + astray, ruler, TextArg.Key(RoadKey(m.Direction)), hours),
                    Signature = sign,
                    Seal = SealKind.Threat,
                };
            case Core.Raids.CampWatch.WatchSetOut:
                // Wave 3б.13 (A2-24): «Оставить наблюдать» — the herald; AtTick is when the watch ends if nothing happens.
                return Card(m, herald: TextLine.Of("herald.watch.set_out", who, hours), chronicle: TextLine.Of("chronicle.watch.set_out", who, ClanClause(m)));
            case Core.Raids.CampWatch.WatchEnded:
                return Card(m, herald: TextLine.Of("herald.watch.ended", who, hours), chronicle: TextLine.Of("chronicle.watch.ended", who));
            case Core.Raids.CampWatch.WatchAmbushed:
                return Card(m, herald: TextLine.Of("herald.watch.ambushed", who), chronicle: TextLine.Of("chronicle.watch.ambushed", who), mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.watch.ambushed.title"),
                    LetterBody = TextLine.Of("letter.watch.ambushed", ruler, who, hours),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            default:
                return Card(m, herald: TextLine.Of("herald.track.nothing", who), chronicle: TextLine.Of("chronicle.track.nothing", who));
        }
    }

    // Step 3b, wave 3б.14 (A2-07): the scout at a fork asks which way (Direction the fork's side of the town, AtTick when he decides himself,
    // Numbers its two ways); the hint says which trail holds longer. A fork with fewer than two ways (its trail gone) is told without them.
    private static MomentCard ForkCard(Moment m, TextArg ruler, TextArg who, TextLine sign, TextArg hours)
    {
        IReadOnlyList<(int Way, CompassDirection Direction, int Walkers, bool Packs)> ways = ForkWays(m);
        TextLine body = ways.Count < 2
            ? TextLine.Of("letter.track.fork_bare", ruler, TextArg.Key(RoadKey(m.Direction)), hours)
            : TextLine.Of("letter.track.fork", ruler, TextArg.Key(RoadKey(m.Direction)),
                TextArg.Key(ToKey(ways[0].Direction)), Number(ways[0].Walkers), TextArg.Key(ways[0].Packs ? "letter.track.fork.packs" : "letter.track.fork.light"),
                TextArg.Key(ToKey(ways[1].Direction)), Number(ways[1].Walkers), TextArg.Key(ways[1].Packs ? "letter.track.fork.packs" : "letter.track.fork.light"),
                hours);
        return Card(m, herald: TextLine.Of("herald.track.fork", who, hours), chronicle: TextLine.Of("chronicle.track.fork", who)) with
        {
            LetterTitle = TextLine.Of("letter.track.fork.title"),
            LetterBody = body,
            Signature = sign,
            Seal = SealKind.Good,
        };
    }

    // Step 3b, wave 3б.10 (A2-17): a raid stand found (Direction its side of the town, Numbers [its distance in tiles, the days of quiet its burning
    // brings, the fighters it can be taken with]) or taken (Reason how: plundered or destroyed, Amount the days its clan keeps away).
    private static MomentCard StandCard(Moment m, TextArg ruler)
    {
        long N(int i) => i < m.Numbers.Count ? m.Numbers[i] : 0;
        if (m.Kind == MomentKind.StandFound)
        {
            TextArg road = TextArg.Key(RoadKey(m.Direction));
            TextArg away = Number(N(0));
            return Card(m, herald: TextLine.Of("herald.stand_found", road, away), chronicle: TextLine.Of("chronicle.stand_found", road, away, ClanClause(m)),
                mark: "mark_sword") with
            {
                LetterTitle = TextLine.Of("letter.stand_found.title"),
                LetterBody = TextLine.Of("letter.stand_found.body", ruler, road, away, ClanClause(m), Number(N(1)), Number(N(2))),
                Signature = TextLine.Of("letter.sign.scribe"),
                Seal = SealKind.Threat,
            };
        }

        bool burnt = m.Reason != Core.Raids.PlunderRules.Plundered;
        TextArg how = TextArg.Key("cinema.stand.how." + (burnt ? "destroyed" : "plundered"));
        TextArg days = Number(m.Amount);
        return Card(m, herald: TextLine.Of("herald.stand_taken", how, days), chronicle: TextLine.Of("chronicle.stand_taken", how, days, ClanClause(m)), mark: "mark_crown") with
        {
            LetterTitle = TextLine.Of(burnt ? "letter.stand_taken.title.destroyed" : "letter.stand_taken.title.plundered"),
            LetterBody = TextLine.Of("letter.stand_taken.body", ruler, how, days, ClanClause(m)),
            Signature = TextLine.Of("letter.sign.captain"),
            Seal = SealKind.Good,
        };
    }

    // Step 3b, wave 3б.11 (A2-19): a resident seized on the map (the herald), taken away by the raid (a letter with «Розыск»: the clan only once its
    // camp is known) or back (Reason rescued: taken back on the map, returned: his holder fell; Amount the days away).
    private static MomentCard AbductionCard(Moment m, TextArg ruler)
    {
        TextArg who = TextArg.Plain(m.Name.Length == 0 ? "?" : m.Name);
        switch (m.Kind)
        {
            case MomentKind.ResidentSeized:
                return Card(m, herald: TextLine.Of("herald.resident_seized", who), mark: "mark_cross");
            case MomentKind.ResidentAbducted:
                return Card(m, herald: TextLine.Of("herald.resident_abducted", who), chronicle: TextLine.Of("chronicle.resident_abducted", who, ClanClause(m)),
                    mark: "mark_cross") with
                {
                    LetterTitle = TextLine.Of("letter.resident_abducted.title", who),
                    LetterBody = TextLine.Of("letter.resident_abducted.body", ruler, who, ClanClause(m)),
                    Signature = TextLine.Of("letter.sign.scribe"),
                    Seal = SealKind.Threat,
                };
            default:
                bool rescued = m.Reason == Core.Raids.AbductionRules.Rescued;
                TextArg days = Number(m.Amount);
                return Card(m, herald: TextLine.Of(rescued ? "herald.resident_rescued" : "herald.resident_returned", who),
                    chronicle: TextLine.Of(rescued ? "chronicle.resident_rescued" : "chronicle.resident_returned", who, days), mark: "mark_crown") with
                {
                    LetterTitle = TextLine.Of(rescued ? "letter.resident_rescued.title" : "letter.resident_returned.title", who),
                    LetterBody = TextLine.Of(rescued ? "letter.resident_rescued.body" : "letter.resident_returned.body", ruler, who, days),
                    Signature = TextLine.Of("letter.sign.captain"),
                    Seal = SealKind.Good,
                };
        }
    }

    // Step 3b, wave 3б.6 (A2-20): a captive answered. Reason is the way it was asked, Amount the game hours of the march it named (0: it said nothing,
    // its camp is gone), Numbers [the fighters it named or −1, 1 for the words of a cunning clan], the clan and its chief named by the captive.
    private static MomentCard AnsweredCard(Moment m, TextArg ruler, TextArg faction)
    {
        long N(int i) => i < m.Numbers.Count ? m.Numbers[i] : -1;
        TextArg way = TextArg.Key("ui.factions.captive.way." + (m.Reason.Length == 0 ? "intimidate" : m.Reason));
        if (m.Amount <= 0)
        {
            return Card(m, herald: TextLine.Of("herald.captive_answered.silent", faction), chronicle: TextLine.Of("chronicle.captive_answered.silent", faction));
        }

        TextArg hours = Number(m.Amount);
        TextArg doubt = N(1) > 0 ? TextArg.Clause("letter.captive_answered.doubt") : TextArg.Plain(string.Empty);
        return Card(m, herald: TextLine.Of("herald.captive_answered", faction, hours), chronicle: TextLine.Of("chronicle.captive_answered", faction, way, hours), mark: "mark_sword") with
        {
            LetterTitle = TextLine.Of("letter.captive_answered.title"),
            LetterBody = N(0) >= 0
                ? TextLine.Of("letter.captive_answered.body_fighters", ruler, way, hours, ClanClause(m), doubt, Number(N(0)))
                : TextLine.Of("letter.captive_answered.body", ruler, way, hours, ClanClause(m), doubt),
            Signature = TextLine.Of("letter.sign.scribe"),
            Seal = N(1) > 0 ? SealKind.Threat : SealKind.Good,
        };
    }

    // Wave 5b-2: the campaign is home — the report (06 §3.7): how it ended, who went and who fell, the foes slain, the plunder, the food
    // eaten, the hours out.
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
                Number(N(5)), Number(N(6))),
            Signature = TextLine.Of("letter.sign.captain"),
            Seal = won ? SealKind.Good : SealKind.Threat,
        };
    }

    // Wave 6: the living world. A camp subjugated has a letter; the rest is told by the herald and the chronicle (the captive let go: the
    // chronicle only).
    private static MomentCard PacificationCard(Moment m, TextArg ruler, TextArg faction)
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
            default:
                return Card(m, chronicle: TextLine.Of("chronicle.captive_let_go", faction, amount));
        }
    }

    private static TextArg Number(long value) => TextArg.Plain(value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    // Step 4, wave 4.18 (A3-30): a trophy in the hall — a camp's banner (Reason its faction), a chief's banner, an engine of the arsenal (Reason the
    // unit), a master's technology (Reason its id); Amount how many of the kind.
    private static MomentCard TrophyCard(Moment m)
    {
        string kind = m.Name switch
        {
            Core.Heroes.WarTrophyRules.ChiefBanner => "chief_banner",
            Core.Heroes.WarTrophyRules.Engine => "engine",
            Core.Heroes.WarTrophyRules.Tech => "tech",
            _ => "camp_banner",
        };
        TextArg what = kind switch
        {
            "camp_banner" => TextArg.Key(FactionKey(m.Reason)),
            "engine" => TextArg.Key("unit." + (m.Reason.Length == 0 ? "orc_ram" : m.Reason) + ".name"),
            "tech" => TextArg.Key("ui.trophy.tech." + (m.Reason.Length == 0 ? "mine_shoring" : m.Reason)),
            _ => TextArg.Plain(m.Reason),
        };
        return Card(m, herald: TextLine.Of("herald.trophy." + kind, what, Number(m.Amount)), chronicle: TextLine.Of("chronicle.trophy." + kind, what, Number(m.Amount)),
            mark: "mark_crown");
    }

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
