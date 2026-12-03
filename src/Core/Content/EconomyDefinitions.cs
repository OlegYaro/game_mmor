using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Core.Content;

/// <summary>
/// Economy and resident numbers of M3a (FR-ECO-10, FR-ECO-06, FR-NPC-01, FR-NPC-06), <c>data/balance/economy.json</c>.
/// Every number is provisional ([estimate] from docs/research/economy-six-chains.md) and is tuned by simulation.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="FoodPerResidentPerDay">Food units one resident eats per game day.</param>
/// <param name="ShortageSlowdownPermille">Work speed while the settlement is out of food, in thousandths.</param>
/// <param name="DaysWithoutFoodUntilFirstLeaves">Days without food after which the first resident leaves.</param>
/// <param name="LeaveIntervalDays">Days between two leaving residents while food is still missing.</param>
/// <param name="WarnDaysBeforeEmpty">Days of food left at which the player is warned.</param>
/// <param name="TaxPerResidentPerDay">Gold per resident per day; multiplied by the settlement center level in code.</param>
/// <param name="MaxResidents">Upper limit of residents (NFR-01).</param>
/// <param name="ResidentStepTicks">Ticks a resident needs to cross one tile walking.</param>
/// <param name="ArrivalHour">Hour of the day (0..23) when a newcomer may arrive.</param>
/// <param name="ArrivalExtraHour">
/// Hour of the day of the second roll (wave 1b, К9: up to two wanderers a day); -1 for none. It rolls only while the odds are
/// at least <paramref name="ArrivalExtraMinPermille"/> (a good chance).
/// </param>
/// <param name="ArrivalExtraMinPermille">Least chance (thousandths) at which the second roll of the day happens.</param>
/// <param name="ArrivalExtraFoodDays">
/// The second roll happens only while the stored food lasts this many days for everyone including the newcomer: a settlement
/// that lives from hand to mouth (berries only) grows by one a day.
/// </param>
/// <param name="ArrivalExtraMaxResidents">
/// The second roll happens only while the settlement has fewer residents than this: the quick start of a young settlement
/// (village by day 3), not a doubled growth for the whole game (eras by К9/§H).
/// </param>
/// <param name="ArrivalFreeSlotPoints">Chance points (percent) per free house place.</param>
/// <param name="ArrivalMaxSlots">Free places counted at most.</param>
/// <param name="ArrivalFoodPoints">Chance points when food lasts <paramref name="ArrivalFoodDays"/> days for everyone including the newcomer.</param>
/// <param name="ArrivalFoodDays">Days of food needed for the food points.</param>
/// <param name="ArrivalNoRaidPoints">Chance points when there was no raid for <paramref name="ArrivalNoRaidDays"/> days.</param>
/// <param name="ArrivalNoRaidDays">Raid-free days needed for the no-raid points.</param>
/// <param name="ArrivalFamePointsDivisor">Fame is divided by this to get chance points.</param>
/// <param name="ArrivalEraPoints">Chance points per era, in era order; one entry per era.</param>
/// <param name="ArrivalChanceCapPermille">Largest arrival chance, in thousandths.</param>
/// <param name="CarryCapacity">Items a resident carries at most (a gatherer's or a farmer's load, delivered to a storage in one trip).</param>
/// <param name="ResidentGatherYieldPermille">Yield of a resident's gathering action (chop, quarry, forage) against the hero's yield per action, in thousandths, rounded down but at least 1; the action itself takes the hero's ticks.</param>
/// <param name="JobRetryCooldownTicks">Ticks a failed job stays banned for the resident.</param>
/// <param name="ThinkIntervalTicks">Ticks between two decisions of an idle resident.</param>
/// <param name="IdleThinkMaxIntervalTicks">Longest wait between two looks of a resident that keeps finding no work: the wait doubles from <paramref name="ThinkIntervalTicks"/> after every look that found nothing, up to this.</param>
/// <param name="SkillSpeedPermillePerPoint">Work speed gain per skill point, in thousandths.</param>
/// <param name="InitialSkillMax">A newcomer starts with each skill between 0 and this value.</param>
/// <param name="JobSearchMarginTiles">Tiles beyond the territory border where residents still look for resource nodes to work.</param>
/// <param name="ConvoyWaitTicks">Ticks the first member of an outpost's convoy waits at the outpost with its load for the others before the convoy leaves without them (28.10.2026, ADR 0014).</param>
/// <param name="TrendWindowDays">Completed game days the top bar's trend averages over (<see cref="Economy.EconomyTrend"/>).</param>
/// <param name="LowFoodDays">The top bar marks food as low while it lasts fewer days than this (and as gone at 0 days).</param>
/// <param name="LowStockDays">The top bar marks a slot as low while its trend empties it in fewer days than this (and as gone at 0).</param>
/// <param name="JobDangerTiles">
/// Concept rework step 1 (AX23): a gatherer or a planter takes no node or tile within this many tiles (Chebyshev) of a fighter hostile
/// to the player that can fight (<see cref="Jobs.JobDanger"/>); 0 turns the check off.
/// </param>
public sealed record EconomyBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 100)] [property: Description("Food units one resident eats per game day (provisional).")] int FoodPerResidentPerDay,
    [property: Range(1, 1000)] [property: Description("Work speed while the settlement is out of food, in thousandths (provisional).")] int ShortageSlowdownPermille,
    [property: Range(0, 100)] [property: Description("Days without food after which the first resident leaves (provisional).")] int DaysWithoutFoodUntilFirstLeaves,
    [property: Range(1, 100)] [property: Description("Days between two leaving residents while food is still missing (provisional).")] int LeaveIntervalDays,
    [property: Range(0, 100)] [property: Description("Days of food left at which the player is warned (provisional).")] int WarnDaysBeforeEmpty,
    [property: Range(0, 1000)] [property: Description("Gold per resident per day; multiplied by the settlement center level in code (provisional).")] int TaxPerResidentPerDay,
    [property: Range(1, 1000)] [property: Description("Upper limit of residents (NFR-01).")] int MaxResidents,
    [property: Range(1, 100)] [property: Description("Ticks a resident needs to cross one tile walking (provisional).")] int ResidentStepTicks,
    [property: Range(0, 23)] [property: Description("Hour of the day when a newcomer may arrive (provisional).")] int ArrivalHour,
    [property: Range(-1, 23)] [property: Description("Hour of the day of a second arrival roll, -1 for none; it rolls only at a good chance (provisional).")] int ArrivalExtraHour,
    [property: Range(0, 1000)] [property: Description("Least chance in thousandths at which the second roll of the day happens (provisional).")] int ArrivalExtraMinPermille,
    [property: Range(0, 1000)] [property: Description("The second roll of the day happens only below this many residents (provisional).")] int ArrivalExtraMaxResidents,
    [property: Range(0, 100)] [property: Description("The second roll of the day needs food for this many days for everyone including the newcomer (provisional).")] int ArrivalExtraFoodDays,
    [property: Range(0, 100)] [property: Description("Arrival chance points per free house place (provisional).")] int ArrivalFreeSlotPoints,
    [property: Range(1, 100)] [property: Description("Free places counted at most (provisional).")] int ArrivalMaxSlots,
    [property: Range(0, 100)] [property: Description("Arrival chance points when food lasts arrivalFoodDays for everyone including the newcomer (provisional).")] int ArrivalFoodPoints,
    [property: Range(1, 100)] [property: Description("Days of food needed for the food points (provisional).")] int ArrivalFoodDays,
    [property: Range(0, 100)] [property: Description("Arrival chance points when there was no raid for arrivalNoRaidDays (provisional).")] int ArrivalNoRaidPoints,
    [property: Range(1, 100)] [property: Description("Raid-free days needed for the no-raid points (provisional).")] int ArrivalNoRaidDays,
    [property: Range(1, 1000)] [property: Description("Fame is divided by this to get arrival chance points (provisional).")] int ArrivalFamePointsDivisor,
    [property: Description("Arrival chance points per era, in era order; one entry per era, each 0..100 (provisional).")] IReadOnlyList<int> ArrivalEraPoints,
    [property: Range(0, 1000)] [property: Description("Largest arrival chance, in thousandths (provisional).")] int ArrivalChanceCapPermille,
    [property: Range(1, 1000)] [property: Description("Items a resident carries at most: a gatherer's or a farmer's load, delivered to a storage in one trip (provisional).")] int CarryCapacity,
    [property: Range(1, 1000)] [property: Description("Yield of a resident's gathering action (chop, quarry, forage) against the hero's yieldPerAction, in thousandths, rounded down but at least 1 item; the action takes the hero's ticksPerAction (provisional).")] int ResidentGatherYieldPermille,
    [property: Range(1, 1000000)] [property: Description("Ticks a failed job stays banned for the resident, at least 1 so a ban outlives the tick it was given in (provisional).")] int JobRetryCooldownTicks,
    [property: Range(1, 1000)] [property: Description("Ticks between two decisions of an idle resident (provisional).")] int ThinkIntervalTicks,
    [property: Range(1, 1000000)] [property: Description("Longest wait between two looks of a resident that keeps finding no work; the wait doubles from thinkIntervalTicks after every look that found nothing (provisional).")] int IdleThinkMaxIntervalTicks,
    [property: Range(0, 100)] [property: Description("Work speed gain per skill point, in thousandths (provisional).")] int SkillSpeedPermillePerPoint,
    [property: Range(0, 20)] [property: Description("A newcomer starts with each skill between 0 and this value (provisional).")] int InitialSkillMax,
    [property: Range(0, 64)] [property: Description("Tiles beyond the territory border where residents still look for resource nodes to work (provisional).")] int JobSearchMarginTiles,
    [property: Range(1, 100000)] [property: Description("Ticks the first member of an outpost's convoy waits at the outpost with its load for the others before the convoy leaves without them (provisional).")] int ConvoyWaitTicks,
    [property: Range(1, Economy.EconomyTrend.MaxWindowDays)] [property: Description("Completed game days the top bar's trend (inflow minus outflow per day) averages over.")] int TrendWindowDays,
    [property: Range(0, 100)] [property: Description("The top bar marks food as low (amber, '!') while it lasts fewer days than this; 0 days is 'none' (red).")] int LowFoodDays,
    [property: Range(0, 100)] [property: Description("The top bar marks a slot as low while its daily trend empties it in fewer days than this; an empty slot is 'none'.")] int LowStockDays,
    [property: Range(0, 1000)]
    [property: Description("Wave 3 (AL9): from this many residents on a newcomer comes only while the harvest of the staffed fields and bakeries feeds everyone with it (in a season without harvest: while the stock lasts to the season's end); below it the stock for arrivalFoodDays is enough. 0: the stock rule always (provisional).")]
    int ArrivalHarvestFromPopulation = 0,
    [property: Range(0, 100)]
    [property: Description("Wave 3 (AO14): for this many days after a raid the wanderers fear a settlement without a single soldier (0: never; provisional).")]
    int ArrivalFearDays = 0,
    [property: Range(0, 1000)]
    [property: Description("Wave 3 (AO14): the newcomer's chance, in thousandths, in a feared settlement (see arrivalFearDays; provisional).")]
    int ArrivalFearPermille = 1000,
    [property: Description("Wave 3 (К8, К35): what a soldier costs a day; omitted: soldiers cost nothing beyond a resident.")]
    ArmyUpkeepDef? Army = null,
    [property: Range(0, 64)]
    [property: Description("Concept rework step 1 (AX23): a gatherer or a planter takes no node or tile within this many tiles (Chebyshev) of a fighter hostile to the player that can fight, such as the guard of a place of power; 0: off (provisional).")]
    int JobDangerTiles = 0) : IContentDef
{
    /// <summary>Checks the cross-field rules that attributes cannot express.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (ArrivalEraPoints.Count == 0)
        {
            yield return ("arrivalEraPoints", "Needs one entry per era.");
        }

        for (int i = 0; i < ArrivalEraPoints.Count; i++)
        {
            if (ArrivalEraPoints[i] is < 0 or > 100)
            {
                yield return ($"arrivalEraPoints[{i}]", "Era arrival points must be 0..100.");
            }
        }

        if (ArrivalExtraHour == ArrivalHour)
        {
            yield return ("arrivalExtraHour", "The second arrival roll needs another hour than arrivalHour.");
        }

        if (IdleThinkMaxIntervalTicks < ThinkIntervalTicks)
        {
            yield return ("idleThinkMaxIntervalTicks", "idleThinkMaxIntervalTicks must not be below thinkIntervalTicks.");
        }
    }
}


/// <summary>
/// What a soldier (guard, archer: <see cref="Jobs.WorkPriorities.IsSoldier"/>) costs a day (wave 3, К8, К13, К35;
/// <c>data/balance/economy.json</c> <c>army</c>): more food and a wage that grows with the center level (the wage stays above
/// the tax, so a soldier never brings income). A soldier serves for good (P-78, P-79): when the treasury cannot secure the next
/// day's wages, or the settlement has no food, the soldiers grumble (<see cref="Economy.ArmyMorale"/>) — no alarm posts, no
/// own raid, weaker in a fight — until the gold or the food is there again; nobody leaves.
/// </summary>
/// <param name="ExtraFoodPerDay">Food units a soldier eats a day on top of a resident's share.</param>
/// <param name="WageBase">Gold a soldier is paid a day at any center level.</param>
/// <param name="WagePerCenterLevel">Gold a day per level of the settlement center on top of the base.</param>
/// <param name="PaysTax">True: a soldier pays a resident's tax (the wage is still higher).</param>
/// <param name="GrumbleAttackMalus">Attack a grumbling soldier loses.</param>
/// <param name="GrumbleDefenseMalus">Defense a grumbling soldier loses.</param>
/// <param name="WarnDays">Days ahead the player is warned that the treasury runs short of the wages.</param>
public sealed record ArmyUpkeepDef(
    [property: Range(0, 100)] [property: Description("Food units a soldier eats a day on top of a resident's share (provisional).")] int ExtraFoodPerDay,
    [property: Range(0, 1000)] [property: Description("Gold a soldier is paid a day at any center level (provisional).")] int WageBase,
    [property: Range(0, 1000)] [property: Description("Gold a day per settlement center level on top of the base (provisional).")] int WagePerCenterLevel,
    [property: Description("True: a soldier pays a resident's tax; its wage stays higher (К8).")] bool PaysTax = false,
    [property: Range(0, 100)] [property: Description("Attack a grumbling soldier (unpaid or unfed) loses (provisional).")] int GrumbleAttackMalus = 0,
    [property: Range(0, 100)] [property: Description("Defense a grumbling soldier (unpaid or unfed) loses (provisional).")] int GrumbleDefenseMalus = 0,
    [property: Range(0, 30)] [property: Description("Days ahead the player is warned that the treasury runs short of the wages (provisional).")] int WarnDays = 3) : IContentSection
{
    /// <summary>The wage of a soldier at <paramref name="centerLevel"/>.</summary>
    public int WageAt(int centerLevel) => WageBase + (WagePerCenterLevel * centerLevel);
}

/// <summary>
/// Footpath and road numbers (FR-WORLD-15, docs/research/roads-from-paths.md), <c>data/balance/roads.json</c>. A tile has a
/// walk counter that grows with every step and fades lazily; the counter picks the tile class. All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="StepIncrement">Counter growth per step on a tile.</param>
/// <param name="DecayEveryTicks">The counter falls by 1 per this many ticks, computed lazily on access.</param>
/// <param name="MaxCounter">Largest counter value.</param>
/// <param name="TrailThreshold">Counter at which a tile becomes a trail.</param>
/// <param name="RoadThreshold">Counter at which a tile becomes a road.</param>
/// <param name="TrailKeepThreshold">A trail stays a trail while the counter is at least this (hysteresis).</param>
/// <param name="RoadKeepThreshold">A road stays a road while the counter is at least this (hysteresis).</param>
/// <param name="TrailCostPermille">Path step cost on a trail relative to base, in thousandths (lower is faster).</param>
/// <param name="RoadCostPermille">Path step cost on a road relative to base, in thousandths (lower is faster).</param>
/// <param name="RiverWadePermille">Path step cost and step duration of wading through a river tile relative to base, in thousandths (1000 or more: a river is never cheaper than plain ground, which keeps the A* heuristic admissible).</param>
public sealed record RoadsBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 255)] [property: Description("Counter growth per step on a tile (provisional).")] int StepIncrement,
    [property: Range(1, 1000000)] [property: Description("The counter falls by 1 per this many ticks, computed lazily on access (provisional).")] int DecayEveryTicks,
    [property: Range(1, 255)] [property: Description("Largest counter value (provisional).")] int MaxCounter,
    [property: Range(1, 255)] [property: Description("Counter at which a tile becomes a trail (provisional).")] int TrailThreshold,
    [property: Range(1, 255)] [property: Description("Counter at which a tile becomes a road (provisional).")] int RoadThreshold,
    [property: Range(1, 255)] [property: Description("A trail stays a trail while the counter is at least this (provisional).")] int TrailKeepThreshold,
    [property: Range(1, 255)] [property: Description("A road stays a road while the counter is at least this (provisional).")] int RoadKeepThreshold,
    [property: Range(1, 1000)] [property: Description("Path step cost on a trail relative to base, in thousandths; lower is faster (provisional).")] int TrailCostPermille,
    [property: Range(1, 1000)] [property: Description("Path step cost on a road relative to base, in thousandths; lower is faster (provisional).")] int RoadCostPermille,
    [property: Range(1000, 100000)] [property: Description("Path step cost and step duration of wading through a river tile relative to base, in thousandths; at least 1000 so a river is never cheaper than plain ground (provisional).")] int RiverWadePermille) : IContentDef
{
    /// <summary>Checks the cross-field rules that attributes cannot express.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (TrailThreshold >= RoadThreshold)
        {
            yield return ("roadThreshold", "roadThreshold must be above trailThreshold.");
        }

        if (RoadThreshold > MaxCounter)
        {
            yield return ("maxCounter", "maxCounter must reach roadThreshold.");
        }

        if (TrailKeepThreshold > TrailThreshold)
        {
            yield return ("trailKeepThreshold", "trailKeepThreshold must not exceed trailThreshold.");
        }

        if (RoadKeepThreshold > RoadThreshold)
        {
            yield return ("roadKeepThreshold", "roadKeepThreshold must not exceed roadThreshold.");
        }

        if (TrailKeepThreshold >= RoadKeepThreshold)
        {
            yield return ("roadKeepThreshold", "roadKeepThreshold must be above trailKeepThreshold.");
        }

        if (RoadCostPermille >= TrailCostPermille)
        {
            yield return ("roadCostPermille", "A road must be cheaper to walk than a trail.");
        }
    }
}

/// <summary>
/// Stumps and planting (FR-WORLD-04; 24.10.2026, P-70), <c>data/balance/regrowth.json</c>. A stump stands
/// <paramref name="StumpDays"/> and disappears; trees come back only from saplings, which residents plant after felling.
/// All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="StumpDays">Days a stump stands after its tree was felled; then it disappears and the tile is free land.</param>
/// <param name="SaplingGrowDays">Days for a planted sapling to become a tree; it shows as a young tree from half of them on.</param>
/// <param name="PlantActionTicks">Ticks a resident needs to plant a sapling.</param>
/// <param name="TreesPerSapling">Every this many trees a resident fells, it owes one sapling (1: every felled tree is replanted).</param>
/// <param name="MaxOwedSaplings">Most saplings a resident owes at once; trees felled beyond that are not replanted.</param>
/// <param name="PlantRadius">Radius in tiles (Chebyshev) around the last tree the resident felled where its sapling may go.</param>
/// <param name="PlantMinTreeDistance">Least Chebyshev distance from a sapling to any other tree, sapling or tile reserved for one.</param>
/// <param name="PlantEdgeTrees">
/// Step 1 of the concept rework (A1-17): a sapling goes only to the forest's edge, a tile with at least this many trees within
/// <paramref name="PlantEdgeRadius"/> (saplings count too since wave 3); 0: anywhere.
/// </param>
/// <param name="PlantEdgeRadius">Radius in tiles (Chebyshev) in which <paramref name="PlantEdgeTrees"/> are counted.</param>
/// <param name="PlantBuildingDistance">
/// Step 1 of the concept rework (A1-17): least Chebyshev distance from a sapling to any building's footprint, so the land the
/// settlement cleared does not grow over again; 0: only the eight tiles around a building stay free.
/// </param>
/// <param name="PlantOnForestGround">
/// Step 1 of the concept rework, wave 3 (A1-17 fix): a tile where the map's own tree stood (felled, its stump gone) is forest
/// ground and takes a sapling without <paramref name="PlantEdgeTrees"/> around it, so a felled forest grows back where it was
/// even when no tree of it is left; the building distance and the other rules still hold.
/// </param>
/// <param name="PlantFarRadius">
/// Step 1 of the concept rework, wave 3 (A1-17 fix): when nothing within <paramref name="PlantRadius"/> fits — the tree stood on
/// the land the settlement cleared — the sapling still goes to the nearest fitting tile within this radius (the forest away from
/// the buildings), so the forest as a whole keeps its trees; with no tile there either the planter keeps its debt (up to
/// <paramref name="MaxOwedSaplings"/>) for a later felled tree.
/// </param>
public sealed record RegrowthBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 1000)] [property: Description("Days a stump stands after its tree was felled; then it disappears (provisional).")] int StumpDays,
    [property: Range(1, 1000)] [property: Description("Days for a planted sapling to become a tree; a young tree from half of them on (provisional).")] int SaplingGrowDays,
    [property: Range(1, 100000)] [property: Description("Ticks a resident needs to plant a sapling (provisional).")] int PlantActionTicks,
    [property: Range(1, 100)] [property: Description("Every this many trees a resident fells, it owes one sapling (provisional).")] int TreesPerSapling,
    [property: Range(1, 100)] [property: Description("Most saplings a resident owes at once (provisional).")] int MaxOwedSaplings,
    [property: Range(1, 32)] [property: Description("Radius in tiles around the last felled tree where its sapling may go (provisional).")] int PlantRadius,
    [property: Range(1, 8)] [property: Description("Least Chebyshev distance from a sapling to another tree or sapling (provisional).")] int PlantMinTreeDistance,
    [property: Range(0, 100)] [property: Description("A sapling goes only to the forest's edge: at least this many trees or saplings within plantEdgeRadius; 0 anywhere (provisional).")] int PlantEdgeTrees = 0,
    [property: Range(1, 8)] [property: Description("Radius in tiles where plantEdgeTrees are counted (provisional).")] int PlantEdgeRadius = 3,
    [property: Range(0, 64)] [property: Description("Least distance in tiles from a sapling to any building, so cleared land stays clear; 0 only the tiles around a building (provisional).")] int PlantBuildingDistance = 0,
    [property: Description("A tile where the map's own tree was felled is forest ground and takes a sapling without plantEdgeTrees around it (provisional).")] bool PlantOnForestGround = false,
    [property: Range(0, 64)] [property: Description("When no tile within plantRadius fits (the tree stood on cleared land), the sapling goes to the nearest fitting tile within this radius; 0 or not above plantRadius: only plantRadius (provisional).")] int PlantFarRadius = 0) : IContentDef
{
    /// <summary>The most felled trees a saved job may count (the bound of <see cref="MaxFelledTrees"/> the data may give).</summary>
    public const int MaxSavedFelledTrees = 1000;

    /// <summary>Most trees a resident counts as felled and not yet replanted: <see cref="TreesPerSapling"/> × <see cref="MaxOwedSaplings"/>.</summary>
    public int MaxFelledTrees => TreesPerSapling * MaxOwedSaplings;

    /// <summary>Checks that the owed trees fit the saved bound.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (MaxFelledTrees > MaxSavedFelledTrees)
        {
            yield return ("maxOwedSaplings", $"treesPerSapling × maxOwedSaplings must not exceed {MaxSavedFelledTrees}.");
        }
    }
}

/// <summary>
/// First names for residents, <c>data/names/*.json</c>. Names are invented proper names written in Latin letters, not
/// translated. One list per race.
/// </summary>
/// <param name="Id">Definition id: the race id plus <c>_names</c> (e.g. <c>human_names</c>), because ids share one namespace with the race itself.</param>
/// <param name="Names">Unique names: a capital letter followed by 2 to 11 lowercase letters.</param>
public sealed record NameListDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Description("Unique invented first names: a capital Latin letter followed by 2 to 11 lowercase Latin letters.")]
    IReadOnlyList<string> Names) : IContentDef
{
    /// <summary>Pattern of a single name.</summary>
    public const string NamePattern = "^[A-Z][a-z]{2,11}$";

    /// <summary>Checks that the list is not empty, every name matches the pattern and no name repeats.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Names.Count == 0)
        {
            yield return ("names", $"Name list '{Id}' is empty.");
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int i = 0; i < Names.Count; i++)
        {
            if (!Regex.IsMatch(Names[i], NamePattern))
            {
                yield return ($"names[{i}]", $"Name '{Names[i]}' must be a capital Latin letter followed by 2 to 11 lowercase Latin letters.");
            }
            else if (!seen.Add(Names[i]))
            {
                yield return ($"names[{i}]", $"Name '{Names[i]}' is listed twice.");
            }
        }
    }
}

/// <summary>File envelope for <c>data/balance/economy.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record EconomyBalanceFile(
    IReadOnlyList<EconomyBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/roads.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RoadsBalanceFile(
    IReadOnlyList<RoadsBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/regrowth.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RegrowthBalanceFile(
    IReadOnlyList<RegrowthBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/names/*.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record NameListFile(
    IReadOnlyList<NameListDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
