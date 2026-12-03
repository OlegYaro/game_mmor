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
/// <param name="RazeTicks">Ticks a fighter needs next to a hut of the camp to raze it (С13: no fire).</param>
/// <param name="RazeRegenPermille">A razed camp's garrison regrows at this share, in thousandths...</param>
/// <param name="RazeDays">...for this many days; razing again does not add up nor prolong it (С26).</param>
/// <param name="RazeBuildings">Buildings of a hostile camp that can be razed (huts: not walls, gates or towers, С26).</param>
/// <param name="CampSortieHours">The camp's garrison sorties against the field camp after this many game hours of camping (С27).</param>
/// <param name="Estimate">How the strength is told in words (06 §3.5).</param>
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
    [property: Range(1, 100000)] [property: Description("Ticks a fighter needs at a hut to raze it.")] int RazeTicks,
    [property: Range(0, 1000)] [property: Description("A razed camp's garrison regrows at this share, in thousandths.")] int RazeRegenPermille,
    [property: Range(0, 100)] [property: Description("Days the razing slows the regrowth; it neither adds up nor prolongs.")] int RazeDays,
    [property: Description("Buildings of a hostile camp that can be razed (huts only).")] IReadOnlyList<string> RazeBuildings,
    [property: Range(0, 1000)] [property: Description("Game hours of camping after which the camp sorties against the field camp.")] int CampSortieHours,
    [property: Description("How the strength is told in words.")] CampaignEstimateDef Estimate,
    [property: Range(0, 1000)]
    [property: Description("Iteration 2 (Б8, К2): in the storm the army falls back to the field camp once its power is below this share of its power at the set-out (those holding stay); 0: never.")]
    int ArmyRetreatPermille = 0,
    [property: Description("Iteration 2 (Б11): the militia on a campaign — its share, its fame and its price in the work it leaves. Omitted: no militia goes.")]
    CampaignMilitiaDef? Militia = null,
    [property: Description("Wave 4b (Г3): the scout lodge sends residents to look at known camps. Omitted: no scouting.")]
    ScoutingDef? Scouting = null) : IContentDef
{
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
    }
}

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
/// from its lodge, or from where it left, to the raid's camp); slower than to a known camp. Home again at <see cref="TicksPerTile"/>.
/// </param>
/// <param name="TrackTripMinTicks">
/// Fewest ticks a trip on the track takes from leaving to coming home with the camp (the owner's «пара дней», 0.8 of a day); the search at
/// the camp's end fills what the way out and home leave of it, at least <see cref="LookTicks"/>.
/// </param>
/// <param name="TrackTripMaxTicks">Most ticks such a trip takes (2.1 days; the length is a hash of the seed, the scout and the tick it left).</param>
/// <param name="TrackLostMinTicks">Fewest ticks a scout that lost the track searches on before it finds the camp.</param>
/// <param name="TrackLostMaxTicks">Most ticks it searches on.</param>
/// <param name="TrackRetreatedPermille">Chance, in thousandths, that the search ends with the camp found when the raid left with its loot.</param>
/// <param name="TrackRepelledPermille">The same when the player broke the raid.</param>
/// <param name="TrackDecayPermillePerDay">The chance falls by this much for every whole day between the raid's end and the scout's leaving.</param>
/// <param name="TrackMinPermille">The chance never falls below this.</param>
/// <param name="TrackFledPermille">
/// Share of the trip the raiders who fled a broken raid spare the scout (they show the way, A2-37): the trip is this much shorter.
/// </param>
/// <param name="TrackLaborerPacePermille">
/// A resident who goes without a scout lodge (none stands, or its scouts are out) needs this much of a scout's time for the whole trip.
/// </param>
/// <param name="TrackLaborerLossPermille">Chance, in thousandths, that such a resident does not come back (the lodge's scout: <see cref="LossPermille"/>).</param>
/// <param name="TrackHintTicks">Ticks after a raid's end when, with its camp unfound and nobody on its track, a letter reminds the player of the track.</param>
/// <param name="TrackGuaranteeTicks">
/// Ticks after a raid's end when its camp is known whatever happened: the hunters bring word of it (nobody gets stuck, the owner's Р5).
/// </param>
public sealed record ScoutingDef(
    [property: RegularExpression(ContentId.Pattern)] string Building,
    [property: Range(1, 8)] int ScoutsPerLodge,
    [property: Range(1, 100)] int TicksPerTile,
    [property: Range(0, 100000)] int LookTicks,
    [property: Range(0, 1000)] int LossPermille,
    [property: Range(0, 1000)] int GatheringLossPermille,
    [property: Range(1, 100)] int TrackTicksPerTile,
    [property: Range(1, 1000000)] int TrackTripMinTicks,
    [property: Range(1, 1000000)] int TrackTripMaxTicks,
    [property: Range(1, 1000000)] int TrackLostMinTicks,
    [property: Range(1, 1000000)] int TrackLostMaxTicks,
    [property: Range(0, 1000)] int TrackRetreatedPermille,
    [property: Range(0, 1000)] int TrackRepelledPermille,
    [property: Range(0, 1000)] int TrackDecayPermillePerDay,
    [property: Range(0, 1000)] int TrackMinPermille,
    [property: Range(0, 900)] int TrackFledPermille,
    [property: Range(1000, 5000)] int TrackLaborerPacePermille,
    [property: Range(0, 1000)] int TrackLaborerLossPermille,
    [property: Range(1, 10000000)] int TrackHintTicks,
    [property: Range(1, 10000000)] int TrackGuaranteeTicks) : IContentSection
{
    /// <summary>Checks that every range of the track is ordered and that the reminder comes before the hunters' word.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (TrackTripMaxTicks < TrackTripMinTicks)
        {
            yield return ("scouting.trackTripMaxTicks", "trackTripMaxTicks is below trackTripMinTicks");
        }

        if (TrackLostMaxTicks < TrackLostMinTicks)
        {
            yield return ("scouting.trackLostMaxTicks", "trackLostMaxTicks is below trackLostMinTicks");
        }

        if (TrackGuaranteeTicks <= TrackHintTicks)
        {
            yield return ("scouting.trackGuaranteeTicks", "the hunters' word (trackGuaranteeTicks) must come after the reminder (trackHintTicks)");
        }
    }
}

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
