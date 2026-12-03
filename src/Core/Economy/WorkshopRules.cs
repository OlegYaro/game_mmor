using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The workshop rules (M3b, FR-ECO-02): the player's orders, the buffer shape of a recipe, creating the component when
/// a workshop is completed, loading saved workshops. The work itself (fetching inputs, running cycles) is the
/// <see cref="Jobs.JobKind.Craft"/> job in <see cref="Jobs.JobRules"/>. Stateless: everything lives in
/// <see cref="GameWorld.Workshops"/>.
/// </summary>
internal static class WorkshopRules
{
    /// <summary>Input sets the buffer holds at most: one being worked, one fetched meanwhile.</summary>
    public const int BufferSets = 2;

    // A craft speed of 100 percent is the worker's own speed (a unit, not balance).
    private const int PercentOfBase = 100;

    /// <summary>
    /// Executes <see cref="SetWorkshopOrderCommand"/>: "make <paramref name="count"/>"; 0 removes the order,
    /// <see cref="Workshop.Unlimited"/> makes it unlimited; either way a «держать N» (<see cref="Workshop.Keep"/>) goes. The idle
    /// workers assigned to the workshop look for work at once.
    /// </summary>
    public static void OrderSet(Simulation sim, EntityId building, int count)
    {
        if (sim.World is not { } world || !world.Workshops.TryGet(building, out Workshop workshop) || !world.Buildings.TryGet(building, out Building owner)
            || owner.Settlement != Building.PlayerSettlement)
        {
            Log(sim, LogLevel.Warning, $"{SetWorkshopOrderCommand.KindName} ignored: {building} is not a workshop of the settlement");
            return;
        }

        if (count < 0 && count != Workshop.Unlimited)
        {
            Log(sim, LogLevel.Warning, $"{SetWorkshopOrderCommand.KindName} ignored: {count} is not an order");
            return;
        }

        world.Workshops.Get(building) = workshop with { Ordered = count, Remaining = count, Keep = 0 };
        Jobs.JobRules.WakeCrew(sim, world, building);
        string amount = count == Workshop.Unlimited ? "unlimited" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Log(sim, LogLevel.Info, $"{building} makes {amount} x {sim.Content.Get(workshop.Recipe).Id}");
    }

    /// <summary>
    /// Executes <see cref="SetWorkshopRecipeCommand"/> (24.10.2026, P-76): the workshop runs <paramref name="recipeId"/>, one
    /// of the recipes of its type (<see cref="ContentCatalog.RecipesOf"/>), from now on. The order is cleared, the inputs
    /// waiting in the buffer go back to the storages (then the hero's backpack; what fits nowhere is lost, as at a
    /// demolition), the buffer takes the new recipe's shape, and running craft jobs there end (the workers keep their loads).
    /// The same recipe again changes nothing. Ignored (logged) for anything but a finished workshop of the settlement or a
    /// recipe of another type.
    /// </summary>
    public static void OrderRecipe(Simulation sim, EntityId building, string recipeId)
    {
        if (sim.World is not { } world || !world.Workshops.TryGet(building, out Workshop workshop) || !world.Buildings.TryGet(building, out Building b)
            || b.Settlement != Building.PlayerSettlement)
        {
            Log(sim, LogLevel.Warning, $"{SetWorkshopRecipeCommand.KindName} ignored: {building} is not a workshop of the settlement");
            return;
        }

        BuildingDef def = Construction.DefOf(sim.Content, b);
        RecipeDef? recipe = sim.Content.RecipesOf(def.Id).FirstOrDefault(r => string.Equals(r.Id, recipeId, StringComparison.Ordinal));
        if (recipe is null || !sim.Content.TryGetId(recipe.Id, out DefId id))
        {
            Log(sim, LogLevel.Warning, $"{SetWorkshopRecipeCommand.KindName} ignored: '{recipeId}' is not a recipe of {def.Id}");
            return;
        }

        if (id == workshop.Recipe)
        {
            return;
        }

        string lostText = SwitchRecipe(sim, world, building, workshop, recipe, id, "the workshop's recipe changed");
        Log(sim, LogLevel.Info, $"{building} now makes {recipe.Id}{lostText}");
    }

    /// <summary>
    /// After a load (27.10.2026, ADR 0007 «Рецепт, который данные перенесли в другое здание»): a workshop whose saved recipe
    /// belongs to another building type now (the data moved it, like the bow from the sawmill to the forge) switches to
    /// the main recipe of its type exactly like <see cref="OrderRecipe"/>: the order is cleared, the buffered inputs go
    /// back to the storages (then the hero's backpack; what fits nowhere is lost), the craft jobs there end. Called once
    /// every component is loaded (<see cref="Restore"/> accepts such a recipe and the jobs are checked against it).
    /// </summary>
    public static void AfterLoad(Simulation sim)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        EntityId[] shops = world.Workshops.Entities.ToArray();
        foreach (EntityId building in shops)
        {
            Workshop workshop = world.Workshops.Get(building);
            BuildingDef def = Construction.DefOf(content, world.Buildings.Get(building));
            if (OwnRecipe(content, def, workshop.Recipe) is not null)
            {
                continue;
            }

            RecipeDef main = RecipeOf(content, def)!;
            string old = content.Get(workshop.Recipe).Id;
            string lostText = SwitchRecipe(sim, world, building, workshop, main, ItemId(content, main.Id), $"{old} is no recipe of {def.Id} any more");
            Log(sim, LogLevel.Warning, $"{building} made {old}, which {def.Id} no longer makes: now makes {main.Id}{lostText}");
        }
    }

    // The workshop runs `recipe` with no order and an empty buffer; the old buffer goes to the storages, the craft jobs end.
    // Returns "; lost …" for what fit nowhere, or an empty string.
    private static string SwitchRecipe(Simulation sim, GameWorld world, EntityId building, Workshop workshop, RecipeDef recipe, DefId id, string why)
    {
        var returned = new List<ItemAmountDef>();
        Buildings.BuildingRules.AddSlots(sim, returned, workshop.Buffer);
        world.Workshops.Get(building) = new Workshop(id, 0, 0, BufferFor(sim.Content, recipe));
        List<ItemAmountDef> lost = Buildings.BuildingRules.Deliver(sim, returned);
        Jobs.JobRules.EndCraftAt(sim, world, building, why);
        return lost.Count == 0 ? string.Empty : "; lost " + string.Join(", ", lost.Select(l => $"{l.Count} {l.Item}"));
    }

    // The recipe of the type of `def` with the id `recipe`, or null when the type has no such recipe.
    private static RecipeDef? OwnRecipe(ContentCatalog content, BuildingDef def, DefId recipe) =>
        content.RecipesOf(def.Id).FirstOrDefault(r => content.TryGetId(r.Id, out DefId id) && id == recipe);

    /// <summary>The craft speed of the current level of <paramref name="building"/> (<see cref="WorkDef.CraftSpeedPercent"/>, 25.10.2026).</summary>
    /// <exception cref="InvalidOperationException">The level has no craft work (the content check makes sure every craft level has a speed).</exception>
    public static int SpeedPercentOf(ContentCatalog content, Building building) =>
        Construction.LevelOf(content, building).Work is { IsCraft: true, CraftSpeedPercent: { } percent }
            ? percent
            : throw new InvalidOperationException($"Building {building.Def} has no craft work at level {building.Level}.");

    /// <summary>
    /// A worker's speed (thousandths, its skill speed for the recipe) at a workshop level of <paramref name="percent"/>
    /// craft speed: <c>speed × percent / 100</c>, rounded down, at least 1. Integers only, so a cycle at level 2 (150) of a
    /// worker at 1000 runs 1500 a tick and takes two thirds of the ticks.
    /// </summary>
    public static int SpeedPermille(int workerSpeedPermille, int percent) =>
        (int)Math.Clamp((long)workerSpeedPermille * percent / PercentOfBase, 1, int.MaxValue);

    /// <summary>
    /// Cycles the order of <paramref name="workshop"/> still asks for: <see cref="int.MaxValue"/> for an unlimited order and for a
    /// «держать N» (iteration 2: the stock caps it, <see cref="WorkshopKeepState.CyclesWanted"/>, like the stock limit caps both).
    /// </summary>
    public static int CyclesLeft(Workshop workshop) => workshop.IsUnlimited || workshop.IsKeeping ? int.MaxValue : workshop.Remaining;

    /// <summary>The main recipe of the workshop type of <paramref name="def"/> (a new workshop starts with it), or null when the type has no craft work.</summary>
    public static RecipeDef? RecipeOf(ContentCatalog content, BuildingDef def) =>
        def.Levels[0].Work is { IsCraft: true } ? content.RecipeOf(def.Id) : null;

    /// <summary>
    /// An empty buffer for <paramref name="recipe"/>: for every input the stacks that hold <see cref="BufferSets"/> times
    /// its count (by the item's stack size), so the buffer always has room for the next set while one is worked.
    /// </summary>
    public static Inventory BufferFor(ContentCatalog content, RecipeDef recipe)
    {
        int stacks = 0;
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            int stackSize = content.Get<ItemDef>(ItemId(content, input.Item)).StackSize;
            stacks += ((BufferSets * input.Count) + stackSize - 1) / stackSize;
        }

        return Inventory.Create(stacks, 0);
    }

    /// <summary>True when <paramref name="buffer"/> holds <paramref name="sets"/> full input sets of <paramref name="recipe"/>.</summary>
    public static bool HasInputSets(ContentCatalog content, RecipeDef recipe, Inventory buffer, int sets)
    {
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (buffer.Count(ItemId(content, input.Item)) < (long)sets * input.Count)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The first input of <paramref name="recipe"/> (in recipe order) of which the buffer plus the inputs already on their
    /// way (<paramref name="incoming"/>, aligned with <see cref="RecipeDef.Inputs"/>) hold less than <paramref name="sets"/>
    /// sets, with how many are missing; false when nothing is missing.
    /// </summary>
    public static bool TryFindMissingInput(ContentCatalog content, RecipeDef recipe, Inventory buffer, int sets, ReadOnlySpan<int> incoming,
        out DefId item, out int missing)
    {
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            item = ItemId(content, recipe.Inputs[i].Item);
            long lacking = ((long)sets * recipe.Inputs[i].Count) - buffer.Count(item) - incoming[i];
            if (lacking > 0)
            {
                missing = (int)lacking;
                return true;
            }
        }

        item = default;
        missing = 0;
        return false;
    }

    /// <summary>The index of <paramref name="item"/> in <see cref="RecipeDef.Inputs"/>, or -1 when it is no input.</summary>
    public static int InputIndex(ContentCatalog content, RecipeDef recipe, DefId item)
    {
        for (int i = 0; i < recipe.Inputs.Count; i++)
        {
            if (ItemId(content, recipe.Inputs[i].Item) == item)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The item made by <paramref name="recipe"/> (its one output).</summary>
    public static DefId OutputOf(ContentCatalog content, RecipeDef recipe) => ItemId(content, recipe.Output.Item);

    /// <summary>
    /// Takes one input set of <paramref name="recipe"/> out of the buffer of <paramref name="workshop"/> (a finished cycle)
    /// and counts it as <see cref="LedgerFlow.Consumed"/>; a limited order counts down. The caller made sure the set is there.
    /// </summary>
    public static void ConsumeSet(Simulation sim, EntityId workshop, RecipeDef recipe)
    {
        ref Workshop shop = ref sim.World!.Workshops.Get(workshop);
        Inventory buffer = shop.Buffer;
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            DefId item = ItemId(sim.Content, input.Item);
            buffer = buffer.Remove(item, input.Count, out int removed);
            sim.World.Ledger.Add(LedgerFlow.Consumed, item, removed);
        }

        shop = shop with { Buffer = buffer, Remaining = shop.IsUnlimited ? Workshop.Unlimited : Math.Max(0, shop.Remaining - 1) };
    }

    /// <summary>Puts up to <paramref name="count"/> <paramref name="item"/> into the buffer of <paramref name="workshop"/>; returns how many went in.</summary>
    public static int AddInput(Simulation sim, EntityId workshop, DefId item, int count)
    {
        ref Workshop shop = ref sim.World!.Workshops.Get(workshop);
        shop = shop with { Buffer = shop.Buffer.Add(item, count, sim.Content.Get<ItemDef>(item).StackSize, out int added) };
        return added;
    }

    /// <summary>True when <paramref name="item"/> is an input of <paramref name="recipe"/>.</summary>
    public static bool IsInput(ContentCatalog content, RecipeDef recipe, DefId item) => InputIndex(content, recipe, item) >= 0;

    /// <summary>
    /// The component of a workshop whose construction just completed (buffered: played back after the construction
    /// system); nothing for a building without craft work or one that already has its component (an upgrade, a move).
    /// Iteration 2 (В5, ONB-010): it starts with «держать N» (<see cref="StartingKeep"/>).
    /// </summary>
    public static void OnCompleted(Simulation sim, GameWorld world, EntityId entity, BuildingDef def)
    {
        if (world.Workshops.Has(entity) || RecipeOf(sim.Content, def) is not { } recipe)
        {
            return;
        }

        int keep = WorkshopKeepState.StartingKeep(sim, def);
        Workshop shop = keep == Workshop.Unlimited
            ? new Workshop(ItemId(sim.Content, recipe.Id), Workshop.Unlimited, Workshop.Unlimited, BufferFor(sim.Content, recipe))
            : new Workshop(ItemId(sim.Content, recipe.Id), 0, 0, BufferFor(sim.Content, recipe), keep);
        sim.Buffer.Add(entity, shop);
    }

    /// <summary>
    /// The component of a workshop a faction settlement puts on the map finished (slice 1d): added at once, without an order;
    /// nothing for a building without craft work. Nobody works there (only the player's settlement has workers).
    /// </summary>
    internal static void AddFinished(Simulation sim, GameWorld world, EntityId entity, BuildingDef def)
    {
        if (!world.Workshops.Has(entity) && RecipeOf(sim.Content, def) is { } recipe)
        {
            world.Workshops.Add(entity, new Workshop(ItemId(sim.Content, recipe.Id), 0, 0, BufferFor(sim.Content, recipe)));
        }
    }

    /// <summary>
    /// Loads the saved workshops after the buildings, validating them against the content and the buildings. A recipe of
    /// another building type (the data moved it there since the save) is accepted as saved; <see cref="AfterLoad"/>
    /// switches it to the main recipe once the jobs are loaded.
    /// </summary>
    /// <exception cref="ArgumentException">A workshop is inconsistent, or a finished workshop building has none.</exception>
    public static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        foreach (ComponentEntry<Workshop> entry in state.Workshops)
        {
            Workshop w = entry.Value;
            if (!world.Buildings.TryGet(entry.Entity, out Building building) || building.State == BuildingState.Constructing
                || RecipeOf(content, Construction.DefOf(content, building)) is null
                || (OwnRecipe(content, Construction.DefOf(content, building), w.Recipe)
                    ?? content.Recipes.FirstOrDefault(r => content.TryGetId(r.Id, out DefId id) && id == w.Recipe)) is not { } recipe
                || !IsOrderValid(w) || !IsBufferValid(content, recipe, w.Buffer))
            {
                throw new ArgumentException($"Workshop of {entry.Entity} is invalid: {w}.", nameof(state));
            }

            world.Workshops.Add(entry.Entity, w);
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].State != BuildingState.Constructing && RecipeOf(content, Construction.DefOf(content, buildings[i])) is not null
                && !world.Workshops.Has(owners[i]))
            {
                throw new ArgumentException($"Workshop building {owners[i]} has no workshop component.", nameof(state));
            }
        }
    }

    // An unlimited order (both Unlimited), or 0 <= remaining <= ordered; a keep (iteration 2) is 0, or above 0 without an order.
    private static bool IsOrderValid(Workshop w) =>
        (w.IsUnlimited ? w.Remaining == Workshop.Unlimited : w.Ordered >= 0 && w.Remaining >= 0 && w.Remaining <= w.Ordered)
        && w.Keep >= 0 && (w.Keep == 0 || (w.Ordered == 0 && w.Remaining == 0));

    // The buffer has the recipe's stacks, no equipment, and holds only the recipe's inputs.
    private static bool IsBufferValid(ContentCatalog content, RecipeDef recipe, Inventory buffer)
    {
        if (buffer.Backpack.Count != BufferFor(content, recipe).Backpack.Count || buffer.Equipment.Count != 0)
        {
            return false;
        }

        foreach (ItemSlot slot in buffer.Backpack)
        {
            if (!slot.IsEmpty && !IsInput(content, recipe, slot.Item))
            {
                return false;
            }
        }

        return true;
    }

    private static DefId ItemId(ContentCatalog content, string id) =>
        content.TryGetId(id, out DefId item) ? item : throw new InvalidOperationException($"'{id}' is not in the content.");

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, EconomyRules.LogCategory, "{message}", LogField.Of("message", message));
}
