using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

internal static partial class JobRules
{
    /// <summary>
    /// Why the own work of an idle <paramref name="resident"/> has no place for it (read-only, for <see cref="JobBoard.IdleReasonOf"/>,
    /// wave 1a UI-016): for the building work of its own work types (fields, mines, workshops), none of that kind stands
    /// (<see cref="IdleCause.NoWorkplace"/>), every one is full (<see cref="IdleCause.WorkplacesFull"/>), or no workshop it may run
    /// has an order (<see cref="IdleCause.NoOrder"/>); the first such reason in work type order, or none (gathering work, or a
    /// place exists and it only waits for its next look).
    /// </summary>
    internal static IdleReason IdleReasonOf(Simulation sim, GameWorld world, EntityId entity, Resident resident)
    {
        // Wave 1b: a laborer has no trade of its own (it waits for hands work); a trade whose stock reached its limit rests.
        if (Residents.Wants.IsLaborer(sim.Content, resident.Profession))
        {
            return new IdleReason(IdleCause.NoHandsWork, JobKind.None);
        }

        if (LimitOfOwnWork(sim, world, resident) is { } limited)
        {
            return limited;
        }

        EntityId assigned = WorkCrews.WorkplaceOf(world, entity);
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            if (kind is not (JobKind.Farm or JobKind.Mine or JobKind.Craft) || resident.Priorities.Get(kind) != 1 || assigned != EntityId.None)
            {
                continue;
            }

            int places = 0;
            int free = 0;
            int ordered = 0;
            ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
            Span<Building> buildings = world.Buildings.Values;
            for (int i = 0; i < owners.Length; i++)
            {
                Building building = buildings[i];
                if (building.State != BuildingState.Active || building.Settlement != Building.PlayerSettlement
                    || !WorkCrews.TryGetWork(sim.Content, building, out JobKind work, out int slots) || work != kind)
                {
                    continue;
                }

                places++;
                free += Math.Max(0, slots - WorkCrews.Of(world, owners[i]).Count);
                if (kind == JobKind.Craft && TryGetWorkshop(sim, world, owners[i], out _, out _, out Workshop shop, out RecipeDef? recipe)
                    && WorkshopRules.CyclesLeft(shop) > 0 && MayCraft(sim, resident, recipe))
                {
                    ordered++;
                }
            }

            IdleCause cause = places == 0 ? IdleCause.NoWorkplace : free == 0 ? IdleCause.WorkplacesFull
                : kind == JobKind.Craft && ordered == 0 ? IdleCause.NoOrder : IdleCause.None;
            if (cause != IdleCause.None)
            {
                return new IdleReason(cause, kind);
            }
        }

        return default;
    }

    // The first own work type (priority 1, in type order) whose items all reached their stock limit (gathering: its item; a field
    // or a mine: the items of the active ones), with the limit; null when some own work is still wanted or yields nothing now.
    private static IdleReason? LimitOfOwnWork(Simulation sim, GameWorld world, Resident resident)
    {
        IdleReason? found = null;
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            if (resident.Priorities.Get(kind) != 1 || kind is JobKind.Train or JobKind.Plant)
            {
                continue;
            }

            var items = new List<DefId>();
            if (kind == JobKind.Craft)
            {
                // Wave 1b (CTRL-022): the products of the ordered workshops the resident may run.
                foreach (EntityId owner in world.Buildings.Entities)
                {
                    if (TryGetWorkshop(sim, world, owner, out _, out _, out Workshop shop, out RecipeDef? recipe)
                        && WorkshopRules.CyclesLeft(shop) > 0 && MayCraft(sim, resident, recipe) && recipe is not null)
                    {
                        items.Add(WorkshopRules.OutputOf(sim.Content, recipe));
                    }
                }
            }
            else if (JobKinds.IsGathering(kind))
            {
                items.Add(ItemId(sim.Content, GatherDefOf(sim, kind).Item));
            }
            else
            {
                ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
                for (int i = 0; i < owners.Length; i++)
                {
                    if (TryGetWorkplace(sim, world, owners[i], kind, out Building building, out WorkDef? work) && TryCycleOf(sim, world, building, work, out FieldCycle cycle))
                    {
                        items.Add(cycle.Item);
                    }
                }
            }

            foreach (DefId item in items)
            {
                if (StockLimits.IsWanted(sim, item))
                {
                    return null;
                }
            }

            if (items.Count > 0 && found is null)
            {
                found = new IdleReason(IdleCause.LimitReached, kind, StockLimits.IndexOf(sim.Content, items[0]));
            }
        }

        return found;
    }

    /// <summary>
    /// Why the storages keep the own work of <paramref name="entity"/> from it (read-only, for <see cref="JobBoard.IdleRefusal"/>):
    /// the refusal every item of that work meets (<see cref="Storages.RefusalOf"/>, or <see cref="StorageRefusal.LimitReached"/>
    /// for a gathered item whose stock reached its limit), the worst first (limit, full, then filtered, then no storage), or
    /// <see cref="StorageRefusal.None"/> when some item of it has room or its work yields nothing.
    /// </summary>
    /// <remarks>
    /// The own work is the work types the resident does first (priority 1, its profession's by default) and the work of
    /// the building it is assigned to. Items: the gathered item of a gathering type; the items of the active fields and
    /// mines with something left (farm, mine); the products of the workshops with an order the resident may run (craft).
    /// Planting yields nothing, so a lumberjack counts by its wood. Every job start already refuses work whose item no
    /// storage takes (TryStartGather, TryStartCycleWork, TryStartCraft); this names that reason.
    /// </remarks>
    internal static StorageRefusal OwnWorkRefusal(Simulation sim, GameWorld world, EntityId entity, Resident resident)
    {
        JobKind assigned = JobKind.None;
        if (WorkCrews.WorkplaceOf(world, entity) is var workplace && workplace != EntityId.None && world.Buildings.TryGet(workplace, out Building at))
        {
            WorkCrews.TryGetWork(sim.Content, at, out assigned, out _);
        }

        // An outpost's miner counts the storages on the outpost's land only (27.10.2026, 29.10.2026): full ones mean it waits for the haulers.
        StorageRefusal worst = StorageRefusal.None;
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            if (resident.Priorities.Get(kind) != 1 && kind != assigned)
            {
                continue;
            }

            if (JobKinds.IsGathering(kind))
            {
                if (!FoldGathered(sim, world, entity, resident, ItemId(sim.Content, GatherDefOf(sim, kind).Item), ref worst))
                {
                    return StorageRefusal.None;
                }
            }
            else if (kind is JobKind.Farm or JobKind.Mine)
            {
                ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
                for (int i = 0; i < owners.Length; i++)
                {
                    if (TryGetWorkplace(sim, world, owners[i], kind, out Building building, out WorkDef? work)
                        && TryCycleOf(sim, world, building, work, out FieldCycle cycle) && !FoldGathered(sim, world, entity, resident, cycle.Item, ref worst))
                    {
                        return StorageRefusal.None;
                    }
                }
            }
            else if (kind == JobKind.Craft)
            {
                ReadOnlySpan<EntityId> shops = world.Workshops.Entities;
                for (int i = 0; i < shops.Length; i++)
                {
                    if (TryGetWorkshop(sim, world, shops[i], out _, out _, out Workshop shop, out RecipeDef? recipe)
                        && WorkshopRules.CyclesLeft(shop) > 0 && MayCraft(sim, resident, recipe)
                        && !Fold(sim, WorkshopRules.OutputOf(sim.Content, recipe), StorageScope.Main, ref worst))
                    {
                        return StorageRefusal.None;
                    }
                }
            }
        }

        return worst;
    }

    // Like Fold for a gathered, farmed or mined item: one whose stock reached its limit (wave 1b) is refused for that reason first.
    private static bool FoldGathered(Simulation sim, GameWorld world, EntityId entity, Resident resident, DefId item, ref StorageRefusal worst)
    {
        if (StockLimits.IsWanted(sim, item))
        {
            return Fold(sim, item, DeliveryScope(sim, world, entity, resident, item), ref worst);
        }

        worst = Rank(StorageRefusal.LimitReached) > Rank(worst) ? StorageRefusal.LimitReached : worst;
        return true;
    }

    // Folds the refusal of `item` into `worst` (full before filtered before no storage); false when a storage has room for
    // it. On an outpost's land a full storage is "the outpost is full".
    private static bool Fold(Simulation sim, DefId item, StorageScope scope, ref StorageRefusal worst)
    {
        StorageRefusal refusal = Storages.RefusalOf(sim, item, scope);
        if (refusal == StorageRefusal.None)
        {
            return false;
        }

        if (scope.Within is not null && refusal == StorageRefusal.Full)
        {
            refusal = StorageRefusal.OutpostFull;
        }

        worst = Rank(refusal) > Rank(worst) ? refusal : worst;
        return true;
    }

    private static int Rank(StorageRefusal refusal) => refusal switch
    {
        StorageRefusal.LimitReached => 4,
        StorageRefusal.Full or StorageRefusal.OutpostFull => 3,
        StorageRefusal.Filtered => 2,
        StorageRefusal.NoStorage => 1,
        _ => 0,
    };
}
