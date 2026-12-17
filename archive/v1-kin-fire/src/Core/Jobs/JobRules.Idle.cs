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
    /// Why an idle <paramref name="resident"/> with empty hands does not do its own work (read-only, for <see cref="JobBoard.IdleReasonOf"/>,
    /// wave 1a UI-016): a laborer has no trade of its own (<see cref="IdleCause.NoHandsWork"/>); the stock of everything its
    /// trade brings in reached its limit (<see cref="IdleCause.LimitReached"/>); no storage it delivers to has room for it
    /// (<see cref="IdleCause.StoragesFull"/>, or <see cref="IdleCause.OutpostFull"/> on an outpost's land; step 2 wave 2.3г); for
    /// the building work of its own work types (fields, mines, workshops), none of that kind stands (<see cref="IdleCause.NoWorkplace"/>)
    /// or every one is full (<see cref="IdleCause.WorkplacesFull"/>); the first such reason, or none (gathering work, or a place
    /// exists and it only waits for its next look).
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

        if (RoomOfOwnWork(sim, world, entity, resident) is { } full)
        {
            return full;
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
            }

            IdleCause cause = places == 0 ? IdleCause.NoWorkplace : free == 0 ? IdleCause.WorkplacesFull : IdleCause.None;
            if (cause != IdleCause.None)
            {
                return new IdleReason(cause, kind);
            }
        }

        return default;
    }

    /// <summary>
    /// Why an idle <paramref name="resident"/> still holds its load (read-only, for <see cref="JobBoard.IdleReasonOf"/>): no
    /// storage it delivers to (<see cref="DeliveryScope"/>) has room (<see cref="IdleCause.StoragesFull"/>, on an outpost's land
    /// <see cref="IdleCause.OutpostFull"/>: it waits for the outpost's cart); none when one has room (it only waits for its next look).
    /// </summary>
    internal static IdleReason LoadReasonOf(Simulation sim, GameWorld world, EntityId entity, Resident resident, ResidentJob job)
    {
        StorageScope scope = DeliveryScope(sim, world, entity, resident, job.CarryItem);
        return Storages.HasRoom(sim, scope) ? default : new IdleReason(scope.Within is null ? IdleCause.StoragesFull : IdleCause.OutpostFull, JobKind.None);
    }

    // The first own work type (priority 1, in type order) whose items all reached their stock limit (gathering: its item; a field
    // or a mine: the items of the active ones), with the limit; null when some own work is still wanted or yields nothing now.
    private static IdleReason? LimitOfOwnWork(Simulation sim, GameWorld world, Resident resident)
    {
        IdleReason? found = null;
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            if (resident.Priorities.Get(kind) != 1 || kind is JobKind.Service or JobKind.Plant)
            {
                continue;
            }

            var items = new List<DefId>();
            if (kind == JobKind.Craft)
            {
                // Wave 1b (CTRL-022): the products of the workshops the resident may run.
                foreach (EntityId owner in world.Buildings.Entities)
                {
                    if (TryGetWorkshop(sim, world, owner, out _, out _, out _, out RecipeDef? recipe) && MayCraft(sim, resident, recipe) && recipe is not null)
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

    // Step 2 wave 2.3г: the own work waits for room when every item of it that is still wanted finds no room in the storages it goes
    // to (an outpost's miner: the storages on the outpost's land; a workshop's product: the main storages). The own work is the work
    // types the resident does first (priority 1, its profession's by default) and the work of the building it is assigned to; its
    // items: the gathered item of a gathering type, the items of the active fields and mines with something left, the products below
    // their hold of the workshops the resident may run. Every job start already refuses work whose item finds no room
    // (TryStartGather, TryStartCycleWork, TryStartCraft); this names that reason. Null when some item has room or nothing is wanted.
    private static IdleReason? RoomOfOwnWork(Simulation sim, GameWorld world, EntityId entity, Resident resident)
    {
        JobKind assigned = JobKind.None;
        if (WorkCrews.WorkplaceOf(world, entity) is var workplace && workplace != EntityId.None && world.Buildings.TryGet(workplace, out Building at))
        {
            WorkCrews.TryGetWork(sim.Content, at, out assigned, out _);
        }

        bool waits = false;
        bool outpost = false;
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            if (resident.Priorities.Get(kind) != 1 && kind != assigned)
            {
                continue;
            }

            foreach ((DefId item, StorageScope scope) in OwnWorkItems(sim, world, entity, resident, kind))
            {
                if (Storages.HasRoom(sim, scope))
                {
                    return null;
                }

                waits = true;
                outpost |= scope.Within is not null;
            }
        }

        return waits ? new IdleReason(outpost ? IdleCause.OutpostFull : IdleCause.StoragesFull, JobKind.None) : null;
    }

    // The items of one own work type that are still wanted, with the storages each goes to.
    private static IEnumerable<(DefId Item, StorageScope Scope)> OwnWorkItems(Simulation sim, GameWorld world, EntityId entity, Resident resident, JobKind kind)
    {
        if (JobKinds.IsGathering(kind))
        {
            DefId item = ItemId(sim.Content, GatherDefOf(sim, kind).Item);
            if (StockLimits.IsWanted(sim, item))
            {
                yield return (item, DeliveryScope(sim, world, entity, resident, item));
            }
        }
        else if (kind is JobKind.Farm or JobKind.Mine)
        {
            EntityId[] owners = world.Buildings.Entities.ToArray();
            foreach (EntityId owner in owners)
            {
                if (TryGetWorkplace(sim, world, owner, kind, out Building building, out WorkDef? work) && TryCycleOf(sim, world, building, work, out FieldCycle cycle)
                    && StockLimits.IsWanted(sim, cycle.Item))
                {
                    yield return (cycle.Item, DeliveryScope(sim, world, entity, resident, cycle.Item));
                }
            }
        }
        else if (kind == JobKind.Craft)
        {
            EntityId[] shops = world.Workshops.Entities.ToArray();
            foreach (EntityId shop in shops)
            {
                if (TryGetWorkshop(sim, world, shop, out _, out _, out _, out RecipeDef? recipe) && WorkshopRules.CyclesWanted(sim, recipe) > 0 && MayCraft(sim, resident, recipe))
                {
                    yield return (WorkshopRules.OutputOf(sim.Content, recipe), StorageScope.Main);
                }
            }
        }
    }
}
