using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Save;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The «держать N» of one workshop in a save (iteration 2, В5, format v24 with a defaulting field): the workshop's entity and
/// its <see cref="Workshop.Keep"/>. Only workshops with a keep are written, in ascending entity index order.
/// </summary>
/// <param name="Index">Workshop entity slot index.</param>
/// <param name="Generation">Workshop entity generation.</param>
/// <param name="Keep">The stock the workshop keeps, 1 or more.</param>
public sealed record WorkshopKeepDto(int Index, int Generation, int Keep);

/// <summary>DTO of <see cref="SetWorkshopKeepCommand"/> (format v24, iteration 2, without a bump: older saves never hold it).</summary>
/// <param name="Index">Workshop slot index.</param>
/// <param name="Generation">Workshop generation.</param>
/// <param name="Count">The stock to keep; 0 removes the keep.</param>
public sealed record SetWorkshopKeepCommandDto(int Index, int Generation, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetWorkshopKeepCommand(new EntityId(Index, Generation), Count);
}

/// <summary>
/// «Держать N» of a workshop (iteration 2, В5, 04_ui_design.md §B2, owner's answer to question 3: every workshop keeps its own
/// number, so swords and bows are kept apart). A workshop with a <see cref="Workshop.Keep"/> has no order; it makes its output
/// while the main storages, their yards and the loads of the output on their way there hold fewer than the keep
/// (<see cref="Stocked"/>), so the player never orders again after the soldiers took their swords. The keep stops a workshop
/// together with the settlement's stock limit (<see cref="StockLimits.IsWanted"/>), like every order. A new workshop starts
/// with the keep of its data, or the settlement's hold of its product (<see cref="StartingKeep"/>).
/// </summary>
/// <remarks>
/// <para>Save (ADR 0007, ADR 0028, format v24 without a bump): <see cref="Write"/> gives the entries of the workshops with a keep,
/// or null when none has one, for a field written only when present; <see cref="Read"/> puts them back onto the loaded
/// workshops before <see cref="WorkshopRules.Restore"/> checks them. A file without the field loads every workshop with a keep of
/// 0. The keep needs no tick of its own: the craft job reads the stock when it looks for work (<see cref="CyclesWanted"/>).</para>
/// <para>The hash: <see cref="Workshop.WriteState"/> writes the keep as a tail behind <see cref="Workshop.KeepHashMarker"/>,
/// only for a workshop that has one.</para>
/// </remarks>
public static class WorkshopKeepState
{
    /// <summary>
    /// Executes <see cref="SetWorkshopKeepCommand"/>: the workshop keeps <paramref name="count"/> of its output (its order is
    /// cleared); 0 removes the keep, which stops the workshop. Ignored (logged) for anything but a workshop of the settlement or a
    /// negative count. The idle workers assigned to the workshop look for work at once.
    /// </summary>
    public static void OrderKeep(Simulation sim, EntityId building, int count)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Workshops.TryGet(building, out Workshop workshop) || !world.Buildings.TryGet(building, out Building owner)
            || owner.Settlement != Building.PlayerSettlement)
        {
            Log(sim, LogLevel.Warning, $"{SetWorkshopKeepCommand.KindName} ignored: {building} is not a workshop of the settlement");
            return;
        }

        if (count < 0)
        {
            Log(sim, LogLevel.Warning, $"{SetWorkshopKeepCommand.KindName} ignored: {count} is not a stock to keep");
            return;
        }

        world.Workshops.Get(building) = workshop with { Ordered = 0, Remaining = 0, Keep = count };
        JobRules.WakeCrew(sim, world, building);
        Log(sim, LogLevel.Info, $"{building} keeps {count.ToString(System.Globalization.CultureInfo.InvariantCulture)} x {sim.Content.Get(workshop.Recipe).Id}");
    }

    /// <summary>
    /// The «держать N» a new workshop of <paramref name="def"/> starts with: its data's own (<see cref="WorkDef.KeepDefault"/>);
    /// without one (step 1 of the concept rework, CUT-02: one hold per good) the settlement's hold of its main recipe's product
    /// now (<see cref="StockLimits"/>, an item limit), so the workshop never stops its product below the hold the storages keep
    /// for the town hall; <see cref="Workshop.Unlimited"/> (an endless order) when that hold is "no limit"; 0 (no order) without
    /// an item limit or a recipe.
    /// </summary>
    public static int StartingKeep(Simulation sim, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(def);
        if (def.Levels[0].Work?.KeepDefault is { } keep)
        {
            return keep;
        }

        if (WorkshopRules.RecipeOf(sim.Content, def) is not { } recipe)
        {
            return 0;
        }

        int limit = StockLimits.IndexOf(sim.Content, WorkshopRules.OutputOf(sim.Content, recipe));
        if (limit < 0 || sim.Content.Labor.StockLimits[limit].IsFoodDays)
        {
            return 0;
        }

        int hold = StockLimits.HoldOf(sim, limit);
        return hold == LaborBalanceDef.Unlimited ? Workshop.Unlimited : hold;
    }

    /// <summary>
    /// How many <paramref name="item"/> count against a keep: the stock of the player's main storages
    /// (<see cref="StorageScope.Main"/>) and of their yards, plus the loads of the item on their way to a storage — those being
    /// delivered and those a craft worker holds while it runs the next cycle (an input carried to a workshop is not stock).
    /// </summary>
    public static long Stocked(Simulation sim, DefId item)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return 0;
        }

        long stock = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (IsMainStorage(sim, world, owners[i], buildings[i]))
            {
                stock += world.Inventories.Get(owners[i]).Count(item);
            }
        }

        foreach (YardEntry entry in world.Yard)
        {
            if (entry.Item == item && world.Buildings.TryGet(entry.Storage, out Building yard) && IsMainStorage(sim, world, entry.Storage, yard))
            {
                stock += entry.Count;
            }
        }

        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < jobs.Length; i++)
        {
            ResidentJob job = jobs[i];
            if (job.CarryCount > 0 && job.CarryItem == item && (job.Kind == JobKind.Deliver || job is { Kind: JobKind.Craft, Phase: JobPhase.Working }))
            {
                stock += job.CarryCount;
            }
        }

        return stock;
    }

    /// <summary>
    /// The cycles <paramref name="shop"/> still asks for now: <see cref="WorkshopRules.CyclesLeft"/> for an order; for a keep the
    /// cycles that bring <see cref="Stocked"/> up to it (rounded up by the recipe's output), 0 once it is reached.
    /// </summary>
    public static int CyclesWanted(Simulation sim, Workshop shop, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(recipe);
        if (!shop.IsKeeping)
        {
            return WorkshopRules.CyclesLeft(shop);
        }

        long missing = shop.Keep - Stocked(sim, WorkshopRules.OutputOf(sim.Content, recipe));
        int perCycle = Math.Max(1, recipe.Output.Count);
        return missing <= 0 ? 0 : (int)Math.Min(int.MaxValue, (missing + perCycle - 1) / perCycle);
    }

    /// <summary>The «держать N» entries of <paramref name="workshops"/> for a save: those with a keep, in their order; null when none has one.</summary>
    public static IReadOnlyList<WorkshopKeepDto>? Write(IEnumerable<ComponentEntry<Workshop>> workshops)
    {
        ArgumentNullException.ThrowIfNull(workshops);
        WorkshopKeepDto[] keeps = workshops.Where(e => e.Value.Keep != 0)
            .Select(e => new WorkshopKeepDto(e.Entity.Index, e.Entity.Generation, e.Value.Keep)).ToArray();
        return keeps.Length == 0 ? null : keeps;
    }

    /// <summary>
    /// The loaded <paramref name="workshops"/> with the saved keeps put on (a null list: every keep 0). The entries must be in
    /// ascending entity index order, each naming a loaded workshop by index and generation, with a keep of 1 or more; whether a
    /// workshop with a keep has no order is checked by <see cref="WorkshopRules.Restore"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">An entry is out of order, names no workshop or keeps less than 1.</exception>
    public static ComponentEntry<Workshop>[] Read(IReadOnlyList<ComponentEntry<Workshop>> workshops, IReadOnlyList<WorkshopKeepDto?>? keeps)
    {
        ArgumentNullException.ThrowIfNull(workshops);
        ComponentEntry<Workshop>[] result = workshops.ToArray();
        int previous = -1;
        foreach (WorkshopKeepDto? keep in keeps ?? [])
        {
            if (keep is null)
            {
                throw new InvalidDataException("A workshop keep entry is missing.");
            }

            if (keep.Index <= previous)
            {
                throw new InvalidDataException($"Workshop keep of {keep.Index} is not in ascending index order.");
            }

            if (keep.Keep < 1)
            {
                throw new InvalidDataException($"Workshop {keep.Index} keeps {keep.Keep}; a keep is 1 or more.");
            }

            previous = keep.Index;
            var entity = new EntityId(keep.Index, keep.Generation);
            int at = Array.FindIndex(result, e => e.Entity == entity);
            if (at < 0)
            {
                throw new InvalidDataException($"Workshop keep names {entity}, which is no workshop.");
            }

            result[at] = result[at] with { Value = result[at].Value with { Keep = keep.Keep } };
        }

        return result;
    }

    // A storage of the player whose stock counts as the settlement's: built, active, a storage, not an outpost's.
    private static bool IsMainStorage(Simulation sim, GameWorld world, EntityId entity, Building building) =>
        Construction.IsAvailableStorage(world, entity, building) && Construction.IsStorage(Construction.DefOf(sim.Content, building))
        && StorageScope.Main.Covers(sim.Content, building);

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, EconomyRules.LogCategory, "{message}", LogField.Of("message", message));
}
