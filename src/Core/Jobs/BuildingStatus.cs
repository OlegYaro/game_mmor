using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;

namespace Core.Jobs;

/// <summary>What the status line of a building says (wave 1b, plan §2.B п. 6: "Waits: no stone"). Presentation only.</summary>
public enum BuildingStatusKind : byte
{
    /// <summary>Nothing to say: it works, or it is no building with work.</summary>
    None = 0,

    /// <summary>Being built or upgraded; <see cref="BuildingStatus.Count"/> laborers help.</summary>
    Building = 1,

    /// <summary>A field, mine or workshop with nobody at work and nobody assigned.</summary>
    NoWorkers = 2,

    /// <summary>A workshop whose product is below its hold waits for an input no storage holds (<see cref="BuildingStatus.Item"/>).</summary>
    WaitsForInput = 3,

    /// <summary>A mine whose vein is empty.</summary>
    VeinEmpty = 4,

    /// <summary>
    /// A field, mine or workshop whose item reached its stock limit "hold N" (<see cref="BuildingStatus.Limit"/>; a workshop of a
    /// good held at 0 is switched off this way): its workers rest.
    /// </summary>
    LimitReached = 5,

    /// <summary>A storage whose every stack is used.</summary>
    StorageFull = 6,

    /// <summary>Goods wait in a storage's yard (<see cref="BuildingStatus.Count"/>): laborers unload them when there is room.</summary>
    YardWaiting = 7,

    /// <summary>
    /// Wave 4 (SIM-009): an outpost whose garrison has no soldier and no barracks has one free: its convoy cannot leave ("needs 1
    /// guard — assign one").
    /// </summary>
    OutpostNoEscort = 8,

    /// <summary>Wave 4: an outpost without a soldier of its own; a soldier of a barracks escorts its convoy.</summary>
    OutpostBarracksEscort = 9,

    /// <summary>
    /// Wave 4 (ECO-039): a forge above the base tier without the smith at it: its weapons are of the base tier
    /// (<see cref="BuildingStatus.Count"/>).
    /// </summary>
    NoSmith = 10,
}

/// <summary>The status line of a building (<see cref="BuildingStatuses.Of"/>).</summary>
/// <param name="Kind">What it says.</param>
/// <param name="Item">The item it is about (an input that is missing), or empty.</param>
/// <param name="Count">Helpers at a site, goods in a yard; 0 otherwise.</param>
/// <param name="Limit">The stock limit index for <see cref="BuildingStatusKind.LimitReached"/>; -1 otherwise.</param>
public readonly record struct BuildingStatus(BuildingStatusKind Kind, string Item = "", int Count = 0, int Limit = -1);

/// <summary>Read-only status lines of the player's buildings for the inspector (wave 1b, UI-016, plan §2.B п. 6).</summary>
public static class BuildingStatuses
{
    /// <summary>The status of <paramref name="building"/>, the first that applies (see <see cref="BuildingStatusKind"/>).</summary>
    public static BuildingStatus Of(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement)
        {
            return default;
        }

        if (b.State is BuildingState.Constructing or BuildingState.Upgrading)
        {
            return new BuildingStatus(BuildingStatusKind.Building, Count: world.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, building)));
        }

        if (b.State != BuildingState.Active)
        {
            return default;
        }

        BuildingDef def = Construction.DefOf(sim.Content, b);
        if (Outposts.IsOutpost(def) && WorkCrews.TryGetGarrison(sim.Content, b, out _, out _) && !HasPostSoldier(world, building))
        {
            // Wave 4 (SIM-009): the convoy's rule on the building.
            return JobRules.BarracksEscortOf(sim, world, building) == EntityId.None
                ? new BuildingStatus(BuildingStatusKind.OutpostNoEscort)
                : new BuildingStatus(BuildingStatusKind.OutpostBarracksEscort);
        }

        if (Construction.IsStorage(def))
        {
            int waiting = 0;
            foreach (YardEntry entry in world.Yard)
            {
                waiting += entry.Storage == building ? entry.Count : 0;
            }

            return waiting > 0 ? new BuildingStatus(BuildingStatusKind.YardWaiting, Count: waiting)
                : Storages.IsEveryStackUsed(world, building) ? new BuildingStatus(BuildingStatusKind.StorageFull)
                : default;
        }

        if (!WorkCrews.TryGetWork(sim.Content, b, out JobKind kind, out _))
        {
            return default;
        }

        WorkDef work = Construction.LevelOf(sim.Content, b).Work!;
        if (kind == JobKind.Craft)
        {
            return CraftStatus(sim, world, building, b, def);
        }

        if (work.IsMine && Mines.VeinUnder(sim.Content, world, b).Kind == WorldGen.ResourceKind.None)
        {
            return new BuildingStatus(BuildingStatusKind.VeinEmpty);
        }

        DefId item = work.IsMine ? Mines.ItemOf(sim.Content, Mines.VeinUnder(sim.Content, world, b).Kind)
            : sim.Content.TryGetId(work.Item ?? string.Empty, out DefId field) ? field : default;
        if (item != default && !StockLimits.IsWanted(sim, item))
        {
            return new BuildingStatus(BuildingStatusKind.LimitReached, sim.Content.Get(item).Id, Limit: StockLimits.IndexOf(sim.Content, item));
        }

        return IsUnmanned(world, building) ? new BuildingStatus(BuildingStatusKind.NoWorkers) : default;
    }

    // A workshop: its product at its stock limit "hold N" (CTRL-022; the loads on their way counted), an input no main storage
    // holds (and the buffer lacks), nobody at work.
    private static BuildingStatus CraftStatus(Simulation sim, GameWorld world, EntityId building, Building b, BuildingDef def)
    {
        if (!world.Workshops.TryGet(building, out Economy.Workshop shop))
        {
            return default;
        }

        RecipeDef? recipe = sim.Content.TryGet(sim.Content.Get(shop.Recipe).Id, out RecipeDef r) ? r : WorkshopRules.RecipeOf(sim.Content, def);
        if (recipe is not null && WorkshopRules.CyclesWanted(sim, recipe) == 0)
        {
            DefId product = WorkshopRules.OutputOf(sim.Content, recipe);
            return new BuildingStatus(BuildingStatusKind.LimitReached, sim.Content.Get(product).Id, Limit: StockLimits.IndexOf(sim.Content, product));
        }

        if (recipe is not null && !WorkshopRules.HasInputSets(sim.Content, recipe, shop.Buffer, 1))
        {
            foreach (ItemAmountDef input in recipe.Inputs)
            {
                if (sim.Content.TryGetId(input.Item, out DefId id) && shop.Buffer.Count(id) < input.Count && MainStock(sim, world, id) + shop.Buffer.Count(id) < input.Count)
                {
                    return new BuildingStatus(BuildingStatusKind.WaitsForInput, input.Item);
                }
            }
        }

        if (IsUnmanned(world, building))
        {
            return new BuildingStatus(BuildingStatusKind.NoWorkers);
        }

        // Wave 4 (ECO-039): a forge above the base tier makes the base tier's weapons without the smith.
        if (sim.Content.Combat.Specialists is { } work && string.Equals(def.Id, sim.Content.Combat.ForgeBuilding, StringComparison.Ordinal)
            && b.Level > work.BaseTier && !Combat.WeaponTiers.HasSmith(sim, world, building, work))
        {
            return new BuildingStatus(BuildingStatusKind.NoSmith, work.Smith, Count: work.BaseTier);
        }

        return default;
    }

    // True when the garrison of an outpost holds a soldier who is here (not away, leaving or hiding).
    private static bool HasPostSoldier(GameWorld world, EntityId outpost)
    {
        foreach (EntityId member in WorkCrews.Of(world, outpost))
        {
            if (world.Residents.TryGet(member, out Residents.Resident resident) && resident.State is not (Residents.ResidentState.Leaving
                or Residents.ResidentState.Travelling or Residents.ResidentState.Arriving))
            {
                return true;
            }
        }

        return false;
    }

    // Items of `item` in the available main storages (where craft workers fetch their inputs).
    private static int MainStock(Simulation sim, GameWorld world, DefId item)
    {
        int count = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && StorageScope.Main.Covers(sim.Content, buildings[i]))
            {
                count += Storages.AvailableFrom(sim, owners[i], item);
            }
        }

        return count;
    }

    // Nobody holds a work slot and nobody is assigned.
    private static bool IsUnmanned(GameWorld world, EntityId building) =>
        world.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, building)) == 0 && WorkCrews.Of(world, building).Count == 0;
}
