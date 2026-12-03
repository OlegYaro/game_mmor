using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Relations between factions and the strategic layer of the faction settlements (M4, ADR 0014 a, GDD §9),
/// <c>data/balance/factions.json</c>. Relations run from <see cref="RelationMin"/> to <see cref="RelationMax"/>.
/// Exactly one definition; all numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the numbers are placeholders.</param>
/// <param name="HostileRelation">A relation at or below this is hostile: the factions fight and evil ones raid.</param>
/// <param name="NeutralMin">Lowest neutral relation.</param>
/// <param name="NeutralMax">Highest neutral relation.</param>
/// <param name="FriendlyMin">Lowest friendly relation.</param>
/// <param name="AllianceMin">Lowest relation of an alliance.</param>
/// <param name="EvilFriendshipPenaltyPermille">
/// A positive modifier with an evil faction gives every good faction a modifier of minus this share of it (P-27).
/// </param>
/// <param name="MaxModifiersPerPair">Most modifiers a pair of factions keeps; beyond it the two oldest of one reason merge.</param>
/// <param name="GraceDays">No raid before this day (FR-WAR-05).</param>
/// <param name="GraceResidents">No raid while the settlement has fewer residents than this.</param>
/// <param name="LoadGraceDays">
/// A save from before the factions (format v9 and older, C0 builds) gets its table at load with a grace period of at least
/// this many days from the load (ADR 0014 е).
/// </param>
/// <param name="PlunderRecoveryDays">A plundered faction settlement sends no raid for this many days.</param>
/// <param name="TreasuryCapDays">A faction settlement's treasury grows up to this many days of its level's income.</param>
/// <param name="MaterializeTiles">A faction settlement within this many tiles of the hero becomes buildings on the map.</param>
/// <param name="DematerializeTiles">A materialized settlement farther than this from the hero goes back to the strategic layer...</param>
/// <param name="DematerializeQuietTicks">...once it has seen no fight for this many ticks.</param>
/// <param name="FriendOfEvilReason">Relation reason of the good factions' answer to a friendship with an evil one.</param>
/// <param name="DebugReason">Relation reason of the developer console's changes.</param>
/// <param name="PlayerRaidFighters">Most fighters (besides the hero) in the player's own raid party (FR-WAR-09, slice C6).</param>
/// <param name="PlunderReason">Relation reason of a plundered settlement (slice C6).</param>
/// <param name="DestroyReason">Relation reason of a destroyed settlement (slice C6).</param>
/// <param name="PlayerRaidMaxEngagedHours">
/// The player's raid that has been at its camp this many game hours without reaching its aim ends as timed out (AE1,
/// P-126); a running plunder finishes first.
/// </param>
/// <param name="PlayerRaidAloneHours">
/// The player's raid in which only the hero is left ends as beaten once the hero has kept away from the camp (beyond the
/// plunder radius) this many game hours (AE1, P-126).
/// </param>
/// <param name="Subjugation">Holding a camp after its garrison fell, to make it pay tribute (wave 6, step 1: data only).</param>
/// <param name="FriendPerks">What a friendly faction gives the player (wave 6).</param>
/// <param name="AllyHelp">What an allied faction sends when a raid against the player is announced (wave 6).</param>
public sealed record FactionBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int HostileRelation,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int NeutralMin,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int NeutralMax,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int FriendlyMin,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)] int AllianceMin,
    [property: Range(0, 1000)] int EvilFriendshipPenaltyPermille,
    [property: Range(2, 1024)] int MaxModifiersPerPair,
    [property: Range(0, 10000)] int GraceDays,
    [property: Range(0, 1000)] int GraceResidents,
    [property: Range(0, 10000)] int LoadGraceDays,
    [property: Range(0, 10000)] int PlunderRecoveryDays,
    [property: Range(0, 10000)] int TreasuryCapDays,
    [property: Range(1, 4096)] int MaterializeTiles,
    [property: Range(1, 4096)] int DematerializeTiles,
    [property: Range(0, 1000000)] int DematerializeQuietTicks,
    [property: RegularExpression(ContentId.Pattern)] string FriendOfEvilReason,
    [property: RegularExpression(ContentId.Pattern)] string DebugReason,
    [property: Range(0, 64)] int PlayerRaidFighters,
    [property: RegularExpression(ContentId.Pattern)] string PlunderReason,
    [property: RegularExpression(ContentId.Pattern)] string DestroyReason,
    [property: Range(1, 1000)] int PlayerRaidMaxEngagedHours,
    [property: Range(1, 1000)] int PlayerRaidAloneHours,
    [property: Description("Subjugating a camp: the hold, the daily tribute by camp level, the relation reason (wave 6).")] SubjugationDef Subjugation,
    [property: Description("Perks of a friendly faction: cheaper market and cheaper poaching (wave 6).")] FriendPerksDef FriendPerks,
    [property: Description("The help of an allied faction (relation at least allianceMin): the guards it sends for an announced raid, their unit and the cooldown (wave 6).")] AllyHelpDef AllyHelp,
    [property: Description("Iteration 2 (Б18): most fighters of a campaign by the settlement's era (index 0: the first era; the last entry for a later one), never above playerRaidFighters. Omitted: playerRaidFighters in every era.")]
    IReadOnlyList<int>? PlayerRaidFightersByEra = null) : IContentDef
{
    /// <summary>Lowest relation.</summary>
    public const int RelationMin = -100;

    /// <summary>Highest relation.</summary>
    public const int RelationMax = 100;

    /// <summary>Checks that the relation bands are in order and that a settlement leaves the map farther than it comes.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (!(HostileRelation < NeutralMin && NeutralMin <= NeutralMax && NeutralMax <= FriendlyMin && FriendlyMin <= AllianceMin))
        {
            yield return ("hostileRelation", "Relation bands must be in order: hostileRelation < neutralMin <= neutralMax <= friendlyMin <= allianceMin.");
        }

        if (DematerializeTiles <= MaterializeTiles)
        {
            yield return ("dematerializeTiles", "dematerializeTiles must be above materializeTiles.");
        }

        for (int i = 0; i < (PlayerRaidFightersByEra?.Count ?? 0); i++)
        {
            if (PlayerRaidFightersByEra![i] < 0 || PlayerRaidFightersByEra[i] > PlayerRaidFighters || (i > 0 && PlayerRaidFightersByEra[i] < PlayerRaidFightersByEra[i - 1]))
            {
                yield return ($"playerRaidFightersByEra[{i}]", "A campaign's ceiling by era lies within 0..playerRaidFighters and does not fall with the era.");
            }
        }

        for (int i = 1; i < Subjugation.TributeGoldPerDayByLevel.Count; i++)
        {
            if (Subjugation.TributeGoldPerDayByLevel[i] < Subjugation.TributeGoldPerDayByLevel[i - 1])
            {
                yield return ($"subjugation.tributeGoldPerDayByLevel[{i}]", "The tribute must not fall with the camp's level.");
            }
        }
    }
}

/// <summary>
/// Subjugation of a camp (wave 6, step 1; plan «pacify_realm»): once the garrison has fallen the squad holds the camp for
/// <see cref="SubjugateTicks"/>; the camp then pays <see cref="TributeGoldPerDayByLevel"/> a day and its race's relation takes
/// <see cref="Reason"/>. The tribute list is indexed by the camp's level (index 0 is the race's first level).
/// </summary>
/// <param name="SubjugateTicks">Ticks the squad must hold the camp after the garrison falls.</param>
/// <param name="TributeGoldPerDayByLevel">Daily tribute gold by camp level (index 0: the first level); at least as long as the longest level list of a race.</param>
/// <param name="Reason">Relation reason of a subjugated camp.</param>
/// <param name="ReleaseCampAllowed">True: the player may release a subjugated camp (it stops paying and keeps the relation).</param>
/// <param name="HoldRelation">
/// Iteration 2 (Б20, К5): a subjugated camp is held while its faction's relation is at least this, or while the player's outpost or a
/// soldier of the player stands within <see cref="HoldTiles"/> of its center.
/// </param>
/// <param name="HoldTiles">Radius of that hold in tiles; 0: every subjugated camp counts as held (the rule of wave 6).</param>
/// <param name="UnheldDecayPermille">An unheld camp's tribute falls by this many thousandths of the full tribute each day it is not held; a held one pays in full again.</param>
public sealed record SubjugationDef(
    [property: Range(1, 1000000)] int SubjugateTicks,
    [property: MinLength(1)] IReadOnlyList<int> TributeGoldPerDayByLevel,
    [property: RegularExpression(ContentId.Pattern)] string Reason,
    bool ReleaseCampAllowed,
    [property: Range(FactionBalanceDef.RelationMin, FactionBalanceDef.RelationMax)]
    [property: Description("Iteration 2 (Б20): the camp is held while its faction's relation is at least this (or an outpost or soldier stands near).")]
    int HoldRelation = FactionBalanceDef.RelationMin,
    [property: Range(0, 4096)] [property: Description("Iteration 2 (Б20): an outpost or soldier of the player within this many tiles holds the camp; 0: every camp is held.")] int HoldTiles = 0,
    [property: Range(0, 1000)] [property: Description("Iteration 2 (Б20): an unheld camp's tribute falls by this many thousandths of the full tribute a day.")] int UnheldDecayPermille = 0) : IContentSection;

/// <summary>
/// Perks of a friendly faction (relation at least <see cref="FactionBalanceDef.FriendlyMin"/>, wave 6, <see cref="Factions.FriendPerks"/>):
/// cheaper goods bought at the market of its town on the map (not what the player sells there, so a deal can never turn back into more
/// gold; checked against the trade data's prices) and a cheaper poaching of its specialists.
/// </summary>
/// <param name="MarketDiscountPermille">Discount on what the player buys at the faction's town market, in thousandths.</param>
/// <param name="PoachDiscountPermille">Discount on the cost of poaching the faction's specialists, in thousandths.</param>
public sealed record FriendPerksDef(
    [property: Range(0, 1000)] int MarketDiscountPermille,
    [property: Range(0, 1000)] int PoachDiscountPermille) : IContentSection;

/// <summary>
/// The help of an ally (relation at least <see cref="FactionBalanceDef.AllianceMin"/>, wave 6, <see cref="Raids.AllyHelpRules"/>): when a
/// raid against the player is announced, its town sends <see cref="GuardCount"/> fighters of <see cref="Unit"/> once per raid, at most once
/// in <see cref="CooldownTicks"/>.
/// </summary>
/// <param name="GuardCount">Guards the ally sends for a raid.</param>
/// <param name="CooldownTicks">Ticks from one help sent to the next one the faction may send.</param>
/// <param name="Unit">The unit the guards fight as (a fighter that does not flee and is no engine).</param>
public sealed record AllyHelpDef(
    [property: Range(1, 64)] int GuardCount,
    [property: Range(1, 100000000)] int CooldownTicks,
    [property: RegularExpression(ContentId.Pattern)] string Unit) : IContentSection;

/// <summary>
/// The console's test raid (<c>raidtest [n] [side] [ram] [catapult[=N]]</c>, 24.10.2026, P-68): <see cref="Count"/> fighters by default,
/// <see cref="ArcherPermille"/> of them archers, appear <see cref="DistanceTiles"/> from the settlement center
/// <see cref="WarningTicks"/> after the warning and the alarm (25.10.2026, P-91; no gathering or march) and storm it.
/// </summary>
/// <param name="Count">Fighters when the console names no number.</param>
/// <param name="DistanceTiles">Distance of the entry tile from the settlement center.</param>
/// <param name="ArcherPermille">Share of archers among the fighters, in thousandths (rounded down).</param>
/// <param name="Warrior">Unit of the melee fighters.</param>
/// <param name="Archer">Unit of the archers.</param>
/// <param name="Ram">Unit added by the console's <c>ram</c>.</param>
/// <param name="Catapult">Unit added by the console's <c>catapult</c>.</param>
/// <param name="MaxCatapults">Most catapults one test raid may bring.</param>
/// <param name="WarningTicks">Ticks from the warning (and the alarm) to the fighters' appearing; 0: at once.</param>
public sealed record TestRaidDef(
    [property: Range(1, 100)] [property: Description("Fighters of a test raid when the console names no number.")] int Count,
    [property: Range(1, 1024)] [property: Description("Distance of the test raid's entry tile from the settlement center.")] int DistanceTiles,
    [property: Range(0, 1000)] [property: Description("Share of archers among the fighters, in thousandths.")] int ArcherPermille,
    [property: RegularExpression(ContentId.Pattern)] string Warrior,
    [property: RegularExpression(ContentId.Pattern)] string Archer,
    [property: RegularExpression(ContentId.Pattern)] string Ram,
    [property: RegularExpression(ContentId.Pattern)] string Catapult,
    [property: Range(0, 16)] [property: Description("Most catapults one test raid may bring (the console's catapult=N).")] int MaxCatapults,
    [property: Range(0, 9000)] [property: Description("Ticks from the warning and the alarm to the test raid's appearing (0: at once).")] int WarningTicks) : IContentSection;

/// <summary>
/// One level of a race's settlements on the strategic layer (ADR 0014 a, question A10; wave 2, ADR 0022): it is reached by
/// the day at the latest (the calendar is the floor) or earlier by the settlement's might gathered from events, holds a
/// garrison in raid points that regrows by the hour and a treasury that grows by the day, and sends raids of its raid points.
/// </summary>
/// <param name="Id">Level id, unique within the race (saves name the level by it).</param>
/// <param name="FromDay">First day of this level by the calendar (the floor); the first level starts on day 0, later ones later.</param>
/// <param name="Population">Population of a settlement of this level.</param>
/// <param name="Garrison">Most garrison, in raid points.</param>
/// <param name="GarrisonRegenPermillePerDay">Garrison regained per day (credited every hour), in thousandths of the most.</param>
/// <param name="TreasuryPerDay">Gold the treasury gains per day, up to ten days of it.</param>
/// <param name="Technologies">Technology tags this level adds to the race's start technologies.</param>
/// <param name="RaidPoints">
/// Raid points a raid of a settlement of this level carries (wave 2, V1-C: the raid's size comes from the camp), before the
/// difficulty, the adaptation, the garrison's share and the player's population cap; 0: a level that sends no raid of its own.
/// </param>
/// <param name="Might">
/// Might (<see cref="Factions.SettlementRecord.Might"/>, gathered from successful raids, captures and tribute) at which a
/// settlement reaches this level before its day; 0 for the first level.
/// </param>
/// <param name="GrowthPoints">Wave 4a (Г6): growth points at which the settlement reaches this level; 0 for the first level and for races that do not grow by points.</param>
/// <param name="FloorDay">Wave 4a (Г6): the first day the settlement may reach this level by points; <paramref name="FromDay"/> is then the ceiling; 0: no floor.</param>
public sealed record SettlementLevelDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(0, 100000)] int FromDay,
    [property: Range(0, 100000)] int Population,
    [property: Range(0, 1000000)] int Garrison,
    [property: Range(0, 1000)] int GarrisonRegenPermillePerDay,
    [property: Range(0, 1000000)] int TreasuryPerDay,
    IReadOnlyList<string> Technologies,
    [property: Range(0, 1000000)] [property: Description("Raid points of a raid of this level, before the difficulty, the adaptation, the garrison's share and the population cap (wave 2, V1-C; provisional).")]
    int RaidPoints = 0,
    [property: Range(0, 1000000)] [property: Description("Might gathered from events at which the settlement reaches this level before its day; 0 for the first level (wave 2; provisional).")]
    int Might = 0,
    [property: Range(0, 1000000)] [property: Description("Wave 4a (Г6): growth points at which the settlement reaches this level (200 and 600 for the orcs' second and third); 0 for the first level and for races that do not grow by points (provisional).")]
    int GrowthPoints = 0,
    [property: Range(0, 100000)] [property: Description("Wave 4a (Г6): the first day the settlement may reach this level by points (18 and 36); fromDay is then the ceiling it reaches by the calendar at the latest; 0: no floor (provisional).")]
    int FloorDay = 0) : IContentSection;

/// <summary>One unit of a race's army table: raids pick units by weight among those the source settlement's level allows.</summary>
/// <param name="Unit">Unit definition id.</param>
/// <param name="Weight">Relative weight.</param>
/// <param name="MinLevel">First settlement level (1 is the race's first) that fields the unit.</param>
/// <param name="Technology">
/// Iteration 2 (Б6): the technology a settlement must know to field the unit (<see cref="RaceDef.Knows"/>); omitted: none. A siege engine
/// with it goes into a raid by the raid's plan (a whole gate at the target), not by weight.
/// </param>
public sealed record ArmyEntryDef(
    [property: RegularExpression(ContentId.Pattern)] string Unit,
    [property: Range(1, 1000)] int Weight,
    [property: Range(1, 16)] int MinLevel,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The technology a settlement must know to field the unit (iteration 2, Б6); omitted: none.")]
    string? Technology = null) : IContentSection;

/// <summary>
/// The layout of a faction settlement of one level (M4, ADR 0014 д, FR-WAR-09; human villages, towns and castles since M5
/// slice C3; a layout per level that grows with it since slice 1d), <c>data/settlements/templates.json</c>: buildings,
/// defender posts, the plunder and the peaceful figures, all relative to the settlement's center. The world generator keeps
/// a 17×17 clearing there (<see cref="HalfSite"/>); a layout may reach <see cref="HalfLayout"/> tiles out (a castle's 23×23
/// wall), the materializer fits it to the ground around (ADR 0015, «1d»). The hall stands 3×3 on the center. The layout
/// faces south (positive dy); the materializer turns it so the gate faces the player's start. Provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Provisional">True while the layout and numbers are placeholders.</param>
/// <param name="Race">Race whose settlements use the layout.</param>
/// <param name="Level">Settlement level id (<see cref="SettlementLevelDef.Id"/> of the race).</param>
/// <param name="PlunderTicks">Ticks a plunder takes once the garrison has fallen (4 game hours, FR-WAR-10).</param>
/// <param name="PlunderRadiusTiles">The plunder runs while a fighter of the player's raid stands within this many tiles of the site center.</param>
/// <param name="AssaultRadiusTiles">The player's raid party turns to the assault once the hero is within this many tiles of the site center.</param>
/// <param name="Buildings">The buildings.</param>
/// <param name="Posts">Where the garrison stands.</param>
/// <param name="PlunderLoot">What a plunder of the camp yields.</param>
/// <param name="Civilians">Peaceful figures that walk about the houses while the settlement is on the map (M5 slice C3; 0: none).</param>
/// <param name="CivilianUnit">Unit of the peaceful figures: one that flees and never fights (required when <paramref name="Civilians"/> is above 0).</param>
/// <param name="CivilianWanderTicks">A peaceful figure standing still walks to the next spot once in this many ticks.</param>
/// <param name="CivilianHome">Building the peaceful figures live in (houses, huts): they go home now and then and at night (slice 1d; none: the hall).</param>
/// <param name="GateCauldrons">
/// Wave 5b-1: every gate of the layout has a ready cauldron of boiling oil (<see cref="OilDef"/>) while the settlement is on the map;
/// false (the default): none.
/// </param>
public sealed record SettlementTemplateDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    bool Provisional,
    [property: RegularExpression(ContentId.Pattern)] string Race,
    [property: RegularExpression(ContentId.Pattern)] string Level,
    [property: Range(1, 1000000)] int PlunderTicks,
    [property: Range(1, 256)] int PlunderRadiusTiles,
    [property: Range(1, 256)] int AssaultRadiusTiles,
    IReadOnlyList<TemplateBuildingDef> Buildings,
    IReadOnlyList<TemplatePostDef> Posts,
    IReadOnlyList<PlunderLootDef> PlunderLoot,
    [property: Range(0, 32)] [property: Description("Peaceful figures walking about the houses while the settlement is on the map (provisional; 0: none).")]
    int Civilians = 0,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Unit of the peaceful figures (one that flees); omitted without them.")]
    string? CivilianUnit = null,
    [property: Range(10, 100000)] [property: Description("A peaceful figure standing still walks on once in this many ticks (provisional).")]
    int CivilianWanderTicks = 200,
    [property: RegularExpression(ContentId.Pattern)]
    [property: Description("Building the peaceful figures live in: they go home now and then and at night (omitted: the hall).")]
    string? CivilianHome = null,
    [property: Description("Wave 5b-1: every gate of the layout has a ready cauldron of boiling oil while the settlement is on the map (default false).")]
    bool GateCauldrons = false) : IContentDef
{
    /// <summary>Half the side of the clearing the world generator keeps for a settlement site (17×17).</summary>
    public const int HalfSite = 8;

    /// <summary>Half the side of the largest layout: building and post offsets run from −12 to 12 (a 25×25 square).</summary>
    public const int HalfLayout = 12;

    /// <summary>Most tiles the materializer moves a layout off the site's center to fit it to the ground (slice 1d).</summary>
    public const int MaxShift = 2;

    /// <summary>Half the side of a settlement's land, where the player does not build: the layout and its shift.</summary>
    public const int HalfLand = HalfLayout + MaxShift;

    /// <summary>Checks that every offset lies on the site and that the plunder ranges are ordered.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        for (int i = 0; i < Posts.Count; i++)
        {
            if (Math.Abs(Posts[i].Dx) > HalfLayout || Math.Abs(Posts[i].Dy) > HalfLayout)
            {
                yield return ($"posts[{i}]", $"Post {i} of '{Id}' lies off the 25×25 layout square.");
            }
        }

        for (int i = 0; i < Buildings.Count; i++)
        {
            if (Math.Abs(Buildings[i].Dx) > HalfLayout || Math.Abs(Buildings[i].Dy) > HalfLayout)
            {
                yield return ($"buildings[{i}]", $"Building {i} of '{Id}' lies off the 25×25 layout square.");
            }
        }

        for (int i = 0; i < PlunderLoot.Count; i++)
        {
            if (PlunderLoot[i].Max < PlunderLoot[i].Min)
            {
                yield return ($"plunderLoot[{i}].max", "max must not be below min.");
            }
        }
    }
}

/// <summary>A building of a camp layout.</summary>
/// <param name="Building">Building definition id.</param>
/// <param name="Level">Building level, from 1.</param>
/// <param name="Dx">Column of the footprint's top-left tile relative to the site center.</param>
/// <param name="Dy">Row of the footprint's top-left tile relative to the site center.</param>
/// <param name="Rotation">Quarter turns.</param>
public sealed record TemplateBuildingDef(
    [property: RegularExpression(ContentId.Pattern)] string Building,
    [property: Range(1, 16)] int Level,
    [property: Range(-16, 16)] int Dx,
    [property: Range(-16, 16)] int Dy,
    [property: Range(0, 3)] int Rotation) : IContentSection;

/// <summary>A garrison post of a camp layout.</summary>
/// <param name="Dx">Column relative to the site center.</param>
/// <param name="Dy">Row relative to the site center.</param>
/// <param name="Role">
/// <c>melee</c> (in the camp: it defends the ground within the leash of its post), <c>ranged</c> (on the wall) or <c>gate</c> (wave 5b-1:
/// a melee fighter right behind the gate that holds there and does not run out through it).
/// </param>
public sealed record TemplatePostDef(
    [property: Range(-16, 16)] int Dx,
    [property: Range(-16, 16)] int Dy,
    [property: RegularExpression("^(melee|ranged|gate)$")] string Role) : IContentSection;

/// <summary>What a plunder of a camp yields of one item (a uniform count in the range).</summary>
/// <param name="Item">Item definition id.</param>
/// <param name="Min">Least count (inclusive).</param>
/// <param name="Max">Most count (inclusive).</param>
public sealed record PlunderLootDef(
    [property: RegularExpression(ContentId.Pattern)] string Item,
    [property: Range(0, 100000)] int Min,
    [property: Range(0, 100000)] int Max) : IContentSection;

/// <summary>File envelope for <c>data/balance/factions.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record FactionBalanceFile(
    IReadOnlyList<FactionBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/raids.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record RaidBalanceFile(
    IReadOnlyList<RaidBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/settlements/templates.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record SettlementTemplateFile(
    IReadOnlyList<SettlementTemplateDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
