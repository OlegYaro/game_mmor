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
/// <param name="ArrivalHour">Hour of the day (0..23) of the one arrival roll of the day (step 2, wave 2.3a: the morning only).</param>
/// <param name="ArrivalChancePermille">
/// The chance of the morning roll, in thousandths, while all three reasons hold: a free place, food and quiet (step 2, wave 2.3a;
/// <see cref="Residents.Arrivals"/>).
/// </param>
/// <param name="ArrivalFoodDays">
/// The food reason: the stock plus the harvest of this many days feeds the residents for this many days; 0: food is not asked.
/// </param>
/// <param name="ArrivalQuietDays">The quiet reason: no raid on the map now and none ended within this many days; 0: only none on the map now.</param>
/// <param name="ArrivalGroupSize">Newcomers who come together on a successful morning while the settlement is young (fewer residents than <paramref name="ArrivalGroupBelowResidents"/>).</param>
/// <param name="ArrivalGroupBelowResidents">Below this many residents <paramref name="ArrivalGroupSize"/> come at once; from it on one at a time.</param>
/// <param name="CarryCapacity">Items a resident carries at most (a gatherer's or a farmer's load, delivered to a storage in one trip).</param>
/// <param name="ResidentGatherYieldPermille">Yield of a resident's gathering action (chop, quarry, forage) against the hero's yield per action, in thousandths, rounded down but at least 1; the action itself takes the hero's ticks.</param>
/// <param name="JobRetryCooldownTicks">Ticks a failed job stays banned for the resident.</param>
/// <param name="ThinkIntervalTicks">Ticks between two decisions of an idle resident.</param>
/// <param name="IdleThinkMaxIntervalTicks">Longest wait between two looks of a resident that keeps finding no work: the wait doubles from <paramref name="ThinkIntervalTicks"/> after every look that found nothing, up to this.</param>
/// <param name="SkillSpeedPermillePerPoint">Work speed gain per skill point, in thousandths.</param>
/// <param name="InitialSkillMax">A newcomer starts with each skill between 0 and this value.</param>
/// <param name="JobSearchMarginTiles">Tiles beyond the territory border where residents still look for resource nodes to work.</param>
/// <param name="OutpostCart">The outpost's daily cart (step 2 wave 2.4б, ADR 0041: it replaced the convoy; <see cref="Economy.OutpostCarts"/>).</param>
/// <param name="TrendWindowDays">Completed game days the top bar's trend averages over (<see cref="Economy.EconomyTrend"/>).</param>
/// <param name="LowFoodDays">The top bar marks food as low while it lasts fewer days than this (and as gone at 0 days).</param>
/// <param name="LowStockDays">The top bar marks a slot as low while its trend empties it in fewer days than this (and as gone at 0).</param>
/// <param name="JobDangerTiles">
/// Concept rework step 1 (AX23): a gatherer or a planter takes no node or tile within this many tiles (Chebyshev) of a fighter hostile
/// to the player that can fight (<see cref="Jobs.JobDanger"/>); 0 turns the check off.
/// </param>
/// <param name="ArrivalProsperityChancePermille">
/// Step 3a, wave 3а.3 (A1-09): the fourth reason of the newcomers, a small one — the morning roll's chance rises by this much at full
/// prosperity and in proportion below it (<see cref="Economy.Prosperity"/>), at most to 1000. It never brings anybody without a place, food
/// and quiet.
/// </param>
/// <param name="GoodLandYieldPermille">
/// Step 3a, wave 3а.5 (A1-25 «Угодья»): a field on good land (<see cref="WorldGen.WorldMap.IsGoodLand"/>) gives this many thousandths of its
/// yield per cycle, rounded down (<see cref="Economy.GoodLand"/>); 1000: no bonus.
/// </param>
/// <param name="GoodLandMinSharePermille">Step 3a, wave 3а.5: a field is on good land when at least this share of its tiles is good land.</param>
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
    [property: Range(0, 23)] [property: Description("Hour of the day of the one arrival roll (provisional).")] int ArrivalHour,
    [property: Range(0, 1000)] [property: Description("Chance of the morning roll in thousandths while a free place, food and quiet are all there (provisional).")] int ArrivalChancePermille,
    [property: Range(0, 100)] [property: Description("Food reason: the stock plus the harvest of this many days feeds the residents for this many days; 0: not asked (provisional).")] int ArrivalFoodDays,
    [property: Range(0, 100)] [property: Description("Quiet reason: no raid on the map and none ended within this many days; 0: only none on the map now (provisional).")] int ArrivalQuietDays,
    [property: Range(1, 10)] [property: Description("Newcomers who come together on a successful morning while the settlement has fewer residents than arrivalGroupBelowResidents (provisional).")] int ArrivalGroupSize,
    [property: Range(0, 1000)] [property: Description("Below this many residents arrivalGroupSize newcomers come at once, from it on one at a time (provisional).")] int ArrivalGroupBelowResidents,
    [property: Range(1, 1000)] [property: Description("Items a resident carries at most: a gatherer's or a farmer's load, delivered to a storage in one trip (provisional).")] int CarryCapacity,
    [property: Range(1, 1000)] [property: Description("Yield of a resident's gathering action (chop, quarry, forage) against the hero's yieldPerAction, in thousandths, rounded down but at least 1 item; the action takes the hero's ticksPerAction (provisional).")] int ResidentGatherYieldPermille,
    [property: Range(1, 1000000)] [property: Description("Ticks a failed job stays banned for the resident, at least 1 so a ban outlives the tick it was given in (provisional).")] int JobRetryCooldownTicks,
    [property: Range(1, 1000)] [property: Description("Ticks between two decisions of an idle resident (provisional).")] int ThinkIntervalTicks,
    [property: Range(1, 1000000)] [property: Description("Longest wait between two looks of a resident that keeps finding no work; the wait doubles from thinkIntervalTicks after every look that found nothing (provisional).")] int IdleThinkMaxIntervalTicks,
    [property: Range(0, 100)] [property: Description("Work speed gain per skill point, in thousandths (provisional).")] int SkillSpeedPermillePerPoint,
    [property: Range(0, 20)] [property: Description("A newcomer starts with each skill between 0 and this value (provisional).")] int InitialSkillMax,
    [property: Range(0, 64)] [property: Description("Tiles beyond the territory border where residents still look for resource nodes to work (provisional).")] int JobSearchMarginTiles,
    [property: Description("Step 2 wave 2.4б: the outpost's daily cart that takes its stock to the main storages (it replaced the convoy).")] OutpostCartDef OutpostCart,
    [property: Range(1, Economy.EconomyTrend.MaxWindowDays)] [property: Description("Completed game days the top bar's trend (inflow minus outflow per day) averages over.")] int TrendWindowDays,
    [property: Range(0, 100)] [property: Description("The top bar marks food as low (amber, '!') while it lasts fewer days than this; 0 days is 'none' (red).")] int LowFoodDays,
    [property: Range(0, 100)] [property: Description("The top bar marks a slot as low while its daily trend empties it in fewer days than this; an empty slot is 'none'.")] int LowStockDays,
    [property: Description("Wave 3 (К8, К35): what a soldier costs a day; omitted: soldiers cost nothing beyond a resident.")]
    ArmyUpkeepDef? Army = null,
    [property: Range(0, 64)]
    [property: Description("Concept rework step 1 (AX23): a gatherer or a planter takes no node or tile within this many tiles (Chebyshev) of a fighter hostile to the player that can fight, such as the guard of a place of power; 0: off (provisional).")]
    int JobDangerTiles = 0,
    [property: Range(0, 1000)]
    [property: Description("Step 3a (A1-09): the morning roll's chance rises by this much at full prosperity (1000), in proportion below it, never above 1000; the place, the food and the quiet still decide whether anybody comes (provisional).")]
    int ArrivalProsperityChancePermille = 0,
    [property: Range(1000, 10000)]
    [property: Description("Step 3a (A1-25): a field whose land is mostly good land gives this many thousandths of its yield per cycle (provisional).")]
    int GoodLandYieldPermille = 1000,
    [property: Range(1, 1000)]
    [property: Description("Step 3a (A1-25): a field counts as on good land when at least this share of its tiles is good land, in thousandths (provisional).")]
    int GoodLandMinSharePermille = 500) : IContentDef
{
    /// <summary>Checks the cross-field rules that attributes cannot express.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (IdleThinkMaxIntervalTicks < ThinkIntervalTicks)
        {
            yield return ("idleThinkMaxIntervalTicks", "idleThinkMaxIntervalTicks must not be below thinkIntervalTicks.");
        }
    }
}


/// <summary>
/// The outpost's cart (step 2 wave 2.4б, CUT-11, ADR 0041; <c>data/balance/economy.json</c> <c>outpostCart</c>): once a day at
/// <see cref="Hour"/> every finished outpost of the player with goods in its stock and no cart out sends one with up to
/// <see cref="Capacity"/> of them along a walking path to the nearest main storage it can reach; it goes
/// <see cref="TicksPerTile"/> ticks a straight tile of plain ground (a road is cheaper, so faster). <see cref="Economy.OutpostCarts"/>.
/// </summary>
/// <param name="Hour">Hour of the day (0..23) the carts leave.</param>
/// <param name="Capacity">Items a cart takes at most.</param>
/// <param name="TicksPerTile">Ticks a cart needs for a straight step on plain ground (the path's cost sets the time).</param>
public sealed record OutpostCartDef(
    [property: Range(0, 23)] [property: Description("Hour of the day (0..23) the outposts' carts leave (provisional).")] int Hour,
    [property: Range(1, OutpostCartDef.MaxCapacity)] [property: Description("Items an outpost's cart takes at most (provisional).")] int Capacity,
    [property: Range(1, 1000)] [property: Description("Ticks a cart needs for a straight step on plain ground; a road is cheaper, so faster (provisional).")] int TicksPerTile) : IContentSection
{
    /// <summary>The upper bound of <see cref="Capacity"/> in the data's range check (and of a saved cart's load).</summary>
    public const int MaxCapacity = 100000;
}

/// <summary>
/// What a soldier (guard, archer: <see cref="Jobs.WorkPriorities.IsSoldier"/>) costs a day (wave 3, К8, К13, К35;
/// <c>data/balance/economy.json</c> <c>army</c>): more food and a wage that grows with the center level (the wage stays above
/// the tax, so a soldier never brings income). A soldier serves for good (P-78, P-79): when the treasury cannot secure the next
/// day's wages, or the settlement has no food, the army is in debt (<see cref="Economy.ArmyMorale"/>) until the gold or the food
/// is there again; nobody leaves, and the soldiers still take their posts, march and fight at full strength — only their squads
/// start a fight with <see cref="MoraleDef.DebtStartPenalty"/> less morale (step 2 wave 2.4a, CUT-15).
/// </summary>
/// <param name="ExtraFoodPerDay">Food units a soldier eats a day on top of a resident's share.</param>
/// <param name="WageBase">Gold a soldier is paid a day at any center level.</param>
/// <param name="WagePerCenterLevel">Gold a day per level of the settlement center on top of the base.</param>
/// <param name="PaysTax">True: a soldier pays a resident's tax (the wage is still higher).</param>
/// <param name="WarnDays">Days ahead the player is warned that the treasury runs short of the wages.</param>
public sealed record ArmyUpkeepDef(
    [property: Range(0, 100)] [property: Description("Food units a soldier eats a day on top of a resident's share (provisional).")] int ExtraFoodPerDay,
    [property: Range(0, 1000)] [property: Description("Gold a soldier is paid a day at any center level (provisional).")] int WageBase,
    [property: Range(0, 1000)] [property: Description("Gold a day per settlement center level on top of the base (provisional).")] int WagePerCenterLevel,
    [property: Description("True: a soldier pays a resident's tax; its wage stays higher (К8).")] bool PaysTax = false,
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
/// <param name="PavedCostPermille">Step 3a (A1-18): path step cost on a paved road relative to base, in thousandths; below a road's.</param>
/// <param name="Built">
/// Step 3a (A1-18): the roads the player builds (<see cref="Buildings.BuiltRoads"/>), one entry per class (trail, road, paved): the price of
/// a tile and the era it needs. A tile's class is the better of its built and its trodden class.
/// </param>
/// <param name="EntranceSnapTiles">
/// Step 3a (A1-18): a building placed with at most this many tiles between it and a built road is moved up to the road
/// (<see cref="Buildings.Entrances.Snap"/>); 0: no snapping.
/// </param>
/// <param name="SquareMinSide">
/// Step 3a (A1-19): a block of built road at least this many tiles on a side is a square (<see cref="Buildings.BuiltRoads.Square"/>): the
/// army musters on it; 0: no squares.
/// </param>
/// <param name="SquareMinClass">Step 3a (A1-19): the worst class of built road that counts as a square's paving.</param>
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
    [property: Range(1000, 100000)] [property: Description("Path step cost and step duration of wading through a river tile relative to base, in thousandths; at least 1000 so a river is never cheaper than plain ground (provisional).")] int RiverWadePermille,
    [property: Range(1, 1000)] [property: Description("Step 3a (A1-18): path step cost on a paved road relative to base, in thousandths; below a road's (provisional).")] int PavedCostPermille,
    [property: Description("Step 3a (A1-18): the roads the player builds, one entry per class (trail, road, paved): the price of a tile and the era it needs.")] IReadOnlyList<BuiltRoadDef> Built,
    [property: Range(0, 8)] [property: Description("Step 3a (A1-18): a building placed with this many tiles or fewer between it and a road the player built is moved up to the road, its entrance facing it; 0: no snapping (provisional).")] int EntranceSnapTiles = 0,
    [property: Range(0, 16)] [property: Description("Step 3a (A1-19): a block of built road at least this many tiles on a side is a square, and the army musters on it; 0: no squares (provisional).")] int SquareMinSide = 0,
    [property: RegularExpression("^(trail|road|paved)$")] [property: Description("Step 3a (A1-19): the worst class of built road that counts as a square's paving (provisional).")] string SquareMinClass = "road") : IContentDef
{
    /// <summary>The worst class of built road a square is paved with (<see cref="SquareMinClass"/>).</summary>
    public Tiles.RoadClass SquareClass()
    {
        IReadOnlyList<string> names = Tiles.TileStateNames.RoadClasses;
        for (int i = 1; i < names.Count; i++)
        {
            if (string.Equals(names[i], SquareMinClass, StringComparison.Ordinal))
            {
                return (Tiles.RoadClass)i;
            }
        }

        return Tiles.RoadClass.Road;
    }

    /// <summary>The built road of class <paramref name="kind"/>, or null when the player cannot build that class.</summary>
    public BuiltRoadDef? BuiltOf(Tiles.RoadClass kind)
    {
        IReadOnlyList<string> names = Tiles.TileStateNames.RoadClasses;
        if (kind == Tiles.RoadClass.None || (uint)kind >= (uint)names.Count)
        {
            return null;
        }

        foreach (BuiltRoadDef road in Built ?? [])
        {
            if (string.Equals(road.Class, names[(int)kind], StringComparison.Ordinal))
            {
                return road;
            }
        }

        return null;
    }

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

        if (PavedCostPermille >= RoadCostPermille)
        {
            yield return ("pavedCostPermille", "A paved road must be cheaper to walk than a road.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlyList<BuiltRoadDef> built = Built ?? [];
        for (int i = 0; i < built.Count; i++)
        {
            if (!seen.Add(built[i].Class))
            {
                yield return ($"built[{i}].class", $"The road class '{built[i].Class}' is built twice.");
            }
        }
    }
}

/// <summary>
/// Step 3a (A1-18): a road class the player builds (<c>data/balance/roads.json</c>, <see cref="RoadsBalanceDef.Built"/>). A built tile is
/// laid at once when the order is paid; its class stays until the player takes it away. Provisional.
/// </summary>
/// <param name="Class">The class: <c>trail</c>, <c>road</c> or <c>paved</c>.</param>
/// <param name="Cost">Items paid for one tile (none: free).</param>
/// <param name="Era">The era the settlement must have reached to build it; null for any.</param>
/// <param name="Decor">
/// Decor points of a tile for «Достаток» (A1-09, wave 3а.3: a house by a good road lives better); read by
/// <see cref="Buildings.Amenities"/> and weighed by <see cref="Economy.Prosperity"/>.
/// </param>
public sealed record BuiltRoadDef(
    [property: RegularExpression("^(trail|road|paved)$")] string Class,
    [property: Description("Items paid for one tile; empty: free (provisional).")] IReadOnlyList<ItemAmountDef> Cost,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The era the settlement must have reached to build it; omitted for any.")] string? Era = null,
    [property: Range(0, 100)] [property: Description("Decor points of one tile for the coming «Достаток» (A1-09); provisional.")] int Decor = 0) : IContentSection;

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
/// <param name="ClearedDays">
/// Step 3a (A1-16): a tile a clearing order emptied is cleared land (<see cref="Tiles.FloraState.Cleared"/>) for this many days: no
/// sapling goes there, then the mark disappears.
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
    [property: Range(0, 64)] [property: Description("When no tile within plantRadius fits (the tree stood on cleared land), the sapling goes to the nearest fitting tile within this radius; 0 or not above plantRadius: only plantRadius (provisional).")] int PlantFarRadius = 0,
    [property: Range(1, 1000)] [property: Description("Days cleared land (a tile a clearing order emptied, step 3a, A1-16) takes no sapling; then the mark disappears (provisional).")] int ClearedDays = 10) : IContentDef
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
