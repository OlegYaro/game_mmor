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
    /// <see cref="EconomyEvent.Lost"/> stayed in the backpack (no room, or the filter refuses them).
    /// </summary>
    HeroDeposit = 3,

    /// <summary>
    /// A resident or the hero holds <see cref="EconomyEvent.Amount"/> of <see cref="EconomyEvent.Item"/> and the filter of
    /// every available storage refuses the item (<see cref="StorageRefusal.Filtered"/>). At most once per game day per item.
    /// </summary>
    ItemRefused = 4,

    /// <summary>
    /// A resident or the hero holds <see cref="EconomyEvent.Amount"/> of <see cref="EconomyEvent.Item"/>, storages allow it,
    /// but all of them are full (<see cref="StorageRefusal.Full"/>). At most once per game day per item.
    /// </summary>
    StoragesFull = 5,

    /// <summary>
    /// The hero opened a chest or ruins (K1) and found <see cref="EconomyEvent.Amount"/> of <see cref="EconomyEvent.Item"/>;
    /// <see cref="EconomyEvent.Lost"/> of them fit neither the backpack nor the storages and were lost. One event per loot line.
    /// </summary>
    Found = 6,

    /// <summary>
    /// An outpost's stock is full (27.10.2026): every stack of <see cref="EconomyEvent.Building"/> holds something, its miners
    /// wait for the stock to be carried away; <see cref="EconomyEvent.Amount"/> is the stacks it holds. Once when it fills
    /// up, and again only after it has been emptied below one load (<see cref="Content.EconomyBalanceDef.CarryCapacity"/>).
    /// </summary>
    OutpostFull = 7,

    /// <summary>A season began (wave 3): <see cref="EconomyEvent.Item"/> is its id, <see cref="EconomyEvent.Amount"/> its index, <see cref="EconomyEvent.DaysLeft"/> its length.</summary>
    SeasonBegan = 8,

    /// <summary>Perishable food spoilt at the day's start (wave 3, winter): <see cref="EconomyEvent.Amount"/> of <see cref="EconomyEvent.Item"/>.</summary>
    Spoiled = 9,

    /// <summary>The houses burnt firewood (wave 3, winter): <see cref="EconomyEvent.Amount"/> burnt, <see cref="EconomyEvent.Lost"/> missing (cold houses).</summary>
    Firewood = 10,

    /// <summary>The soldiers' pay (wave 3, К8): <see cref="EconomyEvent.Amount"/> paid, <see cref="EconomyEvent.Lost"/> unpaid.</summary>
    Wages = 11,

    /// <summary>The wages fell short and the soldiers grumble (wave 3): <see cref="EconomyEvent.Amount"/> soldiers, <see cref="EconomyEvent.Lost"/> gold unpaid.</summary>
    Grumbling = 12,

    /// <summary>A luxury building held its feast (wave 3): <see cref="EconomyEvent.Amount"/> gold, <see cref="EconomyEvent.Building"/> the building, <see cref="EconomyEvent.Item"/> its id.</summary>
    Feast = 13,

    /// <summary>The luxury buildings were kept (wave 3): <see cref="EconomyEvent.Amount"/> gold paid, <see cref="EconomyEvent.Lost"/> unpaid.</summary>
    Upkeep = 14,
}

/// <summary>
/// An economy event for the game's event panel ("food runs out in 2 days", "the tax brought 10 gold"). Presentation
/// only: not part of the state, not saved, not hashed (like the log); <see cref="Sim.GameWorld.EconomyEvents"/> keeps the
/// latest ones. Residents leaving because of hunger are resident events (<see cref="Residents.ResidentEventKind.LeftHungry"/>).
/// </summary>
/// <param name="Sequence">Running number (1, 2, ...) since the simulation object was created.</param>
/// <param name="Tick">Tick it happened in.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Item">The item id of a tax, of an item no storage takes or of found loot; empty otherwise.</param>
/// <param name="Amount">See <see cref="EconomyEventKind"/>.</param>
/// <param name="Lost">See <see cref="EconomyEventKind"/>.</param>
/// <param name="DaysLeft">See <see cref="EconomyEventKind"/>; 0 where it has no meaning.</param>
/// <param name="Building">The building the event is about (an outpost that is full); <see cref="Entities.EntityId.None"/> otherwise.</param>
public sealed record EconomyEvent(long Sequence, long Tick, EconomyEventKind Kind, string Item, int Amount, int Lost, int DaysLeft,
    Entities.EntityId Building = default);
