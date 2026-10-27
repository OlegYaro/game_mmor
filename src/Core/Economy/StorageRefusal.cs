namespace Core.Economy;

/// <summary>
/// Why no storage of the settlement takes an item now (<see cref="Storages.RefusalOf"/>): the reason a resident stands
/// idle with its load (<see cref="Jobs.JobBoard.LoadRefusal"/>) and the reason of the "nowhere to put" warning
/// (<see cref="EconomyEventKind.ItemRefused"/>, <see cref="EconomyEventKind.StoragesFull"/>). Presentation only: not saved,
/// not hashed.
/// </summary>
public enum StorageRefusal : byte
{
    /// <summary>A storage takes at least one of the item.</summary>
    None = 0,

    /// <summary>There are available storages, but the filter of every one of them refuses the item's category.</summary>
    Filtered = 1,

    /// <summary>A storage's filter allows the item, but every such storage is full (counting the loads on their way).</summary>
    Full = 2,

    /// <summary>The settlement has no available storage (none built yet, or all are under construction or gone).</summary>
    NoStorage = 3,

    /// <summary>
    /// A storage would take the item, but this resident cannot walk up to any such storage now: a walk to each of them
    /// failed and the resident has banned it for <see cref="Content.EconomyBalanceDef.JobRetryCooldownTicks"/>. Only
    /// <see cref="Jobs.JobBoard.LoadRefusal"/> gives it (it is about one resident); <see cref="Storages.RefusalOf"/> never does.
    /// </summary>
    Unreachable = 4,

    /// <summary>
    /// Not about the storages: the player switched off the gathering of every item of the resident's own work
    /// (24.10.2026, P-77, <see cref="GatherToggles"/>). Only <see cref="Jobs.JobBoard.IdleRefusal"/> gives it.
    /// </summary>
    GatherDisabled = 5,

    /// <summary>
    /// The resident belongs to an outpost (<see cref="Buildings.Outposts.HomeOf"/>, 27.10.2026) and every storage on the
    /// outpost's land is full: it waits for the garrison or the haulers the player sends (<see cref="Sim.SendHaulersCommand"/>)
    /// to carry the stock away instead of walking it to the far storages itself. Only <see cref="Jobs.JobBoard.LoadRefusal"/>
    /// and <see cref="Jobs.JobBoard.IdleRefusal"/> give it.
    /// </summary>
    OutpostFull = 6,
}
