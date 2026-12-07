using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Switches a workshop to another recipe of its type (24.10.2026, P-76, window "Building": the forge makes swords or
/// bows). The waiting inputs go back to the storages and running craft jobs there end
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
/// Sets the hold of one stock limit "hold N" (wave 1b, ECO-003, CTRL-006; step 2 wave 2.3в, CUT-01: the one production knob,
/// it replaced the trades' "want N", the workshops' orders and keeps and the work presets): while the stock of the limit's
/// items reaches the hold nobody gathers, farms or mines them and no workshop makes them, and their people do hands work. -1
/// is "no limit", 0 "make none" (a workshop stops without being demolished), at most the limit's
/// <see cref="Content.StockLimitDef.Max"/>; a food limit counts days of food. Unknown limits and holds out of range are ignored
/// with a warning. Saved and hashed with the food state.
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
/// Step 3a, wave 3а.6 (UX-09 «Староста»): the steward's course, one knob of four positions (<c>data/balance/steward.json</c>): «ровно» (the
/// default: the steward does nothing), «строить», «запас», «война». A course that does something sets the stock limits no pin holds at once
/// and every hour after, and sends idle hands back to the laborers; «ровно» again gives the limits their defaults back
/// (<see cref="Economy.StewardRules.OrderCourse"/>). An unknown course is ignored with a warning. Saved and hashed with the economy.
/// </summary>
/// <param name="Course">The course id, e.g. <c>build</c>.</param>
public sealed record SetStewardCourseCommand(string Course) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "set_steward_course";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.StewardRules.OrderCourse(sim, Course);
    }

    /// <summary>Writes the course id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Course);
    }
}

/// <summary>
/// Step 3a, wave 3а.6 (UX-09): pins a knob so the steward never touches it, or gives it back (<paramref name="On"/> false): a stock limit
/// (<paramref name="Limit"/>) or, when the limit is empty, a workplace (<paramref name="Building"/>: its crew stays as the player set it, a
/// workshop does not take a laborer by itself either). A hold the player sets by hand is pinned without this command
/// (<see cref="SetStockLimitCommand"/>). Unknown limits and buildings that are no workplace of the settlement are ignored with a warning
/// (<see cref="Economy.StewardRules.OrderPin"/>).
/// </summary>
/// <param name="Limit">Stock limit id, or empty for a building.</param>
/// <param name="Building">The workplace (ignored for a limit).</param>
/// <param name="On">True to pin, false to give it back to the steward.</param>
public sealed record PinCommand(string Limit, EntityId Building, bool On) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "pin";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Economy.StewardRules.OrderPin(sim, Limit, Building, On);
    }

    /// <summary>Writes the limit id, the building and the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Limit ?? string.Empty);
        Building.WriteState(writer);
        writer.WriteInt32(On ? 1 : 0);
    }
}

/// <summary>
/// The hero hands its backpack in at a storage (FR-ECO-01): every backpack stack, in slot order, goes in as far as the
/// storage has room in units (step 2 wave 2.3г); the rest stays in the backpack. The hero must stand within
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
/// The laborer takes the building's profession (<see cref="Jobs.WorkCrews.TryGetProfessionFor"/>) and is pinned there (step 2
/// wave 2.3в: "pin a resident", the one manual assignment left). The resident leaves other work in the same tick: a job at
/// another building or node ends, a load is delivered first (a delivery under way goes on), then it goes to its building; −1
/// unpins the last assigned resident and it goes back to the laborers. The outcome, a refusal with its reason included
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
