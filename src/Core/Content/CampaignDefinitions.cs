using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// The player's campaign «поход одним действием» (frame K-2 of wave 2, 03.11.2026, ADR 0022; the thin campaign of wave 5b-2,
/// ADR 0029, <c>docs/audit/06_siege_research.md</c> §3, <c>07_critic_siege.md</c> С5, С13, С19, С21, С26–С28),
/// <c>data/balance/campaign.json</c>. The campaign's save record is the frame's (<see cref="Factions.PartyRecord.Phase"/>,
/// <see cref="Factions.PartyRecord.CampTile"/>, <see cref="Factions.PartyRecord.Supplies"/>) plus fields with natural defaults
/// (format v24 without a bump). Its size is the soldiers the player has, at most
/// <see cref="FactionBalanceDef.PlayerRaidFighters"/> (С5: a ceiling of the tick budget, not a scale of growth). Exactly one
/// definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="Enabled">False: the campaign command is refused and the player's raid is only the one of slice C6.</param>
/// <param name="MusterTicks">Longest wait at the banner: the soldiers not by the hero then stay at home.</param>
/// <param name="BannerTiles">The banner stands this far from the settlement center, towards the target.</param>
/// <param name="WalkTiles">The last tiles before the target are walked on the map in formation (the rest is a trip off the map).</param>
/// <param name="CampDistanceTiles">The field camp stands this far from the target's center: outside the reach of its towers.</param>
/// <param name="CampRadiusTiles">Around the field camp's tile the soldiers rest (and heal while there is food).</param>
/// <param name="FoodPerFighterPerDay">
/// Food units one soldier eats a day on the campaign — a soldier's meal at home (economy <c>foodPerResidentPerDay</c> + army
/// <c>extraFoodPerDay</c>), so the food only moves from the storages to the campaign (С28: a field of the record, no wagon).
/// </param>
/// <param name="SupplyDays">Days of food the campaign takes from the storages when it sets out; what is left comes back.</param>
/// <param name="CampHealPermille">Healing in the field camp, in thousandths of the barracks' rest (С27: at most half, and only while there is food).</param>
/// <param name="HungerWithdrawHours">Game hours without food after which the campaign turns home by itself.</param>
/// <param name="AutoRetreatPermille">Share of the soldiers fallen at which the horn sounds by itself (the player may call it off).</param>
/// <param name="WithdrawTicks">Longest wait for the soldiers to gather at the field camp before the way home.</param>
/// <param name="HornTicks">The horn sounds at least this long before the way home: the player may still call it off with «Штурм!».</param>
/// <param name="AwayWarnHours">A raid decided while the campaign is out is announced at least this many game hours ahead (С19).</param>
/// <param name="CampSortieHours">The camp's garrison sorties against the field camp after this many game hours of camping (С27).</param>
/// <param name="Estimate">How the strength is told in words (06 §3.5).</param>
/// <param name="MusterBuilding">
/// Step 3a (A1-19): the army musters by the player's finished building of this type nearest to the center (the well on the square)
/// instead of <paramref name="BannerTiles"/> out towards the target; null: the banner only.
/// </param>
public sealed record CampaignBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Description("False: the campaign command is refused (the raid of slice C6 only).")] bool Enabled,
    [property: Range(0, 100000)] [property: Description("Longest wait at the banner; who is not by the hero then stays home.")] int MusterTicks,
    [property: Range(1, 64)] [property: Description("Tiles from the settlement center to the banner, towards the target.")] int BannerTiles,
    [property: Range(0, 512)] [property: Description("The last tiles before the target walked on the map in formation.")] int WalkTiles,
    [property: Range(1, 256)] [property: Description("Tiles from the target's center to the field camp (outside its towers' reach).")] int CampDistanceTiles,
    [property: Range(1, 32)] [property: Description("Tiles around the field camp where the soldiers rest.")] int CampRadiusTiles,
    [property: Range(0, 1000)] [property: Description("Food units one soldier eats a day on the campaign (a soldier's meal at home).")] int FoodPerFighterPerDay,
    [property: Range(0, 100)] [property: Description("Days of food the campaign takes from the storages.")] int SupplyDays,
    [property: Range(0, 1000)] [property: Description("Healing in the field camp, in thousandths of the barracks' rest (at most 500, С27).")] int CampHealPermille,
    [property: Range(1, 1000)] [property: Description("Game hours without food before the campaign turns home by itself.")] int HungerWithdrawHours,
    [property: Range(0, 1000)] [property: Description("Share of the soldiers fallen at which the horn sounds by itself.")] int AutoRetreatPermille,
    [property: Range(0, 100000)] [property: Description("Longest wait at the field camp before the way home.")] int WithdrawTicks,
    [property: Range(0, 100000)] [property: Description("The horn sounds at least this long before the way home (it may be called off).")] int HornTicks,
    [property: Range(0, 1000)] [property: Description("A raid decided while the campaign is out is announced at least this many game hours ahead.")] int AwayWarnHours,
    [property: Range(0, 1000)] [property: Description("Game hours of camping after which the camp sorties against the field camp.")] int CampSortieHours,
    [property: Description("How the strength is told in words.")] CampaignEstimateDef Estimate,
    [property: Range(0, 1000)]
    [property: Description("Iteration 2 (Б8, К2): in the storm the army falls back to the field camp once its power is below this share of its power at the set-out (those holding stay); 0: never.")]
    int ArmyRetreatPermille = 0,
    [property: Description("Iteration 2 (Б11): the militia on a campaign — its share, its fame and its price in the work it leaves. Omitted: no militia goes.")]
    CampaignMilitiaDef? Militia = null,
    [property: Description("Wave 4b (Г3): the scout lodge sends residents to look at known camps. Omitted: no scouting.")]
    ScoutingDef? Scouting = null,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Step 3a (A1-19): the army musters by the player's finished building of this type nearest to the center (the well on the square) instead of the banner tiles out. Omitted: the banner only.")]
    string? MusterBuilding = null,
    [property: Description("Step 4, wave 4.10 (A3-19): the wagon train a campaign may take (sizes, siege stock, hunger, night camps). Omitted: no train, every campaign as before.")]
    CampaignWagonDef? Wagon = null,
    [property: Description("Step 4, wave 4.11 (A3-05): the days of the siege before the field camp — the order of the day (bombard, blockade, mine, parley) and its numbers. Omitted: no orders of the day, no limit of the siege.")]
    CampaignSiegeDef? Siege = null,
    [property: Range(0, 64)]
    [property: Description("Step 4, wave 4.12 (A3-09): the field camp stands at least this far beyond the target's outermost wall, tower or gate (its template's), when that is farther than campDistanceTiles from its center (the stronghold's wide ring). 0: the center's distance only.")]
    int CampBeyondWallsTiles = 0,
    [property: Description("Step 4, wave 4.14 (A3-33): the chief of a stronghold in its hall — his unit, the phases by his health, his aura, his flight and the duel. Omitted: no chief, the stronghold falls like any camp.")]
    ChiefHallDef? ChiefHall = null,
    [property: Description("Step 4, wave 4.15 (A3-04): the campaign by stages — scouting, preparation, siege, storm, the chief's hall — their fame, the camp's mock-up by the looks and «what to take». Omitted: no stages, no looks counted.")]
    CampaignStagesDef? Stages = null) : IContentDef
{
    /// <summary>
    /// Tiles from the center of a target built by <paramref name="template"/> to its field camp: <see cref="CampDistanceTiles"/>, or (step 4, wave 4.12)
    /// <see cref="CampBeyondWallsTiles"/> beyond the template's outermost defense when that is farther.
    /// </summary>
    public int CampDistanceFor(SettlementTemplateDef? template, Func<string, bool> isDefense)
    {
        ArgumentNullException.ThrowIfNull(isDefense);
        if (CampBeyondWallsTiles <= 0 || template is null)
        {
            return CampDistanceTiles;
        }

        int ring = 0;
        foreach (TemplateBuildingDef building in template.Buildings)
        {
            if (isDefense(building.Building))
            {
                ring = Math.Max(ring, Math.Max(Math.Abs(building.Dx), Math.Abs(building.Dy)));
            }
        }

        return Math.Max(CampDistanceTiles, ring + CampBeyondWallsTiles);
    }

    /// <summary>Checks the field camp's healing against the barracks' (07_critic_siege С27) and the bands of the estimate.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (CampHealPermille > 500)
        {
            yield return ("campHealPermille", "A field camp heals at most half as well as a barracks (07_critic_siege С27).");
        }

        if (Estimate is not null && !(Estimate.AdvantagePermille > Estimate.EvenPermille && Estimate.EvenPermille > Estimate.RiskyPermille))
        {
            yield return ("estimate", "The bands of the estimate must fall: advantage > even > risky.");
        }

        if (HornTicks > WithdrawTicks)
        {
            yield return ("hornTicks", "The horn cannot sound longer than the longest wait at the camp.");
        }

        if (WalkTiles > 0 && WalkTiles <= CampDistanceTiles)
        {
            yield return ("walkTiles", "The walk on foot must start farther from the target than the field camp stands.");
        }

        if (Wagon is not null)
        {
            foreach ((string path, string message) in Wagon.CheckConsistency(HungerWithdrawHours))
            {
                yield return ("wagon." + path, message);
            }
        }

        if (Siege is not null)
        {
            foreach ((string path, string message) in Siege.CheckConsistency())
            {
                yield return ("siege." + path, message);
            }
        }

        if (ChiefHall is not null)
        {
            foreach ((string path, string message) in ChiefHall.CheckConsistency())
            {
                yield return ("chiefHall." + path, message);
            }
        }

        if (Stages is not null)
        {
            foreach ((string path, string message) in Stages.CheckConsistency())
            {
                yield return ("stages." + path, message);
            }
        }
    }
}

/// <summary>
/// The campaign by stages (concept rework step 4, wave 4.15, A3-04, <see cref="Raids.CampaignPlanRules"/>): Разведка → Подготовка → Осада → Штурм → Зал
/// вождя. Each stage has its goal and a small fame when it is met; a campaign that fails still keeps the fame of the stages it met. The mock-up of the
/// camp grows with the looks at it (<see cref="DetailLooks"/>), and «what to take» is read off the mock-up. All numbers are provisional ([предложение],
/// P-344).
/// </summary>
/// <param name="ScoutingGlory">Fame for setting out with the camp scouted to <see cref="ScoutDetail"/>.</param>
/// <param name="PreparationGlory">Fame for setting out prepared: with a train (when the data have one) and an engine when the camp has a gate.</param>
/// <param name="SiegeGlory">Fame for <see cref="SiegeDays"/> siege days with an order (or a surrender to the envoys).</param>
/// <param name="StormGlory">Fame for the walls passed: a gate or a wall of the camp broken, or its garrison fallen.</param>
/// <param name="HallGlory">Fame for the chief's hall won (he fell, fled or yielded); a stronghold only.</param>
/// <param name="DetailLooks">Looks at a camp for each detail of its mock-up, from the first (garrison, gate and walls), ascending.</param>
/// <param name="ScoutDetail">The detail of the mock-up the scouting asks for (at most the count of <see cref="DetailLooks"/>).</param>
/// <param name="LookGapHours">A camp seen again after this many game hours unseen counts as a new look.</param>
/// <param name="SiegeDays">Siege days with an order the siege stage asks for.</param>
/// <param name="FightersPerLadder">«What to take»: one ladder for this many of the garrison (its high end), at least one for a camp with walls.</param>
/// <param name="MostLadders">«What to take»: at most this many ladders.</param>
/// <param name="AdviceFoodDays">«What to take»: the train has food for at least this many days.</param>
public sealed record CampaignStagesDef(
    [property: Range(0, 1000)] [property: Description("Fame for setting out with the camp scouted to scoutDetail.")] int ScoutingGlory,
    [property: Range(0, 1000)] [property: Description("Fame for setting out prepared: with a train (when the data have one) and an engine when the camp has a gate.")] int PreparationGlory,
    [property: Range(0, 1000)] [property: Description("Fame for siegeDays siege days with an order (or a surrender to the envoys).")] int SiegeGlory,
    [property: Range(0, 1000)] [property: Description("Fame for the walls passed: a gate or wall of the camp broken, or its garrison fallen.")] int StormGlory,
    [property: Range(0, 1000)] [property: Description("Fame for the chief's hall won (he fell, fled or yielded); a stronghold only.")] int HallGlory,
    [property: Description("Looks at a camp for each detail of its mock-up, from the first (garrison, gate and walls), ascending.")] IReadOnlyList<int> DetailLooks,
    [property: Range(0, 16)] [property: Description("The detail of the mock-up the scouting asks for (at most the count of detailLooks).")] int ScoutDetail,
    [property: Range(1, 1000)] [property: Description("A camp seen again after this many game hours unseen counts as a new look.")] int LookGapHours,
    [property: Range(0, 100)] [property: Description("Siege days with an order the siege stage asks for.")] int SiegeDays,
    [property: Range(1, 1000)] [property: Description("What to take: one ladder for this many of the garrison (its high end), at least one for a camp with walls.")] int FightersPerLadder,
    [property: Range(0, 64)] [property: Description("What to take: at most this many ladders.")] int MostLadders,
    [property: Range(0, 100)] [property: Description("What to take: the train has food for at least this many days.")] int AdviceFoodDays) : IContentSection
{
    /// <summary>Checks the looks rise and the scouting asks for a detail the mock-up has.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (DetailLooks is null || DetailLooks.Count == 0)
        {
            yield return ("detailLooks", "the mock-up has at least one detail");
            yield break;
        }

        for (int i = 0; i < DetailLooks.Count; i++)
        {
            if (DetailLooks[i] < 1 || (i > 0 && DetailLooks[i] <= DetailLooks[i - 1]))
            {
                yield return ("detailLooks", "the looks of the details rise from 1");
                break;
            }
        }

        if (ScoutDetail > DetailLooks.Count)
        {
            yield return ("scoutDetail", "the scouting asks for a detail the mock-up has (at most the count of detailLooks)");
        }
    }

    /// <summary>The detail of a mock-up after <paramref name="looks"/> looks: how many of <see cref="DetailLooks"/> they reach.</summary>
    public int DetailOf(int looks)
    {
        int detail = 0;
        foreach (int need in DetailLooks)
        {
            detail += looks >= need ? 1 : 0;
        }

        return detail;
    }
}

/// <summary>
/// The hall of a stronghold's chief (concept rework step 4, wave 4.14, A3-33, <see cref="Factions.ChiefHallRules"/>): the storm of a stronghold ends in
/// its hall. The chief (<see cref="Unit"/>) stands there with his guard; under <see cref="RallyBelowPermille"/> of his health he rallies the
/// garrison to the hall (his aura grows), under <see cref="FleeBelowPermille"/> he runs for the back gate and is gone after <see cref="EscapeTicks"/>.
/// Once he fell, fled or yielded the stronghold is plundered or taken at once (no hold). With the hall surrounded the player's chief may call him
/// out: the duel is settled by the attack and defence of both, their levels, the chief's wounds and a roll of the hash. All numbers are
/// provisional ([предложение], P-342).
/// </summary>
/// <param name="Unit">The chief's unit (<c>units.json</c>).</param>
/// <param name="Levels">The settlement levels (races' <c>settlementLevels</c>) whose layout has a chief in its hall.</param>
/// <param name="RallyBelowPermille">Under this share of his health, in thousandths, the chief rallies the garrison (once a materialization).</param>
/// <param name="FleeBelowPermille">Under this share of his health he runs for the back gate.</param>
/// <param name="AuraTiles">The garrison's fighters within this many tiles of the chief strike harder (Chebyshev).</param>
/// <param name="AuraDamagePermille">How much harder, in thousandths of the counter of their blow.</param>
/// <param name="RallyAuraDamagePermille">How much harder after the rally.</param>
/// <param name="RallyTiles">The rally calls the garrison's melee fighters within this many tiles of the hall to it.</param>
/// <param name="FleeTiles">The chief runs for a tile this far behind the hall, away from the field camp.</param>
/// <param name="EscapeTicks">A chief on the run is gone after this many ticks, or once he reaches that tile.</param>
/// <param name="DuelRadiusTiles">The hall is surrounded when at least <see cref="DuelFighters"/> of the campaign stand within this many tiles of the chief.</param>
/// <param name="DuelFighters">See <see cref="DuelRadiusTiles"/>.</param>
/// <param name="DuelBasePermille">The chance of the player's chief in a duel of equals, in thousandths.</param>
/// <param name="DuelPointPermille">Per point of attack plus defence the player's chief has over the stronghold's.</param>
/// <param name="DuelLevelPermille">Per level the player's chief has over the stronghold's.</param>
/// <param name="DuelWoundPermille">Per thousandth of his health the stronghold's chief lost, this many thousandths of a thousandth.</param>
/// <param name="DuelMinPermille">The chance is at least this.</param>
/// <param name="DuelMaxPermille">The chance is at most this.</param>
/// <param name="ChiefLevel">The level of the stronghold's chief.</param>
/// <param name="BotDuelPermille">The bots (<c>design_ladder</c>) call the chief out from this chance on.</param>
public sealed record ChiefHallDef(
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The chief's unit (units.json).")] string Unit,
    [property: Description("The settlement levels (races' settlementLevels) whose layout has a chief in its hall.")] IReadOnlyList<string> Levels,
    [property: Range(1, 1000)] [property: Description("Under this share of his health, in thousandths, the chief rallies the garrison to the hall.")] int RallyBelowPermille,
    [property: Range(0, 1000)] [property: Description("Under this share of his health he runs for the back gate.")] int FleeBelowPermille,
    [property: Range(0, 64)] [property: Description("The garrison's fighters within this many tiles of the chief strike harder.")] int AuraTiles,
    [property: Range(0, 1000)] [property: Description("How much harder, in thousandths of the counter of their blow.")] int AuraDamagePermille,
    [property: Range(0, 1000)] [property: Description("How much harder after the rally.")] int RallyAuraDamagePermille,
    [property: Range(0, 128)] [property: Description("The rally calls the garrison's melee fighters within this many tiles of the hall to it.")] int RallyTiles,
    [property: Range(1, 128)] [property: Description("The chief runs for a tile this far behind the hall, away from the field camp.")] int FleeTiles,
    [property: Range(1, 100000)] [property: Description("A chief on the run is gone after this many ticks, or once he reaches that tile.")] int EscapeTicks,
    [property: Range(1, 32)] [property: Description("The hall is surrounded when enough of the campaign stand within this many tiles of the chief.")] int DuelRadiusTiles,
    [property: Range(1, 100)] [property: Description("How many of the campaign surround the hall for a duel.")] int DuelFighters,
    [property: Range(0, 1000)] [property: Description("The chance of the player's chief in a duel of equals, in thousandths.")] int DuelBasePermille,
    [property: Range(0, 1000)] [property: Description("Per point of attack plus defence the player's chief has over the stronghold's.")] int DuelPointPermille,
    [property: Range(0, 1000)] [property: Description("Per level the player's chief has over the stronghold's.")] int DuelLevelPermille,
    [property: Range(0, 1000)] [property: Description("Per thousandth of his health the stronghold's chief lost, this many thousandths of a thousandth.")] int DuelWoundPermille,
    [property: Range(0, 1000)] [property: Description("The chance is at least this, in thousandths.")] int DuelMinPermille,
    [property: Range(0, 1000)] [property: Description("The chance is at most this, in thousandths.")] int DuelMaxPermille,
    [property: Range(1, 100)] [property: Description("The level of the stronghold's chief.")] int ChiefLevel,
    [property: Range(0, 1000)] [property: Description("The bots call the chief out from this chance on, in thousandths.")] int BotDuelPermille) : IContentSection
{
    /// <summary>Checks the phases come in order and the duel's chance has room.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (FleeBelowPermille >= RallyBelowPermille)
        {
            yield return ("fleeBelowPermille", "the chief rallies before he runs (fleeBelowPermille < rallyBelowPermille)");
        }

        if (DuelMinPermille > DuelMaxPermille)
        {
            yield return ("duelMinPermille", "the duel's least chance is not above its most");
        }

        if (Levels is null || Levels.Count == 0)
        {
            yield return ("levels", "a chief stands in the hall of at least one level");
        }
    }
}

/// <summary>
/// The days of the siege (concept rework step 4, wave 4.11, A3-05, <see cref="Raids.SiegeDayRules"/>): the army before a camp need not storm at once.
/// Once a siege day (from <see cref="SiegeDayHour"/> to the next) the player gives the field camp its order: the engines bombard the walls, the
/// blockade starves the garrison, the miners dig under the wall, or the envoys offer the garrison its surrender. All numbers are provisional
/// ([предложение], P-339).
/// </summary>
/// <param name="SiegeDayHour">The hour a siege day begins: the order of the day before is settled then, and a new one may be given.</param>
/// <param name="BlockadePermillePerDay">A day of blockade takes this share of the garrison on the map (the hungry and the deserters), rounded up.</param>
/// <param name="BlockadeMoralePerDay">A day of blockade lowers the garrison's morale by this much, in thousandths.</param>
/// <param name="BombardMoralePerDay">A day of bombardment lowers the garrison's morale by this much, in thousandths.</param>
/// <param name="MineDays">Days of digging after which the mine brings the wall down.</param>
/// <param name="MineTiles">Wall tiles nearest the field camp the mine brings down.</param>
/// <param name="MineStock">Units of the train's siege stock the mine's timbering costs (paid when the digging starts).</param>
/// <param name="MineSpottedPermille">The chance, in thousandths, that the garrison finds the mine on a day of digging (it is lost then).</param>
/// <param name="MineMorale">A wall brought down by the mine lowers the garrison's morale by this much, in thousandths.</param>
/// <param name="ParleyMoraleBelow">The garrison surrenders to the envoys only with its morale below this, in thousandths.</param>
/// <param name="ParleyPowerRatio">...and only when the army's power is at least this many thousandths of the garrison's.</param>
/// <param name="MaxSiegeDays">Siege days the army stays before the camp without a storm; then it goes home.</param>
public sealed record CampaignSiegeDef(
    [property: Range(0, 23)] [property: Description("The hour a siege day begins: the order of the day before is settled then and a new one may be given.")] int SiegeDayHour,
    [property: Range(0, 1000)] [property: Description("A day of blockade takes this share of the garrison on the map, in thousandths, rounded up.")] int BlockadePermillePerDay,
    [property: Range(0, 1000)] [property: Description("A day of blockade lowers the garrison's morale by this much, in thousandths.")] int BlockadeMoralePerDay,
    [property: Range(0, 1000)] [property: Description("A day of bombardment lowers the garrison's morale by this much, in thousandths.")] int BombardMoralePerDay,
    [property: Range(1, 30)] [property: Description("Days of digging after which the mine brings the wall down.")] int MineDays,
    [property: Range(1, 32)] [property: Description("Wall tiles nearest the field camp the mine brings down.")] int MineTiles,
    [property: Range(0, 10000)] [property: Description("Units of the train's siege stock the mine's timbering costs, paid when the digging starts.")] int MineStock,
    [property: Range(0, 1000)] [property: Description("The chance, in thousandths, that the garrison finds the mine on a day of digging.")] int MineSpottedPermille,
    [property: Range(0, 1000)] [property: Description("A wall brought down by the mine lowers the garrison's morale by this much, in thousandths.")] int MineMorale,
    [property: Range(0, 1000)] [property: Description("The garrison surrenders to the envoys only with its morale below this, in thousandths.")] int ParleyMoraleBelow,
    [property: Range(1000, 100000)] [property: Description("...and only when the army's power is at least this many thousandths of the garrison's.")] int ParleyPowerRatio,
    [property: Range(1, 100)] [property: Description("Siege days the army stays before the camp without a storm; then it goes home.")] int MaxSiegeDays) : IContentSection
{
    /// <summary>Checks the mine is dug within the siege and the morale can fall to the parley's line.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (MineDays >= MaxSiegeDays)
        {
            yield return ("mineDays", "the mine is dug within the siege (mineDays < maxSiegeDays)");
        }

        if (ParleyMoraleBelow > 0 && BlockadeMoralePerDay + BombardMoralePerDay + MineMorale == 0)
        {
            yield return ("parleyMoraleBelow", "nothing lowers the garrison's morale, so the parley never wins");
        }
    }
}

/// <summary>
/// The campaign's wagon train (concept rework step 4, wave 4.10, A3-19, <see cref="Raids.WagonRules"/>): the player picks its size, not the goods.
/// It carries <see cref="WagonSizeDef.FoodDays"/> days of food for the army and <see cref="WagonSizeDef.Stock"/> units of siege stock (stone, wood and
/// planks at <see cref="StockItems"/>' rates) that the campaign's catapults and ladders spend instead of the town's storages; its wagons stand in the
/// field camp and can be lost. Without food the army's morale falls by <see cref="Hunger"/>, then its fighters desert; with the train the march
/// stops for <see cref="MarchCampHours"/> every day (a night camp, <see cref="MarchCampMoralePermille"/> more morale). All numbers are provisional
/// ([предложение], P-338).
/// </summary>
/// <param name="Sizes">The sizes the player picks from, small to large (the command's <c>Wagon</c> 1, 2, 3).</param>
/// <param name="StockItems">The goods the siege stock is loaded from, in loading order, and how many stock units one item is worth.</param>
/// <param name="Unit">The unit of a wagon in the field camp (<c>units.json</c>).</param>
/// <param name="FightersPerWagon">One wagon for every this many of the campaign's fighters (at least one).</param>
/// <param name="Hunger">The steps of the hunger: from so many hours without food the start morale of the army's regiments is this much lower.</param>
/// <param name="DesertFromHours">Hours without food from which the fighters desert (before <see cref="CampaignBalanceDef.HungerWithdrawHours"/>).</param>
/// <param name="DesertEveryHours">One fighter deserts every this many hours from then on.</param>
/// <param name="MarchCampHours">Hours the train's march stops for every day of marching off the map (a night camp); 0: none.</param>
/// <param name="MarchCampMoralePermille">The start morale of the army's regiments is this much higher, in thousandths, once it made a night camp and while it has food.</param>
/// <param name="PlunderFoodDays">Days of food for the army the plunder of a camp loads onto the train (at most the train's size).</param>
public sealed record CampaignWagonDef(
    [property: MinLength(1)] [property: Description("The sizes the player picks from, small to large (the command's Wagon 1, 2, 3).")] IReadOnlyList<WagonSizeDef> Sizes,
    [property: MinLength(1)] [property: Description("The goods the siege stock is loaded from, in loading order, and how many stock units one item is worth.")] IReadOnlyList<StockItemDef> StockItems,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The unit of a wagon in the field camp.")] string Unit,
    [property: Range(1, 1000)] [property: Description("One wagon for every this many of the campaign's fighters (at least one).")] int FightersPerWagon,
    [property: Description("The steps of the hunger: from so many hours without food the start morale of the regiments is this much lower.")] IReadOnlyList<HungerStepDef> Hunger,
    [property: Range(0, 1000)] [property: Description("Hours without food from which the fighters desert.")] int DesertFromHours,
    [property: Range(1, 1000)] [property: Description("One fighter deserts every this many hours from then on.")] int DesertEveryHours,
    [property: Range(0, 23)] [property: Description("Hours the train's march stops for every day of marching off the map (a night camp); 0: none.")] int MarchCampHours,
    [property: Range(0, 1000)] [property: Description("The start morale of the regiments is this much higher, in thousandths, once the army made a night camp and while it has food.")] int MarchCampMoralePermille,
    [property: Range(0, 100)] [property: Description("Days of food for the army the plunder of a camp loads onto the train (at most its size).")] int PlunderFoodDays) : IContentSection
{
    /// <summary>The size of <paramref name="size"/> (1 small, 2 medium, 3 large), or null when the data has no such size.</summary>
    public WagonSizeDef? SizeOf(int size) => size >= 1 && size <= (Sizes?.Count ?? 0) ? Sizes![size - 1] : null;

    /// <summary>Stock units one <paramref name="item"/> is worth (0: the stock is not loaded from it).</summary>
    public int UnitsOf(string item)
    {
        foreach (StockItemDef stock in StockItems ?? [])
        {
            if (string.Equals(stock.Item, item, StringComparison.Ordinal))
            {
                return stock.Units;
            }
        }

        return 0;
    }

    /// <summary>Checks the sizes grow, the hunger's steps are ordered and the desertion comes before the withdrawal.</summary>
    /// <returns>(JSON path below the section, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency(int withdrawHours)
    {
        IReadOnlyList<WagonSizeDef> sizes = Sizes ?? [];
        for (int i = 1; i < sizes.Count; i++)
        {
            if (sizes[i].FoodDays < sizes[i - 1].FoodDays || sizes[i].Stock < sizes[i - 1].Stock)
            {
                yield return ($"sizes[{i}]", "a bigger train carries no less food and stock than the one before");
            }
        }

        IReadOnlyList<HungerStepDef> hunger = Hunger ?? [];
        for (int i = 1; i < hunger.Count; i++)
        {
            if (hunger[i].Hours <= hunger[i - 1].Hours || hunger[i].MoralePermille < hunger[i - 1].MoralePermille)
            {
                yield return ($"hunger[{i}]", "the steps of the hunger come later and weigh no less than the one before");
            }
        }

        if (DesertFromHours >= withdrawHours)
        {
            yield return ("desertFromHours", "the fighters desert before the hungry campaign turns home (desertFromHours < hungerWithdrawHours)");
        }

        if (StockItems?.Any(s => s.Units < 1) == true)
        {
            yield return ("stockItems", "an item of the stock is worth at least one unit");
        }
    }
}

/// <summary>One size of the wagon train (step 4, wave 4.10, A3-19).</summary>
/// <param name="Id">Its name (<c>small</c>, <c>medium</c>, <c>large</c>).</param>
/// <param name="FoodDays">Days of food for the army it carries.</param>
/// <param name="Stock">Units of siege stock it carries.</param>
public sealed record WagonSizeDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 100)] int FoodDays,
    [property: Range(0, 10000)] int Stock);

/// <summary>An item the siege stock is loaded from (step 4, wave 4.10).</summary>
/// <param name="Item">Item id.</param>
/// <param name="Units">Stock units one item is worth.</param>
public sealed record StockItemDef([property: RegularExpression(ContentId.Pattern)] string Item, [property: Range(1, 100)] int Units);

/// <summary>A step of the hunger of a campaign (step 4, wave 4.10).</summary>
/// <param name="Hours">Hours without food from which it holds.</param>
/// <param name="MoralePermille">Thousandths of the start morale the regiments lose.</param>
public sealed record HungerStepDef([property: Range(0, 1000)] int Hours, [property: Range(0, 1000)] int MoralePermille);

/// <summary>
/// How the campaign window tells the strength in words (06_siege_research §3.5: «Перевес / Равные силы / Опасно /
/// Безнадёжно», no exact ratio printed). The camp's side is its garrison's power times the walls (with a ram, less) plus the
/// towers and the cauldron; the player's side is the power of the fighters that go.
/// </summary>
/// <param name="Powers">Power of the player's units (they cost no raid points, <see cref="UnitDef.Power"/> is 0 for them).</param>
/// <param name="WallPermille">A camp behind a wall counts this much, in thousandths.</param>
/// <param name="RamWallPermille">...and this much when the campaign brings a ram (the gate is no wall for it).</param>
/// <param name="TowerPermille">Each tower of the camp adds this much, in thousandths.</param>
/// <param name="CauldronPermille">A cauldron over the camp's gate adds this much, in thousandths.</param>
/// <param name="SpreadPermille">An unseen garrison is told as a range this wide on each side, in thousandths.</param>
/// <param name="AdvantagePermille">Ratio of the sides (thousandths) from which the words are «advantage».</param>
/// <param name="EvenPermille">From which they are «even».</param>
/// <param name="RiskyPermille">From which they are «risky»; below it «hopeless».</param>
/// <param name="Formula">
/// Iteration 2 (Б19, 03_combat_design §11.1): the one power formula of both sides (DPS and EHP against the reference Attack and Defense,
/// scaled so the reference unit has its power); omitted: <paramref name="Powers"/> and the factions' raid points.
/// </param>
/// <param name="StaleIntelDays">Iteration 2 (Б9): the window tells «разведайте» when what is known of the camp is older than this many days; 0: never.</param>
/// <param name="HintShooters">Iteration 2 (Б9): the window tells «shields against the arrows» from this many shooters seen in the camp; 0: never.</param>
public sealed record CampaignEstimateDef(
    IReadOnlyList<UnitPowerDef> Powers,
    [property: Range(1000, 10000)] int WallPermille,
    [property: Range(1000, 10000)] int RamWallPermille,
    [property: Range(0, 5000)] int TowerPermille,
    [property: Range(0, 5000)] int CauldronPermille,
    [property: Range(0, 1000)] int SpreadPermille,
    [property: Range(1, 100000)] int AdvantagePermille,
    [property: Range(1, 100000)] int EvenPermille,
    [property: Range(1, 100000)] int RiskyPermille,
    [property: Description("Iteration 2 (Б19): the one power formula of both sides (03_combat_design §11.1).")] PowerFormulaDef? Formula = null,
    [property: Range(0, 1000)] [property: Description("Iteration 2 (Б9): «разведайте» when what is known of the camp is older than this many days; 0: never.")] int StaleIntelDays = 0,
    [property: Range(0, 1000)] [property: Description("Iteration 2 (Б9, Б16): «на стенах N стрелков — щиты» from this many shooters seen in the camp; 0: never.")] int HintShooters = 0)
{
    /// <summary>The power of <paramref name="unit"/> for the estimate (0 when it is not listed).</summary>
    public int PowerOf(string unit)
    {
        foreach (UnitPowerDef power in Powers ?? [])
        {
            if (string.Equals(power.Unit, unit, StringComparison.Ordinal))
            {
                return power.Power;
            }
        }

        return 0;
    }
}

/// <summary>The power of one of the player's units in the campaign's estimate.</summary>
/// <param name="Unit">Unit id.</param>
/// <param name="Power">Its power, in the raid points of the factions' units.</param>
public sealed record UnitPowerDef(string Unit, [property: Range(0, 10000)] int Power);

/// <summary>
/// The one power formula (iteration 2, Б19, 03_combat_design §11.1), integers only: <c>DPS = (min + max) / 2 × mult(A, ref) / 1000 × 10 /
/// cooldown</c>, <c>EHP = HP × 1000 / mult(ref, D)</c>, <c>Power = ReferencePower × isqrt(DPS × EHP) / isqrt(that of the reference unit)</c>;
/// a shooter counts <see cref="RangedPermille"/>, on a wall or tower <see cref="WallRangedPermille"/>, a melee fighter on a wall
/// <see cref="WallMeleePermille"/>; an engine that strikes only buildings has no field power.
/// </summary>
/// <param name="ReferenceUnit">The unit whose power is <see cref="ReferencePower"/> (the orc warrior).</param>
/// <param name="ReferencePower">Its power.</param>
/// <param name="ReferenceAttack">The Attack the defence is measured against (and the Defense the damage is).</param>
/// <param name="RangedPermille">A shooter out of melee counts this many thousandths of its power.</param>
/// <param name="WallRangedPermille">A shooter on a wall or a tower counts this many.</param>
/// <param name="WallMeleePermille">A melee fighter on a wall counts this many.</param>
public sealed record PowerFormulaDef(
    [property: RegularExpression(ContentId.Pattern)] string ReferenceUnit,
    [property: Range(1, 10000)] int ReferencePower,
    [property: Range(0, 100)] int ReferenceAttack,
    [property: Range(0, 10000)] int RangedPermille,
    [property: Range(0, 10000)] int WallRangedPermille,
    [property: Range(0, 10000)] int WallMeleePermille) : IContentSection;

/// <summary>
/// The militia on a campaign (iteration 2, Б11, 03_combat_design §5 п. 3, 06_plan Р4): at most <see cref="SharePermille"/> of the
/// campaign's fighters, half the fame, and its price is the work it leaves: each villager's day of work in gold by profession, plus
/// <see cref="DeathGold"/> times the chance to fall (крит. М5).
/// </summary>
/// <param name="SharePermille">Most militia among the campaign's fighters, in thousandths.</param>
/// <param name="FamePermille">Fame for what the militia does, in thousandths of a soldier's.</param>
/// <param name="DeathGold">What a fallen villager costs, in gold.</param>
/// <param name="DefaultGoldPerDay">A day of work of a villager whose profession is not listed, in gold.</param>
/// <param name="WorkGold">A day of work by profession, in gold (economy_tables §5: a gatherer ≈ 45, a farmer ≈ 34).</param>
public sealed record CampaignMilitiaDef(
    [property: Range(0, 1000)] int SharePermille,
    [property: Range(0, 1000)] int FamePermille,
    [property: Range(0, 100000)] int DeathGold,
    [property: Range(0, 100000)] int DefaultGoldPerDay,
    IReadOnlyList<ProfessionGoldDef> WorkGold) : IContentSection
{
    /// <summary>The gold a day of work of <paramref name="profession"/> brings (<see cref="DefaultGoldPerDay"/> when not listed).</summary>
    public int GoldPerDay(string profession)
    {
        foreach (ProfessionGoldDef work in WorkGold ?? [])
        {
            if (string.Equals(work.Profession, profession, StringComparison.Ordinal))
            {
                return work.GoldPerDay;
            }
        }

        return DefaultGoldPerDay;
    }
}

/// <summary>
/// The scouts of the scout lodge (wave 4b, Г3, 05_progression §3.2, 06_plan Г3, owner's question 10 = (а)): a finished
/// <see cref="Building"/> of the player sends a resident (no soldier, no hero) to look at a known camp; at most
/// <see cref="ScoutsPerLodge"/> of one lodge are out at once. The scout goes off the map, <see cref="TicksPerTile"/> a tile each way, watches
/// the camp <see cref="LookTicks"/> and brings back a fresh intel record; it does not come back with a chance of <see cref="LossPermille"/>,
/// <see cref="GatheringLossPermille"/> while a war party of the camp gathers. All numbers are provisional.
/// </summary>
/// <param name="Building">The building that sends the scouts (the scout lodge).</param>
/// <param name="ScoutsPerLodge">Scouts of one lodge out at once.</param>
/// <param name="TicksPerTile">Ticks a scout needs for a tile off the map (Chebyshev from the lodge to the camp), each way.</param>
/// <param name="LookTicks">Ticks the scout watches the camp.</param>
/// <param name="LossPermille">Chance, in thousandths, that the scout does not come back.</param>
/// <param name="GatheringLossPermille">The same while a war party of the camp gathers.</param>
/// <param name="TrackTicksPerTile">
/// Concept rework step 1 (decision Р5, «Пойти по следу»): ticks a scout on the last raid's track needs for a tile on the way out (Chebyshev
/// from its lodge, or from where it left, to the start of the trail, and between its marks); slower than to a known camp. Home again at
/// <see cref="TicksPerTile"/>.
/// </param>
/// <param name="TrackLaborerPacePermille">
/// A resident who goes without a scout lodge (none stands, or its scouts are out) needs this much of a scout's time for every walk of the trip.
/// </param>
/// <param name="TrackLaborerLossPermille">
/// Chance, in thousandths, that such a resident walks into an ambush at the camp (the lodge's scout: <see cref="LossPermille"/>); on the track
/// an ambush wounds, it does not kill (step 3b).
/// </param>
/// <param name="TrackHintTicks">Ticks after a raid's end when, with its camp unfound and nobody on its track, a letter reminds the player of the track.</param>
/// <param name="TrackGuaranteeTicks">
/// Ticks after a raid's end when its camp is known whatever happened: the hunters bring word of it (nobody gets stuck, the owner's Р5).
/// </param>
/// <param name="Tracking">Step 3b (A2-06, A2-05): how the scout reads the trail hour by hour (<see cref="TrackingDef"/>).</param>
/// <param name="Search">
/// Step 3b (A2-03, A2-15): the circle of the search — the places a raid may have come from and the clues that cross them out
/// (<see cref="SearchDef"/>); omitted: no investigation is kept.
/// </param>
public sealed record ScoutingDef(
    [property: RegularExpression(ContentId.Pattern)] string Building,
    [property: Range(1, 8)] int ScoutsPerLodge,
    [property: Range(1, 100)] int TicksPerTile,
    [property: Range(0, 100000)] int LookTicks,
    [property: Range(0, 1000)] int LossPermille,
    [property: Range(0, 1000)] int GatheringLossPermille,
    [property: Range(1, 100)] int TrackTicksPerTile,
    [property: Range(1000, 5000)] int TrackLaborerPacePermille,
    [property: Range(0, 1000)] int TrackLaborerLossPermille,
    [property: Range(1, 10000000)] int TrackHintTicks,
    [property: Range(1, 10000000)] int TrackGuaranteeTicks,
    [property: Description("Step 3b (A2-06, A2-05): how the scout reads the trail hour by hour.")] TrackingDef Tracking,
    [property: Description("Step 3b (A2-03, A2-15): the circle of the search, its places and clues. Omitted: no investigation is kept.")] SearchDef? Search = null)
    : IContentSection
{
    /// <summary>Checks that the reminder comes before the hunters' word and that the reading's ranges are ordered.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (TrackGuaranteeTicks <= TrackHintTicks)
        {
            yield return ("scouting.trackGuaranteeTicks", "the hunters' word (trackGuaranteeTicks) must come after the reminder (trackHintTicks)");
        }

        if (Tracking is null)
        {
            yield return ("scouting.tracking", "the scouting needs its 'tracking' section");
            yield break;
        }

        if (Tracking.ReadHoursMax < Tracking.ReadHoursMin)
        {
            yield return ("scouting.tracking.readHoursMax", "readHoursMax is below readHoursMin");
        }

        IReadOnlyList<int> radii = Tracking.CircleRadii ?? [];
        if (radii.Count == 0 || radii.Any(r => r is < 1 or > FogBalanceDef.MaxRadius))
        {
            yield return ("scouting.tracking.circleRadii", $"at least one circle, each of 1 to {FogBalanceDef.MaxRadius} tiles");
        }

        for (int i = 1; i < radii.Count; i++)
        {
            if (radii[i] < radii[i - 1])
            {
                yield return ($"scouting.tracking.circleRadii[{i}]", "the circles widen: each radius at least the one before");
            }
        }

        if (Tracking.MissesToLose > radii.Count && radii.Count > 0)
        {
            yield return ("scouting.tracking.missesToLose", "every circle walked before the track is lost needs its radius (missesToLose <= circleRadii)");
        }

        if (Tracking.Terrain is null)
        {
            yield return ("scouting.tracking.terrain", "the reading needs its 'terrain' section");
        }

        if (Search is null)
        {
            yield break;
        }

        // Step 3b (A2-03): the trail is read closer than the watchman sees, and a camp's character is named once.
        if (Search.TrailCosPermille < Search.DirectionCosPermille)
        {
            yield return ("scouting.search.trailCosPermille", "the trail's sector is no wider than the watchman's (trailCosPermille >= directionCosPermille)");
        }

        // Step 3b, wave 3б.15 (A2-39): a camp gathering a raid smokes more, never less.
        if (Search.Smoke is { } smoke && smoke.GatherRangeTiles < smoke.RangeTiles)
        {
            yield return ("scouting.search.smoke.gatherRangeTiles", "a gathering camp is seen no nearer than a quiet one (gatherRangeTiles >= rangeTiles)");
        }

        IReadOnlyList<PersonalityStrengthDef> strengths = Search.PersonalityStrength ?? [];
        for (int i = 0; i < strengths.Count; i++)
        {
            if (strengths.Take(i).Any(s => string.Equals(s.Personality, strengths[i].Personality, StringComparison.Ordinal)))
            {
                yield return ($"scouting.search.personalityStrength[{i}]", $"the personality '{strengths[i].Personality}' is named twice");
            }
        }
    }
}

/// <summary>
/// The circle of the search (concept rework step 3b, A2-03, A2-15; <see cref="Raids.SearchRules"/>): every raid on the player opens an
/// investigation of the places it may have come from (the generator's sites of its race and its camps off them), and every clue crosses some of
/// them out. A sector clue holds the places whose direction from the town's center lies within its angle, given as the cosine of its half in
/// thousandths, widened as far as the raid's camp needs (a clue never lies, A2-08 is out). All numbers are provisional ([предложение], P-309).
/// </summary>
/// <param name="MaxOpen">Investigations kept at once (the newest raids'); an older one is dropped with its summary.</param>
/// <param name="AreaMax">An investigation with this many places left or fewer knows the camp's area (level 2).</param>
/// <param name="DirectionCosPermille">The watchman's side of the raid: half its sector, as a cosine in thousandths (707: ±45°).</param>
/// <param name="TrailCosPermille">Where the first marks of the raid's trail lead: half the sector (966: ±15°).</param>
/// <param name="LostSectorCosPermille">Where a scout lost the trail: half the sector (866: ±30°).</param>
/// <param name="TrailMarks">The mark of the trail whose direction the watchmen read when the raid ends (the first ones, from the town's end).</param>
/// <param name="PersonalityStrength">
/// A camp's character (<see cref="AssaultPersonalityDef"/>) adds this to the strength of its raids' trails (A2-15: the furious hide nothing,
/// the cunning blur their prints); a character not listed adds nothing.
/// </param>
/// <param name="DistanceBandPermille">
/// Step 3b, wave 3б.6 (A2-20): the band of a captive's «so many nights away», in thousandths of the distance it names (250: ±25 %); widened as
/// far as the camp needs unless the captive lies.
/// </param>
public sealed record SearchDef(
    [property: Range(1, 8)] [property: Description("Investigations kept at once (the newest raids').")] int MaxOpen,
    [property: Range(1, 64)] [property: Description("Places left at which the camp's area is known (level 2).")] int AreaMax,
    [property: Range(0, 1000)] [property: Description("The watchman's side: half its sector as a cosine in thousandths.")] int DirectionCosPermille,
    [property: Range(0, 1000)] [property: Description("The trail's first marks: half their sector as a cosine in thousandths.")] int TrailCosPermille,
    [property: Range(0, 1000)] [property: Description("Where a scout lost the trail: half the sector as a cosine in thousandths.")] int LostSectorCosPermille,
    [property: Range(1, 64)] [property: Description("The mark of the trail (from the town's end) whose direction the watchmen read when the raid ends.")] int TrailMarks,
    [property: Description("A camp's character adds this to the strength of its raids' trails; one not listed adds nothing.")] IReadOnlyList<PersonalityStrengthDef> PersonalityStrength,
    [property: Range(0, 1000)] [property: Description("The band of a captive's distance, in thousandths of the distance it names.")] int DistanceBandPermille,
    [property: Description("Step 3b, wave 3б.15 (A2-39): the smoke of the camps over the fog, seen from the player's towers and chief; none: no bearings.")] SmokeDef? Smoke = null)
    : IContentSection
{
    /// <summary>What the character <paramref name="personality"/> adds to a trail's strength (0 when not listed).</summary>
    public int StrengthOf(string personality)
    {
        foreach (PersonalityStrengthDef entry in PersonalityStrength ?? [])
        {
            if (string.Equals(entry.Personality, personality, StringComparison.Ordinal))
            {
                return entry.Strength;
            }
        }

        return 0;
    }
}

/// <summary>
/// The smoke of the camps and the stands (concept rework step 3b, wave 3б.15, A2-39; <see cref="Raids.SearchRules.SmokeSources"/>): once a game hour
/// every camp or stand whose center lies within <see cref="RangeTiles"/> of a finished tower of the player or of the chief
/// (<see cref="GatherRangeTiles"/> while it gathers a raid: more fires, more smoke) gives the open investigation of its raid a bearing from there,
/// a sector of half <see cref="BearingCosPermille"/>; two bearings from different places leave the area. All numbers are provisional
/// ([предложение], P-320).
/// </summary>
/// <param name="RangeTiles">Tiles from a tower or the chief within which a camp's smoke is seen over the fog.</param>
/// <param name="GatherRangeTiles">The same while the camp gathers a raid (at least <paramref name="RangeTiles"/>).</param>
/// <param name="BearingCosPermille">Half the sector of a bearing, as a cosine in thousandths (985: about ±10°).</param>
public sealed record SmokeDef(
    [property: Range(1, 4096)] [property: Description("Tiles from a tower or the chief within which a camp's smoke is seen over the fog.")] int RangeTiles,
    [property: Range(1, 4096)] [property: Description("The same while the camp gathers a raid (at least rangeTiles).")] int GatherRangeTiles,
    [property: Range(0, 1000)] [property: Description("Half the sector of a bearing, as a cosine in thousandths.")] int BearingCosPermille) : IContentSection;

/// <summary>What a camp's character adds to the strength of its raids' trails (step 3b, A2-15).</summary>
/// <param name="Personality">A character of <c>assault.json personalities</c>.</param>
/// <param name="Strength">Thousandths of a sure read added to every mark (negative: taken away; a mark never falls below 0).</param>
public sealed record PersonalityStrengthDef(
    [property: RegularExpression(ContentId.Pattern)] string Personality,
    [property: Range(-1000, 1000)] int Strength);

/// <summary>
/// How a scout reads a raid's trail (concept rework step 3b, A2-06, A2-05, <see cref="Raids.TrackReading"/>): once a game hour he tries the
/// next mark with a chance of the mark's strength × his skill × the ground; a miss sends him walking circles around the last mark he read, one
/// game hour each, at <see cref="CircleChancePermille"/> of the chance; after <see cref="MissesToLose"/> circles in vain the track is lost and
/// he goes home. Every mark read explores the fog around it. All numbers are provisional ([предложение], P-306).
/// </summary>
/// <param name="LodgeSkillPermille">Skill of a scout of the lodge, in thousandths.</param>
/// <param name="AloneSkillPermille">Skill of a resident who goes by himself, in thousandths.</param>
/// <param name="ReadHoursMin">Fewest game hours the reading of a mark takes (besides the walk to it).</param>
/// <param name="ReadHoursMax">Most game hours it takes (a roll of the trip).</param>
/// <param name="CircleRadii">Radius in tiles of each circle walked after a miss, widening; the last one repeats.</param>
/// <param name="CircleChancePermille">A circle finds the track with this share of the reading's chance, in thousandths.</param>
/// <param name="MissesToLose">Circles in vain in a row after which the track is lost.</param>
/// <param name="FogRadiusTiles">Tiles explored around every mark the scout reads.</param>
/// <param name="WoundHpPermille">A scout wounded at the camp comes home with this share of his most health, in thousandths.</param>
/// <param name="Terrain">The ground of a mark's tile, in thousandths of the chance.</param>
/// <param name="WarPathBonusPermille">
/// Step 3b (WLD-11): a mark on its camp's worn war path (<see cref="WarPathDef.WornAt"/>) is read with this many thousandths more of the chance
/// (a trodden way is easy to follow); 0: no help.
/// </param>
public sealed record TrackingDef(
    [property: Range(0, 2000)] [property: Description("Skill of a scout of the lodge, in thousandths.")] int LodgeSkillPermille,
    [property: Range(0, 2000)] [property: Description("Skill of a resident who goes by himself, in thousandths.")] int AloneSkillPermille,
    [property: Range(1, 48)] [property: Description("Fewest game hours the reading of a mark takes (besides the walk to it).")] int ReadHoursMin,
    [property: Range(1, 48)] [property: Description("Most game hours the reading of a mark takes.")] int ReadHoursMax,
    [property: MinLength(1)] [property: Description("Radius in tiles of each circle walked after a miss, widening; the last one repeats.")] IReadOnlyList<int> CircleRadii,
    [property: Range(0, 1000)] [property: Description("A circle finds the track with this share of the reading's chance, in thousandths.")] int CircleChancePermille,
    [property: Range(1, 16)] [property: Description("Circles in vain in a row after which the track is lost.")] int MissesToLose,
    [property: Range(0, FogBalanceDef.MaxRadius)] [property: Description("Tiles explored around every mark read.")] int FogRadiusTiles,
    [property: Range(1, 1000)] [property: Description("A scout wounded at the camp comes home with this share of his most health, in thousandths.")] int WoundHpPermille,
    [property: Description("The ground of a mark's tile, in thousandths of the chance.")] TrackTerrainDef Terrain,
    [property: Range(0, 1000)] [property: Description("Step 3b (WLD-11): a mark on its camp's worn war path is read with this many thousandths more of the chance; 0: no help.")] int WarPathBonusPermille = 0) : IContentSection;

/// <summary>
/// The ground under a mark of the trail (step 3b, A2-06; no snow, A2-35 is out): its biome, a stone outcrop or ore on it, or a river (a ford),
/// in thousandths of the reading's chance.
/// </summary>
/// <param name="Meadow">A meadow.</param>
/// <param name="Forest">A forest.</param>
/// <param name="Mountain">Mountains and hills.</param>
/// <param name="Stone">A stone outcrop or ore on the tile (bare rock keeps no prints), before its biome.</param>
/// <param name="Wasteland">A wasteland.</param>
/// <param name="Ford">A river on the tile (the trail crosses it), before everything else.</param>
public sealed record TrackTerrainDef(
    [property: Range(0, 1000)] int Meadow,
    [property: Range(0, 1000)] int Forest,
    [property: Range(0, 1000)] int Mountain,
    [property: Range(0, 1000)] int Stone,
    [property: Range(0, 1000)] int Wasteland,
    [property: Range(0, 1000)] int Ford) : IContentSection;

/// <summary>A day of work of one profession, in gold.</summary>
/// <param name="Profession">Profession id.</param>
/// <param name="GoldPerDay">What a resident of it brings in a day.</param>
public sealed record ProfessionGoldDef([property: RegularExpression(ContentId.Pattern)] string Profession, [property: Range(0, 100000)] int GoldPerDay);

/// <summary>File envelope for <c>data/balance/campaign.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CampaignBalanceFile(
    IReadOnlyList<CampaignBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
