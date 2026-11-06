using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Cinema;

// The numbers of the cinematic moments and of the interface look (ADR 0019): data/ui/cinema.json, schema
// data/schema/ui_cinema.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the
// schema and the tests read the data through it. Presentation numbers, not balance: floats are fine (Core never sees them).

/// <summary>How much of the cinema the player wants («Кино» in the settings).</summary>
public enum CinemaLevel
{
    /// <summary>Scenes (the camera takes over for a few seconds), letters, the herald.</summary>
    Full = 0,

    /// <summary>No scenes: a scene becomes its letter.</summary>
    Letters = 1,

    /// <summary>No scenes and no letters: the herald and the chronicle only.</summary>
    Off = 2,
}

/// <summary>The look of the interface (ADR 0019; <c>docs/research/ui-style.md</c>).</summary>
public enum UiDirection
{
    /// <summary>Direction A: dark walnut and brass panels, parchment for letters, tooltips and the chronicle, book fonts.</summary>
    Parchment = 0,

    /// <summary>The old flat dark-blue panels with the system font.</summary>
    Classic = 1,
}

/// <summary>What a font is used for.</summary>
public enum FontRole
{
    /// <summary>Running text of the interface (the theme's default font).</summary>
    Body = 0,

    /// <summary>Bold running text (buttons).</summary>
    BodyBold = 1,

    /// <summary>Titles of panels, windows and letters.</summary>
    Title = 2,

    /// <summary>Big headings: the game's name, the era titles.</summary>
    Heading = 3,

    /// <summary>The text of letters, the herald and the chronicle.</summary>
    Letter = 4,

    /// <summary>Short numbers on the map and in counters (pixel font).</summary>
    Numbers = 5,
}

/// <summary>A cinematic moment: what the director reacts to (docs/audit/_atm_4_cinema.md §5).</summary>
public enum MomentKind
{
    /// <summary>A new game begins: the first dawn.</summary>
    FirstDawn = 0,

    /// <summary>The first settlement centre (campfire) is finished: «Огонь зажжён».</summary>
    FireLit = 1,

    /// <summary>A traveller joined the settlement.</summary>
    ResidentArrived = 2,

    /// <summary>A resident left hungry.</summary>
    ResidentLeftHungry = 3,

    /// <summary>A resident was killed.</summary>
    ResidentKilled = 4,

    /// <summary>A caravan set out towards the settlement.</summary>
    CaravanSetOut = 5,

    /// <summary>A caravan stands at the storage.</summary>
    CaravanArrived = 6,

    /// <summary>A raid (or a retaliation) on the player is announced: the messenger.</summary>
    RaidWarning = 7,

    /// <summary>The raid entered the map: the horn, the horde out of the mist.</summary>
    RaidArrived = 8,

    /// <summary>The alarm went on.</summary>
    AlarmOn = 9,

    /// <summary>A gate was broken.</summary>
    GateBroken = 10,

    /// <summary>A ladder was put to the wall.</summary>
    LadderPlaced = 11,

    /// <summary>The hero is down.</summary>
    HeroDowned = 12,

    /// <summary>The raid was beaten: the victory.</summary>
    RaidDefeated = 13,

    /// <summary>The raid went away with loot.</summary>
    RaidRetreated = 14,

    /// <summary>The settlement reached a new era.</summary>
    EraReached = 15,

    /// <summary>The player's own raid set out.</summary>
    PlayerRaidStarted = 16,

    /// <summary>The player's own raid ended.</summary>
    PlayerRaidEnded = 17,

    /// <summary>A faction settlement grew.</summary>
    SettlementGrew = 18,

    /// <summary>Food ran out.</summary>
    FoodShortage = 19,

    /// <summary>A chest or ruins were opened.</summary>
    Found = 20,

    /// <summary>A rumour from the border days before a raid (wave 1a, critic K1): the orcs gather.</summary>
    RaidRumour = 21,

    /// <summary>The militia is called to the posts (wave 2b): the herald counts the villagers who took up pitchforks.</summary>
    MilitiaCalled = 22,

    /// <summary>The militia goes home (wave 2b): how many came back of how many were called.</summary>
    MilitiaDismissed = 23,

    /// <summary>Wave 3 (К15, CON-012): the winter begins: a letter says what it does (firewood, fields asleep, no orcs).</summary>
    WinterCame = 24,

    /// <summary>Wave 3: the spring after a winter: the fields grow again, the orcs leave their camps.</summary>
    SpringCame = 25,

    /// <summary>Wave 3 (К13): a luxury building held its feast for gold (the herald names it).</summary>
    Feast = 26,

    /// <summary>Wave 3 (К8): an unpaid soldier left the settlement.</summary>
    Grumbling = 27,

    /// <summary>Wave 3 (К15): the houses had no firewood this morning: they are cold.</summary>
    ColdHouses = 28,

    /// <summary>Wave 4 (Q9): the player took a place of power (the letter «Найдено…»: what it holds and pays).</summary>
    LairTaken = 29,

    /// <summary>Wave 4: a captive of a place of power is free (joins the settlement, or goes to the people without a house).</summary>
    LairCaptive = 30,

    /// <summary>Wave 4: the herald's word of the orcs coming for a held place, or their arrival there.</summary>
    LairThreat = 31,

    /// <summary>Wave 4: the band at a held place was beaten.</summary>
    LairDefended = 32,

    /// <summary>Wave 4: the band held the place and went home with its gold.</summary>
    LairPlundered = 33,

    /// <summary>Wave 5a: the chief rose to a new level (the letter «Вождь возвысился»: a talent waits to be chosen).</summary>
    ChiefRose = 34,

    /// <summary>Wave 5a: the chief took a talent (the herald and the chronicle).</summary>
    TalentChosen = 35,

    /// <summary>Wave 5a: a piece of gear came to the chief (worn at once or to the armory).</summary>
    GearFound = 36,

    /// <summary>Wave 5a (AP11): a blueprint was found: the smith can forge its piece.</summary>
    BlueprintFound = 37,

    /// <summary>Wave 5b (К28): the chief proclaimed a decree (the herald and the chronicle).</summary>
    EdictIssued = 38,

    /// <summary>Wave 5b: a decree is no longer in force (the herald).</summary>
    EdictEnded = 39,

    /// <summary>Wave 5b (Q1): the party's goal was chosen (the chronicle).</summary>
    GoalChosen = 40,

    /// <summary>Wave 5b (Q1): a milestone of the party's goal is reached (a letter: what is done and what is next).</summary>
    MilestoneReached = 41,

    /// <summary>Wave 5b: the goal of the party is reached (the herald and the chronicle; the outcome screen shows the rest).</summary>
    PartyWon = 42,

    /// <summary>Wave 5b (Q2): the party is lost (the chronicle; the outcome screen shows the rest).</summary>
    PartyLost = 43,

    /// <summary>Wave 5b (Q2): the soft mode set the settlement back (a letter: what was lost and how long nobody may live there).</summary>
    Setback = 44,

    /// <summary>Wave 5b (Q2): the settlement has no resident left: the ruin clock runs (a letter).</summary>
    Deserted = 45,

    /// <summary>Wave 5b-1: the player's own assault ladder stands against an enemy wall (the herald: «наши лезут»).</summary>
    OwnLadder = 46,

    /// <summary>Wave 5b-1: the player's storm broke the gate of an enemy settlement.</summary>
    EnemyGateBroken = 47,

    /// <summary>Wave 5b-1: a cauldron poured boiling oil (heralded at most once in a while, <see cref="MomentWatcher"/>).</summary>
    OilPoured = 48,

    /// <summary>Wave 5b-1: a siege engine of the player stands ready at its barracks (<see cref="Moment.Name"/> its unit; <c>cancelled</c> in <see cref="Moment.Reason"/> when the barracks was gone).</summary>
    EngineBuilt = 49,

    /// <summary>Wave 5b-1: a siege engine was destroyed (<see cref="Moment.Reason"/> <c>player</c> for the player's own, <c>enemy</c> otherwise).</summary>
    EngineDestroyed = 50,

    /// <summary>Wave 5b-1: a camp sortied against the player's ram at its gate.</summary>
    Sortie = 51,

    /// <summary>Wave 5b-1: the cauldron fitted over the player's gate is ready.</summary>
    CauldronReady = 52,

    /// <summary>Wave 5b-2: the campaign left the banner for its target (the herald, the war drums; <see cref="Moment.Amount"/> the soldiers).</summary>
    CampaignSetOut = 53,

    /// <summary>
    /// Wave 5b-2: the field camp is pitched before the target (a letter: the strength in words in <see cref="Moment.Reason"/>, the garrison
    /// told in <see cref="Moment.Numbers"/>: low, high, seen 1/0).
    /// </summary>
    CampaignCamped = 54,

    /// <summary>Wave 5b-2: «Штурм!» — the campaign storms (the horn, a shake).</summary>
    CampaignAssault = 55,

    /// <summary>Wave 5b-2: the horn of the withdrawal (<see cref="Moment.Reason"/> the outcome).</summary>
    CampaignWithdraw = 56,

    /// <summary>
    /// Wave 5b-2: the campaign is home (a letter, the report: <see cref="Moment.Reason"/> the outcome, <see cref="Moment.Numbers"/> out, lost,
    /// slain, huts, gold, goods, food eaten, hours).
    /// </summary>
    CampaignReport = 57,

    /// <summary>Wave 5b-2: a raid on the settlement is announced while the campaign is out (a letter: the messenger from home).</summary>
    CampaignHomeThreat = 58,

    /// <summary>Wave 5b-2: the campaign's food ran out.</summary>
    CampaignHungry = 59,

    /// <summary>Wave 5b-2: a hut of the camp was razed (<see cref="Moment.Reason"/> <c>slowed</c> when the camp regrows slower).</summary>
    HutRazed = 60,

    /// <summary>Wave 6: the garrison of a camp has fallen and the squad holds it to subjugate it (the herald: how long it takes, <see cref="Moment.AtTick"/>).</summary>
    SubjugationStarted = 61,

    /// <summary>Wave 6: a camp is subjugated (a letter: the tribute a day in <see cref="Moment.Numbers"/> and the relation shift).</summary>
    CampSubjugated = 62,

    /// <summary>Wave 6: the day's tribute came in (a weak herald line: the gold, the camps that paid).</summary>
    TributePaid = 63,

    /// <summary>Wave 6: the player released a subjugated camp (<see cref="Moment.Amount"/> the gold it paid).</summary>
    CampReleased = 64,

    /// <summary>Wave 6 (К18): captives were taken from a repelled raid (<see cref="Moment.Amount"/> how many).</summary>
    CaptivesTaken = 65,

    /// <summary>Wave 6: a captive was set free (<see cref="Moment.Amount"/> the relation it brought).</summary>
    CaptiveReleased = 66,

    /// <summary>Wave 6: a faction ransomed a captive (<see cref="Moment.Amount"/> the gold).</summary>
    CaptiveRansomed = 67,

    /// <summary>Wave 6: a captive was let go after its days, without a bonus (the chronicle).</summary>
    CaptiveLetGo = 68,

    /// <summary>Wave 6: a neighbour gave an order (a letter: <see cref="Moment.Reason"/> <c>goods</c> or <c>clear_lair</c>, <see cref="Moment.Name"/> the good or the lair; <see cref="Moment.Numbers"/>: amount, days, gold, glory).</summary>
    OrderGiven = 69,

    /// <summary>Wave 6: the player did a neighbour's order (<see cref="Moment.Amount"/> the gold).</summary>
    OrderDone = 70,

    /// <summary>Wave 6: a neighbour's order ran out undone (<see cref="Moment.Amount"/> the relation shift).</summary>
    OrderFailed = 71,

    /// <summary>Wave 6: an ally announced that guards come against a raid (<see cref="Moment.Amount"/> how many, <see cref="Moment.Direction"/> from where).</summary>
    AllyHelpSent = 72,

    /// <summary>Wave 6: the ally's guards came onto the map.</summary>
    AllyArrived = 73,

    /// <summary>Wave 6: the ally's guards are gone (<see cref="Moment.Reason"/> <c>home</c> or <c>turned_back</c>; <see cref="Moment.Numbers"/>: went home, fell).</summary>
    AllyLeft = 74,
}

/// <summary>The file <c>data/ui/cinema.json</c>.</summary>
/// <param name="Defaults">What the game does before the player changes a setting (decisions of the owner are pending: the recommendations).</param>
/// <param name="Timing">Lengths of the scenes and of the text.</param>
/// <param name="Shake">The camera shake ("trauma" model).</param>
/// <param name="Herald">How often the herald speaks of newcomers.</param>
/// <param name="Moments">The level of each moment (0 chronicle, 1 herald, 2 letter, 3 scene).</param>
/// <param name="Fonts">The font files of the parchment look.</param>
/// <param name="ChronicleLimit">Most entries the chronicle keeps (the oldest go first).</param>
/// <param name="Menu">The living world behind the main menu.</param>
/// <param name="RaidRumourHours">
/// Game hours before a raid's earliest arrival when the rumour from the border comes (wave 1a, critic K1: days before the
/// messenger, at least 5–10 real minutes even at ×4).
/// </param>
/// <param name="SentinelHours">
/// Game hours before an announced «weak wall» raid arrives when the sentinel names the stretch it looks at (wave 2b: a hint in the
/// raid panel and a marker on the wall, never an order).
/// </param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CinemaFile(
    CinemaDefaults Defaults,
    CinemaTiming Timing,
    ShakeSettings Shake,
    HeraldSettings Herald,
    IReadOnlyList<MomentSetting> Moments,
    IReadOnlyList<FontSetting> Fonts,
    [property: Range(16, 10000)] int ChronicleLimit,
    MenuBackdropSettings Menu,
    [property: Range(0, 240)] int RaidRumourHours,
    [property: Range(0, 48)] int SentinelHours,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content (Core never reads it, it is not in the content hash).</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "cinema.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_cinema.schema.json";

    /// <summary>Pattern of a font file under <c>src/Game/</c> (<c>res://</c>).</summary>
    public const string FontPattern = "^art/fonts/[A-Za-z0-9_.-]+\\.(ttf|otf)$";

    /// <summary>Highest moment level: a scene.</summary>
    public const int SceneLevel = 3;

    /// <summary>Moment level of a letter.</summary>
    public const int LetterLevel = 2;

    /// <summary>Moment level of the herald.</summary>
    public const int HeraldLevel = 1;

    /// <summary>The level of <paramref name="kind"/> (0 when the file does not name it).</summary>
    public int LevelOf(MomentKind kind) => Moments.FirstOrDefault(m => m.Kind == kind)?.Level ?? 0;

    /// <summary>The font file of <paramref name="role"/>, or null.</summary>
    public FontSetting? FontOf(FontRole role) => Fonts.FirstOrDefault(f => f.Role == role);

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static CinemaFile Parse(string json)
    {
        CinemaFile file = AudioJson.Read<CinemaFile>(json, FileName);
        foreach (MomentKind kind in Enum.GetValues<MomentKind>())
        {
            AudioJson.Require(file.Moments.Count(m => m.Kind == kind) == 1, $"cinema: the moment '{kind}' must be listed exactly once.");
        }

        foreach (FontRole role in Enum.GetValues<FontRole>())
        {
            AudioJson.Require(file.Fonts.Count(f => f.Role == role) == 1, $"cinema: the font role '{role}' must be listed exactly once.");
        }

        CinemaTiming t = file.Timing;
        AudioJson.Require(t.ShotInSeconds + t.ShotHoldSeconds + t.ShotOutSeconds <= t.MaxSceneSeconds,
            "cinema: the horde shot (in + hold + out) is longer than maxSceneSeconds.");
        AudioJson.Require((t.OrbitPoints * t.OrbitSecondsPerPoint) + t.ShotOutSeconds <= t.MaxSceneSeconds,
            "cinema: the era orbit (points × seconds + out) is longer than maxSceneSeconds.");
        AudioJson.Require(t.DawnSeconds <= t.MaxSceneSeconds && t.VictorySeconds <= t.MaxSceneSeconds,
            "cinema: the dawn or the victory scene is longer than maxSceneSeconds.");
        AudioJson.Require(file.Shake.Trauma.All(v => v.Value <= 1f), "cinema: trauma is at most 1.");
        foreach (MomentKind kind in Enum.GetValues<MomentKind>())
        {
            AudioJson.Require(file.Shake.Trauma.Count(v => v.Kind == kind) <= 1, $"cinema: the trauma of '{kind}' is listed twice.");
        }

        return file;
    }
}

/// <summary>Defaults of the settings the owner has not decided yet (docs/audit/_atm_4_cinema.md §4).</summary>
/// <param name="Level">Cinema level of a new player.</param>
/// <param name="RaidAutoPause">The game pauses when the messenger's letter about a raid comes.</param>
/// <param name="Direction">The interface look.</param>
/// <param name="InstantText">Letters and the herald show their text at once instead of writing it letter by letter.</param>
public sealed record CinemaDefaults(CinemaLevel Level, bool RaidAutoPause, UiDirection Direction, bool InstantText);

/// <summary>Lengths of the scenes and of the text, in real seconds.</summary>
/// <param name="SceneCooldownSeconds">Fewest seconds between two scenes (a raid at the walls and a new era do not wait).</param>
/// <param name="MaxSceneSeconds">Longest a scene keeps the camera.</param>
/// <param name="LetterboxFraction">Height of each black bar, as a share of the screen height.</param>
/// <param name="LetterboxSeconds">Time the bars take to slide in or out.</param>
/// <param name="ShotInSeconds">Camera glide to the horde.</param>
/// <param name="ShotHoldSeconds">Time the camera holds on it.</param>
/// <param name="ShotOutSeconds">Glide back to where the camera was.</param>
/// <param name="DawnSeconds">The first dawn: the pull-back from the hero with the title.</param>
/// <param name="VictorySeconds">The victory scene: the pull-back over the settlement.</param>
/// <param name="OrbitPoints">Points of the flight round the territory in the era scene.</param>
/// <param name="OrbitSecondsPerPoint">Seconds per point of the flight.</param>
/// <param name="TitleSeconds">Time a title stays after a scene, without the bars.</param>
/// <param name="TypeCharsPerSecond">Letters written per second.</param>
/// <param name="HeraldSeconds">Time the herald's line stays after it is written.</param>
/// <param name="HeraldMergeSeconds">Same-kind news within this many seconds is merged into one line.</param>
/// <param name="EdgeArrowMargin">Distance of the raid arrow from the screen edge, in design pixels.</param>
public sealed record CinemaTiming(
    [property: Range(0.0, 3600.0)] float SceneCooldownSeconds,
    [property: Range(1.0, 10.0)] float MaxSceneSeconds,
    [property: Range(0.0, 0.25)] float LetterboxFraction,
    [property: Range(0.05, 2.0)] float LetterboxSeconds,
    [property: Range(0.1, 5.0)] float ShotInSeconds,
    [property: Range(0.0, 5.0)] float ShotHoldSeconds,
    [property: Range(0.1, 5.0)] float ShotOutSeconds,
    [property: Range(0.5, 10.0)] float DawnSeconds,
    [property: Range(0.5, 10.0)] float VictorySeconds,
    [property: Range(2, 8)] int OrbitPoints,
    [property: Range(0.2, 3.0)] float OrbitSecondsPerPoint,
    [property: Range(0.5, 10.0)] float TitleSeconds,
    [property: Range(5.0, 200.0)] float TypeCharsPerSecond,
    [property: Range(1.0, 30.0)] float HeraldSeconds,
    [property: Range(0.0, 600.0)] float HeraldMergeSeconds,
    [property: Range(8, 400)] int EdgeArrowMargin);

/// <summary>The camera shake: trauma 0..1 decays; the offset is trauma² × noise × <see cref="MaxPixels"/>, whole pixels, no rotation.</summary>
/// <param name="MaxPixels">Largest offset in screen pixels.</param>
/// <param name="DecayPerSecond">Trauma lost per second.</param>
/// <param name="Frequency">Noise speed (cycles per second).</param>
/// <param name="Trauma">Trauma added by the moments that shake the camera.</param>
public sealed record ShakeSettings(
    [property: Range(0, 32)] int MaxPixels,
    [property: Range(0.1, 10.0)] float DecayPerSecond,
    [property: Range(1.0, 60.0)] float Frequency,
    IReadOnlyList<TraumaSetting> Trauma)
{
    /// <summary>The trauma of <paramref name="kind"/>, 0 when it does not shake.</summary>
    public float Of(MomentKind kind) => Trauma.FirstOrDefault(t => t.Kind == kind)?.Value ?? 0f;
}

/// <summary>Trauma one moment adds.</summary>
/// <param name="Kind">The moment.</param>
/// <param name="Value">Trauma, 0..1.</param>
public sealed record TraumaSetting(MomentKind Kind, [property: Range(0.0, 1.0)] float Value);

/// <summary>Newcomers are heralded while there are few, then only now and then (the rest go to the chronicle).</summary>
/// <param name="FirstResidents">The first this many newcomers are heralded.</param>
/// <param name="EveryResident">After them every this-many-th newcomer is heralded.</param>
public sealed record HeraldSettings([property: Range(0, 100)] int FirstResidents, [property: Range(1, 100)] int EveryResident);

/// <summary>How loud a moment is.</summary>
/// <param name="Kind">The moment.</param>
/// <param name="Level">0 chronicle only, 1 herald, 2 letter, 3 scene.</param>
public sealed record MomentSetting(MomentKind Kind, [property: Range(0, 3)] int Level);

/// <summary>A font file of the parchment look.</summary>
/// <param name="Role">What it is used for.</param>
/// <param name="File">Path under <c>src/Game/</c> (<c>res://</c>).</param>
/// <param name="Pixel">A pixel font: no smoothing, no hinting, whole-pixel positions.</param>
public sealed record FontSetting(FontRole Role, [property: RegularExpression(CinemaFile.FontPattern)] string File, bool Pixel);

/// <summary>The living world behind the main menu: a small map from a fixed seed, revealed, the camera drifting over it.</summary>
/// <param name="Seed">World seed (the same picture every time).</param>
/// <param name="MapSize">Side of the map in tiles (a multiple of the chunk size; small, so it is made in a blink).</param>
/// <param name="Zoom">Zoom of the camera: one of the steps of <c>data/ui/camera.json</c> (the nearest step is taken otherwise).</param>
/// <param name="DriftPixelsPerSecond">Speed of the camera drift in world pixels per second.</param>
/// <param name="Preset">Colour preset of the atmosphere (<c>data/art/atmosphere.json</c>), or empty for its default.</param>
public sealed record MenuBackdropSettings(
    [property: Range(1, 2_000_000_000)] int Seed,
    [property: Range(64, 512)] int MapSize,
    [property: Range(0.05, 16.0)] float Zoom,
    [property: Range(0.0, 200.0)] float DriftPixelsPerSecond,
    [property: RegularExpression("^([a-z][a-z0-9_]*)?$")] string Preset);
