using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Core.Content;

/// <summary>
/// The raid model V1-C (wave 2, 03.11.2026, ADR 0022; owner's choice Q6/V1 = C, plan <c>docs/audit/03_plan.md</c> §2.C, §7
/// К5–К7, К16–К18; ADR 0014), <c>data/balance/raids.json</c>. <b>How often</b> a raid comes follows the player's wealth in
/// finished goods: every hour an evil faction whose relation is at or below <see cref="FactionBalanceDef.HostileRelation"/>
/// gains anger <c>(baseAngerPerHour + (hostile − relation) × relationAngerPermille / 1000 + goods wealth / wealthPerAnger) ×
/// 1000 / interval</c> and sets out at the cycle's threshold; the soldiers, walls, gates and towers of the player count
/// nowhere (SIM-001, ECO-031). <b>How big</b> it is follows the source camp: the raid points of its level
/// (<see cref="SettlementLevelDef.RaidPoints"/>, the level reached by the day or by the might of events) times the difficulty's
/// size and the faction's adaptation, never more than <see cref="MaxGarrisonSharePermille"/> of the camp's garrison (К17: a
/// weakened camp sends a weaker raid) nor the cap of the player's population (К7). Exactly one definition; all numbers are
/// provisional (the bot checks them, <c>tools/analysis/design-audit.sh</c>).
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="BaseAngerPerHour">Anger gained every hour by a hostile evil faction.</param>
/// <param name="RelationAngerPermille">Extra anger per point of relation below the hostile line, in thousandths.</param>
/// <param name="WealthPerAnger">Points of the player's goods wealth (<see cref="Raids.RaidDecision.GoodsWealth"/>) that give one point of anger per hour.</param>
/// <param name="AngerDecayPerHour">Anger lost every hour while the relation is above the hostile line.</param>
/// <param name="AngerThreshold">Anger at which a raid sets out (before the spread).</param>
/// <param name="ThresholdSpreadPermille">The threshold of each cycle is moved by up to this share either way (factions stream).</param>
/// <param name="CooldownTicks">After a raid ends the faction's anger stays 0 for this many ticks (times the difficulty's interval).</param>
/// <param name="MinArrivalGapTicks">Least ticks between the arrivals of two raids.</param>
/// <param name="MinPoints">Least raid points of a raid (when the camp's garrison allows them).</param>
/// <param name="MaxGarrisonSharePermille">Most of the source settlement's garrison one raid takes, in thousandths (К17).</param>
/// <param name="MinSourceGarrison">A settlement with a smaller garrison sends no raid...</param>
/// <param name="MinSourceGarrisonPermille">...nor one whose garrison is below this share of its level's (its rest after a raid), in thousandths.</param>
/// <param name="MaxFighters">Most fighters in one raid.</param>
/// <param name="GatherTicks">Ticks a raid gathers in its settlement before it marches.</param>
/// <param name="StrategicTicksPerTile">March time per tile of straight distance on the strategic layer.</param>
/// <param name="EntryMarginTiles">The raid enters the map this many tiles outside the player's territory.</param>
/// <param name="WarningTicks">The player is warned at least this many ticks before the raid arrives.</param>
/// <param name="RetreatAtPermille">A raid retreats once its living fighters are at most this share of those that came.</param>
/// <param name="RetreatPowerPermille">
/// Iteration 2 (Б4, 03_combat_design §7.1): the assault commander withdraws once its living power is below this share of the
/// defenders' power at the chosen fronts (besides the routed share of <c>assault.json withdraw</c> and <paramref name="MaxSiegeTicks"/>).
/// </param>
/// <param name="MaxSiegeTicks">A raid retreats after this many ticks on the map.</param>
/// <param name="LootRadiusTiles">A retreating fighter takes its load from a storage (or gold at the center) within this many tiles.</param>
/// <param name="LootPerFighter">
/// Most items one retreating fighter carries off a storage, of the good worth the most there (step 2 wave 2.3г: a part of the most
/// valuable good, no more stacks); 0 takes nothing.
/// </param>
/// <param name="RetaliationMinDays">The retaliation for a destroyed settlement comes after at least this many days...</param>
/// <param name="RetaliationMaxDays">...and at most this many.</param>
/// <param name="RetaliationPermille">Strength and cap of a retaliation, in thousandths of a raid's.</param>
/// <param name="GoldWealthPermille">Goods wealth of one gold coin of the player's treasury, in thousandths.</param>
/// <param name="Difficulty">Size and rhythm of the raids per difficulty (SIM-023).</param>
/// <param name="FirstRaid">The first raid of a small settlement waits (03_plan §C п. 6).</param>
/// <param name="PopulationCaps">Most raid points by the player's residents (К7: by population, not by era), ascending, the first from 0.</param>
/// <param name="Adaptation">How the faction's raids answer the last outcome (К6: never smaller for giving up).</param>
/// <param name="Goods">Value of the items for the raiders' choice of a load and the goods wealth; an item not listed is worth 1 and is no finished good.</param>
/// <param name="TreasuryLoot">How much of the treasury the raiders carry off (К5).</param>
/// <param name="Trophies">Weapons the fallen raiders leave (К18).</param>
/// <param name="CampGrowth">Might a camp gathers from events (03_plan §D п. 5).</param>
/// <param name="Habits">The raid's habits by weight, chosen by seed (03_plan §C п. 3; one system with the siege).</param>
/// <param name="WeakWall">How the habit «weak wall» rates a stretch of the player's wall.</param>
/// <param name="TestRaid">The console's test raid (<c>raidtest</c>, 24.10.2026, P-68).</param>
/// <param name="TrackRevealTiles">
/// Radius in tiles explored around the source camp of a raid once it is found (concept rework step 1, decision Р5): when a scout that went
/// on the raid's track comes home with its camp (<see cref="Core.Raids.Scouting"/>), when the hunters bring word of it after
/// <see cref="ScoutingDef.TrackGuaranteeTicks"/>, and right when the raid ends in a game with easy scouting (the old instant reveal of И4);
/// 0 reveals nothing.
/// </param>
/// <param name="Intel">Iteration 2 (Б10): what one side knows of the other's settlement.</param>
/// <param name="PosadLootPermille">
/// Step 3a, wave 3а.5 (A1-26 «Посад», no fire): the load of a storage in the posad (outside the walls that close the center in,
/// <see cref="Buildings.Enclosure.Walled"/>) counts this many thousandths of its value when a retreating raider picks its loot, so the raiders
/// rob the posad first; 1000 is no preference.
/// </param>
public sealed record RaidBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(0, 1000)] int BaseAngerPerHour,
    [property: Range(0, 100000)] int RelationAngerPermille,
    [property: Range(1, 10000000)] [property: Description("Goods wealth that gives one point of anger per hour (finished goods and the treasury; no soldiers, walls or towers).")] int WealthPerAnger,
    [property: Range(0, 1000)] int AngerDecayPerHour,
    [property: Range(1, 1000000)] int AngerThreshold,
    [property: Range(0, 999)] int ThresholdSpreadPermille,
    [property: Range(0, 10000000)] int CooldownTicks,
    [property: Range(0, 10000000)] int MinArrivalGapTicks,
    [property: Range(0, 100000)] int MinPoints,
    [property: Range(0, 1000)] [property: Description("Most of the source camp's garrison one raid takes, in thousandths (К17: a weakened camp sends a weaker raid).")] int MaxGarrisonSharePermille,
    [property: Range(0, 100000)] int MinSourceGarrison,
    [property: Range(0, 1000)] [property: Description("A camp sends no raid while its garrison is below this share of its level's, in thousandths.")] int MinSourceGarrisonPermille,
    [property: Range(1, 1000)] int MaxFighters,
    [property: Range(0, 1000000)] int GatherTicks,
    [property: Range(1, 1000)] int StrategicTicksPerTile,
    [property: Range(0, 1024)] int EntryMarginTiles,
    [property: Range(0, 1000000)] int WarningTicks,
    [property: Range(0, 1000)] int RetreatAtPermille,
    [property: Range(0, 10000)] [property: Description("Iteration 2 (Б4): the assault commander withdraws once its living power is below this share of the defenders' power at its fronts, in thousandths.")]
    int RetreatPowerPermille,
    [property: Range(1, 10000000)] int MaxSiegeTicks,
    [property: Range(0, 1024)] int LootRadiusTiles,
    [property: Range(0, 10000)] [property: Description("Most items one retreating fighter carries off a storage, of the good worth the most there; 0 takes nothing.")]
    int LootPerFighter,
    [property: Range(0, 1000)] int RetaliationMinDays,
    [property: Range(0, 1000)] int RetaliationMaxDays,
    [property: Range(0, 100000)] int RetaliationPermille,
    [property: Range(0, 100000)] [property: Description("Goods wealth of one gold coin of the treasury, in thousandths.")] int GoldWealthPermille,
    [property: Description("Size and rhythm of the raids per difficulty (SIM-023).")] RaidDifficultiesDef Difficulty,
    [property: Description("The first raid of a small settlement waits (03_plan §C п. 6).")] FirstRaidDef FirstRaid,
    [property: Description("Most raid points by the player's residents, ascending, the first from 0 residents (К7).")] IReadOnlyList<PopulationCapDef> PopulationCaps,
    [property: Description("How the faction's raids answer the last outcome (К6).")] RaidAdaptationDef Adaptation,
    [property: Description("Value of the items (loot choice, goods wealth); an item not listed is worth 1 and no finished good.")] IReadOnlyList<RaidGoodsDef> Goods,
    [property: Description("How much of the treasury the raiders carry off (К5).")] TreasuryLootDef TreasuryLoot,
    [property: Description("Weapons the fallen raiders leave (К18).")] TrophiesDef Trophies,
    [property: Description("Might a camp gathers from events (03_plan §D п. 5).")] CampGrowthDef CampGrowth,
    [property: Description("The raid's habits by weight, chosen by seed (03_plan §C п. 3).")] IReadOnlyList<RaidHabitDef> Habits,
    [property: Description("How the habit «weak_wall» rates a stretch of the player's wall.")] WeakWallDef WeakWall,
    [property: Description("The console's test raid, raidtest (24.10.2026).")] TestRaidDef? TestRaid = null,
    [property: Range(0, FogBalanceDef.MaxRadius)] [property: Description("Tiles explored around a raid's source camp once it is found: a scout on the raid's track comes home with it, the hunters bring word of it, or (easy scouting) the raid ends (step 1, Р5). 0: none.")] int TrackRevealTiles = 0,
    [property: Description("Iteration 2 (Б10): what one side knows of the other's settlement — how the knowledge ages and when the camps strike while the army is away. Omitted: no intel weight.")] RaidIntelDef? Intel = null,
    [property: Range(0, 100000)] [property: Description("Step 3a (A1-26): a load of a storage in the posad (outside the walls that close the center in) counts this many thousandths of its value when a raider picks its loot, so the posad is robbed first; 1000: no preference (provisional).")] int PosadLootPermille = 1000) : IContentDef
{
    /// <summary>The test raid's numbers (<see cref="TestRaid"/>); the content check makes sure the data gives them.</summary>
    /// <exception cref="InvalidOperationException">The definition has no test raid section (only one built in code can lack it).</exception>
    public TestRaidDef TestRaidRules => TestRaid ?? throw new InvalidOperationException($"Raid balance '{Id}' has no 'testRaid' section.");

    /// <summary>The size and rhythm of <paramref name="difficulty"/>.</summary>
    public RaidDifficultyDef DifficultyOf(Sim.Difficulty difficulty) => difficulty switch
    {
        Sim.Difficulty.Peaceful => Difficulty.Peaceful,
        Sim.Difficulty.Hard => Difficulty.Hard,
        _ => Difficulty.Normal,
    };

    /// <summary>The most raid points against a settlement of <paramref name="residents"/> residents (К7); the first cap without caps.</summary>
    public int PopulationCap(int residents)
    {
        int cap = PopulationCaps.Count == 0 ? int.MaxValue : PopulationCaps[0].Points;
        foreach (PopulationCapDef step in PopulationCaps)
        {
            if (residents >= step.Residents)
            {
                cap = step.Points;
            }
        }

        return cap;
    }

    /// <summary>The goods entry of <paramref name="item"/>, or null when the item is not listed (worth 1, no finished good).</summary>
    public RaidGoodsDef? GoodsOf(string item)
    {
        foreach (RaidGoodsDef goods in Goods)
        {
            if (string.Equals(goods.Item, item, StringComparison.Ordinal))
            {
                return goods;
            }
        }

        return null;
    }

    /// <summary>Checks the ordered pairs and the sections (references are checked by the catalog).</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (RetaliationMinDays > RetaliationMaxDays)
        {
            yield return ("retaliationMinDays", "retaliationMinDays must not be above retaliationMaxDays.");
        }

        if (TestRaid is null)
        {
            yield return ("testRaid", "The raid balance needs a 'testRaid' section.");
        }

        if (Difficulty is null || FirstRaid is null || PopulationCaps is null || Adaptation is null || Goods is null || TreasuryLoot is null
            || Trophies is null || CampGrowth is null || Habits is null || WeakWall is null)
        {
            yield return ("$", "The raid balance needs every section: difficulty, firstRaid, populationCaps, adaptation, goods, treasuryLoot, trophies, campGrowth, habits, weakWall.");
            yield break;
        }

        foreach ((string name, RaidDifficultyDef? level) in new[] { ("peaceful", Difficulty.Peaceful), ("normal", Difficulty.Normal), ("hard", Difficulty.Hard) })
        {
            if (level is null)
            {
                yield return ($"difficulty.{name}", $"The difficulty '{name}' is missing.");
            }
            else if ((level.SizePermille == 0) != (level.IntervalPermille == 0))
            {
                yield return ($"difficulty.{name}", "sizePermille and intervalPermille are 0 together (no raids) or both above 0.");
            }
        }

        for (int i = 0; i < PopulationCaps.Count; i++)
        {
            if (i == 0 ? PopulationCaps[0].Residents != 0 : PopulationCaps[i].Residents <= PopulationCaps[i - 1].Residents)
            {
                yield return ($"populationCaps[{i}].residents", "The caps go up by residents, the first from 0.");
            }
        }

        if (PopulationCaps.Count == 0)
        {
            yield return ("populationCaps", "At least one population cap (from 0 residents).");
        }

        if (!(Adaptation.MinPermille <= 1000 && 1000 <= Adaptation.MaxPermille))
        {
            yield return ("adaptation", "adaptation.minPermille <= 1000 <= adaptation.maxPermille: a fresh faction starts at 1000.");
        }

        var items = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Goods.Count; i++)
        {
            if (!items.Add(Goods[i].Item))
            {
                yield return ($"goods[{i}].item", $"Item '{Goods[i].Item}' is listed twice.");
            }
        }

        var units = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Trophies.PerUnit.Count; i++)
        {
            if (!units.Add(Trophies.PerUnit[i].Unit))
            {
                yield return ($"trophies.perUnit[{i}].unit", $"Unit '{Trophies.PerUnit[i].Unit}' has two trophies.");
            }
        }

        var habits = new HashSet<string>(StringComparer.Ordinal);
        int weight = 0;
        for (int i = 0; i < Habits.Count; i++)
        {
            if (!Raids.RaidHabits.TryParse(Habits[i].Id, out Raids.RaidHabit habit) || habit == Raids.RaidHabit.None)
            {
                yield return ($"habits[{i}].id", $"'{Habits[i].Id}' is no habit ({string.Join(", ", Raids.RaidHabits.Names.Skip(1))}).");
            }

            if (!habits.Add(Habits[i].Id))
            {
                yield return ($"habits[{i}].id", $"Habit '{Habits[i].Id}' is listed twice.");
            }

            weight += Habits[i].Weight;
        }

        if (weight == 0)
        {
            yield return ("habits", "At least one habit with a weight above 0.");
        }
    }
}

/// <summary>The raids' size and rhythm on the three difficulties (SIM-023: hard is a real handle of the threat's pace).</summary>
/// <param name="Peaceful">Peaceful (0 and 0: no raids).</param>
/// <param name="Normal">Normal.</param>
/// <param name="Hard">Hard.</param>
public sealed record RaidDifficultiesDef(RaidDifficultyDef Peaceful, RaidDifficultyDef Normal, RaidDifficultyDef Hard) : IContentSection;

/// <summary>A difficulty's raids.</summary>
/// <param name="SizePermille">Raid points times this, in thousandths (also the population cap); 0: no raids.</param>
/// <param name="IntervalPermille">The time between raids times this, in thousandths: the anger grows by 1000 / this, the cooldown lasts this share; 0: no raids.</param>
public sealed record RaidDifficultyDef(
    [property: Range(0, 10000)] [property: Description("Raid points (and the population cap) times this, in thousandths; 0: no raids.")] int SizePermille,
    [property: Range(0, 10000)] [property: Description("Time between raids times this, in thousandths (anger × 1000 / this, cooldown × this / 1000); 0: no raids.")] int IntervalPermille)
    : IContentSection;

/// <summary>
/// Intel without cheats (iteration 2, Б10, 03_combat_design §4.4, §16 п. 11): how a record of what one side saw of the other's settlement
/// ages, when a camp's wolf scout watches the player's town, and how much likelier a raid is once it saw the army leave.
/// </summary>
/// <param name="AgePermillePerDay">An unseen garrison's range widens by this many thousandths on each side per day since it was seen.</param>
/// <param name="ScoutAngerPermille">A camp's wolf scout watches the player's town each hour while the faction's anger is at least this share of its cycle's threshold.</param>
/// <param name="AwayRaidWeightPermille">While its scout saw the player's army away on a campaign, the faction's anger grows this many thousandths as fast.</param>
public sealed record RaidIntelDef(
    [property: Range(0, 1000)] [property: Description("An unseen garrison's range widens by this many thousandths on each side per day since it was seen.")] int AgePermillePerDay,
    [property: Range(0, 1000)] [property: Description("A camp's wolf scout watches the town each hour while the anger is at least this share of the threshold, in thousandths.")] int ScoutAngerPermille,
    [property: Range(1000, 10000)] [property: Description("The anger grows this many thousandths as fast while the scout saw the army away.")] int AwayRaidWeightPermille) : IContentSection;

/// <summary>The first raid of a small settlement (03_plan §C п. 6): not before <paramref name="MinDay"/> while it has fewer than <paramref name="BelowResidents"/> residents; it is always announced.</summary>
/// <param name="MinDay">The day before which no raid comes to a small settlement.</param>
/// <param name="BelowResidents">A settlement with fewer residents is small.</param>
public sealed record FirstRaidDef(
    [property: Range(0, 10000)] [property: Description("No raid before this day while the settlement has fewer than belowResidents residents.")] int MinDay,
    [property: Range(0, 1000)] [property: Description("A settlement with fewer residents waits for its first raid until minDay.")] int BelowResidents) : IContentSection;

/// <summary>One step of the population cap (К7).</summary>
/// <param name="Residents">From this many residents of the player...</param>
/// <param name="Points">...a raid carries at most this many raid points (times the difficulty's size).</param>
public sealed record PopulationCapDef(
    [property: Range(0, 100000)] int Residents,
    [property: Range(0, 1000000)] int Points) : IContentSection;

/// <summary>
/// The adaptation of a faction's raids (К6): after a raid the player broke (its losses reached the retreat line) the next
/// raids of the faction grow by <paramref name="StepUpPermille"/>; after one the player fought (killed at least
/// <paramref name="FoughtPermille"/> of the raiders or lost a soldier) but did not break, they shrink by
/// <paramref name="StepDownPermille"/> and the faction rests <paramref name="ReliefTicks"/> longer; a raid the player let in
/// without a fight changes nothing — giving up never makes the raids smaller.
/// </summary>
/// <param name="MinPermille">Lowest multiplier.</param>
/// <param name="MaxPermille">Highest multiplier.</param>
/// <param name="StepUpPermille">Added after a broken raid.</param>
/// <param name="StepDownPermille">Taken off after a lost fight.</param>
/// <param name="FoughtPermille">Share of the raiders killed at which the player fought, in thousandths.</param>
/// <param name="ReliefTicks">Extra rest of the faction after a lost fight.</param>
public sealed record RaidAdaptationDef(
    [property: Range(0, 1000)] int MinPermille,
    [property: Range(1000, 10000)] int MaxPermille,
    [property: Range(0, 1000)] int StepUpPermille,
    [property: Range(0, 1000)] int StepDownPermille,
    [property: Range(0, 1000)] [property: Description("Share of the raiders killed at which the player fought, in thousandths.")] int FoughtPermille,
    [property: Range(0, 10000000)] [property: Description("Extra rest of the faction after a lost fight, in ticks.")] int ReliefTicks) : IContentSection;

/// <summary>An item's value to the raiders and in the goods wealth.</summary>
/// <param name="Item">Item id.</param>
/// <param name="Value">Value of one item: a raider takes the load (count capped by the load) of the highest value.</param>
/// <param name="Finished">True for a finished good: it counts in the goods wealth that calls the raids.</param>
public sealed record RaidGoodsDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(0, 100000)] int Value,
    bool Finished) : IContentSection;

/// <summary>The raiders and the treasury (К5): retreating raiders that reach the settlement center take gold.</summary>
/// <param name="MaxPermille">A raid carries off at most this share of the treasury it found, in thousandths.</param>
/// <param name="PerRaiderPermille">One raider at the center takes this share of the treasury it found, in thousandths.</param>
public sealed record TreasuryLootDef(
    [property: Range(0, 1000)] [property: Description("Most of the treasury one raid carries off, in thousandths.")] int MaxPermille,
    [property: Range(0, 1000)] [property: Description("Share of the treasury one raider at the center takes, in thousandths.")] int PerRaiderPermille) : IContentSection;

/// <summary>
/// The weapons the fallen raiders of a beaten or broken raid leave (К18: a norm, so trophies never replace the forge): per unit
/// one item for every <see cref="TrophyDef.PerKilled"/> killed, at most <paramref name="MaxPerRaid"/> items a raid.
/// </summary>
/// <param name="MaxPerRaid">Most trophies of one raid.</param>
/// <param name="PerUnit">The trophies per unit.</param>
public sealed record TrophiesDef(
    [property: Range(0, 1000)] [property: Description("Most trophies of one raid (the common norm).")] int MaxPerRaid,
    IReadOnlyList<TrophyDef> PerUnit) : IContentSection;

/// <summary>One unit's trophy.</summary>
/// <param name="Unit">Unit id.</param>
/// <param name="Item">Item it leaves.</param>
/// <param name="PerKilled">One item per this many killed.</param>
public sealed record TrophyDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(1, 1000)] int PerKilled) : IContentSection;

/// <summary>
/// The might a camp gathers from events (03_plan §D п. 5, К16): it reaches its next level once the might reaches the level's
/// <see cref="SettlementLevelDef.Might"/>, before the day; the calendar remains the floor.
/// </summary>
/// <param name="PerStolenStack">Might per load a raid carried home (one per thief that carried goods off).</param>
/// <param name="PerKilledResident">Might per resident of the player a raid killed.</param>
/// <param name="PerCapture">Might per captive taken (wave 6).</param>
/// <param name="TributeGoldPerMight">Tribute gold that gives one might (wave 6, К16: the player sees the orcs grow rich on it).</param>
public sealed record CampGrowthDef(
    [property: Range(0, 10000)] int PerStolenStack,
    [property: Range(0, 10000)] int PerKilledResident,
    [property: Range(0, 10000)] int PerCapture,
    [property: Range(1, 1000000)] int TributeGoldPerMight) : IContentSection;

/// <summary>A habit of the raids and its weight (<see cref="Raids.RaidHabit"/>).</summary>
/// <param name="Id">Habit id: <c>direct</c> or <c>weak_wall</c>.</param>
/// <param name="Weight">Relative weight (0: never).</param>
public sealed record RaidHabitDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 1000)] int Weight) : IContentSection;

/// <summary>
/// How the habit «weak wall» rates a stretch of the player's wall (lower is weaker): every soldier of the player within
/// <paramref name="DefenderRadiusTiles"/> adds <paramref name="DefenderPoints"/>, every tower within
/// <paramref name="TowerRadiusTiles"/> <paramref name="TowerPoints"/>, the wall's height <paramref name="RaisePoints"/> per
/// level of raise, and every <paramref name="TilesPerPoint"/> tiles from the entry one more.
/// </summary>
/// <param name="DefenderRadiusTiles">Soldiers this near count.</param>
/// <param name="DefenderPoints">Points per soldier.</param>
/// <param name="TowerRadiusTiles">Towers this near count.</param>
/// <param name="TowerPoints">Points per tower.</param>
/// <param name="RaisePoints">Points per level of the wall's raise.</param>
/// <param name="TilesPerPoint">Tiles of distance from the entry per point.</param>
/// <param name="CauldronRadiusTiles">Wave 5b-1: a gate with a cauldron (<see cref="OilDef"/>) this near counts (0: never).</param>
/// <param name="CauldronPoints">Wave 5b-1: points per gate with a cauldron that near; the habit «direct» also rates the gates by these numbers.</param>
public sealed record WeakWallDef(
    [property: Range(0, 64)] int DefenderRadiusTiles,
    [property: Range(0, 10000)] int DefenderPoints,
    [property: Range(0, 64)] int TowerRadiusTiles,
    [property: Range(0, 10000)] int TowerPoints,
    [property: Range(0, 10000)] int RaisePoints,
    [property: Range(1, 1000)] int TilesPerPoint,
    [property: Range(0, 64)] [property: Description("Wave 5b-1: a gate with a cauldron this near counts (0: never).")] int CauldronRadiusTiles = 0,
    [property: Range(0, 10000)] [property: Description("Wave 5b-1: points per gate with a cauldron that near; the habit direct rates the gates by the same numbers.")] int CauldronPoints = 0) : IContentSection;
