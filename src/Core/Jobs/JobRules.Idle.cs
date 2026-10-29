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
    /// Why the storages keep the own work of <paramref name="entity"/> from it (read-only, for <see cref="JobBoard.IdleRefusal"/>):
    /// the refusal every item of that work meets (<see cref="Storages.RefusalOf"/>, or <see cref="StorageRefusal.GatherDisabled"/>
    /// for a gathered item the player switched off), the worst first (switched off, full, then filtered, then no storage), or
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

    // Like Fold for a gathered, farmed or mined item: switched off by the player (P-77) it is refused for that reason first.
    private static bool FoldGathered(Simulation sim, GameWorld world, EntityId entity, Resident resident, DefId item, ref StorageRefusal worst)
    {
        if (GatherToggles.IsEnabled(world, item))
        {
            return Fold(sim, item, DeliveryScope(sim, world, entity, resident, item), ref worst);
        }

        worst = Rank(StorageRefusal.GatherDisabled) > Rank(worst) ? StorageRefusal.GatherDisabled : worst;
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
        StorageRefusal.GatherDisabled => 4,
        StorageRefusal.Full or StorageRefusal.OutpostFull => 3,
        StorageRefusal.Filtered => 2,
        StorageRefusal.NoStorage => 1,
        _ => 0,
    };
}
