using System.Text.Json.Serialization;

namespace Core.Save;

// Save format DTOs (ADR 0007, ADR 0040; current version in SaveFormat.CurrentVersion). They describe ONLY the current format version:
// older files are refused at the header (the format was reset on 03.12.2026, no migrations). Property order is the declaration
// order (constructor parameter order) and is part of the format; every property is always written. There are no
// dictionaries: collections are arrays in a canonical order, so output is byte-stable.

/// <summary>Save file header: the first line of the file, uncompressed JSON (ADR 0007).</summary>
/// <param name="FormatVersion">Format version of the body; see <see cref="SaveFormat.CurrentVersion"/>.</param>
/// <param name="GameVersion">Version of the build that wrote the file (informational).</param>
/// <param name="WorldGenVersion">World generator version the seed belongs to; see <see cref="SaveFormat.WorldGenVersion"/>.</param>
/// <param name="Seed">World seed.</param>
/// <param name="Codec">Body encoding: <see cref="SaveFormat.CodecBrotliJson"/> or <see cref="SaveFormat.CodecJson"/>.</param>
public sealed record SaveHeader(int FormatVersion, string GameVersion, int WorldGenVersion, ulong Seed, string Codec);

/// <summary>
/// Save body, format v12 (v1 plus <c>game</c>, <c>fog</c> and the <c>revealer</c> store in v2; plus <c>tiles</c> and the
/// <c>hero</c>, <c>inventory</c>, <c>mover</c> and <c>building</c> stores in v3; plus <c>settlement</c>, <c>jobs</c> and
/// the <c>resident</c>, <c>job</c>, <c>workOutput</c> and <c>storageFilter</c> stores in v4; without <c>workOutput</c> in
/// v5; plus the <c>workshop</c> and <c>workBonus</c> stores in v6; plus the <c>workCrew</c> store in v7; without
/// <c>workBonus</c> in v8; plus <c>pois</c> and the <c>loot</c> RNG stream in v9; plus <c>factions</c>, <c>combat</c>,
/// the <c>combatant</c>, <c>combatOrder</c>, <c>partyMember</c>, <c>durability</c> and <c>ladder</c> stores and the
/// <c>raid</c> RNG stream in v10; plus the <c>garrisonOrder</c> store, the residents' <c>formerProfession</c> and
/// <c>trainCycles</c> and the alarm's <c>callToArms</c> in v11; plus the jobs' <c>felledTrees</c> and <c>replantTile</c>
/// and the flora state <c>young</c> in v12).
/// </summary>
/// <param name="Tick">Last executed tick.</param>
/// <param name="Rng">One entry per RNG stream, in stream id order.</param>
/// <param name="Entities">Entity registry slots.</param>
/// <param name="Components">Component stores.</param>
/// <param name="Commands">Command queue.</param>
/// <param name="Game">New-game parameters and map identity.</param>
/// <param name="Fog">Explored fog layer.</param>
/// <param name="Tiles">Tile changes against the generated map.</param>
/// <param name="Settlement">State of the player's settlement.</param>
/// <param name="Jobs">Reservations and banned targets of the job board.</param>
/// <param name="Pois">Opened chests and ruins (since v9).</param>
/// <param name="Factions">The factions' table (since v10).</param>
/// <param name="Combat">The alarm and the projectiles in flight (since v10).</param>
/// <param name="Chief">The hero as chief (since v24, frame K-3 «вождь»): fame, talents, armory, wounds of the places, the frame of wave 5b.</param>
/// <param name="Battles">
/// Iteration 2 (Б21, ADR 0038): the battle theatres; a v24 field with a natural default, written only once a theatre was opened, a file
/// without it reads as a game in which none was.
/// </param>
/// <param name="Engines">
/// Wave 4a (Б14, Б15): the set-up siege engines, the fitted ballistas and the known engine blueprints (<see cref="Core.Siege.Engines.SiegeEngineState"/>);
/// a v25 tail block written only while any exists, a file without it reads as a game with none.
/// </param>
/// <param name="EraFeast">
/// Wave 4b (Г9): the id of the last era whose feast was held (<see cref="Core.Heroes.EraFeastState"/>); a v25 tail field written only once a
/// feast of an era was held, a file without it reads as a game with none.
/// </param>
/// <param name="Scouting">
/// Wave 4b (Г3): the scouts of the scout lodges out to a camp (<see cref="Core.Raids.ScoutingState"/>); a v25 tail block written only while
/// a scout is out, a file without it reads as a game with none out.
/// </param>
/// <param name="Investigations">
/// Concept rework step 3b (A2-03): the investigations of the raids on the player (<see cref="Core.Raids.Investigations"/>); a v105 tail block
/// written only once one was opened, a file without it reads as a game with none.
/// </param>
/// <param name="Levy">
/// Concept rework step 4, wave 4.5 (A3-22): the levy of the countryside — the pool, the recruits in training, the servicemen
/// (<see cref="Core.Army.LevyState"/>); a v105 tail block written only once the levy was used, a file without it reads as a game without one.
/// </param>
/// <param name="Wounded">
/// Concept rework step 4, wave 4.17 (A3-29): the fighters carried off wounded (<see cref="Core.Army.WoundedState"/>); a v105 tail block written
/// only while anybody lies wounded, a file without it reads as a game with none.
/// </param>
public sealed record SaveBodyDto(
    long Tick,
    IReadOnlyList<RngStreamDto> Rng,
    EntitiesDto Entities,
    ComponentsDto Components,
    CommandQueueDto Commands,
    GameDto Game,
    FogDto Fog,
    TilesDto Tiles,
    SettlementDto Settlement,
    JobsDto Jobs,
    PoisDto Pois,
    FactionsDto Factions,
    CombatDto Combat,
    ChiefDto Chief,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Battle.BattleTheatresDto? Battles = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Siege.Engines.SiegeEnginesDto? Engines = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EraFeast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Raids.ScoutTripDto>? Scouting = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Raids.InvestigationsDto? Investigations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Army.LevyDto? Levy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Army.WoundedDto>? Wounded = null);

/// <summary>
/// The hero as chief (format v24, frame K-3 «вождь», wave 5a, ADR 0026). Without a world, and in a v23 save, it is
/// <c>{fame: 0, talents: [], armory: [], wounds: [], bigDealDay: -1, bigDeals: 0,
/// trophies: 0, edicts: [], mode: "soft", milestone: 0, outcome: "none", outcomeTick: -1}</c>. The worn gear is the
/// hero's inventory equipment.
/// </summary>
/// <param name="Fame">Fame (the level follows from it).</param>
/// <param name="Talents">Talent ids in the order they were chosen.</param>
/// <param name="Armory">Spare gear ids in the order they came.</param>
/// <param name="Wounds">Guard points the places of power lost (AP5), by point.</param>
/// <param name="BigDealDay">Day of <paramref name="BigDeals"/>; -1 before the first big deal.</param>
/// <param name="BigDeals">Big deals that brought fame that day.</param>
/// <param name="Trophies">Repelled raids that left a trophy.</param>
/// <param name="Edicts">Ids of the decrees that are on, in data order (wave 5b; format v104, step 2 wave 2.4b: permanent toggles).</param>
/// <param name="Mode">The party's mode (wave 5b; <c>soft</c> by default).</param>
/// <param name="Milestone">Milestones of the arc reached (wave 5b; format v105, step 2 wave 2.5: one arc, no goal field).</param>
/// <param name="Outcome">The party's outcome: <c>none</c>, <c>victory</c> or <c>defeat</c> (wave 5b).</param>
/// <param name="OutcomeTick">Tick of the outcome; -1 without one.</param>
/// <param name="RuinTick">
/// Wave 5b, a v24 field with a natural default (ADR 0014 «добавочное поле»): the tick since which the settlement has had no resident;
/// written only while the ruin clock runs, a file without it reads as -1.
/// </param>
/// <param name="Setbacks">Wave 5b, a v24 field with a natural default: times the settlement was set back; written only when above 0.</param>
/// <param name="EasyScouting">
/// Concept rework step 1 (A2-38), format v25 without a bump: the party's «лёгкая разведка» (a raid's camp is explored when the raid ends);
/// written only when on, a file without it reads as off.
/// </param>
/// <param name="FeastUntil">
/// Format v104 (step 2 wave 2.4b): the first tick the feast of an era in force is over; written only while one is, a file without it
/// has none.
/// </param>
/// <param name="WarTrophies">Step 4, wave 4.18 (A3-30), format v105 without a bump: the war's trophies; written only when there is one.</param>
public sealed record ChiefDto(int Fame, IReadOnlyList<string> Talents, IReadOnlyList<string> Armory, IReadOnlyList<PlaceWoundDto> Wounds, long BigDealDay, int BigDeals,
    int Trophies, IReadOnlyList<string> Edicts, string Mode, int Milestone, string Outcome, long OutcomeTick,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RuinTick = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Setbacks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? EasyScouting = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? FeastUntil = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WarTrophiesDto? WarTrophies = null);

/// <summary>The war's trophies of the chief (step 4, wave 4.18, A3-30; <c>Core.Heroes.WarTrophies</c>).</summary>
/// <param name="CampBanners">The camps whose banners were taken (settlement numbers), in the order taken.</param>
/// <param name="ChiefBanners">The banners of the strongholds' chiefs.</param>
/// <param name="FreeEngines">The engines of the arsenal (unit ids), in the order taken.</param>
/// <param name="Techs">The technologies the masters taught, in the order learnt.</param>
public sealed record WarTrophiesDto(IReadOnlyList<int> CampBanners, int ChiefBanners, IReadOnlyList<string> FreeEngines, IReadOnlyList<string> Techs);

/// <summary>Guard points a place of power lost (format v24).</summary>
/// <param name="Point">Index of the place of power.</param>
/// <param name="LostPoints">Points lost.</param>
/// <param name="UntilTick">Tick the guard is whole again.</param>
public sealed record PlaceWoundDto(int Point, int LostPoints, long UntilTick);

/// <summary>
/// The factions' table (M4, ADR 0014 a, format v10; the caravans and the trade bonus since v18, the travelling party since v21; the
/// settlements' specialists of v20 and the towns' markets of v19 are gone since v104). Without a world, and in a game whose
/// table is not set up, it is <c>{graceUntilTick: -1, states: [], relations: [], settlements: [], parties: [], nextPartyId: 1,
/// caravans: [], nextCaravanId: 1, nextCaravanTick: -1, tradeBonusDay: -1, tradeBonusCount: 0, travels: []}</c>.
/// </summary>
/// <param name="GraceUntilTick">End of the grace period; -1 while the table is not set up.</param>
/// <param name="States">Raid state per AI faction, in faction order.</param>
/// <param name="Relations">Relation modifiers per pair of factions, in (a, b) faction order.</param>
/// <param name="Settlements">Faction settlements in number order.</param>
/// <param name="Parties">Parties in number order.</param>
/// <param name="NextPartyId">Number of the next party.</param>
/// <param name="Caravans">Caravans in number order (since v18, M5 slice C2).</param>
/// <param name="NextCaravanId">Number of the next caravan (since v18).</param>
/// <param name="NextCaravanTick">Tick the next caravan sets out; -1: on the first caravan day of the trade data (since v18).</param>
/// <param name="TradeBonusDay">Game day of the trade bonus count; -1 before the first deal (since v18).</param>
/// <param name="TradeBonusCount">Deals that moved the relation on that day (since v18).</param>
/// <param name="Travels">The player's travelling party across the world map: none or one (since v21, M5 slice C5).</param>
/// <param name="Captives">The captives in number order (since v23, frame K-2; empty today).</param>
/// <param name="NextCaptiveId">Number of the next captive (since v23).</param>
/// <param name="LastRaid">
/// The last raid on the player that ended on the map (iteration 2 И4: a v24 field with a natural default, written only once a raid ended; a
/// file without it reads as a game in which none did).
/// </param>
/// <param name="Intel">
/// Iteration 2 (Б10, ADR 0034): what each faction knows of the others' settlements (<see cref="Core.Raids.IntelState"/>), by observer then
/// settlement; a tail block of v25 written only once something is known, a file without it reads as a game in which nobody saw anything.
/// </param>
/// <param name="Horde">
/// Wave 4b (Г7): the Great Horde (<see cref="Core.Factions.HordeState"/>); a tail block of v25 written only once a Horde was declared, a file
/// without it reads as a game without one.
/// </param>
/// <param name="Trails">
/// Step 3b (A2-01): the raids' trails on the world map (<see cref="Core.Raids.RaidTrails"/>); a tail block of v105 written only once a trail
/// was laid, a file without it reads as a game without one.
/// </param>
/// <param name="WarPaths">
/// Step 3b (WLD-11): the camps' war paths (<see cref="Core.Raids.WarPaths"/>); a tail block of v105 written only once a camp has one, a file
/// without it reads as a game without one.
/// </param>
/// <param name="LootHeld">
/// Step 3b, wave 3б.13 (A2-18): the loads the raids carried off and their camps hold (<see cref="Core.Raids.LootHeld"/>); a tail block of v105 written
/// only while one is held, a file without it reads as a game in which nothing is.
/// </param>
/// <param name="Readiness">
/// Step 4, wave 4.4 (A3-01): the highest step of the player's readiness for war already told (<see cref="Core.Raids.WarReadinessState"/>); a tail block of
/// v105 written only once a step was told, a file without it reads as a game in which none was.
/// </param>
/// <param name="ChiefHalls">
/// Step 4, wave 4.14 (A3-33): the halls of the strongholds' chiefs (<see cref="Core.Factions.ChiefHallState"/>); a tail block of v105 written only once
/// something happened in a hall, a file without it reads as a game in which nothing did.
/// </param>
public sealed record FactionsDto(
    long GraceUntilTick,
    IReadOnlyList<FactionStateDto> States,
    IReadOnlyList<RelationPairDto> Relations,
    IReadOnlyList<SettlementRecordDto> Settlements,
    IReadOnlyList<PartyDto> Parties,
    int NextPartyId,
    IReadOnlyList<CaravanDto> Caravans,
    int NextCaravanId,
    long NextCaravanTick,
    long TradeBonusDay,
    int TradeBonusCount,
    IReadOnlyList<TravelDto> Travels,
    IReadOnlyList<CaptiveDto> Captives,
    int NextCaptiveId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LastRaidDto? LastRaid = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Raids.IntelRecordDto>? Intel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Factions.CampGrowthRecordDto>? CampGrowth = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Factions.HordeDto? Horde = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Raids.RaidTrailsDto? Trails = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Raids.WarPathDto>? WarPaths = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Raids.LootLotDto>? LootHeld = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Raids.WarReadinessDto? Readiness = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Core.Factions.ChiefHallDto>? ChiefHalls = null);

/// <summary>The last raid on the player that ended on the map (iteration 2 И4, format v24 with a defaulting field).</summary>
/// <param name="Source">The settlement the raid came from.</param>
/// <param name="Faction">Race id of the raid's faction.</param>
/// <param name="EntryTile">Tile the raid came onto the map at.</param>
/// <param name="EndTick">Tick the raid ended.</param>
/// <param name="Outcome"><c>repelled</c> or <c>retreated</c>.</param>
/// <param name="Fallen">The raid's fighters killed on the map.</param>
/// <param name="Fled">
/// Concept rework step 1 (A2-37), format v25 without a bump: the raid's fighters that got away; written only when above 0, a file without it
/// reads as 0.
/// </param>
public sealed record LastRaidDto(int Source, string Faction, int EntryTile, long EndTick, string Outcome, int Fallen,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Fled = null);

/// <summary>A captive (format v23, frame K-2; wave 6).</summary>
/// <param name="Id">Captive number, from 1.</param>
/// <param name="Holder">Name of the faction that holds the captive (<c>player</c> or a race id).</param>
/// <param name="Origin">Name of the faction the captive belongs to.</param>
/// <param name="Settlement">Where the captive is held (1: the player's settlement).</param>
/// <param name="Unit">The captive's unit id.</param>
/// <param name="TakenTick">Tick the captive was taken.</param>
/// <param name="Source">Step 3b, wave 3б.6: the camp its raid came from; written only when above 0 (an older save reads as unknown).</param>
/// <param name="Way">Wave 3б.6: how it was asked (<see cref="Core.Raids.CaptiveOrderNames.Ways"/>); written only once asked.</param>
/// <param name="AnswerTick">Wave 3б.6: the tick it answers; written only while its answer is to come.</param>
/// <param name="Abducted">Step 3b, wave 3б.11 (A2-19): the player's resident a raid carried off; written only for such a record.</param>
public sealed record CaptiveDto(int Id, string Holder, string Origin, int Settlement, string Unit, long TakenTick,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Source = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Way = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? AnswerTick = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbductedDto? Abducted = null);

/// <summary>A resident of the player carried off by a raid (step 3b, wave 3б.11, A2-19).</summary>
/// <param name="ResidentIndex">Entity index of the resident.</param>
/// <param name="ResidentGeneration">Entity generation of the resident.</param>
/// <param name="Party">The raid that carried him off.</param>
/// <param name="CarrierIndex">Entity index of the raider carrying him on the map; written only while one does.</param>
/// <param name="CarrierGeneration">Entity generation of that raider; written with <paramref name="CarrierIndex"/>.</param>
public sealed record AbductedDto(int ResidentIndex, int ResidentGeneration, int Party,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CarrierIndex = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CarrierGeneration = null);

/// <summary>The player's travelling party across the world map (format v21, M5 slice C5).</summary>
/// <param name="StartTick">Tick it set out.</param>
/// <param name="ArriveTick">Tick it arrives.</param>
/// <param name="StartTile">Tile index the hero left from.</param>
/// <param name="TargetTile">Tile index it goes to.</param>
/// <param name="MemberIndices">Entity index of each member, the hero first.</param>
/// <param name="MemberGenerations">Generation of each member, aligned with <paramref name="MemberIndices"/>.</param>
/// <param name="Route">Tile indices of the route over the coarse cell graph, start and target included.</param>
public sealed record TravelDto(long StartTick, long ArriveTick, int StartTile, int TargetTile, IReadOnlyList<int> MemberIndices,
    IReadOnlyList<int> MemberGenerations, IReadOnlyList<int> Route);

/// <summary>A caravan (format v18, M5 slice C2; since v104 no specialists, no level, purse or goods: constant prices, CUT-12).</summary>
/// <param name="Id">Caravan number, from 1.</param>
/// <param name="Faction">Its faction's name (a race id).</param>
/// <param name="Source">Settlement it comes from (0: none, a developer's caravan).</param>
/// <param name="State"><c>coming</c> or <c>standing</c>.</param>
/// <param name="DepartTick">Tick it set out.</param>
/// <param name="ArriveTick">Tick it reaches (or reached) the center.</param>
/// <param name="LeaveTick">Tick it leaves; -1 while coming.</param>
/// <param name="Tile">Tile index where it stands; -1 while coming.</param>
public sealed record CaravanDto(int Id, string Faction, int Source, string State, long DepartTick, long ArriveTick, long LeaveTick, int Tile);

/// <summary>How many of one item: a raid party's supplies (<see cref="PartyDto"/>).</summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many.</param>
public sealed record CaravanGoodsDto(string Item, int Count);

/// <summary>The raid state of one AI faction.</summary>
/// <param name="Faction">Faction name (the race id).</param>
/// <param name="Anger">Anger of the current cycle.</param>
/// <param name="CycleThreshold">The cycle's threshold; -1 while not rolled.</param>
/// <param name="CooldownUntilTick">Anger does not grow before this tick.</param>
/// <param name="LastRaidEndTick">Tick the last raid ended; -1 before the first.</param>
/// <param name="AdaptPermille">The adaptation of its raids in thousandths (since v23, wave 2; 1000 before).</param>
public sealed record FactionStateDto(string Faction, int Anger, int CycleThreshold, long CooldownUntilTick, long LastRaidEndTick, int AdaptPermille);

/// <summary>The relation modifiers of a pair of factions.</summary>
/// <param name="A">The lower faction's name (<c>player</c> or a race id).</param>
/// <param name="B">The higher faction's name.</param>
/// <param name="Modifiers">Modifiers by creation tick, then in the order they were added.</param>
public sealed record RelationPairDto(string A, string B, IReadOnlyList<RelationModifierDto> Modifiers);

/// <summary>One relation modifier.</summary>
/// <param name="Reason">Relation reason id (<c>data/balance/relations.json</c>).</param>
/// <param name="Param">What it is about (a resident's index, a settlement number) or 0.</param>
/// <param name="Delta">The shift when it was made.</param>
/// <param name="CreatedTick">Tick it was made.</param>
public sealed record RelationModifierDto(string Reason, int Param, int Delta, long CreatedTick);

/// <summary>A faction settlement on the strategic layer.</summary>
/// <param name="Id">Settlement number, from 2.</param>
/// <param name="Faction">Owning faction's name (a race id).</param>
/// <param name="X">Column of the site's center.</param>
/// <param name="Y">Row of the site's center.</param>
/// <param name="Level">Level id of the race (<c>settlementLevels[].id</c>).</param>
/// <param name="Garrison">Garrison in raid points.</param>
/// <param name="Treasury">Gold in the treasury.</param>
/// <param name="State"><c>strategic</c>, <c>active</c>, <c>plundered</c>, <c>destroyed</c> or <c>subjugated</c> (wave 6).</param>
/// <param name="StateUntilTick">End of a timed state; -1 otherwise.</param>
/// <param name="AssaultMode"><c>none</c>, <c>plunder</c>, <c>destroy</c> or <c>subjugate</c> (wave 6).</param>
/// <param name="PlunderEndTick">Tick the running plunder (or the hold of a subjugation) ends; -1 when none runs.</param>
/// <param name="Might">Might gathered from events (since v23, wave 2; 0 before).</param>
/// <param name="Subjugation">
/// The subjugation of wave 6: a v24 field with a natural default, written only while the settlement is subjugated; a file without it
/// reads as free.
/// </param>
public sealed record SettlementRecordDto(int Id, string Faction, int X, int Y, string Level, int Garrison, int Treasury, string State,
    long StateUntilTick, string AssaultMode, long PlunderEndTick, int Might,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SubjugationDto? Subjugation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StandDto? Stand = null);

/// <summary>The stand's fields of a settlement (concept rework step 3b, wave 3б.8, A2-17, format v105 with a defaulting field); null for a camp.</summary>
/// <param name="Kind">The settlement's kind (<c>stand</c>).</param>
/// <param name="Owner">The camp the stand belongs to.</param>
/// <param name="LeaveTick">The tick the stand is left unless a raid sets out from it before.</param>
public sealed record StandDto(string Kind, int Owner, long LeaveTick);

/// <summary>The subjugation's fields of a settlement (wave 6, format v24 with a defaulting field).</summary>
/// <param name="SinceTick">Tick the player subjugated it.</param>
/// <param name="TributePaid">Gold its tribute brought the treasury since then.</param>
public sealed record SubjugationDto(long SinceTick, int TributePaid);

/// <summary>A party.</summary>
/// <param name="Id">Party number, from 1.</param>
/// <param name="Faction">Its faction's name.</param>
/// <param name="Kind"><c>raid</c>, <c>retaliation</c> or <c>player</c>.</param>
/// <param name="Source">Settlement it comes from.</param>
/// <param name="Target">Settlement it goes to.</param>
/// <param name="Points">Raid points.</param>
/// <param name="Composition">Fighters by unit, in unit id order.</param>
/// <param name="State"><c>scheduled</c>, <c>gathering</c>, <c>marching</c>, <c>engaged</c>, <c>retreating</c> or <c>returning</c>.</param>
/// <param name="DecisionTick">Tick the raid was decided.</param>
/// <param name="DepartTick">Tick it leaves its settlement.</param>
/// <param name="ArriveTick">Tick it arrives.</param>
/// <param name="WarnTick">Tick the player is warned.</param>
/// <param name="EntryTile">Tile index where it enters the map; -1 before it is chosen.</param>
/// <param name="InitialCount">Fighters that entered the map.</param>
/// <param name="ReturnTick">Tick the survivors are home; -1 before it leaves the map.</param>
/// <param name="Habit"><c>none</c>, <c>direct</c> or <c>weak_wall</c> (since v23, wave 2).</param>
/// <param name="AssaultTile">The wall tile its ladders aim at; -1 without one (since v23).</param>
/// <param name="SoldiersLost">Soldiers of the player it killed on the map (since v23).</param>
/// <param name="ResidentsLost">Residents of the player it killed on the map, soldiers included (since v23).</param>
/// <param name="GoldTaken">Gold its raiders took from the treasury (since v23).</param>
/// <param name="StacksTaken">Loads its raiders carried off the map, one per thief that carried goods off (since v23).</param>
/// <param name="Fallen">Its fighters killed on the map, by unit in unit id order (since v23).</param>
/// <param name="Phase">The campaign's phase: <c>none</c>, <c>muster</c>, <c>march</c>, <c>camp</c>, <c>assault</c> or <c>withdraw</c> (since v23, frame K-2).</param>
/// <param name="PhaseTick">Tick the phase began; -1 without a campaign (since v23).</param>
/// <param name="CampTile">Tile of the field camp; -1 without one (since v23).</param>
/// <param name="Supplies">What the campaign carries, in item order (since v23).</param>
/// <param name="WagonIndex">Slot index of the campaign's wagon; -1 without one (since v23).</param>
/// <param name="WagonGeneration">Generation of the wagon; 0 without one (since v23).</param>
/// <param name="Campaign">
/// The player's campaign of wave 5b-2: a v24 field with a natural default, written only while a campaign uses it; a file without
/// it reads as none.
/// </param>
/// <param name="Booked">
/// Iteration 2 (Б21): true once a battle theatre booked the raid's end; a v24 field with a natural default, written only when true.
/// </param>
/// <param name="Assault">
/// Iteration 2 (Б4): what the commander of its assault decided; a v24 field with a natural default, written only once it looked.
/// </param>
/// <param name="ApproachTile">
/// Concept rework step 3b (VIS-25): where the raid appears on the map and leaves it; a v105 field with a natural default, written only when it
/// has one (a file without it reads as -1: at the entry tile).
/// </param>
/// <param name="Tier">
/// Concept rework step 3b, wave 3б.7 (A2-26): the id of the raid's step of the ladder of threats (<c>raids.json tiers</c>); a v105 field with a natural
/// default, written only when the raid is on the ladder (a file without it reads as off the ladder).
/// </param>
/// <param name="Seized">
/// Concept rework step 3b, wave 3б.11 (A2-19): how many residents the raid seized; a v105 field with a natural default, written only when it seized one.
/// </param>
public sealed record PartyDto(int Id, string Faction, string Kind, int Source, int Target, int Points, IReadOnlyList<UnitCountDto> Composition,
    string State, long DecisionTick, long DepartTick, long ArriveTick, long WarnTick, int EntryTile, int InitialCount, long ReturnTick, string Habit,
    int AssaultTile, int SoldiersLost, int ResidentsLost, int GoldTaken, int StacksTaken, IReadOnlyList<UnitCountDto> Fallen, string Phase, long PhaseTick, int CampTile, IReadOnlyList<CaravanGoodsDto> Supplies,
    int WagonIndex, int WagonGeneration,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CampaignDto? Campaign = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Booked = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AssaultDto? Assault = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ApproachTile = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Tier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Seized = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WagonTrainDto? Train = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SiegeDaysDto? Siege = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SiegePlatformDto? Platform = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CampaignPlanDto? Plan = null);

/// <summary>
/// The stages of the player's campaign (concept rework step 4, wave 4.15, A3-04; <c>Raids.CampaignPlan</c>): a v105 field with a natural default, written
/// only while the campaign has them (a file without it reads as no stages).
/// </summary>
/// <param name="Stage">The stage now: <c>scouting</c>, <c>preparation</c>, <c>siege</c>, <c>storm</c>, <c>hall</c> or <c>done</c>.</param>
/// <param name="Met">The stages whose goal was met, by name, in stage order.</param>
/// <param name="Missed">The stages passed without their goal, by name, in stage order.</param>
/// <param name="Glory">The fame the stages gave.</param>
public sealed record CampaignPlanDto(string Stage, IReadOnlyList<string> Met, IReadOnlyList<string> Missed, int Glory);

/// <summary>
/// The siege platform of the player's campaign (concept rework step 4, wave 4.12, A3-09; <c>Raids.SiegePlatform</c>): a v105 field with a natural default,
/// written only while the campaign has one (a file without it reads as no platform).
/// </summary>
/// <param name="Works">The works under way and finished, in order.</param>
/// <param name="Ruined">Works an enemy ruined.</param>
public sealed record SiegePlatformDto(IReadOnlyList<PlatformWorkDto> Works, int Ruined);

/// <summary>A work of the siege platform (step 4, wave 4.12; <c>Raids.PlatformWork</c>).</summary>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="Tile">The site's tile.</param>
/// <param name="Progress">Ticks of work done.</param>
/// <param name="EngineIndex">Slot index of the finished engine; -1 while it is built.</param>
/// <param name="EngineGeneration">Its generation; 0 while it is built.</param>
/// <param name="Goal">A siege tower's foot tile at the wall; -1 without one.</param>
/// <param name="BridgeIndices">Slot index of each ladder the tower laid.</param>
/// <param name="BridgeGenerations">Generation of each.</param>
public sealed record PlatformWorkDto(string Unit, int Tile, int Progress, int EngineIndex, int EngineGeneration, int Goal, IReadOnlyList<int> BridgeIndices,
    IReadOnlyList<int> BridgeGenerations);

/// <summary>
/// The days of the siege of the player's campaign (concept rework step 4, wave 4.11, A3-05; <c>Raids.SiegeDays</c>): a v105 field with a natural
/// default, written only while the campaign has them (a file without it reads as no siege).
/// </summary>
/// <param name="OrderDay">The siege day the order was given for.</param>
/// <param name="Order"><c>none</c>, <c>bombard</c>, <c>blockade</c>, <c>mine</c> or <c>parley</c>.</param>
/// <param name="Mine">Days the mine has been dug.</param>
/// <param name="Morale">The garrison's morale from the orders, in thousandths.</param>
/// <param name="Garrison">Fighters of the garrison when the first order was given.</param>
/// <param name="Starved">Fighters the blockade took.</param>
/// <param name="Spotted">Mines the garrison found.</param>
/// <param name="Days">Siege days settled with an order.</param>
/// <param name="Surrendered">True once the garrison surrendered.</param>
public sealed record SiegeDaysDto(int OrderDay, string Order, int Mine, int Morale, int Garrison, int Starved, int Spotted, int Days, bool Surrendered);

/// <summary>
/// The wagon train of the player's campaign (concept rework step 4, wave 4.10, A3-19; <c>Raids.WagonTrain</c>): a v105 field with a natural default,
/// written only while the campaign has one (a file without it reads as no train).
/// </summary>
/// <param name="Size"><c>small</c>, <c>medium</c> or <c>large</c>.</param>
/// <param name="Wagons">Wagons left.</param>
/// <param name="Hp">Health of the wagons left, all together.</param>
/// <param name="FoodDays">Days of food it was loaded with.</param>
/// <param name="SiegeStock">Units of siege stock it was loaded with.</param>
/// <param name="Nights">Night camps of the march out.</param>
/// <param name="Deserted">Fighters that deserted for hunger.</param>
/// <param name="Lost">Wagons lost in the field camp.</param>
/// <param name="CartIndices">Slot index of each wagon in the field camp.</param>
/// <param name="CartGenerations">Generation of each.</param>
/// <param name="Hungry">True once the army's food ran out on this campaign.</param>
public sealed record WagonTrainDto(string Size, int Wagons, int Hp, int FoodDays, int SiegeStock, int Nights, int Deserted, int Lost,
    IReadOnlyList<int> CartIndices, IReadOnlyList<int> CartGenerations, bool Hungry);

/// <summary>What the commander of a party's assault decided (iteration 2, Б4, format v24 with a defaulting field; <c>Factions.AssaultRecord</c>).</summary>
/// <param name="Fronts">The fronts struck at, best first.</param>
/// <param name="SinceTick">Tick the main front and tactic were taken.</param>
/// <param name="ReviewTick">Tick of the last look.</param>
/// <param name="ReviewCount">The party's fighters on the map at the last look.</param>
/// <param name="Ladders">The party's ladders at the last look.</param>
/// <param name="Switches">Times the main front or its tactic changed.</param>
public sealed record AssaultDto(IReadOnlyList<AssaultFrontDto> Fronts, long SinceTick, long ReviewTick, int ReviewCount, int Ladders, int Switches);

/// <summary>A front of an assault (iteration 2, Б4).</summary>
/// <param name="Tile">The front's key tile.</param>
/// <param name="Tactic">How it is taken: <c>gate</c>, <c>escalade</c>, <c>breach</c>, <c>storm</c>, <c>reserve</c> or <c>withdraw</c>.</param>
public sealed record AssaultFrontDto(int Tile, string Tactic);

/// <summary>The campaign's fields of a party (wave 5b-2, format v24 with a defaulting field).</summary>
/// <param name="Outcome">Why it turns home: <c>none</c> while it goes on (<c>FactionNames.CampaignOutcomes</c>).</param>
/// <param name="FoodTaken">Food units it took from the storages.</param>
/// <param name="Slain">Fighters of the target's faction killed while it was out.</param>
/// <param name="AutoRetreatOff">True once the player called off the horn that sounded by itself.</param>
/// <param name="HungryTick">Tick its food ran out; -1 while it has food.</param>
public sealed record CampaignDto(string Outcome, int FoodTaken, int Slain, bool AutoRetreatOff, long HungryTick);

/// <summary>Fighters of one unit in a party.</summary>
/// <param name="Unit">Unit id.</param>
/// <param name="Count">Fighters.</param>
public sealed record UnitCountDto(string Unit, int Count);

/// <summary>
/// The alarm, the projectiles in flight (M4, format v10) and the squads (format v14; of every faction since v25). Without a world:
/// alarm off, none in flight, next number 1, no squads, next squad id 1.
/// </summary>
/// <param name="Alarm">The alarm.</param>
/// <param name="Projectiles">Projectiles in number order.</param>
/// <param name="NextProjectileId">Number of the next projectile.</param>
/// <param name="Squads">The squads of every faction by ascending id (since v25; the player's by number in v14 to v24).</param>
/// <param name="NextSquadId">Id the next squad gets (since v25).</param>
/// <param name="Burning">The burning buildings in entity order (since v23, frame K-2; empty today).</param>
/// <param name="Militia">
/// The militia at the posts (wave 2b): a v23 field with a natural default (ADR 0014 «добавочное поле»), written only while a
/// militia is called; a v23 file without it reads as none.
/// </param>
/// <param name="Cauldrons">
/// The gates' cauldrons of boiling oil (wave 5b-1): a v24 field with a natural default, written only while a gate has one; a file
/// without it reads as none.
/// </param>
/// <param name="EngineOrders">The siege engines on order (wave 5b-1): a v24 field with a natural default, written only while one is.</param>
public sealed record CombatDto(AlarmDto Alarm, IReadOnlyList<ProjectileDto> Projectiles, int NextProjectileId, IReadOnlyList<SquadDto> Squads,
    int NextSquadId, IReadOnlyList<BurningDto> Burning,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MilitiaDto? Militia = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CauldronDto>? Cauldrons = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EngineOrderDto>? EngineOrders = null);

/// <summary>A gate's cauldron of boiling oil (wave 5b-1, format v24 with a defaulting field).</summary>
/// <param name="Index">Slot index of the gate.</param>
/// <param name="Generation">Generation of the gate.</param>
/// <param name="ReadyTick">Tick the cauldron is ready.</param>
/// <param name="LastPourTick">Tick of its last pour; -1 never.</param>
public sealed record CauldronDto(int Index, int Generation, long ReadyTick, long LastPourTick);

/// <summary>A siege engine on order (wave 5b-1, format v24 with a defaulting field).</summary>
/// <param name="Index">Slot index of the building that builds it.</param>
/// <param name="Generation">Generation of the building.</param>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="ReadyTick">Tick it is ready.</param>
public sealed record EngineOrderDto(int Index, int Generation, string Unit, long ReadyTick);

/// <summary>The militia at the posts (wave 2b, format v23 with a defaulting field); members as two parallel arrays, as in <c>workCrew</c>.</summary>
/// <param name="StartTick">Tick of the call.</param>
/// <param name="UntilTick">Tick the call ends by itself.</param>
/// <param name="Called">How many villagers were called.</param>
/// <param name="MemberIndices">Slot index of each member still at the posts, ascending.</param>
/// <param name="MemberGenerations">Generation of each member, aligned with <paramref name="MemberIndices"/>.</param>
public sealed record MilitiaDto(long StartTick, long UntilTick, int Called, IReadOnlyList<int> MemberIndices, IReadOnlyList<int> MemberGenerations);

/// <summary>A burning building (format v23, frame K-2).</summary>
/// <param name="Index">Slot index of the building.</param>
/// <param name="Generation">Generation of the building.</param>
/// <param name="StartTick">Tick it caught fire.</param>
/// <param name="UntilTick">Tick the fire goes out.</param>
public sealed record BurningDto(int Index, int Generation, long StartTick, long UntilTick);

/// <summary>
/// A squad of any faction (iteration 2 Б7, <c>Core.Combat.SquadRecord</c>); the fighters are two parallel arrays, as in <c>workCrew</c>.
/// </summary>
/// <param name="Id">Its id, from 1.</param>
/// <param name="Faction">Its faction's name.</param>
/// <param name="Party">The party it belongs to, or -1.</param>
/// <param name="Number">The player's hotkey 1 to 9, or 0.</param>
/// <param name="Role">Its role (<c>melee</c>, <c>ranged</c>, <c>militia</c>, <c>mounted</c>, <c>engine</c>).</param>
/// <param name="Formation">Its formation (<c>blob</c>, <c>line</c>, <c>column</c>, <c>wedge</c>).</param>
/// <param name="Facing">The direction it faces, 0 to 7.</param>
/// <param name="UnitIndices">Slot index of each fighter, in slot order (the leader first).</param>
/// <param name="UnitGenerations">Generation of each fighter, aligned with <paramref name="UnitIndices"/>.</param>
/// <param name="Order">Its order.</param>
/// <param name="Morale">Its morale, 0 to 1000.</param>
/// <param name="State">Its morale state (<c>steady</c>, <c>wavering</c>, <c>routing</c>, <c>rallying</c>).</param>
/// <param name="StartCount">Fighters it had at the start.</param>
/// <param name="StateTick">Tick the state was entered; -1 for a squad a v24 save brought that the load has not judged.</param>
/// <param name="TurnFacing">The direction it turns to (its facing when it does not turn).</param>
/// <param name="TurnTick">Tick the turn began, or -1.</param>
/// <param name="ChargedTick">Tick it was last charged into, or -1.</param>
/// <param name="StruckTick">Tick a member last struck in melee, or -1.</param>
/// <param name="ChargeTick">Tick its last charge struck, or -1.</param>
/// <param name="Queue">The orders queued behind its order (Shift), first next.</param>
/// <param name="Wing">Step 4 wave 4.6: its wing (<c>left</c>, <c>center</c>, <c>right</c>, <c>reserve</c>, <c>engines</c>); absent: none.</param>
/// <param name="Stars">Step 4 wave 4.6: its stars, 1 to 3; absent: 0.</param>
/// <param name="Battles">Step 4 wave 4.6: the battles it fought; absent: 0.</param>
/// <param name="Kills">Step 4 wave 4.6: the enemies its members killed; absent: 0.</param>
/// <param name="Title">Step 4 wave 4.18: its title's id; absent: none.</param>
/// <param name="Hunted">Step 4 wave 4.18: the kills of the hunting title's units; absent: 0.</param>
/// <param name="BannerLost">Step 4 wave 4.18: true while its banner is lost; absent: false.</param>
/// <param name="Origin">Step 4 wave 4.18: the regiment a detachment was split from; absent: 0 (its own).</param>
public sealed record SquadDto(int Id, string Faction, int Party, int Number, string Role, string Formation, int Facing, IReadOnlyList<int> UnitIndices,
    IReadOnlyList<int> UnitGenerations, SquadOrderDto Order, int Morale, string State, int StartCount, long StateTick, int TurnFacing, long TurnTick,
    long ChargedTick, long StruckTick, long ChargeTick, IReadOnlyList<SquadOrderDto> Queue, string? Wing = null, int? Stars = null, int? Battles = null,
    int? Kills = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Hunted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? BannerLost = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Origin = null);

/// <summary>A squad's order (format v25, <c>Core.Combat.SquadOrder</c>).</summary>
/// <param name="Kind">What to do (<c>none</c>, <c>attack</c>, <c>hold</c>, <c>retreat</c>, <c>flank</c>, <c>take_wall</c>).</param>
/// <param name="Tile">The tile of a hold, a retreat or an attack's march, or -1.</param>
/// <param name="TargetSquad">The squad attacked or gone round, or 0.</param>
/// <param name="BuildingIndex">Slot index of the wall or tower taken, or that of no entity.</param>
/// <param name="BuildingGeneration">Generation of the wall or tower.</param>
/// <param name="Waypoint">The tile a flank goes over first, or -1.</param>
/// <param name="IssuedTick">Tick it was given, or -1 for no order.</param>
public sealed record SquadOrderDto(string Kind, int Tile, int TargetSquad, int BuildingIndex, int BuildingGeneration, int Waypoint, long IssuedTick);

/// <summary>The settlement's alarm.</summary>
/// <param name="On">True while on.</param>
/// <param name="Reason"><c>none</c>, <c>raid</c> or <c>manual</c>.</param>
/// <param name="SinceTick">Tick it was raised; -1 when off.</param>
/// <param name="QuietSinceTick">Tick since which no enemy has been in the settlement; -1 otherwise.</param>
public sealed record AlarmDto(bool On, string Reason, long SinceTick, long QuietSinceTick);

/// <summary>A projectile in flight.</summary>
/// <param name="Id">Projectile number.</param>
/// <param name="ShooterIndex">Shooter slot index.</param>
/// <param name="ShooterGeneration">Shooter generation.</param>
/// <param name="TargetIndex">Target slot index.</param>
/// <param name="TargetGeneration">Target generation.</param>
/// <param name="FromTile">Tile index it was shot from.</param>
/// <param name="ImpactTick">Tick it hits.</param>
/// <param name="Attack">The shooter's Attack.</param>
/// <param name="DamageMin">Least damage.</param>
/// <param name="DamageMax">Most damage.</param>
/// <param name="TargetTile">The tile a shot at the ground falls on; -1 for an arrow at a fighter (since v23, frame K-2).</param>
/// <param name="Splash">Tiles around the target tile it hits (since v23; 0).</param>
public sealed record ProjectileDto(int Id, int ShooterIndex, int ShooterGeneration, int TargetIndex, int TargetGeneration, int FromTile, long ImpactTick,
    int Attack, int DamageMin, int DamageMax, int TargetTile, int Splash);

/// <summary>The points of interest the hero has opened (K1, format v9). Empty without a world.</summary>
/// <param name="Opened">Tile indices (<c>y * mapSize + x</c>) of the opened chests and ruins, ascending.</param>
public sealed record PoisDto(IReadOnlyList<int> Opened);

/// <summary>State of the player's settlement that is not in a component (FR-BUILD-13, FR-ECO-10).</summary>
/// <param name="ReachedEra">
/// Id of the highest era reached (the era never falls back when residents leave); empty without a world.
/// </param>
/// <param name="DaysWithoutFood">Days in a row the settlement could not eat its fill; 0 without a shortage.</param>
/// <param name="LastLeaveDay">Day the last hungry resident left in the current shortage; -1 when none did.</param>
/// <param name="Treasury">The settlement's gold outside the storages (format v22, wave 1b); 0 without a world.</param>
/// <param name="StockLimits">The holds of the stock limits "hold N" in data order (the one production knob, v101); empty without a world.</param>
/// <param name="Carts">The outposts' carts out, in the order they left (v104, step 2 wave 2.4б, ADR 0041); empty without one.</param>
/// <param name="Blueprints">
/// The sites waiting to start, in queue order (step 3a, A1-03, A1-16; the format changed in place, ADR 0040); null when none (a file
/// without the property loads as none).
/// </param>
/// <param name="ClearOrders">The tiles the clearing orders marked, ascending (step 3a, A1-16); null when none.</param>
/// <param name="Requests">
/// The townsfolk's open requests in order of opening (step 3a, wave 3а.3, A1-10; the format changed in place, ADR 0040); null when none
/// (a file without the property loads as none).
/// </param>
/// <param name="Steward">
/// The steward's course and the player's pins (step 3a, wave 3а.6, UX-09; the format changed in place, ADR 0040); null for a new game's
/// (a file without the property loads as the default course without pins).
/// </param>
public sealed record SettlementDto(string ReachedEra, int DaysWithoutFood, long LastLeaveDay, int Treasury, IReadOnlyList<StockLimitDto> StockLimits,
    IReadOnlyList<OutpostCartDto> Carts, IReadOnlyList<BlueprintDto>? Blueprints = null, IReadOnlyList<int>? ClearOrders = null,
    IReadOnlyList<CityRequestDto>? Requests = null, StewardDto? Steward = null);

/// <summary>The steward (step 3a, wave 3а.6, <see cref="Core.Economy.StewardState"/>).</summary>
/// <param name="Course">The course's id in <c>data/balance/steward.json</c>.</param>
/// <param name="Limits">The pinned stock limits by id, in the data's order; null for none.</param>
/// <param name="BuildingIndices">Entity indices of the pinned workplaces, ascending; null for none.</param>
/// <param name="BuildingGenerations">Entity generations of the pinned workplaces, in the same order; null for none.</param>
public sealed record StewardDto(string Course, IReadOnlyList<string>? Limits = null, IReadOnlyList<int>? BuildingIndices = null,
    IReadOnlyList<int>? BuildingGenerations = null);

/// <summary>An open request of the townsfolk (step 3a, wave 3а.3, <see cref="Core.Economy.OpenRequest"/>).</summary>
/// <param name="Request">The request's id in <c>data/balance/city_requests.json</c>.</param>
/// <param name="OpenedTick">The tick it opened.</param>
public sealed record CityRequestDto(string Request, long OpenedTick);

/// <summary>A site waiting to start (step 3a, <see cref="Core.Buildings.Blueprint"/>).</summary>
/// <param name="Index">Entity index of the site.</param>
/// <param name="Generation">Entity generation of the site.</param>
/// <param name="Paid">What it holds of its level-1 cost, per cost entry in the data's order.</param>
/// <param name="Ring">Step 3a, wave 3а.5 (A1-27): the wall ring the site belongs to; null for a site placed alone (and in older files).</param>
public sealed record BlueprintDto(int Index, int Generation, IReadOnlyList<int> Paid, int? Ring = null);

/// <summary>An outpost's cart on its way (v104, step 2 wave 2.4б, <see cref="Core.Economy.OutpostCart"/>).</summary>
/// <param name="OutpostIndex">Entity index of the outpost that sent it.</param>
/// <param name="OutpostGeneration">Entity generation of the outpost.</param>
/// <param name="StorageIndex">Entity index of the main storage it heads for.</param>
/// <param name="StorageGeneration">Entity generation of the storage.</param>
/// <param name="DepartTick">The tick it left.</param>
/// <param name="ArriveTick">The tick it reaches the end of its path.</param>
/// <param name="Path">Tile indices of its route, start first.</param>
/// <param name="Load">Its goods in item order.</param>
public sealed record OutpostCartDto(int OutpostIndex, int OutpostGeneration, int StorageIndex, int StorageGeneration, long DepartTick, long ArriveTick,
    IReadOnlyList<int> Path, IReadOnlyList<CartLoadDto> Load);

/// <summary>Goods on an outpost's cart (v104).</summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many, above 0.</param>
public sealed record CartLoadDto(string Item, int Count);

/// <summary>A stock limit "hold N" (format v22).</summary>
/// <param name="Limit">Stock limit id.</param>
/// <param name="Hold">The hold: -1 no limit, 0 make none; a food limit counts days.</param>
public sealed record StockLimitDto(string Limit, int Hold);

/// <summary>The job board's reservations and bans (FR-NPC-07, ADR 0009), both in key order.</summary>
/// <param name="Reservations">Reservations by (layer, target index, target generation, holder index, holder generation).</param>
/// <param name="Bans">Bans by (holder index, holder generation, layer, target index, target generation).</param>
public sealed record JobsDto(IReadOnlyList<ReservationDto> Reservations, IReadOnlyList<JobBanDto> Bans);

/// <summary>A reservation: a resident holds an amount of a target.</summary>
/// <param name="Layer">Layer name: <c>tile</c>, <c>work_slot</c>, <c>storage</c> or <c>stock</c> (<c>output</c> was retired with format v5).</param>
/// <param name="Index">Tile index (<c>tile</c>) or the building's slot index.</param>
/// <param name="Generation">The building's generation; 0 for a tile.</param>
/// <param name="HolderIndex">The resident's slot index.</param>
/// <param name="HolderGeneration">The resident's generation.</param>
/// <param name="Item">Item id of a <c>storage</c> or <c>stock</c> reservation; empty otherwise.</param>
/// <param name="Amount">Items, or 1 for a tile or a work slot.</param>
public sealed record ReservationDto(string Layer, int Index, int Generation, int HolderIndex, int HolderGeneration, string Item, int Amount);

/// <summary>A target a resident failed to reach and leaves alone until a tick.</summary>
/// <param name="HolderIndex">The resident's slot index.</param>
/// <param name="HolderGeneration">The resident's generation.</param>
/// <param name="Layer">Layer name of the target (see <see cref="ReservationDto.Layer"/>).</param>
/// <param name="Index">Tile index or the building's slot index.</param>
/// <param name="Generation">The building's generation; 0 for a tile.</param>
/// <param name="UntilTick">First tick at which the target is allowed again.</param>
public sealed record JobBanDto(int HolderIndex, int HolderGeneration, string Layer, int Index, int Generation, long UntilTick);

/// <summary>
/// New-game parameters and the identity of the map (FR-SAVE-05). The map itself is not saved: it is regenerated from
/// the header's seed and <c>worldGenVersion</c> and must hash to <paramref name="MapHash"/>.
/// </summary>
/// <param name="Difficulty">Difficulty name: <c>peaceful</c>, <c>normal</c> or <c>hard</c>.</param>
/// <param name="MapSize">Side of the map in tiles; 0 for a simulation without a world (all v1 saves).</param>
/// <param name="MapHash">Map hash (XXH3-64 of the canonical world bytes); 0 without a world.</param>
public sealed record GameDto(string Difficulty, int MapSize, ulong MapHash);

/// <summary>Fog of war (FR-WORLD-06). Only the explored layer is saved; the visible layer is recomputed on load.</summary>
/// <param name="ExploredRuns">
/// Run lengths over the tiles in index order (<c>y * mapSize + x</c>), alternating unknown and explored, starting with
/// unknown (the first run may be 0, no other). Empty without a world.
/// </param>
public sealed record FogDto(IReadOnlyList<int> ExploredRuns);

/// <summary>
/// Tile changes against the generated map (FR-WORLD-05, ADR 0007): the changed 32×32 chunks of each layer in ascending
/// chunk index (<c>y * chunksPerSide + x</c>). Empty without a world.
/// </summary>
/// <param name="Resources">Chunks with changed resource stocks.</param>
/// <param name="Occupancy">Chunks with occupied tiles.</param>
/// <param name="Flora">Chunks with stumps, saplings or grown trees (FR-WORLD-04).</param>
/// <param name="Walks">Chunks with walked tiles whose counter is above 0 at the saved tick (FR-WORLD-15).</param>
/// <param name="Roads">
/// Chunks with roads the player built (step 3a, A1-18; the format changed in place, ADR 0040); null when none (a file without the property
/// loads as none).
/// </param>
public sealed record TilesDto(IReadOnlyList<ResourceChunkDto> Resources, IReadOnlyList<OccupancyChunkDto> Occupancy,
    IReadOnlyList<FloraChunkDto> Flora, IReadOnlyList<WalkChunkDto> Walks, IReadOnlyList<RoadChunkDto>? Roads = null);

/// <summary>Roads the player built on one chunk (step 3a, A1-18).</summary>
/// <param name="X">Chunk column.</param>
/// <param name="Y">Chunk row.</param>
/// <param name="Mask">16 words of the built-road mask (same layout as <see cref="ResourceChunkDto.Mask"/>).</param>
/// <param name="Classes">Built class of each tile in mask order: <c>trail</c>, <c>road</c> or <c>paved</c>.</param>
public sealed record RoadChunkDto(int X, int Y, IReadOnlyList<ulong> Mask, IReadOnlyList<string> Classes);

/// <summary>Changed resource stocks of one chunk.</summary>
/// <param name="X">Chunk column.</param>
/// <param name="Y">Chunk row.</param>
/// <param name="Mask">16 words of the changed-tile mask: bit <c>ly * 32 + lx</c> of the chunk, least significant first.</param>
/// <param name="Amounts">Remaining stock of each changed tile in mask order; 0 means the node is gone.</param>
public sealed record ResourceChunkDto(int X, int Y, IReadOnlyList<ulong> Mask, IReadOnlyList<int> Amounts);

/// <summary>Occupied tiles of one chunk.</summary>
/// <param name="X">Chunk column.</param>
/// <param name="Y">Chunk row.</param>
/// <param name="Mask">16 words of the occupied-tile mask (same layout as <see cref="ResourceChunkDto.Mask"/>).</param>
/// <param name="OwnerIndices">Owner slot index of each occupied tile in mask order.</param>
/// <param name="OwnerGenerations">Owner generation of each occupied tile in mask order.</param>
public sealed record OccupancyChunkDto(int X, int Y, IReadOnlyList<ulong> Mask, IReadOnlyList<int> OwnerIndices, IReadOnlyList<int> OwnerGenerations);

/// <summary>Flora of one chunk: stumps, saplings and trees grown where the map has none.</summary>
/// <param name="X">Chunk column.</param>
/// <param name="Y">Chunk row.</param>
/// <param name="Mask">16 words of the flora mask (same layout as <see cref="ResourceChunkDto.Mask"/>).</param>
/// <param name="States">State of each tile in mask order: <c>stump</c>, <c>sapling</c>, <c>young</c> (since v12) or <c>tree</c>.</param>
/// <param name="Ticks">Tick each tile was felled, planted (a young tree too) or grew, in mask order.</param>
/// <param name="Stocks">Wood left in each grown tree, 0 for a stump or a sapling, in mask order.</param>
public sealed record FloraChunkDto(int X, int Y, IReadOnlyList<ulong> Mask, IReadOnlyList<string> States, IReadOnlyList<long> Ticks, IReadOnlyList<int> Stocks);

/// <summary>Walked tiles of one chunk (trails and roads, ADR 0007: only tiles whose counter has not faded to 0).</summary>
/// <param name="X">Chunk column.</param>
/// <param name="Y">Chunk row.</param>
/// <param name="Mask">16 words of the walked-tile mask (same layout as <see cref="ResourceChunkDto.Mask"/>).</param>
/// <param name="Counters">Walk counter right after the tile's last step, in mask order; it fades from there.</param>
/// <param name="Ticks">Tick of the tile's last step, in mask order.</param>
/// <param name="Classes">Trodden class of each tile at the saved tick: <c>none</c>, <c>trail</c> or <c>road</c>.</param>
public sealed record WalkChunkDto(int X, int Y, IReadOnlyList<ulong> Mask, IReadOnlyList<int> Counters, IReadOnlyList<long> Ticks, IReadOnlyList<string> Classes);

/// <summary>State of one RNG stream.</summary>
/// <param name="Stream">Stable stream name (see <see cref="SaveMapper.RngStreamNames"/>).</param>
/// <param name="S0">xoshiro256** word 0.</param>
/// <param name="S1">xoshiro256** word 1.</param>
/// <param name="S2">xoshiro256** word 2.</param>
/// <param name="S3">xoshiro256** word 3.</param>
public sealed record RngStreamDto(string Stream, ulong S0, ulong S1, ulong S2, ulong S3);

/// <summary>Entity registry slots as two parallel arrays indexed by slot.</summary>
/// <param name="Generations">Generation per slot.</param>
/// <param name="Alive">Alive flag per slot.</param>
public sealed record EntitiesDto(IReadOnlyList<int> Generations, IReadOnlyList<bool> Alive);

/// <summary>All component stores; one property per store, in store registration order.</summary>
/// <param name="Position">Position components in ascending entity index order.</param>
/// <param name="Revealer">Revealer components in ascending entity index order (empty without a world).</param>
/// <param name="Hero">Hero components in ascending entity index order (empty without a world).</param>
/// <param name="Inventory">Inventory components in ascending entity index order (empty without a world).</param>
/// <param name="Mover">Mover components in ascending entity index order (empty without a world).</param>
/// <param name="Building">Building components in ascending entity index order (empty without a world).</param>
/// <param name="Resident">Resident components in ascending entity index order (empty without a world).</param>
/// <param name="Job">Resident job components in ascending entity index order (empty without a world).</param>
/// <param name="Workshop">Workshop components in ascending entity index order (empty without a world).</param>
/// <param name="WorkCrew">Work crew components in ascending entity index order (empty without a world).</param>
/// <param name="Combatant">Combatant components in ascending entity index order (since v10; empty without a world).</param>
/// <param name="CombatOrder">Combat order components in ascending entity index order (since v10).</param>
/// <param name="PartyMember">Party member components in ascending entity index order (since v10).</param>
/// <param name="Durability">Durability components in ascending entity index order (since v10).</param>
/// <param name="Ladder">Ladder components in ascending entity index order (since v10).</param>
public sealed record ComponentsDto(
    IReadOnlyList<PositionEntryDto> Position,
    IReadOnlyList<RevealerEntryDto> Revealer,
    IReadOnlyList<HeroEntryDto> Hero,
    IReadOnlyList<InventoryEntryDto> Inventory,
    IReadOnlyList<MoverEntryDto> Mover,
    IReadOnlyList<BuildingEntryDto> Building,
    IReadOnlyList<ResidentEntryDto> Resident,
    IReadOnlyList<JobEntryDto> Job,
    IReadOnlyList<WorkshopEntryDto> Workshop,
    IReadOnlyList<WorkCrewEntryDto> WorkCrew,
    IReadOnlyList<CombatantEntryDto> Combatant,
    IReadOnlyList<CombatOrderEntryDto> CombatOrder,
    IReadOnlyList<PartyMemberEntryDto> PartyMember,
    IReadOnlyList<DurabilityEntryDto> Durability,
    IReadOnlyList<LadderEntryDto> Ladder);

/// <summary>One combatant with its owner (M4, format v10).</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Unit">Unit id.</param>
/// <param name="Faction">Faction name (<c>player</c> or a race id).</param>
/// <param name="Hp">Current health.</param>
/// <param name="Cooldown">Ticks until the next blow or shot.</param>
/// <param name="TargetIndex">Target slot index; 0 with generation 0 for none.</param>
/// <param name="TargetGeneration">Target generation; 0 for none.</param>
/// <param name="NextThinkTick">First tick it picks a target again.</param>
/// <param name="LastDamageTick">Tick it last took damage; -1 never.</param>
/// <param name="Flags">Set flags in bit order: <c>climbing</c>, <c>downed</c>, <c>sheltered</c>, <c>fleeing</c>; may be empty.</param>
public sealed record CombatantEntryDto(int Index, int Generation, string Unit, string Faction, int Hp, int Cooldown, int TargetIndex, int TargetGeneration,
    long NextThinkTick, long LastDamageTick, IReadOnlyList<string> Flags);

/// <summary>One combat order with its owner.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Kind"><c>move</c>, <c>attack</c>, <c>hold</c>, <c>follow</c>, <c>objective</c> or <c>retreat</c>.</param>
/// <param name="Tile">Tile index of the order; -1 without one.</param>
/// <param name="TargetIndex">Target slot index; 0 with generation 0 for none.</param>
/// <param name="TargetGeneration">Target generation; 0 for none.</param>
/// <param name="Stance"><c>defend</c>, <c>hold</c> or <c>aggressive</c>.</param>
/// <param name="IssuedTick">Tick it was given.</param>
/// <param name="ByPlayer">True for the player's own order, a post that lasts until released (since v14, 25.10.2026).</param>
public sealed record CombatOrderEntryDto(int Index, int Generation, string Kind, int Tile, int TargetIndex, int TargetGeneration, string Stance, long IssuedTick,
    bool ByPlayer);

/// <summary>One party member with its owner.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Party">Party number.</param>
/// <param name="Role"><c>fighter</c> or <c>ladder_carrier</c>.</param>
public sealed record PartyMemberEntryDto(int Index, int Generation, int Party, string Role);

/// <summary>Health of a gate or a camp hall, with its building.</summary>
/// <param name="Index">Building slot index.</param>
/// <param name="Generation">Building generation.</param>
/// <param name="Hp">Current health.</param>
/// <param name="LastDamageTick">Tick it last took damage; -1 never.</param>
public sealed record DurabilityEntryDto(int Index, int Generation, int Hp, long LastDamageTick);

/// <summary>An assault ladder.</summary>
/// <param name="Index">Ladder slot index.</param>
/// <param name="Generation">Ladder generation.</param>
/// <param name="WallTile">Tile index of the wall it leans on.</param>
/// <param name="FootTile">Tile index of its foot.</param>
/// <param name="Hp">Current health.</param>
/// <param name="Party">The party that set it up.</param>
/// <param name="State"><c>placing</c> or <c>up</c>.</param>
/// <param name="StateTicks">Ticks spent in the state.</param>
public sealed record LadderEntryDto(int Index, int Generation, int WallTile, int FootTile, int Hp, int Party, string State, int StateTicks);


/// <summary>One position component with its owner.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="X">X in 1/256 tile.</param>
/// <param name="Y">Y in 1/256 tile.</param>
public sealed record PositionEntryDto(int Index, int Generation, int X, int Y);

/// <summary>One revealer component with its owner.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Kind">Sight kind name: <c>hero</c>, <c>villager</c> or <c>tower</c>.</param>
public sealed record RevealerEntryDto(int Index, int Generation, string Kind);

/// <summary>One hero component with its owner (FR-HERO-01).</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Attack">Attack.</param>
/// <param name="Defense">Defense.</param>
/// <param name="Health">Current health.</param>
/// <param name="Stamina">Current stamina.</param>
/// <param name="Activity">Activity name: <c>idle</c>, <c>walking</c> or <c>gathering</c>.</param>
/// <param name="TargetX">Column of the node being gathered, -1 otherwise.</param>
/// <param name="TargetY">Row of the node being gathered, -1 otherwise.</param>
/// <param name="ActionTicks">Ticks spent on the current gathering action.</param>
/// <param name="LastStop">Why the last activity ended (see <see cref="SaveMapper.HeroStopReasonNames"/>).</param>
/// <param name="LastOrder">Outcome of the latest order (see <see cref="SaveMapper.HeroOrderResultNames"/>).</param>
public sealed record HeroEntryDto(
    int Index,
    int Generation,
    int Attack,
    int Defense,
    int Health,
    int Stamina,
    string Activity,
    int TargetX,
    int TargetY,
    int ActionTicks,
    string LastStop,
    string LastOrder);

/// <summary>One inventory component with its owner (FR-HERO-04). Only non-empty slots are listed.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="BackpackSize">Number of backpack slots.</param>
/// <param name="Backpack">Non-empty backpack slots in ascending slot order.</param>
/// <param name="EquipmentSize">Number of equipment slots.</param>
/// <param name="Equipment">Non-empty equipment slots in ascending slot order.</param>
public sealed record InventoryEntryDto(int Index, int Generation, int BackpackSize, IReadOnlyList<ItemSlotDto> Backpack, int EquipmentSize, IReadOnlyList<ItemSlotDto> Equipment);

/// <summary>A non-empty inventory slot.</summary>
/// <param name="Slot">Slot number (0-based).</param>
/// <param name="Item">Item definition id (the string id, so content changes do not shift it).</param>
/// <param name="Count">Number of items.</param>
public sealed record ItemSlotDto(int Slot, string Item, int Count);

/// <summary>One mover component with its owner: goal, planned path and step progress (FR-HERO-01).</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Goal">Goal tile index (<c>y * mapSize + x</c>), -1 when idle.</param>
/// <param name="GoalRange">0 to reach the goal tile, otherwise the Chebyshev distance to stop at.</param>
/// <param name="Path">Planned tile indices, the walker's tile first; empty when idle.</param>
/// <param name="StepIndex">Index in the path of the tile the current step starts from.</param>
/// <param name="StepProgress">Progress of the current step in thousandths of a walking tick.</param>
/// <param name="Sprint">Sprint while stamina lasts.</param>
public sealed record MoverEntryDto(int Index, int Generation, int Goal, int GoalRange, IReadOnlyList<int> Path, int StepIndex, int StepProgress, bool Sprint);

/// <summary>
/// One building component with its owner (FR-BUILD-02, 09, 13, ADR 0012). A storage's stock is its inventory entry
/// (same owner) in <see cref="ComponentsDto.Inventory"/>.
/// </summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Building">Building type id (the string id, so content changes do not shift it).</param>
/// <param name="Level">Level, from 1 (the new level while upgrading).</param>
/// <param name="State">State name: <c>constructing</c>, <c>active</c>, <c>upgrading</c> or <c>moving</c>.</param>
/// <param name="TicksLeft">Ticks until the construction, upgrade or move ends; 0 when active.</param>
/// <param name="X">Column of the footprint's top-left tile.</param>
/// <param name="Y">Row of the footprint's top-left tile.</param>
/// <param name="Rotation">Quarter turns, 0 to 3.</param>
/// <param name="TargetX">Column of the new top-left tile while moving, -1 otherwise.</param>
/// <param name="TargetY">Row of the new top-left tile while moving, -1 otherwise.</param>
/// <param name="TargetRotation">Rotation at the new place while moving, -1 otherwise.</param>
/// <param name="Settlement">Owning settlement (1: the player's).</param>
/// <param name="Discount">Step 3a (A1-26): thousandths taken off the level-1 cost when it was placed in the posad; 0 when paid in full.</param>
public sealed record BuildingEntryDto(
    int Index,
    int Generation,
    string Building,
    int Level,
    string State,
    int TicksLeft,
    int X,
    int Y,
    int Rotation,
    int TargetX,
    int TargetY,
    int TargetRotation,
    int Settlement,
    int Discount = 0);

/// <summary>One resident component with its owner (FR-NPC-01, FR-NPC-02). Its position and mover are in their stores.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Name">First name from the <c>human_names</c> list (the name, so reordering the list does not change it).</param>
/// <param name="Profession">Profession id.</param>
/// <param name="Skills">The twelve skill levels (0..20) in the order construction, mining, farming, hunting, cooking, crafting, smithing, medicine, trading, knowledge, melee, shooting.</param>
/// <param name="HomeIndex">Home building slot index; 0 with generation 0 when homeless.</param>
/// <param name="HomeGeneration">Home building generation; 0 when homeless.</param>
/// <param name="State">State name: <c>arriving</c>, <c>idle</c>, <c>walking</c>, <c>working</c> or <c>leaving</c>.</param>
/// <param name="Priorities">The job types with a priority above 0, in job type order (chop, plant, quarry, forage, farm, craft, mine, train); never <c>deliver</c>.</param>
/// <param name="FormerProfession">Profession id a garrison took away (since v11); empty when none.</param>
/// <param name="TrainCycles">Days an apprentice learned from its master (since v11; a soldier's drill cycles until step 4 wave 4.6).</param>
/// <param name="HomeBarracksIndex">Slot index of the barracks a soldier belongs to (since v16); 0 with generation 0 when none.</param>
/// <param name="HomeBarracksGeneration">Generation of that barracks; 0 when none.</param>
public sealed record ResidentEntryDto(
    int Index,
    int Generation,
    string Name,
    string Profession,
    IReadOnlyList<int> Skills,
    int HomeIndex,
    int HomeGeneration,
    string State,
    IReadOnlyList<WorkPriorityDto> Priorities,
    string FormerProfession,
    int TrainCycles,
    int HomeBarracksIndex,
    int HomeBarracksGeneration);

/// <summary>A resident's priority for one job type.</summary>
/// <param name="Job">Job type name.</param>
/// <param name="Priority">1 (highest) to 4.</param>
public sealed record WorkPriorityDto(string Job, int Priority);

/// <summary>One resident's job and load (FR-NPC-06, ADR 0009). Its reservations are in <see cref="JobsDto"/>.</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Kind">Job type name, or <c>none</c>.</param>
/// <param name="Phase">Phase name: <c>none</c>, <c>to_target</c>, <c>working</c>, <c>to_storage</c> or <c>to_source</c>.</param>
/// <param name="BuildingIndex">Slot index of the field, the workshop or the mine; 0 with generation 0 for none.</param>
/// <param name="BuildingGeneration">Generation of that building; 0 for none.</param>
/// <param name="TargetTile">Node tile index of a gathering job; -1 otherwise.</param>
/// <param name="StorageIndex">Slot index of the storage the load goes to (<c>to_storage</c>) or a craft input is taken from (<c>to_source</c>); 0 with generation 0 for none.</param>
/// <param name="StorageGeneration">Generation of that storage; 0 for none.</param>
/// <param name="GoalTile">Tile the resident walks to or works next to; -1 without one.</param>
/// <param name="WorkLeft">Work left in the current action or cycle, in thousandths of a tick at base speed.</param>
/// <param name="CarryItem">Item id of the load; empty when carrying nothing.</param>
/// <param name="CarryCount">Items carried.</param>
/// <param name="NextThinkTick">First tick at which an idle resident looks for work again.</param>
/// <param name="IdleLooks">Looks in a row that found no work (0 with a job); the wait before the next look doubles with each.</param>
/// <param name="FelledTrees">Trees felled and not replanted for yet (since v12, P-70).</param>
/// <param name="ReplantTile">Tile of the last tree the resident felled, where its sapling goes near; -1 for none (since v12).</param>
public sealed record JobEntryDto(
    int Index,
    int Generation,
    string Kind,
    string Phase,
    int BuildingIndex,
    int BuildingGeneration,
    int TargetTile,
    int StorageIndex,
    int StorageGeneration,
    int GoalTile,
    int WorkLeft,
    string CarryItem,
    int CarryCount,
    long NextThinkTick,
    int IdleLooks,
    int FelledTrees,
    int ReplantTile);

/// <summary>A workshop (FR-ECO-02): its recipe and the inputs waiting in its buffer (v101: no order of its own).</summary>
/// <param name="Index">Owner slot index.</param>
/// <param name="Generation">Owner generation.</param>
/// <param name="Recipe">Recipe id of the workshop type.</param>
/// <param name="Buffer">
/// Non-empty buffer stacks in ascending slot order; the number of stacks follows from the recipe (two input sets), so it
/// is not saved.
/// </param>
public sealed record WorkshopEntryDto(int Index, int Generation, string Recipe, IReadOnlyList<ItemSlotDto> Buffer);

/// <summary>The residents assigned to a building (FR-NPC-06, format v7), as two parallel arrays in assignment order.</summary>
/// <param name="Index">Building slot index.</param>
/// <param name="Generation">Building generation.</param>
/// <param name="WorkerIndices">Slot index of each assigned resident, the first assigned first.</param>
/// <param name="WorkerGenerations">Generation of each assigned resident, aligned with <paramref name="WorkerIndices"/>.</param>
public sealed record WorkCrewEntryDto(int Index, int Generation, IReadOnlyList<int> WorkerIndices, IReadOnlyList<int> WorkerGenerations);

/// <summary>The command queue.</summary>
/// <param name="NextSequence">Sequence number of the next enqueued command.</param>
/// <param name="Pending">Waiting commands in execution order.</param>
public sealed record CommandQueueDto(long NextSequence, IReadOnlyList<PendingCommandDto> Pending);

/// <summary>A waiting command.</summary>
/// <param name="ExecuteTick">Tick the command runs in.</param>
/// <param name="Sequence">Enqueue counter.</param>
/// <param name="Command">The command; its <c>kind</c> property selects the type.</param>
public sealed record PendingCommandDto(long ExecuteTick, long Sequence, CommandDto Command);
