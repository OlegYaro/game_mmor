namespace Core.Economy;

/// <summary>What happened in the settlement's economy (<see cref="EconomyEvent"/>). Append only.</summary>
public enum EconomyEventKind : byte
{
    /// <summary>
    /// The day's meal was complete, but the stored food lasts at most <see cref="Content.EconomyBalanceDef.WarnDaysBeforeEmpty"/>
    /// more days: <see cref="EconomyEvent.DaysLeft"/> says how many; <see cref="EconomyEvent.Amount"/> is the food eaten.
    /// </summary>
    FoodLow = 0,

    /// <summary>
    /// The storages did not hold enough food for the day: <see cref="EconomyEvent.Amount"/> food units were eaten,
    /// <see cref="EconomyEvent.Lost"/> were missing; <see cref="EconomyEvent.DaysLeft"/> is the days without food so far.
    /// </summary>
    FoodShortage = 1,

    /// <summary>
    /// The daily tax: <see cref="EconomyEvent.Amount"/> of <see cref="EconomyEvent.Item"/> went into the storages,
    /// <see cref="EconomyEvent.Lost"/> did not fit and were lost.
    /// </summary>
    Tax = 2,

    /// <summary>
    /// The hero handed the backpack in at a storage: <see cref="EconomyEvent.Amount"/> items went in,
    /// <see cref="EconomyEvent.Lost"/> stayed in the backpack (no room in the storage).
    /// </summary>
    HeroDeposit = 3,

    // 4 was ItemRefused (every storage's filter refused an item) and 5 StoragesFull (a daily "nowhere to put" warning), cut in
    // step 2 wave 2.3г with the filters and the yards: a resident whose load finds no room says so through its idle reason
    // (Jobs.IdleCause.StoragesFull); the numbers stay free.

    /// <summary>
    /// The hero opened a chest or ruins (K1) and found <see cref="EconomyEvent.Amount"/> of <see cref="EconomyEvent.Item"/>;
    /// <see cref="EconomyEvent.Lost"/> of them fit neither the backpack nor the storages and were lost. One event per loot line.
    /// </summary>
    Found = 6,

    // 7 was OutpostFull (an outpost's stock filled up and waited for its convoy), cut in step 2 wave 2.4б with the convoy
    // (ADR 0041): the outpost's cart takes the stock once a day and the outpost's card shows its fill; the number stays free.

    /// <summary>A season began (wave 3): <see cref="EconomyEvent.Item"/> is its id, <see cref="EconomyEvent.Amount"/> its index, <see cref="EconomyEvent.DaysLeft"/> its length.</summary>
    SeasonBegan = 8,

    // 9 was the winter spoilage (cut in step 2, wave 2.2, CUT-10); the number stays free.

    /// <summary>The houses burnt firewood (wave 3, winter): <see cref="EconomyEvent.Amount"/> burnt, <see cref="EconomyEvent.Lost"/> missing (cold houses).</summary>
    Firewood = 10,

    /// <summary>The soldiers' pay (wave 3, К8): <see cref="EconomyEvent.Amount"/> paid, <see cref="EconomyEvent.Lost"/> unpaid.</summary>
    Wages = 11,

    /// <summary>
    /// The wages fell short and the army is in debt (wave 3; step 2 wave 2.4a: its squads start a fight with lower morale,
    /// <see cref="ArmyMorale"/>): <see cref="EconomyEvent.Amount"/> soldiers, <see cref="EconomyEvent.Lost"/> gold unpaid.
    /// </summary>
    ArmyDebt = 12,

    // 13 was a luxury building's feast and 14 the luxury buildings' upkeep, never raised since wave 3 (cut in step 2, wave 2.2,
    // CUT-07); the numbers stay free.

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-10): the townsfolk asked for something (<see cref="CityRequests"/>). <see cref="EconomyEvent.Item"/> is the
    /// request's id.
    /// </summary>
    RequestOpened = 15,

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-10): a request of the townsfolk came true. <see cref="EconomyEvent.Item"/> is the request's id,
    /// <see cref="EconomyEvent.Amount"/> the gold given and <see cref="EconomyEvent.Lost"/> the fame earned.
    /// </summary>
    RequestFulfilled = 16,

    /// <summary>
    /// Step 3a, wave 3а.6 (UX-09): the steward's day in one line (at most one a day, only when it did something; <see cref="StewardRules"/>).
    /// <see cref="EconomyEvent.Item"/> is the course's id, <see cref="EconomyEvent.Amount"/> the residents it sent back to the laborers and
    /// <see cref="EconomyEvent.Lost"/> the stock limits whose hold it changed since the last line.
    /// </summary>
    StewardReport = 17,
}

/// <summary>
/// An economy event for the game's event panel ("food runs out in 2 days", "the tax brought 10 gold"). Presentation
/// only: not part of the state, not saved, not hashed (like the log); <see cref="Sim.GameWorld.EconomyEvents"/> keeps the
/// latest ones. Residents leaving because of hunger are resident events (<see cref="Residents.ResidentEventKind.LeftHungry"/>).
/// </summary>
/// <param name="Sequence">Running number (1, 2, ...) since the simulation object was created.</param>
/// <param name="Tick">Tick it happened in.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Item">The item id of a tax or of found loot; empty otherwise.</param>
/// <param name="Amount">See <see cref="EconomyEventKind"/>.</param>
/// <param name="Lost">See <see cref="EconomyEventKind"/>.</param>
/// <param name="DaysLeft">See <see cref="EconomyEventKind"/>; 0 where it has no meaning.</param>
public sealed record EconomyEvent(long Sequence, long Tick, EconomyEventKind Kind, string Item, int Amount, int Lost, int DaysLeft);
