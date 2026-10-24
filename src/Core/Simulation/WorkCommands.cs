using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Sets a resident's priority for one job type (FR-NPC-06, window "Residents"): 1 is the highest tier, 4 the lowest, 0
/// means the resident does not take the job; 0 also ends a running job of that type. Ignored (logged) for a stranger,
/// a leaving resident, an unknown job type or a priority outside 0..4.
/// </summary>
/// <param name="Resident">The resident.</param>
/// <param name="JobType">Job type name (<see cref="Jobs.JobKinds.Names"/>, e.g. <c>chop</c>).</param>
/// <param name="Priority">0 to <see cref="Jobs.WorkPriorities.Max"/>.</param>
public sealed record SetWorkPriorityCommand(EntityId Resident, string JobType, int Priority) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_work_priority";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Jobs.JobRules.OrderSetPriority(sim, Resident, JobType, Priority);
    }

    /// <summary>Writes the resident, the job type and the priority.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Resident.WriteState(writer);
        writer.WriteString(JobType);
        writer.WriteInt32(Priority);
    }
}

/// <summary>
/// Gives a resident another ordinary profession (FR-NPC-02, window "Residents"): its priorities become the new
/// profession's defaults (1 for its job types, 0 for the rest) and a running job ends; the load stays with it. Ignored
/// (logged) for a stranger, a leaving resident, or a specialist or unknown profession.
/// </summary>
/// <param name="Resident">The resident.</param>
/// <param name="Profession">Ordinary profession id.</param>
public sealed record SetProfessionCommand(EntityId Resident, string Profession) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_profession";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Jobs.JobRules.OrderSetProfession(sim, Resident, Profession);
    }

    /// <summary>Writes the resident and the profession id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Resident.WriteState(writer);
        writer.WriteString(Profession);
    }
}

/// <summary>
/// Sets which item categories a storage takes in (FR-ECO-01, window "Storage"): bit <c>1 &lt;&lt; i</c> for
/// <see cref="Content.ItemCategories.All"/>[i]; <see cref="Content.ItemCategories.AllMask"/> takes everything (the
/// default). Items already stored stay. Ignored (logged) for anything but a storage or a mask with unknown bits.
/// </summary>
/// <param name="Storage">The storage building.</param>
/// <param name="Categories">The allowed categories.</param>
public sealed record SetStorageFilterCommand(EntityId Storage, int Categories) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_storage_filter";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.EconomyRules.OrderSetFilter(sim, Storage, Categories);
    }

    /// <summary>Writes the storage and the mask.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Storage.WriteState(writer);
        writer.WriteInt32(Categories);
    }
}

/// <summary>
/// Orders a workshop to run its recipe <paramref name="Count"/> times (M3b, FR-ECO-02, window "Building"): "make N".
/// The order replaces the previous one (the remaining cycles become <paramref name="Count"/>); 0 removes it, a cycle
/// already running is finished; <see cref="Economy.Workshop.Unlimited"/> (-1) orders it to keep making while the storages
/// hold inputs and take the output. Ignored (logged) for anything but a finished workshop or any other negative count.
/// </summary>
/// <param name="Building">The workshop building.</param>
/// <param name="Count">Cycles to run, 0 or more, or <see cref="Economy.Workshop.Unlimited"/>.</param>
public sealed record SetWorkshopOrderCommand(EntityId Building, int Count) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_workshop_order";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.WorkshopRules.OrderSet(sim, Building, Count);
    }

    /// <summary>Writes the building and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt32(Count);
    }
}

/// <summary>
/// Switches a workshop to another recipe of its type (24.10.2026, P-76, window "Building": the sawmill makes boards or
/// bows). The order is cleared, the waiting inputs go back to the storages and running craft jobs there end
/// (<see cref="Economy.WorkshopRules.OrderRecipe"/>). Ignored (logged) for anything but a finished workshop of the
/// settlement or a recipe that its type does not have.
/// </summary>
/// <param name="Building">The workshop building.</param>
/// <param name="Recipe">Recipe id (<see cref="Content.ContentCatalog.RecipesOf"/> of the building type), e.g. <c>recipe_bow</c>.</param>
public sealed record SetWorkshopRecipeCommand(EntityId Building, string Recipe) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_workshop_recipe";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.WorkshopRules.OrderRecipe(sim, Building, Recipe);
    }

    /// <summary>Writes the building and the recipe id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteString(Recipe);
    }
}

/// <summary>
/// Turns the settlement's gathering of one resource item on or off (24.10.2026, P-77, the storage's "Gathering"
/// toggles): with <paramref name="Enabled"/> false no resident chops, quarries, forages, farms or mines that item any more
/// (a job of it in hand ends at once, the load is delivered) and the residents take other work; true allows it again.
/// The item must be one the settlement gathers (<see cref="Economy.GatherToggles.Items"/>); anything else is ignored with
/// a warning. The hero gathers by hand regardless. Saved (format v13) and hashed with the food state.
/// </summary>
/// <param name="Item">Item id, e.g. <c>wood</c>.</param>
/// <param name="Enabled">False to stop gathering it, true to allow it again.</param>
public sealed record SetGatherEnabledCommand(string Item, bool Enabled) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_gather_enabled";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.GatherToggles.OrderSet(sim, Item, Enabled);
    }

    /// <summary>Writes the item id and the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Item);
        writer.WriteBool(Enabled);
    }
}

/// <summary>
/// The hero hands its backpack in at a storage (FR-ECO-01): every backpack stack, in slot order, goes in as far as the
/// storage has room and its filter allows; the rest stays in the backpack. The hero must stand within
/// <see cref="Content.HeroBalanceDef.InteractionRange"/> of the storage's footprint, and the storage must be available.
/// The outcome is an <see cref="Economy.EconomyEventKind.HeroDeposit"/> event; a refusal is logged.
/// </summary>
/// <param name="Storage">The storage building.</param>
public sealed record DepositHeroItemsCommand(EntityId Storage) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "deposit_hero_items";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.EconomyRules.OrderDeposit(sim, Storage);
    }

    /// <summary>Writes the storage.</summary>
    public void WriteState(StateWriter writer) => Storage.WriteState(writer);
}

/// <summary>
/// Assigns a worker to a building where residents work, or takes one off (FR-NPC-06, FR-ECO-02, window "Building": the
/// "+" and "−" next to the workers). <paramref name="Delta"/> +1 takes the free resident nearest to the building (see
/// <see cref="Jobs.WorkCrew"/>; one whose profession already does the work first, then one without a job, then by walking
/// distance to the building, ties to the lower entity id) and gives it the profession of the building's work if it has
/// another one (<see cref="Jobs.WorkCrews.TryGetProfessionFor"/>). The resident leaves other work in the same tick: a job
/// at another building or node ends, a load is delivered first (a delivery under way goes on), then it goes to its
/// building; −1 takes the last
/// assigned resident off (its profession stays). The outcome, a refusal with its reason included
/// (<see cref="Buildings.BuildResult.NotAWorkplace"/>, <see cref="Buildings.BuildResult.SlotsFull"/>,
/// <see cref="Buildings.BuildResult.NoFreeResident"/>, <see cref="Buildings.BuildResult.NoAssignedWorker"/>,
/// <see cref="Buildings.BuildResult.NotABuilding"/>), is a <see cref="Buildings.BuildingEvent"/> of this kind. Ignored
/// (logged) without a world or for a delta other than ±1.
/// </summary>
/// <param name="Building">The building.</param>
/// <param name="Delta">+1 to assign a resident, −1 to take the last assigned one off.</param>
public sealed record AssignWorkerCommand(EntityId Building, int Delta) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "assign_worker";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Jobs.JobRules.OrderAssign(sim, Building, Delta);
    }

    /// <summary>Writes the building and the delta.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        writer.WriteInt32(Delta);
    }
}
