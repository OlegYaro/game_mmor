using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The soldiers' haul <see cref="JobKind.Haul"/> (27.10.2026, ADR 0014 «Аванпост: вывоз», save format v16): an outpost's
/// stock is carried to the main storages by the soldiers of its garrison and by the barracks soldiers the player sends
/// (<see cref="SendHaulersCommand"/>, <see cref="Resident.HaulFor"/>).
/// </summary>
/// <remarks>
/// <para>A hauler looks at the outpost's stock: the item with the most of it that nobody has planned to take
/// (<see cref="Storages.AvailableFrom"/>; ties to the lower item id), at least one full load
/// (<see cref="EconomyBalanceDef.CarryCapacity"/>) for a garrison soldier, any amount for a sent one (it empties the outpost).
/// It needs a main storage with room for the item (<see cref="StorageScope.Main"/>, the nearest to the outpost). It reserves
/// the stock on the outpost (<see cref="ReservationLayer.Stock"/>) and the room on the storage
/// (<see cref="ReservationLayer.Storage"/>), walks to the outpost (<see cref="JobPhase.ToSource"/>), takes what is still there
/// into its hands, releases the stock reservation and carries the load to the storage (<see cref="JobPhase.ToStorage"/>),
/// where the job ends like a delivery; then it looks again. A garrison soldier without a load to haul drills at the outpost; a
/// sent soldier whose outpost holds nothing (or whose load no main storage takes) loses its assignment and drills at its
/// barracks again (the barracks' crew keeps it meanwhile: the residents window shows it hauling).</para>
/// <para>The haul comes before the drill and holds no priority (it is no board job). The alarm ends it like any job
/// (<see cref="HoldForCombat"/>): the load stays with the soldier, who delivers it to a main storage afterwards and hauls on.
/// A soldier taken off its post or sent home with a load in its hands delivers it first.</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>The outpost <paramref name="entity"/> hauls for: the one it was sent to, else the outpost of its garrison crew; <see cref="EntityId.None"/> otherwise.</summary>
    internal static EntityId HaulOutpostOf(Simulation sim, GameWorld world, EntityId entity, Resident resident)
    {
        if (resident.HaulFor != EntityId.None)
        {
            return resident.HaulFor;
        }

        EntityId crew = WorkCrews.WorkplaceOf(world, entity);
        return crew != EntityId.None && TryGetOutpost(sim, world, crew, out _) ? crew : EntityId.None;
    }

    /// <summary>
    /// The storages <paramref name="entity"/> delivers a load to (27.10.2026): a soldier the main storages, a resident of an
    /// outpost (<see cref="Outposts.HomeOf"/>) the storages on the outpost's land (it waits when they are full, for the
    /// haulers), anybody else every storage.
    /// </summary>
    internal static StorageScope DeliveryScope(Simulation sim, GameWorld world, EntityId entity, Resident resident)
    {
        if (WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)))
        {
            return StorageScope.Main;
        }

        return Outposts.HomeOf(sim, world, entity, out Territory disc) != EntityId.None ? StorageScope.In(disc, Construction.GetTerritory(sim)) : StorageScope.Any;
    }

    // The load a haul for `outpost` would take now, for `resident`: the item with the most free stock (at least one full
    // load for a garrison soldier, anything for a sent one), how much of it, and the main storage with room nearest to the
    // outpost; false when there is nothing to haul or nowhere to put it.
    private static bool TryPlanHaul(Simulation sim, GameWorld world, EntityId entity, Resident resident, EntityId outpost, out DefId item, out int amount,
        out EntityId main, out int room)
    {
        (item, amount, main, room) = (default, 0, EntityId.None, 0);
        if (outpost == EntityId.None || !Storages.IsAvailableStorage(sim, outpost))
        {
            return false;
        }

        int capacity = sim.Content.Economy.CarryCapacity;
        int minLoad = resident.HaulFor != EntityId.None ? 1 : capacity;
        int bestFree = 0;
        foreach (ItemSlot slot in world.Inventories.Get(outpost).Backpack)
        {
            if (slot.IsEmpty || slot.Item == item)
            {
                continue;
            }

            int free = Storages.AvailableFrom(sim, outpost, slot.Item);
            if (free >= minLoad && (free > bestFree || (free == bestFree && slot.Item.Value < item.Value)))
            {
                (item, bestFree) = (slot.Item, free);
            }
        }

        if (item == default)
        {
            return false;
        }

        Building o = world.Buildings.Get(outpost);
        main = Storages.FindNearest(sim, o.X, o.Y, item, entity, StorageScope.Main, out room);
        amount = Math.Min(Math.Min(bestFree, capacity), room);
        return main != EntityId.None && amount > 0;
    }

    // True when a drilling soldier should turn to hauling (checked once in a think interval, so a garrison does not scan the
    // stock every tick): it serves or hauls for an outpost that holds a load for it and a main storage would take it.
    private static bool HasHaulWork(Simulation sim, GameWorld world, EntityId entity, Resident resident) =>
        sim.Tick % sim.Content.Economy.ThinkIntervalTicks == 0
        && TryPlanHaul(sim, world, entity, resident, HaulOutpostOf(sim, world, entity, resident), out _, out _, out _, out _);

    // Starts a haul for the outpost the soldier serves or was sent to (see the class remarks); false when there is nothing
    // to haul, no main storage takes it, or the outpost cannot be reached (banned for the cooldown then).
    private static bool TryStartHaul(Simulation sim, GameWorld world, EntityId entity, Resident resident, ref ResidentJob job)
    {
        EntityId outpost = HaulOutpostOf(sim, world, entity, resident);
        ReservationTarget take = ReservationTarget.OfBuilding(ReservationLayer.Stock, outpost);
        if (!TryPlanHaul(sim, world, entity, resident, outpost, out DefId best, out int amount, out EntityId main, out int room)
            || world.Reservations.IsBanned(entity, take, sim.Tick))
        {
            return false;
        }

        ReservationTarget into = ReservationTarget.OfBuilding(ReservationLayer.Storage, main);
        ReservationRequest[] requests =
        [
            new ReservationRequest(take, best, amount, world.Reservations.AmountReserved(take) + amount),
            new ReservationRequest(into, best, amount, world.Reservations.AmountReserved(into) + room),
        ];
        if (!world.Reservations.TryReserveAll(entity, requests))
        {
            return false;
        }

        if (!TryPlanTo(sim, world, entity, outpost, out int goal))
        {
            world.Reservations.ReleaseAll(entity);
            world.Reservations.Ban(entity, take, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        job = job with { Kind = JobKind.Haul, Phase = JobPhase.ToSource, Building = outpost, TargetTile = -1, Storage = main, GoalTile = goal, WorkLeft = 0 };
        return true;
    }

    // At the outpost: the reserved stock (what is still there, at most a load) comes into the soldier's hands, the stock
    // reservation goes, and it walks to the main storage it reserved room at.
    private static void TakeHaulLoad(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        ReservationTarget take = ReservationTarget.OfBuilding(ReservationLayer.Stock, job.Building);
        if (!world.Reservations.TryGet(entity, take, out Reservation reserved))
        {
            End(sim, world, entity, ref job, "its stock reservation is gone");
            return;
        }

        int taken = Storages.Withdraw(sim, job.Building, reserved.Item, Math.Min(reserved.Amount, sim.Content.Economy.CarryCapacity));
        world.Reservations.Release(entity, take);
        if (taken == 0)
        {
            End(sim, world, entity, ref job, "the outpost holds nothing to haul");
            return;
        }

        job = job with { CarryItem = reserved.Item, CarryCount = taken };
        if (!TryPlanTo(sim, world, entity, job.Storage, out int goal))
        {
            // The load stays with the soldier: it delivers it to a main storage it can reach.
            Fail(sim, world, entity, ref job, ReservationTarget.OfBuilding(ReservationLayer.Storage, job.Storage));
            return;
        }

        job = job with { Phase = JobPhase.ToStorage, GoalTile = goal };
        if (sim.Log.IsEnabled(LogLevel.Debug))
        {
            Log(sim, LogLevel.Debug, $"{entity} hauls {taken} {sim.Content.Get(reserved.Item).Id} from outpost {job.Building} to storage {job.Storage}");
        }
    }

    // A sent soldier whose outpost holds nothing it can haul (or whose loads no main storage takes) is done: it drills at its
    // barracks again.
    private static void EndHaulAssignment(Simulation sim, GameWorld world, EntityId entity)
    {
        ref Resident resident = ref world.Residents.Get(entity);
        Log(sim, LogLevel.Info, $"{entity} is done hauling for outpost {resident.HaulFor}; it goes back to its barracks");
        resident = resident with { HaulFor = EntityId.None };
    }

    // True while the haul of `entity` may go on: it still serves or hauls for the outpost (a load on its way is delivered anyway).
    private static bool IsHaulValid(Simulation sim, GameWorld world, EntityId entity, ResidentJob job) =>
        job.Phase == JobPhase.ToStorage || HaulOutpostOf(sim, world, entity, world.Residents.Get(entity)) == job.Building;

    // The shape of a saved haul: a soldier walking to an outpost of the player with empty hands, or from it to a storage with a load.
    private static bool IsHaulShapeValid(Simulation sim, GameWorld world, ResidentJob job, Resident resident) =>
        job.Phase switch
        {
            JobPhase.ToSource => job.CarryCount == 0,
            JobPhase.ToStorage => job.CarryCount > 0,
            _ => false,
        }
        && job.TargetTile == -1 && TryGetOutpost(sim, world, job.Building, out _) && WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession));
}
