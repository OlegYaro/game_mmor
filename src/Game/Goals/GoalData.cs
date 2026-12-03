using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Goals;

// The goals panel and the settlement's alerts (wave 1a, docs/audit/03_plan.md §2.A): data/ui/goals.json, schema
// data/schema/ui_goals.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the
// schema and the tests read the data through it. Presentation, not content: the goals never change the simulation, so the file
// is not in the content hash (like data/ui/cinema.json, ADR 0019). The texts are in locale/strings.csv: goal.<id>.title,
// goal.<id>.why and goal.<id>.opens.

/// <summary>Which line of the goals panel a goal belongs to.</summary>
public enum GoalHorizon
{
    /// <summary>The next few minutes: the first steps, then what the settlement lacks right now.</summary>
    Short = 0,

    /// <summary>The economy's way to the next era (workshops, bread, iron, homes), then the plans of war when the army is ready.</summary>
    Medium = 1,

    /// <summary>
    /// The goal of the game: the next milestone of the party's goal, read from Core (wave 5b, <c>PartyRules</c>, ADR 0027); the data
    /// lists no goal of this line.
    /// </summary>
    Long = 2,
}

/// <summary>What a condition of a goal counts (all are read from the simulation, never changed).</summary>
public enum GoalConditionKind
{
    /// <summary>At least <see cref="GoalCondition.Count"/> of item <see cref="GoalCondition.Id"/> to spend (backpack and storages).</summary>
    Item = 0,

    /// <summary>At least <see cref="GoalCondition.Count"/> finished buildings of type <see cref="GoalCondition.Id"/>.</summary>
    Building = 1,

    /// <summary>At least <see cref="GoalCondition.Count"/> residents.</summary>
    Population = 2,

    /// <summary>The era <see cref="GoalCondition.Id"/> (or a later one) reached.</summary>
    Era = 3,

    /// <summary>At least <see cref="GoalCondition.Count"/> soldiers (guards and archers).</summary>
    Soldiers = 4,

    /// <summary>At least <see cref="GoalCondition.Count"/> free places in the houses (a newcomer needs one).</summary>
    FreePlaces = 5,

    /// <summary>The main storages' stacks in use below <see cref="GoalCondition.Count"/> permille (no storage counts as room).</summary>
    StorageBelow = 6,

    /// <summary>Food for at least <see cref="GoalCondition.Count"/> days (nobody eating counts as enough).</summary>
    FoodDays = 7,

    /// <summary>At least <see cref="GoalCondition.Count"/> workers assigned to the finished buildings of type <see cref="GoalCondition.Id"/> together.</summary>
    Workers = 11,

    /// <summary>
    /// The "want N" of trade <see cref="GoalCondition.Id"/> in the residents window at least <see cref="GoalCondition.Count"/>
    /// permille of the residents, at least one (wave 1b: without a want the newcomers stay laborers).
    /// </summary>
    Want = 12,

    /// <summary>
    /// Work places — slots of the finished buildings whose work trade <see cref="GoalCondition.Id"/> does — for every resident
    /// of that trade (wave 1b: farmers without a field slot only pick berries, and the bushes run out).
    /// </summary>
    Places = 13,

    /// <summary>Wave 3 (MOT-003): fewer buildings of type <see cref="GoalCondition.Id"/> than the era allows (none at the limit; no limit always holds).</summary>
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

    /// <summary>Wave 3: every finished workshop of type <see cref="GoalCondition.Id"/> has an order (a new one has none).</summary>
    Ordered = 18,

    /// <summary>
    /// Wave 3 (AO14): a soldier stands guard, or no raid ended within <see cref="GoalCondition.Count"/> days (step 2, wave 2.3a:
    /// advice only, the wanderers' fear is gone).
    /// </summary>
    Guarded = 19,

    /// <summary>
    /// Wave 5a (К32): the chief has reached level <see cref="GoalCondition.Count"/> (the fame gate of an era). No goal of the data uses it
    /// since the town hall dropped its fame gate (concept rework step 1, wave 1a, P-222); kept for a fame goal of a later scenario.
    /// </summary>
    HeroLevel = 20,

    /// <summary>
    /// Wave 5b: the next milestone of the party's goal (Core's <c>PartyRules</c>; the long line only, built by the board, never in the
    /// data); the count is what the milestone counts to.
    /// </summary>
    Milestone = 21,

    /// <summary>Wave 4b (Г8): the player knows at least <see cref="GoalCondition.Count"/> camps from the sight of a scout, the hero or a soldier (Core's intel).</summary>
    Scouted = 22,

    /// <summary>
    /// Wave 4b (Г8): at least <see cref="GoalCondition.Count"/> camps of level <see cref="GoalCondition.Level"/> or higher are plundered now, destroyed or
    /// subjugated (a step: a plunder counts while it lasts).
    /// </summary>
    CampTaken = 23,

    /// <summary>Wave 4b (Г8): the player knows the blueprint of the engine unit <see cref="GoalCondition.Id"/>.</summary>
    Blueprint = 24,

    /// <summary>Wave 4b (Г7): the Great Horde was beaten off (Core's <c>HordeRules</c>).</summary>
    HordeBeaten = 25,

    /// <summary>Wave 4b (Г7): the beaten Horde's stronghold is destroyed or subjugated (Core's <c>HordeRules</c>).</summary>
    StrongholdTaken = 26,

    // 27 was the town hall's charter chosen (cut in step 2, wave 2.2, CUT-26); the number stays free.

    /// <summary>
    /// Concept rework 1b (A1-32, the raid warning): no raid fights at the settlement, or its militia stands (or none can be called — the
    /// raid panel says why). The count is unused.
    /// </summary>
    Militia = 28,
}

/// <summary>One condition of a goal.</summary>
/// <param name="Kind">What it counts.</param>
/// <param name="Count">How many it needs (permille for <see cref="GoalConditionKind.StorageBelow"/> and <see cref="GoalConditionKind.Want"/>, days for <see cref="GoalConditionKind.FoodDays"/>).</param>
/// <param name="Id">The item, building, era, profession or engine unit id it names (only <see cref="GoalConditionKind.Item"/>, <see cref="GoalConditionKind.Building"/>, <see cref="GoalConditionKind.Era"/>, <see cref="GoalConditionKind.Workers"/>, <see cref="GoalConditionKind.Want"/>, <see cref="GoalConditionKind.Places"/>, <see cref="GoalConditionKind.Blueprint"/>).</param>
/// <param name="Level">
/// For <see cref="GoalConditionKind.Building"/>: only buildings at this level or higher count (town hall II for a town); for
/// <see cref="GoalConditionKind.CampTaken"/>: only camps of this level or higher (2: a war camp).
/// </param>
public sealed record GoalCondition(
    GoalConditionKind Kind,
    [property: Range(0, 1_000_000)] int Count,
    [property: RegularExpression(AudioJson.IdPattern)] string? Id = null,
    [property: Range(1, 10)] int Level = 1);

/// <summary>A goal: done when every condition holds.</summary>
/// <param name="Id">Id (also the text keys <c>goal.&lt;id&gt;.*</c>).</param>
/// <param name="Horizon">Its line of the panel.</param>
/// <param name="Conditions">What it needs (all of them).</param>
/// <param name="Reactive">
/// False: a step of a chain — done once, it stays done for the game; a later step of the same line done first marks it done too
/// (the player did it his own way; on the middle line only a later step of an era does, wave 1b of the concept rework). True: a short-line warning shown while its condition fails, after the first steps are done,
/// and as often as the condition fails again (a house when the places ran out, room in the storages, food).
/// </param>
/// <param name="When">
/// A reactive warning is shown only while every one of these holds too (a field must stand before its farmer is asked for). On a
/// step of the middle line it makes the step a plan («when you are ready», concept rework step 1, wave 1b, A1-32): shown in its place
/// only while every one of these holds (an army of six before the war camp), skipped otherwise; a plan is done only by its own
/// conditions — a later step does not mark it done and it marks no earlier step done.
/// </param>
public sealed record GoalDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    GoalHorizon Horizon,
    [property: MinLength(1)] IReadOnlyList<GoalCondition> Conditions,
    bool Reactive = false,
    IReadOnlyList<GoalCondition>? When = null);

/// <summary>When the settlement's own state is worth a word (the storage fill in the top bar and its toasts).</summary>
/// <param name="StorageWarnPermille">From this share of stacks in use the storage slot is amber and the "almost full" toast comes once.</param>
/// <param name="StorageFullPermille">At this share the slot is red and the "full" toast comes once.</param>
/// <param name="StorageRearmPermille">A toast comes again only after the fill fell below this share (no toast flicker at the line).</param>
/// <param name="StorageToastGapSeconds">Fewest real seconds between two storage toasts, whatever happens.</param>
public sealed record GoalAlerts(
    [property: Range(1, 1000)] int StorageWarnPermille,
    [property: Range(1, 1000)] int StorageFullPermille,
    [property: Range(0, 1000)] int StorageRearmPermille,
    [property: Range(0, 3600)] double StorageToastGapSeconds);

/// <summary>The file <c>data/ui/goals.json</c>.</summary>
/// <param name="Alerts">The storage thresholds.</param>
/// <param name="Goals">Every goal of the short and middle lines, each line in its order (the goal of the game is Core's, wave 5b).</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record GoalsFile(
    GoalAlerts Alerts,
    [property: MinLength(1)] IReadOnlyList<GoalDef> Goals,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "goals.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_goals.schema.json";

    /// <summary>The goals of <paramref name="horizon"/> in file order.</summary>
    public IEnumerable<GoalDef> Of(GoalHorizon horizon) => Goals.Where(g => g.Horizon == horizon);

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static GoalsFile Parse(string json)
    {
        GoalsFile file = AudioJson.Read<GoalsFile>(json, FileName);
        AudioJson.Require(file.Goals.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count() == file.Goals.Count, "goals: an id is listed twice.");
        foreach (GoalDef goal in file.Goals)
        {
            AudioJson.Require(goal.Horizon != GoalHorizon.Long, $"goals: '{goal.Id}' is on the long line, which is the party's goal of the simulation.");
            AudioJson.Require(!goal.Reactive || goal.Horizon == GoalHorizon.Short, $"goals: '{goal.Id}' is reactive but not on the short line.");
            AudioJson.Require(goal.When is null || goal.Reactive || goal.Horizon == GoalHorizon.Medium,
                $"goals: '{goal.Id}' has 'when' but is neither a reactive warning nor a plan of the middle line.");
            foreach (GoalCondition c in goal.Conditions.Concat(goal.When ?? []))
            {
                bool named = c.Kind is GoalConditionKind.Item or GoalConditionKind.Building or GoalConditionKind.Era or GoalConditionKind.Workers or GoalConditionKind.Want or GoalConditionKind.Places
                    or GoalConditionKind.BelowLimit or GoalConditionKind.Ordered or GoalConditionKind.Blueprint;
                AudioJson.Require(named == !string.IsNullOrEmpty(c.Id), $"goals: a '{c.Kind}' condition of '{goal.Id}' {(named ? "needs" : "takes no")} id.");
                AudioJson.Require(c.Level == 1 || c.Kind is GoalConditionKind.Building or GoalConditionKind.CampTaken,
                    $"goals: only a building or a camp condition of '{goal.Id}' takes a level.");
                AudioJson.Require(c.Kind != GoalConditionKind.Milestone, $"goals: '{goal.Id}' counts a milestone, which only the party's line does.");
            }
        }

        GoalAlerts a = file.Alerts;
        AudioJson.Require(a.StorageRearmPermille < a.StorageWarnPermille && a.StorageWarnPermille <= a.StorageFullPermille,
            "goals: the storage thresholds must rise: rearm < warn <= full.");
        return file;
    }
}
