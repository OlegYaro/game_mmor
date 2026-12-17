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

    // 26 was a luxury building's feast (cut in step 2, wave 2.2, CUT-07); the number stays free.

    /// <summary>Wave 3 (К8), step 2 wave 2.4a: the wages fell short — the army is in debt and its squads start a fight with lower morale.</summary>
    ArmyDebt = 27,

    /// <summary>Wave 3 (К15): the houses had no firewood this morning: they are cold.</summary>
    ColdHouses = 28,

    /// <summary>Wave 4 (Q9): the player took a place of power (the letter «Найдено…»: what it held, found once).</summary>
    LairTaken = 29,

    // 30 to 33 were a place's captive and the orcs' attacks on a held place (cut in step 2, wave 2.4a, CUT-25); the numbers stay free.

    /// <summary>Wave 5a: the chief rose to a new level (the letter «Вождь возвысился»: a talent waits to be chosen).</summary>
    ChiefRose = 34,

    /// <summary>Wave 5a: the chief took a talent (the herald and the chronicle).</summary>
    TalentChosen = 35,

    /// <summary>Wave 5a: a piece of gear came to the chief (worn at once or to the armory).</summary>
    GearFound = 36,

    /// <summary>Wave 4a (Б14): the blueprint of a siege engine was found: the workshop can build it.</summary>
    BlueprintFound = 37,

    /// <summary>Wave 5b (К28): the chief proclaimed a decree (the herald and the chronicle).</summary>
    EdictIssued = 38,

    /// <summary>Wave 5b: a decree is no longer in force (the herald).</summary>
    EdictEnded = 39,

    // 40 was the party's goal chosen (one arc for every party since step 2, wave 2.5, CUT-27); the number stays free.

    /// <summary>Wave 5b (step 2 wave 2.5: the arc): a milestone of the arc is reached (a letter: what is done and what is next).</summary>
    MilestoneReached = 41,

    /// <summary>Wave 5b (step 2 wave 2.5): the arc is played through (the herald and the chronicle; the outcome screen shows the rest).</summary>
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
    /// slain, gold, goods, food eaten, hours).
    /// </summary>
    CampaignReport = 57,

    /// <summary>Wave 5b-2: a raid on the settlement is announced while the campaign is out (a letter: the messenger from home).</summary>
    CampaignHomeThreat = 58,

    /// <summary>Wave 5b-2: the campaign's food ran out.</summary>
    CampaignHungry = 59,

    // 60 was a hut of a camp razed by the player (cut in step 2, wave 2.2, CUT-24); the number stays free.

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

    // 69 to 74 were the neighbours' orders and the allies' help (cut in step 2, wave 2.4a, CUT-14); the numbers stay free.

    // 75 and 76 were the town hall's charter chosen and in force (cut in step 2, wave 2.2, CUT-26); the numbers stay free.

    // 77 and 78 were the tavern's rumour bought and veteran hired (cut in step 2, wave 2.2, CUT-07); the numbers stay free.

    /// <summary>Wave 4b-4 (Г7): a chief declared the Great Horde (a letter: <see cref="Moment.Amount"/> the days before it marches).</summary>
    HordeDeclared = 79,

    /// <summary>Wave 4b-4 (Г7): the Great Horde marches (<see cref="Moment.Amount"/> the fighters).</summary>
    HordeMarched = 80,

    /// <summary>Wave 4b-4 (Г7): the Great Horde was beaten off (a letter: <see cref="Moment.Amount"/> the days its stronghold stays weak).</summary>
    HordeBeaten = 81,

    /// <summary>Wave 4b-4 (Г7): the Great Horde was not beaten off: the soft defeat follows (<see cref="Setback"/>).</summary>
    HordeNotBeaten = 82,

    /// <summary>
    /// Step 3a, wave 3а.6 (UX-09): the steward's day — one chronicle line at most a day (<see cref="Moment.Name"/> the course,
    /// <see cref="Moment.Amount"/> the hands sent back to the laborers, <see cref="Moment.Numbers"/>[0] the holds set).
    /// </summary>
    StewardReport = 83,

    /// <summary>
    /// Step 3b, wave 3б.5 (A2-04): the investigation of a raid closed — a chapter of the chronicle (<see cref="Moment.Reason"/> why it closed:
    /// <c>found</c>, <c>hunters</c>, <c>gone</c>, <c>superseded</c>; <see cref="Moment.Name"/> the scout who found the camp, <see cref="Moment.Amount"/>
    /// the game hours it took, <see cref="Moment.Numbers"/>[0] the day of the raid, the clan and its chief in <see cref="Moment.Clan"/> and
    /// <see cref="Moment.Chief"/> once the camp is found).
    /// </summary>
    Investigation = 84,

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-20): a captive answered — a letter (<see cref="Moment.Reason"/> how it was asked, <see cref="Moment.Amount"/> the game
    /// hours of the march to its camp, 0 when it said nothing; <see cref="Moment.Numbers"/>[0] the fighters it named or −1, [1] 1 for the words of a
    /// cunning clan; the clan and its chief in <see cref="Moment.Clan"/> and <see cref="Moment.Chief"/>).
    /// </summary>
    CaptiveAnswered = 85,

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): the player found a raid stand — a letter (<see cref="Moment.Direction"/> the side of the town it stands on, the
    /// place of the stand in <see cref="Moment.X"/>/<see cref="Moment.Y"/>, <see cref="Moment.Numbers"/>[0] its distance from the town's centre in
    /// tiles, [1] the days of quiet burning it brings, [2] the most fighters it is taken with; the clan and its chief in <see cref="Moment.Clan"/> and <see cref="Moment.Chief"/>).
    /// </summary>
    StandFound = 86,

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): a raid stand was plundered or burnt — a letter (<see cref="Moment.Reason"/> <c>plundered</c> or <c>destroyed</c>,
    /// <see cref="Moment.Amount"/> the days the clan keeps away; the clan and its chief in <see cref="Moment.Clan"/> and <see cref="Moment.Chief"/>).
    /// </summary>
    StandTaken = 87,

    /// <summary>
    /// Step 3b, wave 3б.11 (A2-19): a raider seized a resident on the map — the herald (<see cref="Moment.Name"/> his name, the place where he was
    /// seized: the raid's town).
    /// </summary>
    ResidentSeized = 88,

    /// <summary>
    /// Step 3b, wave 3б.11 (A2-19): the raid left with a resident — a letter «Они увели …» with «Розыск» (<see cref="Moment.Name"/> his name; the clan and
    /// its chief in <see cref="Moment.Clan"/> and <see cref="Moment.Chief"/> only once the place is known).
    /// </summary>
    ResidentAbducted = 89,

    /// <summary>
    /// Step 3b, wave 3б.11 (A2-19): a resident carried off is back — a letter (<see cref="Moment.Reason"/> <c>rescued</c>: taken back on the map,
    /// <c>returned</c>: his holder fell; <see cref="Moment.Name"/> his name, <see cref="Moment.Amount"/> the days he was away).
    /// </summary>
    ResidentFreed = 90,

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-18): the player plundered or burnt a place that held the loads its raid carried off — a letter «Наше вернулось»
    /// (<see cref="Moment.Amount"/> the loads, <see cref="Moment.Numbers"/> [the loads, the goods and gold come back]; the clan when it has a name).
    /// </summary>
    LootRecovered = 91,

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-24): a scout watching a place saw a raid gather there — the early warning with its force (<see cref="Moment.Force"/>,
    /// <see cref="Moment.Amount"/> its count, <see cref="Moment.Direction"/> its side, <see cref="Moment.AtTick"/> when it comes, <see cref="Moment.Tier"/> its step).
    /// </summary>
    RaidWatched = 92,

    /// <summary>
    /// Step 4, wave 4.3 (A2-28): the first raid's lesson is over — a letter of what worked and what to mend (<see cref="Moment.Numbers"/>: the
    /// soldiers, the most militia called, the bell rang (1), the storage walled (1), the raiders fallen, the loads carried off; <see cref="Moment.Reason"/>
    /// <c>held</c> or <c>carried</c>).
    /// </summary>
    FirstRaidLesson = 93,

    /// <summary>
    /// Step 4, wave 4.4 (A3-01, CUT-22): the player's readiness for war reached a step — a rumour or a letter of what the camps make of it
    /// (<see cref="Moment.Reason"/> the step: <c>warcamp</c>, <c>ram</c>, <c>envoy</c>; <see cref="Moment.Amount"/> the readiness).
    /// </summary>
    WarReadiness = 94,

    /// <summary>
    /// Step 4, wave 4.13 (A3-21): the clan of a camp the player took means to win it back (<see cref="Moment.AtTick"/> the day it is decided) — a
    /// herald line and the chronicle.
    /// </summary>
    RetakePlanned = 95,

    /// <summary>Step 4, wave 4.13: the clan's retaliation was not repelled — the taken camp is its own again (<see cref="Moment.Amount"/> what it paid).</summary>
    CampRetaken = 96,

    /// <summary>Step 4, wave 4.13: the clan's retaliation for the taken camp was repelled — the camp stays the player's.</summary>
    RetakeRepelled = 97,

    /// <summary>
    /// Step 4, wave 4.14 (A3-33): the player's chief called the stronghold's out in his hall (<see cref="Moment.Reason"/> <c>won</c> or <c>lost</c>,
    /// <see cref="Moment.Amount"/> the chance in thousandths) — a scene of <see cref="CinemaScenes.DuelSeconds"/> at the hall.
    /// </summary>
    ChiefDuel = 98,

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): a stage of the player's campaign met (<see cref="Moment.Reason"/> the stage's name, <see cref="Moment.Amount"/> the fame
    /// it gave) — a herald's line and a chronicle entry.
    /// </summary>
    CampaignStage = 99,

    /// <summary>
    /// Step 4, wave 4.18 (A3-28): a regiment of the player earned its title (<see cref="Moment.Name"/> the title's id, <see cref="Moment.Amount"/> the
    /// regiment's number) — a herald's line and the chronicle (the regiment's page reads it).
    /// </summary>
    RegimentTitled = 100,

    /// <summary>Step 4, wave 4.18: a regiment of the player broke and lost its banner (<see cref="Moment.Name"/> its title or empty, <see cref="Moment.Amount"/> its number).</summary>
    RegimentBannerLost = 101,

    /// <summary>Step 4, wave 4.18: a fighter of a regiment of the player fell (<see cref="Moment.Name"/> its name, <see cref="Moment.Amount"/> the regiment's number) — the chronicle.</summary>
    RegimentFallen = 102,

    /// <summary>
    /// Step 4, wave 4.18 (A3-30): a trophy came into the hall (<see cref="Moment.Name"/> its kind, <see cref="Moment.Reason"/> the faction, the unit or the
    /// technology, <see cref="Moment.Amount"/> how many of its kind now) — a herald's line and the chronicle.
    /// </summary>
    TrophyTaken = 103,
}

/// <summary>The file <c>data/ui/cinema.json</c>.</summary>
/// <param name="Defaults">What the game does before the player changes a setting (decisions of the owner are pending: the recommendations).</param>
/// <param name="Timing">Lengths of the scenes and of the text.</param>
/// <param name="Shake">The camera shake ("trauma" model).</param>
/// <param name="Herald">How often the herald speaks of newcomers.</param>
/// <param name="Moments">The level of each moment (0 chronicle, 1 herald, 2 letter, 3 scene).</param>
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
    [property: Range(16, 10000)] int ChronicleLimit,
    MenuBackdropSettings Menu,
    [property: Range(0, 240)] int RaidRumourHours,
    [property: Range(0, 48)] int SentinelHours,
    CinemaScenes Scenes,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content (Core never reads it, it is not in the content hash).</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "cinema.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_cinema.schema.json";

    /// <summary>Highest moment level: a scene.</summary>
    public const int SceneLevel = 3;

    /// <summary>Moment level of a letter.</summary>
    public const int LetterLevel = 2;

    /// <summary>Moment level of the herald.</summary>
    public const int HeraldLevel = 1;

    /// <summary>The level of <paramref name="kind"/> (0 when the file does not name it).</summary>
    public int LevelOf(MomentKind kind) => Moments.FirstOrDefault(m => m.Kind == kind)?.Level ?? 0;

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static CinemaFile Parse(string json)
    {
        CinemaFile file = AudioJson.Read<CinemaFile>(json, FileName);
        foreach (MomentKind kind in Enum.GetValues<MomentKind>())
        {
            AudioJson.Require(file.Moments.Count(m => m.Kind == kind) == 1, $"cinema: the moment '{kind}' must be listed exactly once.");
        }

        CinemaTiming t = file.Timing;
        AudioJson.Require(t.ShotInSeconds + t.ShotHoldSeconds + t.ShotOutSeconds <= t.MaxSceneSeconds,
            "cinema: the horde shot (in + hold + out) is longer than maxSceneSeconds.");
        AudioJson.Require((t.OrbitPoints * t.OrbitSecondsPerPoint) + t.ShotOutSeconds <= t.MaxSceneSeconds,
            "cinema: the era orbit (points × seconds + out) is longer than maxSceneSeconds.");
        AudioJson.Require(t.DawnSeconds <= t.MaxSceneSeconds && t.VictorySeconds <= t.MaxSceneSeconds,
            "cinema: the dawn or the victory scene is longer than maxSceneSeconds.");
        CinemaScenes s = file.Scenes;
        AudioJson.Require(s.ClueLength(shield: true, t.ShotOutSeconds) <= s.ClueSeconds,
            "cinema: the clues scene (gate, shield, crows and the way back) is longer than scenes.clueSeconds.");
        AudioJson.Require(s.FoundLength(t.ShotOutSeconds) <= s.FoundSeconds,
            "cinema: the camp-found scene (map, camp and the way back) is longer than scenes.foundSeconds.");
        AudioJson.Require(s.DuelGlideSeconds + t.ShotOutSeconds < s.DuelSeconds, "cinema: the duel scene has no time at the hall (glide and way back fill scenes.duelSeconds).");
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
/// <param name="InstantText">Letters and the herald show their text at once instead of writing it letter by letter.</param>
public sealed record CinemaDefaults(CinemaLevel Level, bool RaidAutoPause, bool InstantText);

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
/// <param name="HornZoom">VIS-07: the zoom the horn's scene glides in to (a step of <c>camera.json</c>; the nearest is taken).</param>
/// <param name="HornAimTiles">VIS-07: the horn aims at the middle of the enemy fighters within this many tiles of where the raid comes out.</param>
/// <param name="EraZoom">VIS-07: the zoom of the flight round the town in the new era's scene.</param>
/// <param name="EraRingFraction">VIS-07: the flight's ring, as a share of the territory's radius (smaller: closer to the town).</param>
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
    [property: Range(8, 400)] int EdgeArrowMargin,
    [property: Range(0.5, 4.0)] float HornZoom = 2f,
    [property: Range(0, 64)] int HornAimTiles = 0,
    [property: Range(0.5, 4.0)] float EraZoom = 1f,
    [property: Range(0.05, 1.0)] float EraRingFraction = 0.35f);

/// <summary>
/// Step 3b wave 3б.17 (VIS-27, VIS-31): the two scenes of the search. The clues after a raid went away (gate with footprints, the dropped shield, the
/// crows flying off) and the camp found (the scout's way on the map, then the camp at dawn). Real seconds; a scene is a few seconds shorter than its
/// limit (checked on load) and the camera glides to each place first.
/// </summary>
/// <param name="ClueSeconds">Longest the clues scene keeps the camera (the plan: 10).</param>
/// <param name="ClueGlideSeconds">Glide of the camera to each place of the clues.</param>
/// <param name="ClueZoom">Zoom at the clues (a step of <c>camera.json</c>; the nearest is taken).</param>
/// <param name="ClueGateSeconds">The footprints at the gate: how long the camera stays.</param>
/// <param name="ClueShieldSeconds">The dropped shield: how long the camera stays (no such frame when no shield lies there).</param>
/// <param name="ClueCrowsSeconds">The crows flying off: how long the camera follows them.</param>
/// <param name="ClueFlightTiles">How far along the trail the camera looks at the crows, in tiles.</param>
/// <param name="FoundSeconds">Longest the camp-found scene keeps the screen (the plan: 15).</param>
/// <param name="FoundMapSeconds">The scout's way on the parchment map: how long it is drawn and held.</param>
/// <param name="FoundGlideSeconds">Glide of the camera to the camp.</param>
/// <param name="FoundCampSeconds">The camp at dawn: how long the camera stays.</param>
/// <param name="FoundZoom">Zoom at the camp.</param>
/// <param name="CampFoundLevel">The level of the word that a camp was found (0 chronicle, 1 herald, 2 letter, 3 scene).</param>
/// <param name="DuelSeconds">Step 4, wave 4.14 (A3-33): longest the duel scene in the chief's hall keeps the screen (the plan: 10).</param>
/// <param name="DuelGlideSeconds">Glide of the camera to the hall.</param>
/// <param name="DuelZoom">Zoom at the hall.</param>
public sealed record CinemaScenes(
    [property: Range(1.0, 10.0)] float ClueSeconds,
    [property: Range(0.1, 3.0)] float ClueGlideSeconds,
    [property: Range(0.5, 4.0)] float ClueZoom,
    [property: Range(0.2, 5.0)] float ClueGateSeconds,
    [property: Range(0.2, 5.0)] float ClueShieldSeconds,
    [property: Range(0.2, 5.0)] float ClueCrowsSeconds,
    [property: Range(1, 64)] int ClueFlightTiles,
    [property: Range(1.0, 15.0)] float FoundSeconds,
    [property: Range(1.0, 12.0)] float FoundMapSeconds,
    [property: Range(0.1, 4.0)] float FoundGlideSeconds,
    [property: Range(0.5, 10.0)] float FoundCampSeconds,
    [property: Range(0.5, 4.0)] float FoundZoom,
    [property: Range(0, 3)] int CampFoundLevel,
    [property: Range(1.0, 15.0)] float DuelSeconds = 10f,
    [property: Range(0.1, 4.0)] float DuelGlideSeconds = 1.2f,
    [property: Range(0.5, 4.0)] float DuelZoom = 3f)
{
    /// <summary>Real seconds of the clues scene: each place (glide and stay), then the way back of <paramref name="outSeconds"/>.</summary>
    public float ClueLength(bool shield, float outSeconds) =>
        ClueGlideSeconds + ClueGateSeconds + (shield ? ClueGlideSeconds + ClueShieldSeconds : 0f) + ClueGlideSeconds + ClueCrowsSeconds + outSeconds;

    /// <summary>Real seconds of the camp-found scene: the map, the glide to the camp, the stay, the way back of <paramref name="outSeconds"/>.</summary>
    public float FoundLength(float outSeconds) => FoundMapSeconds + FoundGlideSeconds + FoundCampSeconds + outSeconds;
}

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
