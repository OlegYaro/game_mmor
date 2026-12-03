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
public sealed record CampaignReport(int Settlement, byte Faction, string Outcome, int Out, int Lost, int Slain, int Gold, int Goods,
    int FoodTaken, int FoodEaten, long Ticks);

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
