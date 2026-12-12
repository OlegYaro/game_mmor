using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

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
/// <param name="Trail">Step 3b (A2-01): the trail a raid leaves on the world map (<see cref="RaidTrailDef"/>); null: no trail.</param>
/// <param name="WarPaths">
/// Step 3b (WLD-11): the war paths of the camps (<see cref="WarPathDef"/>, <see cref="Raids.WarPathRules"/>): a raid marches from its camp along the
/// camp's path and enters where it crosses into the territory; null: every raid comes along the straight line, as before.
/// </param>
/// <param name="ApproachTiles">
/// Step 3b (VIS-25): a raid's fighters appear this many tiles further out than its entry tile, along the way it came (at its old arrival tick),
/// walk in from there and leave the map there; 0: they appear and leave at the entry tile.
/// </param>
/// <param name="Tiers">
/// Step 3b, wave 3б.7 (A2-26): the ladder of threats (<see cref="RaidTierDef"/>, <see cref="Raids.RaidTiers"/>), lowest first: a raid the camps
/// decide by themselves takes the highest step both the player's era and its camp's level have reached; null or empty: every raid is as before.
/// </param>
/// <param name="FleeAtSoldierTiles">
/// Step 3b, wave 3б.7 (A2-26): a raid of a step whose objective is <c>edge</c> (the thieves) turns back once a soldier of the player is this many
/// tiles from one of them (Chebyshev).
/// </param>
/// <param name="Stands">
/// Step 3b, wave 3б.8 (A2-17): the raids' forward stands (<see cref="StandDef"/>, <see cref="Raids.StandRules"/>); null: no stands, every raid sets out
/// from its camp, as before.
/// </param>
/// <param name="Abduction">
/// Step 3b, wave 3б.11 (A2-19): the residents a raid carries off (<see cref="AbductionDef"/>, <see cref="Raids.AbductionRules"/>); null: nobody is
/// carried off, as before.
/// </param>
/// <param name="SearchRewards">
/// Step 3b, wave 3б.13 (A2-18, A2-24): the loot held at the raiders' camp, the watch of a found camp and the earlier word of a found clan's raid
/// (<see cref="SearchRewardsDef"/>, <see cref="Raids.LootRules"/>, <see cref="Raids.CampWatch"/>); null: none of them, as before.
/// </param>
/// <param name="Fork">
/// Step 3b, wave 3б.14 (A2-07): the fork of a raid's way back and the scout's letter at it (<see cref="TrailForkDef"/>, <see cref="Raids.TrackFork"/>);
/// null: no way back forks, as before.
/// </param>
/// <param name="WarReadiness">
/// Step 4, wave 4.4 (A3-01): the player's readiness for war (<see cref="WarReadinessDef"/>, <see cref="Raids.WarReadiness"/>): the camps reach their
/// levels and learn their engines by it instead of by the calendar alone; null: always ready (1000), no letters.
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
    [property: Range(0, 100000)] [property: Description("Step 3a (A1-26): a load of a storage in the posad (outside the walls that close the center in) counts this many thousandths of its value when a raider picks its loot, so the posad is robbed first; 1000: no preference (provisional).")] int PosadLootPermille = 1000,
    [property: Description("Step 3b (A2-01): the trail a raid leaves on the world map — how strong it is laid and how it cools. Omitted: raids leave no trail.")] RaidTrailDef? Trail = null,
    [property: Description("Step 3b (WLD-11): the camps' war paths — a raid marches along its camp's path and enters where it crosses into the territory. Omitted: raids come along the straight line.")] WarPathDef? WarPaths = null,
    [property: Range(0, 1024)] [property: Description("Step 3b (VIS-25): a raid's fighters appear this many tiles further out than its entry, along the way it came, walk in and leave there. 0: at the entry.")] int ApproachTiles = 0,
    [property: Description("Step 3b (A2-26): the ladder of threats, lowest first — theft, foray, raid, assault. A raid the camps decide takes the highest step both the player's era and its camp's level reached. Omitted: every raid as before.")] IReadOnlyList<RaidTierDef>? Tiers = null,
    [property: Range(0, 64)] [property: Description("Step 3b (A2-26): thieves (a step with the objective edge) turn back once a soldier of the player is this many tiles from one of them.")] int FleeAtSoldierTiles = 0,
    [property: Description("Step 3b (A2-17): a camp's first raid pitches a forward stand on its war path, and its raids set out from there. Omitted: no stands, every raid from its camp.")] StandDef? Stands = null,
    [property: Description("Step 3b (A2-19): a raid that leaves on its own carries a resident off; he waits at its camp or stand, without a term, until the player takes it. Omitted: nobody is carried off.")] AbductionDef? Abduction = null,
    [property: Description("Step 3b (A2-18, A2-24): the rewards of the search — the loot lies at the raiders' camp for a while and comes back when the player takes it; a scout watches a found camp; a found clan's raid is told earlier. Omitted: none of them.")] SearchRewardsDef? SearchRewards = null,
    [property: Description("Step 3b (A2-07): the way back of a raid may fork — some of the survivors walk off to an abandoned site (or, from a stand, to its camp); the scout at the fork writes and waits for the player's word. Omitted: no fork.")] TrailForkDef? Fork = null,
    [property: Description("Step 4 (A3-01): the player's readiness for war, 0…1000, by the era, the residents, the soldiers, the stone walls and the towers; the camps grow and learn their engines by it, and its steps come as letters. Omitted: always ready (1000), no letters.")] WarReadinessDef? WarReadiness = null) : IContentDef
{
    /// <summary>The ladder of threats (<see cref="Tiers"/>), never null; empty: every raid is as before.</summary>
    [JsonIgnore]
    public IReadOnlyList<RaidTierDef> TierList => Tiers ?? [];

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

        if (Trail is { } trail && trail.BaseStrength > trail.MaxStrength)
        {
            yield return ("trail.baseStrength", "A trail's base strength must not be above its maxStrength.");
        }

        if (Trail is { TownMaxTiles: > 0, TownStepTicks: 0 })
        {
            yield return ("trail.townStepTicks", "A town stretch of the trail (townMaxTiles above 0) needs townStepTicks above 0.");
        }

        foreach ((string path, string message) in CheckTiers())
        {
            yield return (path, message);
        }

        // Step 4, wave 4.3 (A2-28): the lesson's force is not empty, fits the raid's most, and its step is a step of the ladder.
        if (FirstRaid.Composition is { } lesson)
        {
            int count = lesson.Sum(u => u?.Count ?? 0);
            if (count == 0 || count > MaxFighters)
            {
                yield return ("firstRaid.composition", $"The first raid's force has {count} fighters; it needs 1..maxFighters ({MaxFighters}).");
            }

            if (lesson.Select(u => u?.Unit).Distinct(StringComparer.Ordinal).Count() != lesson.Count)
            {
                yield return ("firstRaid.composition", "The first raid's force lists a unit twice.");
            }
        }

        if (FirstRaid.Tier is { } lessonTier && !TierList.Any(t => string.Equals(t?.Id, lessonTier, StringComparison.Ordinal)))
        {
            yield return ("firstRaid.tier", $"'{lessonTier}' is no step of the ladder of threats.");
        }

        if (Stands is { } stands && stands.StandMinTiles > stands.StandMaxTiles)
        {
            yield return ("stands.standMinTiles", "A stand's standMinTiles must not be above its standMaxTiles.");
        }

        if (Stands is { } garrison && garrison.StandGarrison > garrison.StandGarrisonMax)
        {
            yield return ("stands.standGarrison", "A stand's standGarrison must not be above its standGarrisonMax.");
        }

        foreach ((string path, string message) in WarReadiness?.CheckConsistency() ?? [])
        {
            yield return (path, message);
        }
    }

    // Step 3b (A2-26): the ladder's steps have their own ids and a known objective, their fighters fit the raid's most, and they climb: no step
    // asks for fewer fighters or a lower camp than the one below it. The eras are references (the catalog checks them and their order).
    private IEnumerable<(string Path, string Message)> CheckTiers()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < TierList.Count; i++)
        {
            RaidTierDef tier = TierList[i];
            if (tier is null)
            {
                yield return ($"tiers[{i}]", "A step of the ladder is missing.");
                continue;
            }

            if (!ids.Add(tier.Id))
            {
                yield return ($"tiers[{i}].id", $"Step '{tier.Id}' is listed twice.");
            }

            if (!Raids.RaidTiers.TryParseObjective(tier.Objective, out _))
            {
                yield return ($"tiers[{i}].objective", $"'{tier.Objective}' is no objective ({string.Join(", ", Raids.RaidTiers.Objectives)}).");
            }

            if (tier.MinFighters > tier.MaxFighters || tier.MaxFighters > MaxFighters)
            {
                yield return ($"tiers[{i}].maxFighters", "A step needs minFighters <= maxFighters <= the raid's maxFighters.");
            }

            if (i > 0 && TierList[i - 1] is { } below && (tier.MinFighters < below.MinFighters || tier.MinCampLevel < below.MinCampLevel))
            {
                yield return ($"tiers[{i}]", "The ladder climbs: a step asks for no fewer fighters and no lower camp than the one below it.");
            }

            if (Raids.RaidTiers.TryParseObjective(tier.Objective, out Raids.RaidObjective objective) && objective == Raids.RaidObjective.Edge
                && FleeAtSoldierTiles == 0)
            {
                yield return ("fleeAtSoldierTiles", $"The thieves of step '{tier.Id}' (objective edge) need fleeAtSoldierTiles above 0.");
            }
        }

        if (TierList.Count > 0 && TierList[0] is { MinCampLevel: not 1 })
        {
            yield return ("tiers[0].minCampLevel", "The first step opens at camp level 1, so every raid the camps decide has a step.");
        }
    }
}

/// <summary>
/// One step of the ladder of threats (concept rework step 3b, wave 3б.7, A2-26, <see cref="Raids.RaidTiers"/>): the raids grow with the town and
/// change their kind — thieves at the edge, a foray on a storage, a raid with ladders on the center, an assault with siege engines. A raid the camps
/// decide by themselves (<see cref="Raids.RaidDecision"/>) takes the highest step whose <see cref="MinPlayerEra"/> the player's era has reached and
/// whose <see cref="MinCampLevel"/> its source camp has reached (the lower of the two); a retaliation, the Great Horde and the console's raids are
/// not on the ladder. All numbers are provisional ([предложение], P-312).
/// </summary>
/// <param name="Id">The step's id (<c>theft</c>, <c>foray</c>, <c>raid</c>, <c>assault</c>); the warning names it.</param>
/// <param name="MinFighters">
/// The fewest fighters the step is told as (the letter's and the raid block's band); the raid's points decide how many really come.
/// </param>
/// <param name="MaxFighters">Most fighters of a raid of this step (the plan stops buying there; at most the raid's <see cref="RaidBalanceDef.MaxFighters"/>).</param>
/// <param name="Engines">True: the plan may buy siege engines (the ram for a gate, the catapult, the mantlet); false: infantry only.</param>
/// <param name="Objective">
/// Where it goes: <c>edge</c> — the storage nearest to its entry that holds something to take (else a field), outside the walls; <c>storage</c> — the
/// storage with the most valuable load it can walk up to; <c>center</c> — the settlement's center, storming walls with the assault's commander, as
/// every raid before.
/// </param>
/// <param name="RetreatAtPermille">The raid turns back once its living fighters are at most this share of those that came.</param>
/// <param name="MinPlayerEra">The player's era (an id of <c>eras.json</c>) from which this step comes.</param>
/// <param name="MinCampLevel">The source camp's level (from 1, as the army's <c>minLevel</c>) from which this step comes.</param>
public sealed record RaidTierDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 1000)] [property: Description("The fewest fighters the step is told as (the band in the letter); the points decide how many come.")] int MinFighters,
    [property: Range(1, 1000)] [property: Description("Most fighters of a raid of this step (at most the raid's maxFighters).")] int MaxFighters,
    [property: Description("True: the plan may buy siege engines; false: infantry only.")] bool Engines,
    [property: Description("Where it goes: edge (the storage nearest to its entry, else a field, outside the walls; flees from soldiers), storage (the richest storage it can reach), center (the settlement's center, storming walls).")] string Objective,
    [property: Range(0, 1000)] [property: Description("The raid turns back once its living fighters are at most this share of those that came, in thousandths.")] int RetreatAtPermille,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The player's era (eras.json id) from which this step comes.")] string MinPlayerEra,
    [property: Range(1, 16)] [property: Description("The source camp's level (from 1) from which this step comes.")] int MinCampLevel) : IContentSection;

/// <summary>
/// The raids' forward stands (concept rework step 3b, wave 3б.8, A2-17, <see cref="Raids.StandRules"/>): when a camp first decides a raid of its own and
/// has no stand, it pitches one on its war path (three tents, a fire, a pile of loot, no wall), and its raids set out from there — a shorter march, a
/// shorter and fresher trail. The stand's garrison guards it and grows day by day; the raid's survivors come back to it. A stand no raid left for
/// <see cref="StandLeaveDays"/> days is left: an abandoned stand, a place of the search. In winter no stand is pitched, but a standing one stays
/// (<see cref="NoPitchInWinter"/>). All numbers are provisional ([предложение], P-313).
/// </summary>
/// <param name="StandMinTiles">The stand stands at least this many tiles (Euclidean) from the center of the player's town.</param>
/// <param name="StandMaxTiles">...and at most this many.</param>
/// <param name="StandClearance">...and at least this many from any other settlement that stands and from every site of the world generator.</param>
/// <param name="StandGarrison">The stand's garrison when it is pitched, in raid points.</param>
/// <param name="StandGrowthPermillePerDay">The garrison grows by this share of <paramref name="StandGarrison"/> a day (credited hour by hour), off the map.</param>
/// <param name="StandGarrisonMax">The garrison never grows above this; the survivors beyond it go home to the camp.</param>
/// <param name="StandLeaveDays">A stand no raid set out from for this many whole days is left.</param>
/// <param name="NoPitchInWinter">True: no stand is pitched in winter (a raid then comes from its camp); a stand pitched before stays.</param>
/// <param name="StandCampaignCap">
/// Step 3b, wave 3б.9 (A2-17, P-314): most fighters a campaign on a stand takes (militia counted), and no siege engine: a stand is the small war of
/// the second stage, a camp the big one of the third.
/// </param>
/// <param name="StandGlory">Wave 3б.9: the chief's fame for a stand plundered or burnt (the deed <c>stand_taken</c>).</param>
/// <param name="StandPeaceDays">
/// Wave 3б.9: a stand plundered or burnt keeps its clan's raids away this many whole days (the faction's cooldown); its clan sends no retaliation
/// for it.
/// </param>
public sealed record StandDef(
    [property: Range(1, 4096)] [property: Description("The stand stands at least this many tiles from the town's center.")] int StandMinTiles,
    [property: Range(1, 4096)] [property: Description("...and at most this many.")] int StandMaxTiles,
    [property: Range(0, 4096)] [property: Description("...and at least this many from any other standing settlement and every site of the generator.")] int StandClearance,
    [property: Range(0, 100000)] [property: Description("The stand's garrison when it is pitched, in raid points.")] int StandGarrison,
    [property: Range(0, 10000)] [property: Description("The garrison grows by this share of standGarrison a day, in thousandths (hour by hour, off the map).")] int StandGrowthPermillePerDay,
    [property: Range(0, 100000)] [property: Description("The garrison never grows above this; survivors beyond it go home to the camp.")] int StandGarrisonMax,
    [property: Range(1, 1000)] [property: Description("A stand no raid set out from for this many whole days is left.")] int StandLeaveDays,
    [property: Description("True: no stand is pitched in winter (the raid comes from its camp); a stand pitched before stays.")] bool NoPitchInWinter,
    [property: Range(1, 1000)] [property: Description("Most fighters a campaign on a stand takes (militia counted), and no siege engine.")] int StandCampaignCap,
    [property: Range(0, 100000)] [property: Description("The chief's fame for a stand plundered or burnt.")] int StandGlory,
    [property: Range(0, 1000)] [property: Description("A stand plundered or burnt keeps its clan's raids away this many whole days; no retaliation for it.")] int StandPeaceDays) : IContentSection;

/// <summary>
/// The residents a raid carries off (concept rework step 3b, wave 3б.11, A2-19, <see cref="Raids.AbductionRules"/>): a retreating raider next to a
/// resident of the player who is neither in a shelter nor a soldier nor at the militia's posts seizes him and carries him off the map; killed before
/// he is out, the raider drops him. A raid that leaves on its own (not repelled) takes him to its source — a stand or a camp —, where he waits without a
/// term (the owner's decision of 09.12.2026) until the player plunders, burns, destroys or subjugates it; a stand left by its clan hands him on to its
/// camp. While he is away he eats nothing, pays nothing and works nowhere, his house keeps his place, and the newcomers do not count him. All numbers
/// are provisional ([предложение], P-316).
/// </summary>
/// <param name="AbductPerRaid">Most residents one raid carries off.</param>
/// <param name="AbductReachTiles">A retreating raider seizes a resident this many tiles (Chebyshev) from him.</param>
/// <param name="ClothBonus">The way back of a raid that carries a resident off shows rags of his clothes and is this much stronger.</param>
/// <param name="FirstRaidSafe">True: nobody is carried off before the first raid on the player has ended (the first raid teaches, it does not take).</param>
public sealed record AbductionDef(
    [property: Range(1, 16)] [property: Description("Most residents one raid carries off.")] int AbductPerRaid,
    [property: Range(1, 8)] [property: Description("A retreating raider seizes a resident this many tiles (Chebyshev) from him.")] int AbductReachTiles,
    [property: Range(0, 1000)] [property: Description("The way back of a raid that carries a resident off shows rags and is this much stronger.")] int ClothBonus,
    [property: Description("True: nobody is carried off before the first raid on the player has ended.")] bool FirstRaidSafe) : IContentSection;

/// <summary>
/// The rewards of the search (concept rework step 3b, wave 3б.13, A2-18, A2-24): what a found camp gives a player who does not go to war. The loads
/// a raid carried off lie at its camp or stand <see cref="LootKeepDays"/> whole days once its survivors are home (<see cref="Raids.LootRules"/>); the
/// player who plunders or burns that place in time gets them back with <see cref="LootReturnBonusPermille"/> more. A scout told to stay at a found camp
/// or stand watches it up to <see cref="WatchDays"/> days (<see cref="Raids.CampWatch"/>): every hour an ambush may wound him
/// (<see cref="WatchAmbushPermilleHour"/>), and a raid the place gathers is told at once. A raid of a clan whose camp (or stand) the player found is
/// told <see cref="KnownWarnBonusTicks"/> earlier. All numbers are provisional ([предложение], P-318).
/// </summary>
/// <param name="LootKeepDays">Whole days the loot lies at its holder before it is eaten up.</param>
/// <param name="LootReturnBonusPermille">The loot the player takes back from its holder comes with this many thousandths more.</param>
/// <param name="WatchDays">Most whole days a scout watches a found camp or stand.</param>
/// <param name="WatchAmbushPermilleHour">The chance, in thousandths, that a watching scout is ambushed in an hour: wounded, he walks home.</param>
/// <param name="KnownWarnBonusTicks">A raid from a camp or stand the player found is told this many ticks earlier.</param>
public sealed record SearchRewardsDef(
    [property: Range(1, 1000)] [property: Description("Whole days the loot lies at the raiders' camp or stand before it is eaten up.")] int LootKeepDays,
    [property: Range(0, 10000)] [property: Description("The loot taken back from its holder in time comes with this many thousandths more.")] int LootReturnBonusPermille,
    [property: Range(1, 100)] [property: Description("Most whole days a scout watches a found camp or stand.")] int WatchDays,
    [property: Range(0, 1000)] [property: Description("Chance per hour, in thousandths, that the watching scout is ambushed (wounded, he walks home).")] int WatchAmbushPermilleHour,
    [property: Range(0, 1000000)] [property: Description("A raid from a camp or stand the player found is told this many ticks earlier.")] int KnownWarnBonusTicks) : IContentSection;

/// <summary>
/// The fork of a raid's way back (concept rework step 3b, wave 3б.14, A2-07, <see cref="Raids.TrackFork"/>): when at least <see cref="MinSurvivors"/>
/// walk home, with a chance of <see cref="Permille"/> some of them split off at a halt halfway and walk to an abandoned site (from a stand: to its
/// camp) — both ways are real, one leads away from the raid's source. A scout who reaches the fork writes and waits <see cref="WaitHours"/> game
/// hours for the player's word, then takes the stronger way himself; at most <see cref="MaxLetters"/> letters about one fork. All numbers are
/// provisional ([предложение], P-319).
/// </summary>
/// <param name="MinSurvivors">A way back forks only when at least this many walk home.</param>
/// <param name="Permille">The chance, in thousandths, that such a way back forks.</param>
/// <param name="WaitHours">Game hours the scout waits at the fork for the player's word.</param>
/// <param name="MaxLetters">Most letters about one fork; past them the scout takes the stronger way without asking.</param>
public sealed record TrailForkDef(
    [property: Range(2, 1000)] [property: Description("A way back forks only when at least this many walk home.")] int MinSurvivors,
    [property: Range(0, 1000)] [property: Description("The chance, in thousandths, that such a way back forks.")] int Permille,
    [property: Range(1, 72)] [property: Description("Game hours the scout waits at the fork for the player's word.")] int WaitHours,
    [property: Range(1, 16)] [property: Description("Most letters about one fork; past them the scout takes the stronger way without asking.")] int MaxLetters) : IContentSection;

/// <summary>
/// The player's readiness for war (concept rework step 4, wave 4.4, A3-01, <see cref="Raids.WarReadiness"/>): a number 0…1000 the camps grow and
/// learn their engines by. It sums the points of the player's era (<see cref="Eras"/>), <see cref="PerResident"/> per resident up to
/// <see cref="MaxResidents"/>, <see cref="PerSoldier"/> per soldier up to <see cref="MaxSoldiers"/>, <see cref="StoneWalls"/> once a wall stands
/// above its wooden level and <see cref="PerTower"/> per tower up to <see cref="MaxTowers"/>; the sum is capped at 1000. Each of <see cref="Steps"/>,
/// lowest first, comes once as a letter when the readiness first reaches it. All numbers are provisional ([предложение], P-331).
/// </summary>
/// <param name="Eras">Points of each era of the player (an era not listed counts 0).</param>
/// <param name="PerResident">Points per resident of the player (not leaving).</param>
/// <param name="MaxResidents">Most residents that count.</param>
/// <param name="PerSoldier">Points per soldier (guards and archers) of the player.</param>
/// <param name="MaxSoldiers">Most soldiers that count.</param>
/// <param name="StoneWalls">Points once a finished wall of the player stands above its first, wooden level.</param>
/// <param name="PerTower">Points per finished tower of the player.</param>
/// <param name="MaxTowers">Most towers that count.</param>
/// <param name="Steps">The steps of the readiness the letters tell, lowest first.</param>
public sealed record WarReadinessDef(
    [property: Description("Points of each era of the player; an era not listed counts 0.")] IReadOnlyList<ReadinessEraDef> Eras,
    [property: Range(0, 1000)] [property: Description("Points per resident of the player.")] int PerResident,
    [property: Range(0, 1000)] [property: Description("Most residents that count.")] int MaxResidents,
    [property: Range(0, 1000)] [property: Description("Points per soldier (guards and archers) of the player.")] int PerSoldier,
    [property: Range(0, 1000)] [property: Description("Most soldiers that count.")] int MaxSoldiers,
    [property: Range(0, 1000)] [property: Description("Points once a finished wall of the player stands above its wooden level.")] int StoneWalls,
    [property: Range(0, 1000)] [property: Description("Points per finished tower of the player.")] int PerTower,
    [property: Range(0, 64)] [property: Description("Most towers that count.")] int MaxTowers,
    [property: Description("The steps of the readiness the letters tell, lowest first.")] IReadOnlyList<ReadinessStepDef> Steps) : IContentSection
{
    /// <summary>Checks the steps: unique ids, readiness rising above 0; and the eras: each once.</summary>
    /// <returns>(JSON path below the raid balance, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        for (int i = 0; i < (Steps?.Count ?? 0); i++)
        {
            if (Steps![i] is not { } step)
            {
                continue;
            }

            if (i > 0 && Steps[i - 1] is { } before && step.Readiness <= before.Readiness)
            {
                yield return ($"warReadiness.steps[{i}].readiness", "The steps of the readiness rise: each above the one before.");
            }

            if (Steps.Take(i).Any(s => string.Equals(s?.Id, step.Id, StringComparison.Ordinal)))
            {
                yield return ($"warReadiness.steps[{i}].id", $"The step '{step.Id}' is listed twice.");
            }
        }

        for (int i = 0; i < (Eras?.Count ?? 0); i++)
        {
            if (Eras![i] is { } era && Eras.Take(i).Any(e => string.Equals(e?.Era, era.Era, StringComparison.Ordinal)))
            {
                yield return ($"warReadiness.eras[{i}].era", $"The era '{era.Era}' is listed twice.");
            }
        }
    }
}

/// <summary>Points of the readiness for war for one era of the player (step 4, wave 4.4, A3-01).</summary>
/// <param name="Era">The era.</param>
/// <param name="Points">Its points.</param>
public sealed record ReadinessEraDef(
    [property: RegularExpression(ContentId.Pattern)] string Era,
    [property: Range(0, 1000)] int Points) : IContentSection;

/// <summary>A step of the readiness for war (step 4, wave 4.4, A3-01): its letter comes once, when the readiness first reaches it.</summary>
/// <param name="Id">The step's id (the letter's key, the save's name).</param>
/// <param name="Readiness">The readiness, 1…1000, at which it comes.</param>
public sealed record ReadinessStepDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 1000)] int Readiness) : IContentSection;

/// <summary>
/// The war paths of the camps (concept rework step 3b, WLD-11, <see cref="Raids.WarPathRules"/>): the first raid of a camp plans its way to the
/// player's town over the coarse graph of the world travel and the camp keeps it; every later raid marches along it and enters where it crosses
/// into the territory, so the raids of one camp come from one side. Raids wear the path; a path no raid walked for <see cref="FadeDays"/> days is
/// forgotten. A path worn to <see cref="WornAt"/> shows on the map and helps the scout who reads a trail on it
/// (<see cref="TrackingDef.WarPathBonusPermille"/>). All numbers are provisional ([предложение], P-307).
/// </summary>
/// <param name="WearPerRaid">Wear a raid adds to its camp's path when it is decided.</param>
/// <param name="WearPerSurvivor">Wear every survivor adds when the raid is home.</param>
/// <param name="FadeDays">A path no raid walked for this many whole days is forgotten (the next raid plans a new one).</param>
/// <param name="WornAt">A path is worn (shown, read more easily) from this wear on.</param>
public sealed record WarPathDef(
    [property: Range(0, 1000)] [property: Description("Wear a raid adds to its camp's path when it is decided.")] int WearPerRaid,
    [property: Range(0, 1000)] [property: Description("Wear every survivor adds when the raid is home.")] int WearPerSurvivor,
    [property: Range(1, 1000)] [property: Description("A path no raid walked for this many whole days is forgotten.")] int FadeDays,
    [property: Range(0, 100000)] [property: Description("A path is worn (shown on the map, read more easily) from this wear on.")] int WornAt) : IContentSection;

/// <summary>
/// The trail a raid leaves on the world map (concept rework step 3b, A2-01, <see cref="Raids.TrailRules"/>): a line of marks from the raid's
/// entry tile to its camp, laid when the raid is decided (the way there) and again when its survivors walk home (the way back). A trail is
/// <see cref="BaseStrength"/> plus <see cref="PerFighter"/> for every fighter that walked it, at most <see cref="MaxStrength"/>, plus the
/// bonuses of the way back; it cools by <see cref="DecayPermillePerDay"/> for every whole day since it was laid (counted when it is read, not
/// every tick). All numbers are provisional ([предложение], P-305).
/// </summary>
/// <param name="BaseStrength">Strength of every trail, in thousandths of a sure read.</param>
/// <param name="PerFighter">Strength per fighter that walked it (the party's fighters on the way there, the survivors on the way back).</param>
/// <param name="MaxStrength">The base and the fighters together never exceed this (the bonuses come on top).</param>
/// <param name="RetreatBonus">The way back is this much stronger (fresh, and the raiders do not hide it).</param>
/// <param name="LootBonus">...and this much more when the raiders carried loot off (heavy packs).</param>
/// <param name="FledBonus">...and this much more when the player broke the raid and some fled (blood on the way).</param>
/// <param name="DecayPermillePerDay">A trail loses this many thousandths of its strength for every whole day since it was laid.</param>
/// <param name="ColdBelow">A trail whose strength fell below this is cold (the map shows it so).</param>
/// <param name="MaxTrails">The world keeps this many trails, the newest; the oldest goes when a new one is laid.</param>
/// <param name="MaxMarks">Most marks of one trail: a longer route is thinned evenly, its ends kept.</param>
/// <param name="HaltEveryMarks">Every this many marks is a halt (where the raiders rested).</param>
/// <param name="TownStepTicks">
/// Step 3b (A2-12): while a raid retreats, every this many ticks the tiles of its fighters inside the territory are written into the town stretch
/// of its way back (<see cref="Raids.RaidTrail.TownTiles"/>).
/// </param>
/// <param name="TownMaxTiles">Most tiles of the town stretch; 0: no town stretch.</param>
/// <param name="TownSpacingTiles">A fighter's tile is written only this many tiles (Chebyshev) or more from every tile written before: every few tiles of the way.</param>
public sealed record RaidTrailDef(
    [property: Range(0, 1000)] [property: Description("Strength of every trail, in thousandths of a sure read.")] int BaseStrength,
    [property: Range(0, 1000)] [property: Description("Strength per fighter that walked it (the party on the way there, the survivors on the way back).")] int PerFighter,
    [property: Range(1, 1000)] [property: Description("The base and the fighters together never exceed this; the bonuses come on top.")] int MaxStrength,
    [property: Range(0, 1000)] [property: Description("The way back is this much stronger.")] int RetreatBonus,
    [property: Range(0, 1000)] [property: Description("...and this much more when the raiders carried loot off.")] int LootBonus,
    [property: Range(0, 1000)] [property: Description("...and this much more when the player broke the raid and some fled.")] int FledBonus,
    [property: Range(0, 1000)] [property: Description("Thousandths of the strength lost for every whole day since the trail was laid.")] int DecayPermillePerDay,
    [property: Range(0, 1000)] [property: Description("A trail weaker than this is cold.")] int ColdBelow,
    [property: Range(1, 16)] [property: Description("Trails the world keeps, the newest.")] int MaxTrails,
    [property: Range(2, 64)] [property: Description("Most marks of one trail (a longer route is thinned evenly, its ends kept).")] int MaxMarks,
    [property: Range(1, 64)] [property: Description("Every this many marks is a halt.")] int HaltEveryMarks,
    [property: Range(0, 10000)] [property: Description("Step 3b (A2-12): while a raid retreats, every this many ticks the tiles of its fighters inside the territory are written into the town stretch of its way back.")] int TownStepTicks = 0,
    [property: Range(0, Raids.RaidTrails.MostTownTiles)] [property: Description("Most tiles of the town stretch of a way back; 0: none.")] int TownMaxTiles = 0,
    [property: Range(1, 64)] [property: Description("A fighter's tile is written only this many tiles or more from every tile written before.")] int TownSpacingTiles = 1) : IContentSection;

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

/// <summary>
/// The first raid of a small settlement (03_plan §C п. 6): not before <paramref name="MinDay"/> while it has fewer than <paramref name="BelowResidents"/>
/// residents; it is always announced. Step 4, wave 4.3 (A2-28, Р15): with <paramref name="Composition"/> the first raid the camps decide is a
/// lesson (<see cref="Raids.FirstRaidLesson"/>) — that force, the step <paramref name="Tier"/> of the ladder, decided at least
/// <paramref name="RumourHours"/> ahead and arriving at <paramref name="ArrivalHour"/>, carrying off at most <paramref name="MaxStacks"/> loads.
/// </summary>
/// <param name="MinDay">The day before which no raid comes to a small settlement.</param>
/// <param name="BelowResidents">A settlement with fewer residents is small.</param>
/// <param name="Composition">The first raid's units (no engine); none: the first raid is composed like any other.</param>
/// <param name="ArrivalHour">The clock hour (0–23) the first raid arrives at, the first such hour once it may; null: whenever it may.</param>
/// <param name="MaxStacks">Most loads the first raid carries off the map in all; 0: as many as any raid.</param>
/// <param name="RumourHours">The first raid is decided at least this many game hours before it arrives (the hunter's rumour comes then); 0: as any raid.</param>
/// <param name="Tier">The step of the ladder of threats (its id) the first raid takes, so its objective; null: its step by the ladder.</param>
public sealed record FirstRaidDef(
    [property: Range(0, 10000)] [property: Description("No raid before this day while the settlement has fewer than belowResidents residents.")] int MinDay,
    [property: Range(0, 1000)] [property: Description("A settlement with fewer residents waits for its first raid until minDay.")] int BelowResidents,
    [property: Description("Step 4 (A2-28): the first raid's units (no engine); none: composed like any other raid.")] IReadOnlyList<FirstRaidUnitDef>? Composition = null,
    [property: Range(0, 23)] [property: Description("Step 4 (A2-28): the clock hour the first raid arrives at, the first such hour once it may; none: whenever it may.")] int? ArrivalHour = null,
    [property: Range(0, 100)] [property: Description("Step 4 (A2-28): most loads the first raid carries off the map in all; 0: as many as any raid.")] int MaxStacks = 0,
    [property: Range(0, 240)] [property: Description("Step 4 (A2-28): the first raid is decided at least this many game hours before it arrives (the rumour); 0: as any raid.")] int RumourHours = 0,
    [property: Description("Step 4 (A2-28): the id of the step of the ladder the first raid takes (its objective); none: its step by the ladder.")] string? Tier = null) : IContentSection;

/// <summary>A unit of the first raid's force (step 4, wave 4.3, A2-28).</summary>
/// <param name="Unit">Unit id (no siege engine).</param>
/// <param name="Count">How many of it.</param>
public sealed record FirstRaidUnitDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(1, 40)] int Count) : IContentSection;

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
