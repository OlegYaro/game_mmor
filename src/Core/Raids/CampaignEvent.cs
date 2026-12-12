namespace Core.Raids;

/// <summary>What a <see cref="CampaignEvent"/> reports (wave 5b-2, ADR 0029). Presentation only; append only.</summary>
public enum CampaignEventKind : byte
{
    /// <summary>The campaign was called: the soldiers gather at the banner (<see cref="CampaignEvent.Tile"/>; <see cref="CampaignEvent.Ticks"/>: soldiers called; <see cref="CampaignEvent.Reason"/>: the aim).</summary>
    Mustered = 0,

    /// <summary>The campaign set out off the map (<see cref="CampaignEvent.Tile"/>: where it comes back onto the map; <see cref="CampaignEvent.Ticks"/>: the trip's time; <see cref="CampaignEvent.Reason"/>: the soldiers).</summary>
    SetOut = 1,

    /// <summary>The campaign came back onto the map near its target and walks the last tiles in formation (<see cref="CampaignEvent.Tile"/>).</summary>
    Arrived = 2,

    /// <summary>The field camp is pitched at <see cref="CampaignEvent.Tile"/>.</summary>
    Camped = 3,

    /// <summary>The storm: «Штурм!» (the horn).</summary>
    Assault = 4,

    /// <summary>The soldiers fall back to the field camp (<see cref="CampaignEvent.Tile"/>).</summary>
    FellBack = 5,

    /// <summary>The horn of the withdrawal: <see cref="CampaignEvent.Reason"/> is the outcome's name (<c>FactionNames.CampaignOutcomes</c>).</summary>
    Withdraw = 6,

    /// <summary>The campaign left the map on its way home (<see cref="CampaignEvent.Ticks"/>: the trip's time).</summary>
    HomeBound = 7,

    /// <summary>The campaign is home: <see cref="CampaignEvent.Report"/> tells how it went.</summary>
    Report = 8,

    /// <summary>A campaign command was refused: <see cref="CampaignEvent.Reason"/> is the refusal, <see cref="CampaignEvent.Tile"/> -1.</summary>
    Refused = 9,

    /// <summary>The campaign's food ran out: no healing from now on.</summary>
    Hungry = 10,

    /// <summary>A raid on the settlement is announced while the campaign is out (<see cref="CampaignEvent.Ticks"/>: its arrival tick).</summary>
    HomeThreat = 11,

    /// <summary>
    /// A building of a camp the player burnt down (<see cref="CampaignEvent.Settlement"/>: the camp; <see cref="CampaignEvent.Tile"/>: the
    /// middle of its footprint): its burning ruins are drawn there. One per building but the fortifications, raised by
    /// <see cref="PlunderRules"/> as the camp is destroyed, before it leaves the map; no news of its own (the camp's destruction has one).
    /// Step 2 (CUT-24): number 12 was a hut razed by the player's order before.
    /// </summary>
    HutBurned = 12,

    /// <summary>The player called off the horn that sounded by itself: the storm goes on.</summary>
    HornCalledOff = 13,

    /// <summary>The field camp moved to <see cref="CampaignEvent.Tile"/>.</summary>
    CampMoved = 14,

    /// <summary>Step 4, wave 4.10 (A3-19): the march off the map made night camps (<see cref="CampaignEvent.Ticks"/>: how many) on its way out or home.</summary>
    NightCamps = 15,

    /// <summary>Step 4, wave 4.10: a hungry fighter deserted and went home (<see cref="CampaignEvent.Tile"/>: where it stands).</summary>
    Deserted = 16,

    /// <summary>Step 4, wave 4.10: a wagon of the field camp was lost with its share of the food and stock (<see cref="CampaignEvent.Ticks"/>: wagons left).</summary>
    WagonLost = 17,

    /// <summary>Step 4, wave 4.10: the plunder loaded food onto the train (<see cref="CampaignEvent.Ticks"/>: food units).</summary>
    Resupplied = 18,

    /// <summary>Step 4, wave 4.11 (A3-05): the order of the siege day was given (<see cref="CampaignEvent.Reason"/>: its name, <see cref="SiegeDayRules"/>; <see cref="CampaignEvent.Ticks"/>: the siege day).</summary>
    SiegeOrder = 19,

    /// <summary>Step 4, wave 4.11: a siege day ended (<see cref="CampaignEvent.Reason"/>: the order it had; <see cref="CampaignEvent.Ticks"/>: the garrison's morale now, in thousandths; <see cref="CampaignEvent.Tile"/>: fighters the blockade took).</summary>
    SiegeDay = 20,

    /// <summary>Step 4, wave 4.11: the garrison found the mine and filled it in (the stock it cost is lost).</summary>
    MineSpotted = 21,

    /// <summary>Step 4, wave 4.11: the mine brought the wall down (<see cref="CampaignEvent.Ticks"/>: wall tiles fallen; <see cref="CampaignEvent.Tile"/>: the first).</summary>
    MineCollapsed = 22,

    /// <summary>Step 4, wave 4.11: the garrison surrendered to the envoys (<see cref="CampaignEvent.Reason"/>: the campaign's aim).</summary>
    Surrendered = 23,

    /// <summary>Step 4, wave 4.11: the garrison sent the envoys away (<see cref="CampaignEvent.Reason"/>: <c>morale</c> or <c>power</c>; <see cref="CampaignEvent.Ticks"/>: its morale).</summary>
    ParleyRefused = 24,

    /// <summary>Step 4, wave 4.12 (A3-09): a work of the siege platform was ordered (<see cref="CampaignEvent.Reason"/>: the engine's unit; <see cref="CampaignEvent.Tile"/>: its site; <see cref="CampaignEvent.Ticks"/>: the stock paid).</summary>
    PlatformOrdered = 25,

    /// <summary>Step 4, wave 4.12: an engine of the siege platform stands (<see cref="CampaignEvent.Reason"/>: its unit; <see cref="CampaignEvent.Tile"/>: the site).</summary>
    PlatformBuilt = 26,

    /// <summary>Step 4, wave 4.12: an enemy ruined a work of the siege platform (<see cref="CampaignEvent.Reason"/>: its unit; <see cref="CampaignEvent.Tile"/>: the site; the stock is lost).</summary>
    PlatformRuined = 27,

    /// <summary>Step 4, wave 4.12: the siege tower laid its bridge at the wall (<see cref="CampaignEvent.Tile"/>: the foot; <see cref="CampaignEvent.Ticks"/>: ladders laid).</summary>
    TowerBridge = 28,

    /// <summary>Step 4, wave 4.14 (A3-33): the stronghold's chief rallied the garrison to his hall (<see cref="CampaignEvent.Tile"/>: the chief; <see cref="CampaignEvent.Ticks"/>: fighters called).</summary>
    ChiefRallied = 29,

    /// <summary>Step 4, wave 4.14: the stronghold's chief runs for the back gate (<see cref="CampaignEvent.Tile"/>: where he runs; <see cref="CampaignEvent.Ticks"/>: the tick he is gone).</summary>
    ChiefFleeing = 30,

    /// <summary>Step 4, wave 4.14: the stronghold's chief got away (no banner of his).</summary>
    ChiefEscaped = 31,

    /// <summary>Step 4, wave 4.14: the stronghold's chief fell in his hall (his banner is the player's).</summary>
    ChiefFell = 32,

    /// <summary>
    /// Step 4, wave 4.14: the player's chief called the stronghold's out (<see cref="CampaignEvent.Reason"/>: <c>won</c> or <c>lost</c>;
    /// <see cref="CampaignEvent.Ticks"/>: the chance of the player's chief, in thousandths; <see cref="CampaignEvent.Tile"/>: the stronghold's chief).
    /// </summary>
    ChiefDuel = 33,

    /// <summary>Step 4, wave 4.14: the stronghold's chief yielded with his garrison to the envoys (<see cref="CampaignEvent.Tile"/>: the chief).</summary>
    ChiefYielded = 34,

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): a stage of the campaign met (<see cref="CampaignEvent.Reason"/>: its name, <see cref="CampaignPlanRules.StageNames"/>;
    /// <see cref="CampaignEvent.Ticks"/>: the fame it gave; <see cref="CampaignEvent.Tile"/>: the field camp, -1 before it).
    /// </summary>
    StageMet = 35,
}

/// <summary>
/// How a campaign went (wave 5b-2, 06_siege_research §3.7 «отчёт о походе»): told once it is home. Presentation only.
/// </summary>
/// <param name="Settlement">The target settlement.</param>
/// <param name="Faction">The target's faction.</param>
/// <param name="Outcome">Why it turned home (<c>FactionNames.CampaignOutcomes</c>).</param>
/// <param name="Out">Soldiers that set out.</param>
/// <param name="Lost">Soldiers killed.</param>
/// <param name="Slain">Fighters of the target's faction killed while it was out.</param>
/// <param name="Gold">Gold of the camp's treasury brought home.</param>
/// <param name="Goods">Goods of the plunder brought home (units).</param>
/// <param name="FoodTaken">Food units taken from the storages.</param>
/// <param name="FoodEaten">Food units eaten on the way (the rest went back to the storages).</param>
/// <param name="Ticks">How long it was out, from setting out to coming home.</param>
/// <param name="FoodDaysLeft">Step 4, wave 4.10 (A3-19): days of food for the army it brought back, in tenths of a day; -1 without a wagon train.</param>
/// <param name="Hungry">Step 4, wave 4.10: true when its food ran out while it was out.</param>
/// <param name="Deserted">Step 4, wave 4.10: fighters that deserted for hunger.</param>
/// <param name="WagonsLost">Step 4, wave 4.10: wagons of its train lost in the field camp.</param>
/// <param name="SiegeDays">Step 4, wave 4.11 (A3-05): siege days that had an order of the day.</param>
/// <param name="Surrendered">Step 4, wave 4.11: true when the garrison surrendered to the envoys (no storm).</param>
/// <param name="PlatformBuilt">Step 4, wave 4.12 (A3-09): engines its siege platform built.</param>
/// <param name="StagesMet">Step 4, wave 4.15 (A3-04): stages of the campaign whose goal was met; -1 without stages.</param>
/// <param name="StageCount">Step 4, wave 4.15: the stages of the campaign (four, five with a chief's hall); 0 without stages.</param>
/// <param name="StageGlory">Step 4, wave 4.15: the fame its stages gave.</param>
public sealed record CampaignReport(int Settlement, byte Faction, string Outcome, int Out, int Lost, int Slain, int Gold, int Goods,
    int FoodTaken, int FoodEaten, long Ticks, int FoodDaysLeft = -1, bool Hungry = false, int Deserted = 0, int WagonsLost = 0, int SiegeDays = 0,
    bool Surrendered = false, int PlatformBuilt = 0, int StagesMet = -1, int StageCount = 0, int StageGlory = 0);

/// <summary>
/// An event of the player's campaign for the game's messages (wave 5b-2; <see cref="Sim.GameWorld.CampaignEvents"/>). Presentation
/// only: not saved, not hashed, the latest 32 kept.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Settlement">The campaign's target, or 0.</param>
/// <param name="Reason">An aim, an outcome or a refusal (see the kind), or empty.</param>
/// <param name="Tile">A tile the kind names, or -1.</param>
/// <param name="Ticks">A time or a count the kind names, or 0.</param>
/// <param name="Report">The report of <see cref="CampaignEventKind.Report"/>, else null.</param>
public sealed record CampaignEvent(long Sequence, long Tick, CampaignEventKind Kind, int Settlement, string Reason, int Tile, long Ticks, CampaignReport? Report);
