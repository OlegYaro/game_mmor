namespace Core.Trade;

/// <summary>What a <see cref="TradeEvent"/> reports (M5 slice C2). Presentation only; append only.</summary>
public enum TradeEventKind : byte
{
    /// <summary>A caravan set out from its settlement (<see cref="TradeEvent.Gold"/>: ticks until it arrives).</summary>
    CaravanSetOut = 0,

    /// <summary>A caravan arrived and stands at <see cref="TradeEvent.Tile"/>.</summary>
    CaravanArrived = 1,

    /// <summary>A caravan left (<see cref="TradeEvent.Reason"/>: <c>time</c>, <c>alarm</c> or <c>no_center</c>).</summary>
    CaravanLeft = 2,

    /// <summary>A coming caravan turned back before it arrived (<see cref="TradeEvent.Reason"/>: <c>alarm</c>, <c>no_center</c> or <c>no_place</c>).</summary>
    CaravanTurnedBack = 3,

    /// <summary>The player bought <see cref="TradeEvent.Count"/> <see cref="TradeEvent.Item"/> for <see cref="TradeEvent.Gold"/>.</summary>
    Bought = 4,

    /// <summary>The player sold <see cref="TradeEvent.Count"/> <see cref="TradeEvent.Item"/> for <see cref="TradeEvent.Gold"/>.</summary>
    Sold = 5,

    /// <summary>The player hired a specialist (<see cref="TradeEvent.Item"/>: the profession) for <see cref="TradeEvent.Gold"/>.</summary>
    Hired = 6,

    /// <summary>A trade command was refused: <see cref="TradeEvent.Reason"/> is the <see cref="TradeRefusal"/> name.</summary>
    Refused = 7,

    /// <summary>
    /// The hero poached a specialist from a town (M5 slice C4; <see cref="TradeEvent.Item"/>: the profession,
    /// <see cref="TradeEvent.Gold"/>: the price, <see cref="TradeEvent.Count"/>: specialists of it the town has left).
    /// </summary>
    Poached = 8,
}

/// <summary>Why a trade command was refused (M5 slice C2). Names in <see cref="TradeRefusals.Names"/>; append only.</summary>
public enum TradeRefusal : byte
{
    /// <summary>Not refused.</summary>
    None = 0,

    /// <summary>Nobody to trade with: no caravan stands at the storage and the hero is at no town's market (M5 slice C3).</summary>
    NoCaravan = 1,

    /// <summary>The count is not from 1 to <see cref="TradeRules.MaxDealCount"/>.</summary>
    BadCount = 2,

    /// <summary>The item is unknown or caravans do not trade it (or do not buy it).</summary>
    NotTraded = 3,

    /// <summary>The caravan has fewer for sale than asked.</summary>
    NoStock = 4,

    /// <summary>The player has too little gold (backpack and storages).</summary>
    NoGold = 5,

    /// <summary>The storages have no room for what the player gets.</summary>
    NoRoom = 6,

    /// <summary>The player has fewer of the item than offered (backpack and storages).</summary>
    NoItems = 7,

    /// <summary>The caravan's purse is too small for what the player offers.</summary>
    CaravanNoGold = 8,

    /// <summary>The caravan brings no specialist of that profession.</summary>
    NoSpecialist = 9,

    /// <summary>The settlement already has the most residents.</summary>
    PopulationCap = 10,

    /// <summary>The town's faction is hostile or the relation is below the trade data's least (M5 slice C3).</summary>
    Relation = 11,

    /// <summary>The town does not trade now: the player's raid goes for it or it recovers from a plunder (M5 slice C3).</summary>
    TownClosed = 12,

    /// <summary>Poaching: the hero is at no town's market (M5 slice C4).</summary>
    NotInTown = 13,

    /// <summary>Poaching or hiring in a town: the town would lose its last specialists of the profession (M5 slice C4).</summary>
    LastSpecialist = 14,

    /// <summary>Poaching: the town has already lost the most specialists of the limit window (M5 slice C4).</summary>
    PoachLimit = 15,

    /// <summary>Poaching: the player's houses have no free place (the newcomers' rule, M5 slice C4).</summary>
    NoHousing = 16,

    /// <summary>Poaching: the town's faction is hostile or the relation is below the poaching data's least (M5 slice C4).</summary>
    PoachRelation = 17,

    /// <summary>Not offered in the settlement's era yet (wave 3: swords and bows only from the town on).</summary>
    NotYet = 18,
}

/// <summary>Save, event and translation names of <see cref="TradeRefusal"/>.</summary>
public static class TradeRefusals
{
    /// <summary>Names indexed by value.</summary>
    public static IReadOnlyList<string> Names { get; } =
        ["none", "no_caravan", "bad_count", "not_traded", "no_stock", "no_gold", "no_room", "no_items", "caravan_no_gold", "no_specialist", "population_cap",
            "relation", "town_closed", "not_in_town", "last_specialist", "poach_limit", "no_housing", "poach_relation", "not_yet"];

    /// <summary>The name of <paramref name="refusal"/>.</summary>
    public static string NameOf(TradeRefusal refusal) => Names[(int)refusal];
}

/// <summary>
/// A trade event for the game's messages (M5 slice C2; <see cref="Sim.GameWorld.TradeEvents"/>). Presentation only: not saved,
/// not hashed, the latest 64 kept. Fields a kind does not use are 0 or empty.
/// </summary>
/// <param name="Sequence">Running number, from 1.</param>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Faction">The partner's faction (the caravan's or the town's), or 0.</param>
/// <param name="Settlement">The caravan's source settlement or the town, or 0.</param>
/// <param name="Item">The item or profession id, or empty.</param>
/// <param name="Count">How many, or 0.</param>
/// <param name="Gold">Gold paid or received (or the kind's other number), or 0.</param>
/// <param name="Reason">Why (a refusal name, why a caravan left), or empty.</param>
/// <param name="Tile">Tile index of the caravan or next to the town's market, or -1.</param>
public sealed record TradeEvent(long Sequence, long Tick, TradeEventKind Kind, byte Faction, int Settlement, string Item, int Count, int Gold, string Reason, int Tile);
