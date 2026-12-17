using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Core.WorldGen;

namespace Core.Content;

/// <summary>Names of the twelve skills (GDD section 7); the pattern is also emitted into the JSON schemas.</summary>
public static class SkillNames
{
    /// <summary>Pattern of a skill name.</summary>
    public const string Pattern =
        "^(construction|mining|farming|hunting|cooking|crafting|smithing|medicine|trading|knowledge|melee|shooting)$";

    /// <summary>The twelve skills in <see cref="Pattern"/> order; a resident's skill index is the position here.</summary>
    public static IReadOnlyList<string> All { get; } =
        ["construction", "mining", "farming", "hunting", "cooking", "crafting", "smithing", "medicine", "trading", "knowledge", "melee", "shooting"];
}

/// <summary>
/// An era of the settlement, <c>data/eras/*.json</c> (FR-BUILD-13, P-14). The era follows from the settlement
/// population; the eras together must cover every population from 1 up without gaps or overlaps.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Order">Position of the era, starting at 1 with no gaps; requirements compare eras by it.</param>
/// <param name="MinPopulation">Smallest population in this era.</param>
/// <param name="MaxPopulation">Largest population in this era; null (no upper bound) only for the last era.</param>
/// <param name="TerritoryRadius">Radius of the settlement territory in tiles.</param>
/// <param name="PopulationCap">
/// Wave 5a (К9, SIM-015, MOT-004: the era is a gate): no wanderer comes, no captive joins and nobody is hired while the
/// settlement has this many residents in this era (the center of the next era lifts it); null: no cap. Soldiers count.
/// </param>
public sealed record EraDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 16)] int Order,
    [property: Range(1, 1000000)] int MinPopulation,
    [property: Range(1, 1000000)] int? MaxPopulation,
    [property: Range(1, 4096)] int TerritoryRadius,
    [property: Range(1, 1000000)] [property: Description("Wave 5a: most residents the settlement grows to in this era (null: no cap).")] int? PopulationCap = null) : IContentDef
{
    /// <summary>
    /// Checks that the eras are numbered 1..N and tile the population line: the first starts at 1, each next one
    /// starts right after the previous one ends, and only the last has no upper bound.
    /// </summary>
    /// <returns>(index in <paramref name="eras"/>, JSON path below the definition, message) per problem.</returns>
    public static IEnumerable<(int Index, string Path, string Message)> CheckCoverage(IReadOnlyList<EraDef> eras)
    {
        ArgumentNullException.ThrowIfNull(eras);
        List<(EraDef Era, int Index)> sorted = eras.Select((e, i) => (e, i)).OrderBy(x => x.e.Order).ThenBy(x => x.i).ToList();
        for (int i = 0; i < sorted.Count; i++)
        {
            (EraDef era, int index) = sorted[i];
            if (era.Order != i + 1)
            {
                yield return (index, "order", $"Era '{era.Id}' has order {era.Order}; eras must be numbered 1..{sorted.Count} without gaps or repeats.");
            }

            if (era.MaxPopulation is { } max && max < era.MinPopulation)
            {
                yield return (index, "maxPopulation", $"Era '{era.Id}' has maxPopulation below minPopulation.");
            }

            if (i == 0 && era.MinPopulation != 1)
            {
                yield return (index, "minPopulation", $"First era '{era.Id}' must start at population 1.");
            }

            if (i == sorted.Count - 1)
            {
                if (era.MaxPopulation is not null)
                {
                    yield return (index, "maxPopulation", $"Last era '{era.Id}' must have no upper population bound (null).");
                }
            }
            else
            {
                EraDef next = sorted[i + 1].Era;
                if (era.MaxPopulation is null)
                {
                    yield return (index, "maxPopulation", $"Era '{era.Id}' is not the last, so it needs an upper population bound.");
                }
                else if (next.MinPopulation != era.MaxPopulation + 1)
                {
                    yield return (sorted[i + 1].Index, "minPopulation",
                        $"Era '{next.Id}' must start at population {era.MaxPopulation + 1}, right after '{era.Id}' ends (gap or overlap).");
                }
            }
        }
    }
}

/// <summary>
/// A playable or hostile race, <c>data/races/*.json</c> (ROADMAP "what to build into the MVP", item 1): a new race is
/// a new data file, not code. Every race is an AI faction (ADR 0014 a): its faction id is its position among the races
/// ordered by id, plus 1 (0 is the player), so the id <c>player</c> is not allowed.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Side"><c>good</c> or <c>evil</c>.</param>
/// <param name="StartRelation">Starting relation of the player to this race faction, -100..100 (P-18).</param>
/// <param name="Biome">Land biome the race settles in.</param>
/// <param name="StartTechnologies">Technology tags the faction knows at the start. Hard-coded tags under the MVP; the v1 technology tree will replace them.</param>
/// <param name="SettlementBuildings">Ids of buildings the faction settlement starts with (checked against the building definitions).</param>
/// <param name="Army">The army table: units with weights and the first settlement level that fields them (M4).</param>
/// <param name="SettlementLevels">The levels of the race's settlements on the strategic layer, by the day they are reached (M4, A10).</param>
/// <param name="MaxSettlements">How many of the generated settlement sites nearest to the start become this faction's settlements.</param>
/// <param name="Raids">True when the faction gathers anger and raids the player on its own (evil races, P-17).</param>
/// <param name="Retaliates">True when the faction answers a destroyed settlement with a retaliation (e2).</param>
/// <param name="TechOrder">Wave 4a (Б16): the technologies the race's settlements learn, each with its price in craft points, the level that opens it and the intelligence signals that raise its weight.</param>
/// <param name="CampBudgetPermille">Wave 4a (Г6): share of the settlement's daily treasury that becomes points, in thousandths.</param>
/// <param name="GrowthPermille">Wave 4a (Г6): the part of that treasury that becomes growth points, in thousandths.</param>
/// <param name="CraftPermille">Wave 4a (Б16, Г6): the part of that treasury that becomes craft points, in thousandths.</param>
/// <param name="MightGrowthCapPerDay">Wave 4a (Г6): most growth points the might of events adds in a day.</param>
public sealed record RaceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression("^(good|evil)$")] string Side,
    [property: Range(-100, 100)] int StartRelation,
    [property: RegularExpression(BiomeNames.LandPattern)] string Biome,
    [property: Description("Technology tags the faction knows at the start. Hard-coded per faction under the MVP (human: none, orc: siege_ladders); the v1 technology tree replaces them.")]
    IReadOnlyList<string> StartTechnologies,
    [property: Description("Ids of buildings the faction settlement starts with; each must be a building definition.")]
    IReadOnlyList<string> SettlementBuildings,
    [property: Description("The army table: unit id, weight and the first settlement level (1 = the first) that fields it. Provisional.")]
    IReadOnlyList<ArmyEntryDef> Army,
    [property: Description("Settlement levels by the day they are reached: population, garrison (raid points), its daily regrowth, treasury per day, extra technologies. The first starts on day 0. Provisional.")]
    IReadOnlyList<SettlementLevelDef> SettlementLevels,
    [property: Range(0, 24)] [property: Description("How many generated settlement sites nearest to the start become this faction's settlements (provisional).")]
    int MaxSettlements,
    [property: Description("True when the faction gathers anger and raids on its own (evil races); good races only retaliate (P-17).")]
    bool Raids,
    [property: Description("True when the faction sends a retaliation after one of its settlements is destroyed (e2).")]
    bool Retaliates,
    [property: Description("Wave 4a (Б16, 03_combat_design §8.1): the order a faction's settlements learn technologies in, with the points each costs and the scouting signals that raise its weight; omitted: none.")]
    IReadOnlyList<TechOrderDef>? TechOrder = null,
    [property: Range(0, 10000)]
    [property: Description("Wave 4a (Г6, 05_progression §4.2): the share of a settlement's treasuryPerDay it turns into points every day, in thousandths (900: nine tenths); growth and craft shares divide it. 0: the settlement does not grow by itself.")]
    int CampBudgetPermille = 0,
    [property: Range(0, 10000)]
    [property: Description("Wave 4a (Г6): the part of treasuryPerDay that becomes growth points, in thousandths (500); with craftPermille it does not exceed campBudgetPermille.")]
    int GrowthPermille = 0,
    [property: Range(0, 10000)]
    [property: Description("Wave 4a (Б16, Г6): the part of treasuryPerDay that becomes craft points for technologies, in thousandths (400).")]
    int CraftPermille = 0,
    [property: Range(0, 100000)]
    [property: Description("Wave 4a (Г6, крит. М10): most growth points the might of events (successful raids, captives, tribute) adds in one day (20). 0: no cap is read.")]
    int MightGrowthCapPerDay = 0,
    [property: Description("Concept rework step 1 (A2-15): the clans the race's camps are named after (ids: a capital Latin letter and 2 to 11 lowercase ones; the words are the locale's clan.<id>.name). Omitted: the camps have no names.")]
    IReadOnlyList<string>? Clans = null,
    [property: Description("Concept rework step 1 (A2-15): the chiefs of those clans (ids like the clans'; the words are the locale's clan.chief.<id>). Omitted: the camps have no names.")]
    IReadOnlyList<string>? Chiefs = null) : IContentDef
{
    /// <summary>The technology orders of <see cref="TechOrder"/>, never null.</summary>
    [JsonIgnore]
    public IReadOnlyList<TechOrderDef> TechOrderList => TechOrder ?? [];

    /// <summary>The clans of <see cref="Clans"/>, never null.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> ClanList => Clans ?? [];

    /// <summary>The chiefs of <see cref="Chiefs"/>, never null.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> ChiefList => Chiefs ?? [];

    /// <summary>The reserved name of the player's faction; no race may use it.</summary>
    public const string PlayerFactionName = "player";

    /// <summary>The <see cref="Side"/> of the races that raid and never trade.</summary>
    public const string EvilSide = "evil";

    /// <summary>Index (0-based) of the level with id <paramref name="level"/>, or -1.</summary>
    public int LevelIndexOf(string level)
    {
        for (int i = 0; i < SettlementLevels.Count; i++)
        {
            if (string.Equals(SettlementLevels[i].Id, level, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Iteration 2 (Б6, T4): the technologies a settlement of this race knows at level index <paramref name="levelIndex"/> (0-based,
    /// as <see cref="LevelIndexOf"/>): the <see cref="StartTechnologies"/>, then those of every level up to it, each once, in that order.
    /// A negative index gives the start technologies only; an index past the last level gives all.
    /// </summary>
    public IReadOnlyList<string> TechnologiesAt(int levelIndex)
    {
        List<string> known = [];
        foreach (string technology in StartTechnologies)
        {
            AddOnce(known, technology);
        }

        for (int i = 0; i <= levelIndex && i < SettlementLevels.Count; i++)
        {
            foreach (string technology in SettlementLevels[i].Technologies)
            {
                AddOnce(known, technology);
            }
        }

        return known;

        static void AddOnce(List<string> known, string technology)
        {
            if (!known.Contains(technology, StringComparer.Ordinal))
            {
                known.Add(technology);
            }
        }
    }

    /// <summary>True when a settlement of this race at level index <paramref name="levelIndex"/> knows <paramref name="technology"/> (<see cref="TechnologiesAt"/>).</summary>
    public bool Knows(int levelIndex, string technology) => TechnologiesAt(levelIndex).Contains(technology, StringComparer.Ordinal);

    /// <summary>Checks the reserved id, the level order (first on day 0, then later days, unique ids) and the army's levels.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (string.Equals(Id, PlayerFactionName, StringComparison.Ordinal))
        {
            yield return ("id", $"'{PlayerFactionName}' is the player's faction; a race cannot use it.");
        }

        // Concept rework step 1 (A2-15): the names of the clans and their chiefs come in pairs of lists of unique ids.
        if ((ClanList.Count == 0) != (ChiefList.Count == 0))
        {
            yield return ("clans", $"Race '{Id}' needs both clans and chiefs, or neither.");
        }

        foreach ((string path, IReadOnlyList<string> names) in new[] { ("clans", ClanList), ("chiefs", ChiefList) })
        {
            for (int i = 0; i < names.Count; i++)
            {
                if (names[i] is null || !System.Text.RegularExpressions.Regex.IsMatch(names[i], NameListDef.NamePattern) || names.Take(i).Contains(names[i], StringComparer.Ordinal))
                {
                    yield return ($"{path}[{i}]", $"'{names[i]}' must be a unique id: a capital Latin letter and 2 to 11 lowercase ones.");
                }
            }
        }

        if (SettlementLevels.Count == 0)
        {
            yield return ("settlementLevels", $"Race '{Id}' needs at least one settlement level.");
        }

        for (int i = 0; i < SettlementLevels.Count; i++)
        {
            SettlementLevelDef level = SettlementLevels[i];
            if (i == 0 ? level.FromDay != 0 : level.FromDay <= SettlementLevels[i - 1].FromDay)
            {
                yield return ($"settlementLevels[{i}].fromDay", $"Race '{Id}': the first level starts on day 0, each next one on a later day.");
            }

            // Wave 2: the might of the events reaches the levels in order, the first needs none.
            if (i == 0 ? level.Might != 0 : level.Might <= SettlementLevels[i - 1].Might)
            {
                yield return ($"settlementLevels[{i}].might", $"Race '{Id}': the first level needs no might, each next one more than the one before.");
            }

            if (LevelIndexOf(level.Id) != i)
            {
                yield return ($"settlementLevels[{i}].id", $"Race '{Id}' has two levels '{level.Id}'.");
            }

            for (int t = 0; t < level.Technologies.Count; t++)
            {
                if (!ContentId.IsValid(level.Technologies[t]))
                {
                    yield return ($"settlementLevels[{i}].technologies[{t}]", $"Race '{Id}' has an invalid technology '{level.Technologies[t]}'.");
                }
            }
        }

        for (int i = 0; i < Army.Count; i++)
        {
            if (Army[i].MinLevel > SettlementLevels.Count)
            {
                yield return ($"army[{i}].minLevel", $"Race '{Id}' fields '{Army[i].Unit}' from level {Army[i].MinLevel}, but has {SettlementLevels.Count} levels.");
            }
        }

        // Wave 4a (Б16, Г6): the technology order names its technologies once, each requirement is one of them, no technology waits
        // for itself; the growth and craft shares fit the budget and the growth points rise with the level.
        for (int i = 0; i < TechOrderList.Count; i++)
        {
            TechOrderDef tech = TechOrderList[i];
            if (TechOrderList.Take(i).Any(t => t.Id == tech.Id))
            {
                yield return ($"techOrder[{i}].id", $"Race '{Id}' lists the technology '{tech.Id}' twice.");
            }

            if (tech.MinLevel > SettlementLevels.Count)
            {
                yield return ($"techOrder[{i}].minLevel", $"Race '{Id}' opens '{tech.Id}' from level {tech.MinLevel}, but has {SettlementLevels.Count} levels.");
            }

            for (int r = 0; r < tech.Requires.Count; r++)
            {
                if (tech.Requires[r] == tech.Id || !TechOrderList.Any(t => t.Id == tech.Requires[r]))
                {
                    yield return ($"techOrder[{i}].requires[{r}]", $"Race '{Id}': '{tech.Id}' needs '{tech.Requires[r]}', which is not another technology of the order.");
                }
            }
        }

        if (GrowthPermille + CraftPermille > CampBudgetPermille)
        {
            yield return ("growthPermille", $"Race '{Id}': growthPermille + craftPermille must not exceed campBudgetPermille.");
        }

        for (int i = 1; i < SettlementLevels.Count; i++)
        {
            if (SettlementLevels[i].GrowthPoints != 0 && SettlementLevels[i].GrowthPoints <= SettlementLevels[i - 1].GrowthPoints)
            {
                yield return ($"settlementLevels[{i}].growthPoints", $"Race '{Id}': the growth points of a level must be above those of the level before.");
            }

            // Step 4, wave 4.4 (A3-01): the readiness of the levels rises with the level (none below a level that has one).
            if (SettlementLevels[i].MinReadiness < SettlementLevels[i - 1].MinReadiness)
            {
                yield return ($"settlementLevels[{i}].minReadiness", $"Race '{Id}': the readiness of a level must not be below that of the level before.");
            }
        }

        if (SettlementLevels.Count > 0 && SettlementLevels[0].MinReadiness != 0)
        {
            yield return ("settlementLevels[0].minReadiness", $"Race '{Id}': the first level needs no readiness.");
        }
    }
}

/// <summary>
/// One technology of a race's learning order (wave 4a, Б16, 03_combat_design §8.1, <c>techOrder</c> of <c>data/races/races.json</c>):
/// a settlement of at least level <paramref name="MinLevel"/> that is not subjected and has the craft points learns it for
/// <paramref name="Cost"/> once everything in <paramref name="Requires"/> is known. Which one it learns first is a matter of the weights:
/// each <see cref="TechWeightDef"/> whose scouting signal the settlement has seen multiplies its weight. All numbers are provisional.
/// </summary>
/// <param name="Id">The technology tag (the same ids the levels' <c>technologies</c> and the army's <c>technology</c> name).</param>
/// <param name="Cost">Craft points the technology costs.</param>
/// <param name="MinLevel">First settlement level (1 is the race's first) that may learn it.</param>
/// <param name="Requires">Technologies of the order that must be known first.</param>
/// <param name="Needs">A condition of the game outside the order (<c>fire</c>: fire is switched on in siege.json); omitted: none.</param>
/// <param name="Weights">Scouting signals that raise the weight with which it is chosen.</param>
/// <param name="MinPlayerEra">
/// Step 4, wave 4.4 (CUT-22): the era the player's town must have reached before a settlement learns the technology or fields its units in a raid
/// (<see cref="Raids.WarReadiness.Allows"/>); omitted: none.
/// </param>
/// <param name="MinReadiness">
/// Step 4, wave 4.4 (A3-01): the player's readiness for war (<see cref="Raids.WarReadiness"/>, 0…1000) before a settlement learns the technology or
/// fields its units in a raid; 0: none.
/// </param>
public sealed record TechOrderDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 100000)] int Cost,
    [property: Range(1, 16)] int MinLevel,
    IReadOnlyList<string> Requires,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("A condition of the game outside the order (fire: fire is switched on); omitted: none.")]
    string? Needs = null,
    [property: Description("Scouting signals that raise the weight with which the technology is chosen.")]
    IReadOnlyList<TechWeightDef>? Weights = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Step 4 (CUT-22): the era the player's town must have reached before a settlement learns it or fields its units in a raid; omitted: none (provisional).")]
    string? MinPlayerEra = null,
    [property: Range(0, 1000)]
    [property: Description("Step 4 (A3-01): the player's readiness for war (0…1000) before a settlement learns it or fields its units in a raid; 0: none (provisional).")]
    int MinReadiness = 0) : IContentSection;

/// <summary>A scouting signal that raises the weight of a technology (wave 4a, Б16): what the settlement has seen of the player.</summary>
/// <param name="Signal">
/// The signal: <c>gate_stage_2</c> (a gate of the second level seen), <c>archers_on_wall_4</c> (four or more archers on a wall),
/// <c>stone_walls</c> (stone walls or towers seen), <c>soldiers_in_field</c> (many soldiers away in the field).
/// </param>
/// <param name="Permille">Multiplier of the technology's weight while the signal holds, in thousandths (2000: twice).</param>
public sealed record TechWeightDef(
    [property: RegularExpression(ContentId.Pattern)] string Signal,
    [property: Range(1, 100000)] int Permille) : IContentSection;

/// <summary>
/// A resident profession, <c>data/professions/*.json</c>. Ordinary professions can be taken by any resident; a specialist
/// is learned in its school building (step 2 wave 2.4б, CUT-13, FR-NPC-05, FR-NPC-14; <see cref="Residents.Masters"/>).
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Kind"><c>ordinary</c> or <c>specialist</c>. The specialists are the blacksmith and the healer.</param>
/// <param name="Skill">The skill this profession works with.</param>
/// <param name="JobTypes">Job types residents of this profession take from the job board (values of <see cref="Content.JobTypes"/>), no repeats; empty when none yet.</param>
/// <param name="School">
/// A specialist only: the building it is learned in (one master per finished building of the player); omitted: nobody learns it.
/// </param>
/// <param name="LearnDays">A specialist with a school only: game days an apprentice learns before it becomes one (at least 1).</param>
public sealed record ProfessionDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression("^(ordinary|specialist)$")]
    [property: Description("ordinary or specialist (wave 4: the blacksmith works at the forge, the healer treats the wounded).")]
    string Kind,
    [property: RegularExpression(SkillNames.Pattern)] string Skill,
    [property: Description("Job types this profession takes: chop, plant, quarry, forage, farm, craft, mine or train (a soldier's profession: no other work). No repeats; may be empty.")]
    IReadOnlyList<string> JobTypes,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Specialist only (step 2 wave 2.4б): the building it is learned in; each finished one of the player trains one master. Omitted: nobody learns it.")]
    string? School = null,
    [property: Range(1, 100)]
    [property: Description("Specialist with a school only: game days an apprentice learns (provisional, P-268).")]
    int? LearnDays = null) : IContentDef;

/// <summary>Job types of the resident job board (M3a); the pattern is also emitted into the JSON schemas.</summary>
public static class JobTypes
{
    /// <summary>Pattern of a job type: the board's work types (<c>Jobs.JobKinds.WorkTypes</c>), never <c>deliver</c>.</summary>
    public const string Pattern = "^(chop|plant|quarry|forage|farm|craft|mine|train)$";

    /// <summary>The workshop job (M3b): the building's recipe gives the cycle, the inputs and the output.</summary>
    public const string Craft = "craft";

    /// <summary>The farm job: a cycle at a field yields the work's item.</summary>
    public const string Farm = "farm";

    /// <summary>The mine job (M3b): a cycle takes ore from the vein tiles under the mine; the vein gives the item.</summary>
    public const string Mine = "mine";

    /// <summary>
    /// The soldiers' job (24.10.2026): a soldier assigned to a garrison building is on service there (barracks) or stands at its
    /// post (tower); since step 4 wave 4.6 (CUT-16) its skill no longer grows by it. A profession that lists it is a soldier's profession: it takes no
    /// other work (its other priorities are 0). The profession a unit names (<see cref="UnitDef.Profession"/>) must list it.
    /// No building work names it.
    /// </summary>
    public const string Train = "train";

    /// <summary>True when <paramref name="value"/> is a known job type.</summary>
    public static bool IsValid(string value) => System.Text.RegularExpressions.Regex.IsMatch(value, Pattern);
}

/// <summary>
/// A reason that changes the relation between two factions, <c>data/balance/relations.json</c> (P-18). A relation is a
/// list of such modifiers, so the player can be told why. Values are whole points on the -100..100 scale. Decay (A9,
/// ADR 0014 a): a <c>fading</c> modifier is worth <c>Delta × max(0, DecayTicks − age) / DecayTicks</c> (truncated), an
/// <c>expiring</c> one <c>Delta</c> until its age reaches <c>DecayTicks</c>, then 0. Reasons whose shift is computed
/// (<c>friend_of_evil</c>: a share of the source modifier, with its decay; <c>debug</c>: the console's value) have
/// <c>delta</c> 0 here.
/// </summary>
/// <param name="Id">Definition id of the reason.</param>
/// <param name="Delta">Change of the relation per occurrence; 0 when the shift is computed.</param>
/// <param name="DecayKind"><c>none</c>, <c>expiring</c> (gone after <paramref name="DecayTicks"/>) or <c>fading</c> (shrinks to zero over <paramref name="DecayTicks"/>).</param>
/// <param name="DecayTicks">Duration in ticks; 0 exactly when the decay kind is <c>none</c>.</param>
public sealed record RelationModifierDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(-100, 100)] int Delta,
    [property: RegularExpression("^(none|expiring|fading)$")]
    [property: Description("none, expiring or fading (A9 in ADR 0014: friendship stays, penalties fade). A computed reason (friend_of_evil) takes the decay of its source.")]
    string DecayKind,
    [property: Range(0, 100000000)] int DecayTicks) : IContentDef
{
    /// <summary>Checks that the decay duration matches the decay kind.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (DecayKind == "none" && DecayTicks != 0)
        {
            yield return ("decayTicks", $"Reason '{Id}' has decayKind none, so decayTicks must be 0.");
        }
        else if (DecayKind != "none" && DecayTicks == 0)
        {
            yield return ("decayTicks", $"Reason '{Id}' has decayKind {DecayKind}, so decayTicks must be above 0.");
        }
    }
}

/// <summary>File envelope for <c>data/eras/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record EraFile(
    IReadOnlyList<EraDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/races/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RaceFile(
    IReadOnlyList<RaceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/professions/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ProfessionFile(
    IReadOnlyList<ProfessionDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/relations.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RelationModifierFile(
    IReadOnlyList<RelationModifierDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
