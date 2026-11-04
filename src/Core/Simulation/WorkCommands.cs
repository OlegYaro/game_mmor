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
/// Sets the hold of one stock limit "hold N" (wave 1b, ECO-003, CTRL-006; replaces the gathering toggles of P-77): while the
/// stock of the limit's items reaches the hold nobody gathers, farms or mines them, and their people do hands work. -1 is "no
/// limit", 0 "gather none", at most the limit's <see cref="Content.StockLimitDef.Max"/>; a food limit counts days of food.
/// Unknown limits and holds out of range are ignored with a warning. Saved (format v22) and hashed with the food state.
/// </summary>
/// <param name="Limit">Stock limit id (<see cref="Content.LaborBalanceDef.StockLimits"/>), e.g. <c>wood</c>.</param>
/// <param name="Hold">The new hold.</param>
public sealed record SetStockLimitCommand(string Limit, int Hold) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_stock_limit";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.StockLimits.OrderSet(sim, Limit, Hold);
    }

    /// <summary>Writes the limit id and the hold.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Limit);
        writer.WriteInt32(Hold);
    }
}

/// <summary>
/// Sets the player's "want N" of one trade (wave 1b, ECO-001, CTRL-001): free laborers take the trade while fewer residents
/// have it, the trade whose stock is furthest below its limit first; residents beyond the want go back to the laborers (or
/// straight to a trade that is short). <paramref name="Count"/> 0..<see cref="Content.LaborBalanceDef.MaxWant"/>; unknown trades
/// and counts out of range are ignored with a warning. Saved (format v22) and hashed with the food state.
/// </summary>
/// <param name="Profession">Profession id of a trade of <see cref="Content.LaborBalanceDef.Wants"/>, e.g. <c>stonemason</c>.</param>
/// <param name="Count">The new want.</param>
public sealed record SetWantCommand(string Profession, int Count) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_want";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Residents.Wants.OrderSet(sim, Profession, Count);
    }

    /// <summary>Writes the profession id and the count.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Profession);
        writer.WriteInt32(Count);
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
/// "+" and "−" next to the workers). Wave 1b (CTRL-002, SIM-010): <paramref name="Delta"/> +1 takes a free laborer only
/// (<see cref="Content.LaborBalanceDef.LaborerProfession"/>; the best at the work first, then one that can walk to the building,
/// then one without a job, then by walking distance, ties to the lower entity id), never silently another trade's resident: without a free laborer it is refused
/// with <see cref="Buildings.BuildResult.NoFreeLaborer"/> and the player picks someone with <see cref="AssignResidentCommand"/>.
/// The laborer takes the building's profession (<see cref="Jobs.WorkCrews.TryGetProfessionFor"/>) and the trade's want grows
/// to cover it. The resident leaves other work in the same tick: a job at another building or node ends, a load is delivered
/// first (a delivery under way goes on), then it goes to its building; −1 takes the last assigned resident off and it goes
/// back to the laborers (the trade's want drops by one). The outcome, a refusal with its reason included
/// (<see cref="Buildings.BuildResult.NotAWorkplace"/>, <see cref="Buildings.BuildResult.SlotsFull"/>,
/// <see cref="Buildings.BuildResult.NoFreeLaborer"/>, <see cref="Buildings.BuildResult.NoAssignedWorker"/>,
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

/// <summary>
/// Assigns the resident the player picked to a building where residents work (wave 1b, CTRL-026: "+" without a free laborer
/// asks whom, listing the candidates by skill). An ordinary resident who is no soldier and not leaving; one of another trade
/// takes the building's profession (a <see cref="Residents.ResidentEventKind.ProfessionChanged"/> event names it) and leaves
/// another building's crew. Refused like <see cref="AssignWorkerCommand"/> with the reason in a building event
/// (<see cref="Buildings.BuildResult.SlotsFull"/>, <see cref="Buildings.BuildResult.NoFreeResident"/> for a resident that may not
/// work there).
/// </summary>
/// <param name="Building">The building.</param>
/// <param name="Resident">The resident.</param>
public sealed record AssignResidentCommand(EntityId Building, EntityId Resident) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "assign_resident";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Jobs.JobRules.OrderAssignResident(sim, Building, Resident);
    }

    /// <summary>Writes the building and the resident.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Building.WriteState(writer);
        Resident.WriteState(writer);
    }
}
