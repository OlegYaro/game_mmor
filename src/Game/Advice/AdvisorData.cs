using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Advice;

// The advisor «Что мешает?» and the settlement's alerts (step 2 wave 2.5, STEP2-PLAN row 24, UX-13; before it the goals panel of wave
// 1a): data/ui/advisor.json, schema data/schema/ui_advisor.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles
// this file to write the schema and the tests read the data through it. Presentation, not content: the advisor never changes the
// simulation, so the file is not in the content hash (like data/ui/cinema.json, ADR 0019). The texts are in locale/strings.csv:
// goal.<id>.title, goal.<id>.why and goal.<id>.opens (the keys of the goals panel, kept so the translations stay).

/// <summary>What a condition of a problem or a step counts (all are read from the simulation, never changed).</summary>
public enum AdviceConditionKind
{
    /// <summary>At least <see cref="AdviceCondition.Count"/> of item <see cref="AdviceCondition.Id"/> to spend (backpack and storages).</summary>
    Item = 0,

    /// <summary>At least <see cref="AdviceCondition.Count"/> finished buildings of type <see cref="AdviceCondition.Id"/>.</summary>
    Building = 1,

    /// <summary>At least <see cref="AdviceCondition.Count"/> residents.</summary>
    Population = 2,

    /// <summary>The era <see cref="AdviceCondition.Id"/> (or a later one) reached.</summary>
    Era = 3,

    /// <summary>At least <see cref="AdviceCondition.Count"/> soldiers (guards and archers).</summary>
    Soldiers = 4,

    /// <summary>At least <see cref="AdviceCondition.Count"/> free places in the houses (a newcomer needs one).</summary>
    FreePlaces = 5,

    /// <summary>The main storages' fill in units below <see cref="AdviceCondition.Count"/> permille (no storage counts as room).</summary>
    StorageBelow = 6,

    /// <summary>Food for at least <see cref="AdviceCondition.Count"/> days (nobody eating counts as enough).</summary>
    FoodDays = 7,

    /// <summary>At least <see cref="AdviceCondition.Count"/> workers assigned to the finished buildings of type <see cref="AdviceCondition.Id"/> together.</summary>
    Workers = 11,

    /// <summary>
    /// Work places — slots of the finished buildings whose work trade <see cref="AdviceCondition.Id"/> does — for every resident
    /// of that trade (wave 1b: farmers without a field slot only pick berries, and the bushes run out).
    /// </summary>
    Places = 13,

    /// <summary>Wave 3 (MOT-003): fewer buildings of type <see cref="AdviceCondition.Id"/> than the era allows (none at the limit; no limit always holds).</summary>
    BelowLimit = 14,

    /// <summary>
    /// Wave 3 (AL9): in a season with harvest the staffed fields and bakeries feed everyone with one more mouth (step 2, wave 2.3a:
    /// advice only, no gate of the newcomers).
    /// </summary>
    Harvest = 15,

    /// <summary>Wave 3 (К15): firewood for the coming (or this) winter in the storages, and the houses are not cold.</summary>
    Firewood = 16,

    /// <summary>Wave 3 (К15): food for the coming (or this) winter's days without harvest in the storages.</summary>
    WinterFood = 17,

    /// <summary>
    /// Wave 3 (AO14): a soldier stands guard, or no raid ended within <see cref="AdviceCondition.Count"/> days (step 2, wave 2.3a:
    /// advice only, the wanderers' fear is gone).
    /// </summary>
    Guarded = 19,

    // 20 (the chief's level), 21 (the party's milestone), 25 (the Horde beaten) and 26 (the stronghold taken) were the goals panel's;
    // the arc of Core counts the last two now (step 2 wave 2.5). The numbers stay free.

    /// <summary>Wave 4b (Г8): the player knows at least <see cref="AdviceCondition.Count"/> camps from the sight of a scout, the hero or a soldier (Core's intel).</summary>
    Scouted = 22,

    /// <summary>
    /// Wave 4b (Г8): at least <see cref="AdviceCondition.Count"/> camps of level <see cref="AdviceCondition.Level"/> or higher are plundered now, destroyed or
    /// subjugated (a step: a plunder counts while it lasts).
    /// </summary>
    CampTaken = 23,

    /// <summary>Wave 4b (Г8): the player knows the blueprint of the engine unit <see cref="AdviceCondition.Id"/>.</summary>
    Blueprint = 24,

    // 27 was the town hall's charter chosen (cut in step 2, wave 2.2, CUT-26); the number stays free.

    /// <summary>
    /// Concept rework 1b (A1-32, the raid warning): no raid fights at the settlement, or its militia stands (or none can be called — the
    /// raid panel says why). The count is unused.
    /// </summary>
    Militia = 28,

    /// <summary>
    /// Step 2 wave 2.5: at least <see cref="AdviceCondition.Count"/> residents of the gathering trade <see cref="AdviceCondition.Id"/>, or fewer
    /// residents than the trade's <c>perResidents</c> of <c>data/balance/labor.json</c> (the trade is not wanted yet). A trade with a floor of
    /// free laborers (<c>minLaborers</c>) takes a laborer only while more than the floor stay free after the farmers: with every hand busy
    /// it gets nobody until a newcomer comes.
    /// </summary>
    Trade = 29,

    /// <summary>
    /// Step 2 wave 2.5: no announced raid (warned, gathering or marching, not on the map yet) is on its way to the settlement while
    /// the alarm is off. The count is unused.
    /// </summary>
    EnemyNear = 30,

    // 31 was «the harvest covers the need» (a draft of step 2 wave 2.5); the number stays free.

    /// <summary>
    /// Step 2 wave 2.5: the stock of stock limit <see cref="AdviceCondition.Id"/> is short — below the share of its «держать N» at which
    /// Core wants half as many again of its trade (<c>Wants.ShortFillPermille</c>). The count is unused. A trade without its people is a
    /// problem only while its goods are short.
    /// </summary>
    StockShort = 32,

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): the town's prosperity (Core's <c>Prosperity</c>) reaches what the next level of the settlement's center
    /// asks for — or holds while that level asks for none, or while another of its requirements (the residents) still fails, so the problem
    /// stands only when prosperity alone keeps the town hall back. The count is unused.
    /// </summary>
    Prosperity = 33,

    /// <summary>
    /// Step 3a, wave 3а.3б (AX14): a campaign of the default fighters (Core's <c>CampaignRules.DefaultFighters</c>) against at least one
    /// camp of the evil races the player knows (scouted, not destroyed nor subjugated) is told at least the strength
    /// <see cref="AdviceCondition.Count"/> in words — Core's <c>StrengthBand</c>, the camp card's «Силы: …» (0 «безнадёжно», 1 «опасно»,
    /// 2 «равные силы», 3 «перевес»). No known camp fails it. In a plan's <c>when</c>: the war camp is offered as the next step only
    /// to an army that can take it.
    /// </summary>
    ArmyStrength = 34,

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17): at least <see cref="AdviceCondition.Count"/> forward stands of the evil races stand where the player knows them (Core's
    /// <c>StandRules.Found</c>: seen, or scouted). In a plan's <c>when</c>: the stand is offered to burn once it is found.
    /// </summary>
    StandFound = 35,

    /// <summary>Step 3b, wave 3б.9: the player plundered or burnt at least <see cref="AdviceCondition.Count"/> stands (Core's <c>StandRules.Taken</c>).</summary>
    StandTaken = 36,

    /// <summary>
    /// Step 3b, wave 3б.11 (A2-19): no more than <see cref="AdviceCondition.Count"/> residents are held by a raid's camp (Core's
    /// <c>AbductionRules.HeldAt</c>; one still in a raider's hands on the map is the fight's, not the search's). As a problem with <c>count</c> 0: «a
    /// resident is carried off — find where they hold him».
    /// </summary>
    Abducted = 37,

    /// <summary>
    /// Step 4, wave 4.3 (A2-28, the first raid's lesson): at least <see cref="AdviceCondition.Count"/> soldiers (guards and archers), or a militia stands
    /// at the posts.
    /// </summary>
    Defenders = 38,

    /// <summary>Step 4, wave 4.3 (A2-28): the bell rings — the alarm is on (the watchman's word raises it). The count is unused.</summary>
    Bell = 39,

    /// <summary>
    /// Step 4, wave 4.3 (A2-28): at least <see cref="AdviceCondition.Count"/> finished buildings of type <see cref="AdviceCondition.Id"/> stand inside the
    /// player's fortifications (Core's <c>Enclosure.Walled</c>; not in the «посад»). No ring closed fails it.
    /// </summary>
    Walled = 40,
}

/// <summary>What the «Исправить» button of a problem does (<see cref="AdvisorFixes"/>).</summary>
public enum FixKind
{
    /// <summary>The hero gathers item <see cref="AdviceFix.Id"/> (the button selects him and says where to right-click).</summary>
    Gather = 0,

    /// <summary>Places a building of type <see cref="AdviceFix.Id"/> (the button opens its placement; at the era's limit it upgrades one instead).</summary>
    Build = 1,

    /// <summary>Upgrades the lowest-level finished building of type <see cref="AdviceFix.Id"/> that can go up.</summary>
    Upgrade = 2,

    /// <summary>
    /// One more worker at the first finished building of type <see cref="AdviceFix.Id"/> with a free slot (with every slot taken, or
    /// none standing, another one is placed).
    /// </summary>
    Staff = 3,

    /// <summary>Calls the militia of the raid at the settlement.</summary>
    Militia = 4,

    /// <summary>Rings the bell: the alarm goes on.</summary>
    Alarm = 5,

    /// <summary>
    /// Recruits a soldier at the garrison building <see cref="AdviceFix.Id"/> (the barracks) when a weapon is stored, else what is
    /// missing for it: the barracks, the forge.
    /// </summary>
    Soldier = 6,

    /// <summary>
    /// Raises the «держать N» of stock limit <see cref="AdviceFix.Id"/> to cover what the problem's condition asks; when it covers it
    /// already but nobody gathers its goods, the hero gathers the limit's first item.
    /// </summary>
    Hold = 7,

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09): what lifts prosperity most simply now (<see cref="AdvisorFixes.LiftProsperity"/>): the first building of
    /// the prosperity's lifts the town lacks (the well first), a road from a house without one to the center, the next lifts. Takes no id.
    /// </summary>
    Prosperity = 8,

    /// <summary>Step 3b, wave 3б.11 (A2-19): opens the board of the clues (the search for a camp). Takes no id.</summary>
    Search = 9,
}

/// <summary>One condition of a problem or a step.</summary>
/// <param name="Kind">What it counts.</param>
/// <param name="Count">How many it needs (permille for <see cref="AdviceConditionKind.StorageBelow"/>, days for <see cref="AdviceConditionKind.FoodDays"/>).</param>
/// <param name="Id">
/// The item, building, era, profession or engine unit id it names (only <see cref="AdviceConditionKind.Item"/>, <see cref="AdviceConditionKind.Building"/>,
/// <see cref="AdviceConditionKind.Era"/>, <see cref="AdviceConditionKind.Workers"/>, <see cref="AdviceConditionKind.Places"/>, <see cref="AdviceConditionKind.BelowLimit"/>,
/// <see cref="AdviceConditionKind.Blueprint"/>, <see cref="AdviceConditionKind.Trade"/>).
/// </param>
/// <param name="Level">
/// For <see cref="AdviceConditionKind.Building"/>: only buildings at this level or higher count (town hall II for a town); for
/// <see cref="AdviceConditionKind.CampTaken"/>: only camps of this level or higher (2: a war camp).
/// </param>
public sealed record AdviceCondition(
    AdviceConditionKind Kind,
    [property: Range(0, 1_000_000)] int Count,
    [property: RegularExpression(AudioJson.IdPattern)] string? Id = null,
    [property: Range(1, 10)] int Level = 1);

/// <summary>The fix of a problem: what its «Исправить» button does.</summary>
/// <param name="Kind">The kind of the fix.</param>
/// <param name="Id">The item, building or stock limit it names (none for <see cref="FixKind.Militia"/> and <see cref="FixKind.Alarm"/>).</param>
public sealed record AdviceFix(FixKind Kind, [property: RegularExpression(AudioJson.IdPattern)] string? Id = null);

/// <summary>A problem «что мешает»: shown while one of its conditions fails, with its fix.</summary>
/// <param name="Id">Id (also the text keys <c>goal.&lt;id&gt;.*</c>).</param>
/// <param name="Conditions">What it needs (all of them); the problem stands while one fails.</param>
/// <param name="Fix">What the «Исправить» button does.</param>
/// <param name="Once">
/// True: a problem of the prologue (the first steps of the old short line). Done once, it stays done for the game; a later prologue
/// problem done first marks it done too (the player did it his own way). The prologue problems head the list, before every other one.
/// False: a problem shown as often as its conditions fail again (a house when the places ran out, room in the storages, food).
/// </param>
/// <param name="When">It is a problem only while every one of these holds too (a field must stand before its farmer is asked for).</param>
public sealed record ProblemDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    [property: MinLength(1)] IReadOnlyList<AdviceCondition> Conditions,
    AdviceFix Fix,
    bool Once = false,
    IReadOnlyList<AdviceCondition>? When = null);

/// <summary>A step of the way (the economy's ladder to the next era and, with <see cref="When"/>, the plans of war).</summary>
/// <param name="Id">Id (also the text keys <c>goal.&lt;id&gt;.*</c>).</param>
/// <param name="Conditions">What it needs (all of them).</param>
/// <param name="When">
/// Makes the step a plan («when you are ready», concept rework step 1, wave 1b, A1-32): shown in its place only while every one of these
/// holds (an army of six before the war camp), skipped otherwise; a plan is done only by its own conditions — a later step does not
/// mark it done and it marks no earlier step done. A plain step is done once for the game; only a later step of an era reached marks
/// the steps before it done.
/// </param>
public sealed record StepDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    [property: MinLength(1)] IReadOnlyList<AdviceCondition> Conditions,
    IReadOnlyList<AdviceCondition>? When = null);

/// <summary>When the settlement's own state is worth a word (the storage fill in the top bar and its toasts).</summary>
/// <param name="StorageWarnPermille">
/// From this share of the storages' capacity in units (step 2 wave 2.3г: 90 %) the storage slot and a storage's card are amber and
/// the "almost full" toast comes once.
/// </param>
/// <param name="StorageFullPermille">At this share the slot is red and the "full" toast comes once.</param>
/// <param name="StorageRearmPermille">A toast comes again only after the fill fell below this share (no toast flicker at the line).</param>
/// <param name="StorageToastGapSeconds">Fewest real seconds between two storage toasts, whatever happens.</param>
public sealed record AdvisorAlerts(
    [property: Range(1, 1000)] int StorageWarnPermille,
    [property: Range(1, 1000)] int StorageFullPermille,
    [property: Range(0, 1000)] int StorageRearmPermille,
    [property: Range(0, 3600)] double StorageToastGapSeconds);

/// <summary>One tick of the first raid's lesson (step 4, wave 4.3, A2-28): its text is <c>goal.first_raid.&lt;id&gt;</c>.</summary>
/// <param name="Id">Id of the tick.</param>
/// <param name="Condition">What ticks it.</param>
public sealed record LessonTickDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    AdviceCondition Condition);

/// <summary>
/// The first raid's lesson (step 4, wave 4.3, A2-28, owner's decision Р15): from the hunter's rumour until the first raid on the player ends, the goals'
/// column and the raid's banner show these ticks — what to do before the thieves come. Advice only: no problem of the list, so the novice's measure
/// stays as it was.
/// </summary>
/// <param name="Ticks">The ticks in their order.</param>
public sealed record FirstRaidLessonDef([property: MinLength(1)] IReadOnlyList<LessonTickDef> Ticks);

/// <summary>The file <c>data/ui/advisor.json</c>.</summary>
/// <param name="Alerts">The storage thresholds.</param>
/// <param name="Problems">The problems in priority order: the prologue's first, then the others.</param>
/// <param name="Steps">The way in order (the arc's milestones are Core's, <c>PartyRules</c>).</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
/// <param name="FirstRaid">Step 4, wave 4.3 (A2-28): the ticks of the first raid's lesson; none: no lesson's ticks.</param>
public sealed record AdvisorFile(
    AdvisorAlerts Alerts,
    [property: MinLength(1)] IReadOnlyList<ProblemDef> Problems,
    [property: MinLength(1)] IReadOnlyList<StepDef> Steps,
    [property: JsonPropertyName("$schema")] string? Schema = null,
    FirstRaidLessonDef? FirstRaid = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "advisor.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_advisor.schema.json";

    /// <summary>True for a condition kind that names an id.</summary>
    public static bool IsNamed(AdviceConditionKind kind) => kind is AdviceConditionKind.Item or AdviceConditionKind.Building or AdviceConditionKind.Era
        or AdviceConditionKind.Workers or AdviceConditionKind.Places or AdviceConditionKind.BelowLimit or AdviceConditionKind.Blueprint or AdviceConditionKind.Trade
        or AdviceConditionKind.StockShort or AdviceConditionKind.Walled;

    /// <summary>True for a fix kind that names an id (an item, a building or a stock limit).</summary>
    public static bool IsNamed(FixKind kind) => kind is not (FixKind.Militia or FixKind.Alarm or FixKind.Prosperity or FixKind.Search);

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static AdvisorFile Parse(string json)
    {
        AdvisorFile file = AudioJson.Read<AdvisorFile>(json, FileName);
        string[] ids = [.. file.Problems.Select(p => p.Id), .. file.Steps.Select(s => s.Id)];
        AudioJson.Require(ids.Distinct(StringComparer.Ordinal).Count() == ids.Length, "advisor: an id is listed twice.");
        bool others = false;
        foreach (ProblemDef problem in file.Problems)
        {
            AudioJson.Require(problem.Fix is not null, $"advisor: the problem '{problem.Id}' has no fix.");
            AudioJson.Require(IsNamed(problem.Fix!.Kind) == !string.IsNullOrEmpty(problem.Fix.Id),
                $"advisor: the fix '{problem.Fix.Kind}' of '{problem.Id}' {(IsNamed(problem.Fix.Kind) ? "needs" : "takes no")} id.");
            AudioJson.Require(!problem.Once || !others, $"advisor: the prologue problem '{problem.Id}' comes after a problem that is not of the prologue.");
            AudioJson.Require(!problem.Once || problem.When is null, $"advisor: the prologue problem '{problem.Id}' has a 'when'.");
            others |= !problem.Once;
            CheckConditions(problem.Id, [.. problem.Conditions, .. problem.When ?? []]);
        }

        foreach (StepDef step in file.Steps)
        {
            CheckConditions(step.Id, [.. step.Conditions, .. step.When ?? []]);
        }

        if (file.FirstRaid is { } lesson)
        {
            AudioJson.Require(lesson.Ticks.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() == lesson.Ticks.Count, "advisor: a tick of the first raid is listed twice.");
            foreach (LessonTickDef tick in lesson.Ticks)
            {
                AudioJson.Require(tick.Condition is not null, $"advisor: the tick '{tick.Id}' of the first raid has no condition.");
                CheckConditions("first_raid." + tick.Id, [tick.Condition!]);
            }
        }

        AdvisorAlerts a = file.Alerts;
        AudioJson.Require(a.StorageRearmPermille < a.StorageWarnPermille && a.StorageWarnPermille <= a.StorageFullPermille,
            "advisor: the storage thresholds must rise: rearm < warn <= full.");
        return file;
    }

    private static void CheckConditions(string owner, IEnumerable<AdviceCondition> conditions)
    {
        foreach (AdviceCondition c in conditions)
        {
            bool named = IsNamed(c.Kind);
            AudioJson.Require(named == !string.IsNullOrEmpty(c.Id), $"advisor: a '{c.Kind}' condition of '{owner}' {(named ? "needs" : "takes no")} id.");
            AudioJson.Require(c.Level == 1 || c.Kind is AdviceConditionKind.Building or AdviceConditionKind.CampTaken,
                $"advisor: only a building or a camp condition of '{owner}' takes a level.");
            AudioJson.Require(c.Kind != AdviceConditionKind.ArmyStrength || c.Count <= (int)Core.Raids.StrengthBand.Advantage,
                $"advisor: the army_strength condition of '{owner}' counts a strength band 0..{(int)Core.Raids.StrengthBand.Advantage}.");
        }
    }
}
