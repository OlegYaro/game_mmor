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
/// The outpost's convoy <see cref="JobKind.Haul"/> (27.10.2026, save format v16; a convoy since 28.10.2026, ADR 0014
/// «Аванпост: вывоз»): an outpost's stock is carried to the main storages by its convoy, the soldiers of its garrison and the
/// workers of the workplaces on its land (<see cref="Outposts.OfWorkplace"/>), all together.
/// </summary>
/// <remarks>
/// <para>Members: the outpost's garrison crew and the crews of the workplaces on its land, without residents who arrive,
/// leave, shelter or defend. A convoy needs a soldier: one of its garrison or, while the garrison has none (wave 4, SIM-009,
/// owner's decision «конвой выходит с любым вооружённым жителем»), one soldier of a barracks as its escort
/// (<see cref="BarracksEscortOf"/>), who walks out, waits and carries a load with the others. Without either there is no
/// convoy (the stock fills, the "outpost full" event and the outpost's status line tell the player). Nothing about a convoy
/// is saved: it is read off its members' jobs. It is idle while no member holds a
/// haul for the outpost, gathers while a member walks to the outpost (<see cref="JobPhase.ToSource"/>) or waits there
/// (<see cref="JobPhase.Waiting"/>), and is away while members carry their loads (<see cref="JobPhase.ToStorage"/>).</para>
/// <para>An idle convoy gathers when the outpost's stock holds a full load (<see cref="EconomyBalanceDef.CarryCapacity"/>)
/// nobody has planned to take (<see cref="Storages.AvailableFrom"/>) for every member (the sum of ⌊free / capacity⌋ over its
/// items) and a main storage (<see cref="StorageScope.Main"/>) has room. A gathering convoy that is not away calls every
/// member a full load waits for: at its next look it takes a haul before any other work (its workplace's too); one with
/// another job leaves it once in a think interval (a miner with ore in hand delivers it first).</para>
/// <para>A haul takes the item with the most free stock (ties to the lower item id), reserves a load of it on the outpost
/// (<see cref="ReservationLayer.Stock"/>) and the room at the main storage nearest to the outpost
/// (<see cref="ReservationLayer.Storage"/>), walks to the outpost, takes what is still there into its hands, releases the stock
/// reservation and waits (<see cref="EconomyBalanceDef.ConvoyWaitTicks"/>). Before the residents act in a tick, the convoy
/// whose members wait leaves together, all in that tick, when no member is still expected (one walking to the outpost, or
/// one without a haul that a full load waits for), when the wait is over, or when a member is away already (a late member
/// leaves at once). A haul delivers to the main storages only, a miner's too; then the member goes back to its work.</para>
/// <para>The alarm ends a haul like any job (<see cref="HoldForCombat"/>): the load stays with the member. A member taken off
/// the convoy with a load in its hands delivers it first.</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>
    /// The outpost whose convoy <paramref name="entity"/> belongs to: the outpost of its garrison crew, or the outpost on whose
    /// land the workplace of its crew stands; <see cref="EntityId.None"/> otherwise.
    /// </summary>
    internal static EntityId ConvoyOutpostOf(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId workplace = WorkCrews.WorkplaceOf(world, entity);
        if (workplace == EntityId.None || !world.Buildings.TryGet(workplace, out Building building))
        {
            return EntityId.None;
        }

        if (TryGetOutpost(sim, world, workplace, out _))
        {
            return workplace;
        }

        if (WorkCrews.TryGetWork(sim.Content, building, out _, out _))
        {
            return Outposts.OfWorkplace(sim, world, workplace);
        }

        // Wave 4: a soldier of a barracks escorting an outpost's convoy belongs to it.
        return IsBarracks(sim, building) ? EscortedOutpostOf(sim, world, entity) : EntityId.None;
    }

    /// <summary>
    /// The soldier of a barracks who escorts the convoy of <paramref name="outpost"/> (wave 4, SIM-009) while the outpost's own
    /// garrison has no soldier who could go: the one hauling for it already, else the first free soldier of a barracks in entity
    /// order (in its barracks' crew, not on a post, not under the player's order, here and not hiding or defending) that no
    /// outpost before it in entity order took and that hauls for no other outpost; <see cref="EntityId.None"/> when the garrison
    /// has a soldier or no barracks has one free.
    /// </summary>
    internal static EntityId BarracksEscortOf(Simulation sim, GameWorld world, EntityId outpost)
    {
        if (!TryGetOutpost(sim, world, outpost, out _))
        {
            return EntityId.None;
        }

        var taken = new List<EntityId>();
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            EntityId other = buildings[i];
            if (!TryGetOutpost(sim, world, other, out Building b) || b.State != BuildingState.Active || HasGarrisonSoldier(world, other))
            {
                continue;
            }

            EntityId escort = PickEscort(sim, world, other, taken);
            if (other == outpost)
            {
                return escort;
            }

            if (escort != EntityId.None)
            {
                taken.Add(escort);
            }
        }

        return EntityId.None;
    }

    // The outpost a barracks soldier escorts now, or None.
    private static EntityId EscortedOutpostOf(Simulation sim, GameWorld world, EntityId soldier)
    {
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (TryGetOutpost(sim, world, buildings[i], out _) && BarracksEscortOf(sim, world, buildings[i]) == soldier)
            {
                return buildings[i];
            }
        }

        return EntityId.None;
    }

    // True when the garrison crew of `outpost` holds a soldier who can go with its convoy (see ConvoyMembers).
    private static bool HasGarrisonSoldier(GameWorld world, EntityId outpost)
    {
        foreach (EntityId member in WorkCrews.Of(world, outpost))
        {
            if (world.Residents.TryGet(member, out Resident resident) && !IsAway(resident))
            {
                return true;
            }
        }

        return false;
    }

    // The escort for `outpost` among the barracks' soldiers (see BarracksEscortOf), not one of `taken`.
    private static EntityId PickEscort(Simulation sim, GameWorld world, EntityId outpost, List<EntityId> taken)
    {
        EntityId first = EntityId.None;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (resident.HomeBarracks == EntityId.None || IsAway(resident) || WorkCrews.WorkplaceOf(world, owners[i]) != resident.HomeBarracks
                || !WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) || taken.Contains(owners[i])
                || (world.CombatOrders.TryGet(owners[i], out Combat.CombatOrder order) && order.ByPlayer) || !Combat.CombatRules.IsAlive(sim, owners[i]))
            {
                continue;
            }

            ResidentJob job = world.Jobs.Get(owners[i]);
            if (job.Kind == JobKind.Haul)
            {
                if (job.Building == outpost)
                {
                    return owners[i];
                }

                continue;
            }

            first = first == EntityId.None ? owners[i] : first;
        }

        return first;
    }

    // A resident that arrives, leaves, hides, defends or is away takes no part in a convoy.
    private static bool IsAway(Resident resident) =>
        resident.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Sheltering or ResidentState.Sheltered or ResidentState.Defending
            or ResidentState.Travelling;

    /// <summary>
    /// The storages <paramref name="entity"/> delivers a load of <paramref name="item"/> to (29.10.2026: an outpost's stock
    /// is the store of its mine only): a miner (mining is its first work, priority 1) of an outpost
    /// (<see cref="Outposts.HomeOf"/>) delivers a mined item (<see cref="Mines.IsMineItem"/>) to the storages on the outpost's land (it waits when they are full, for the
    /// convoy); anybody else, soldiers and the center's residents included, delivers to the main storages. A haul's load
    /// always goes to the main storages (<see cref="TryHeadToStorage"/>).
    /// </summary>
    internal static StorageScope DeliveryScope(Simulation sim, GameWorld world, EntityId entity, Resident resident, DefId item)
    {
        if (WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) || !Mines.IsMineItem(sim.Content, item)
            || resident.Priorities.Get(JobKind.Mine) != 1)
        {
            return StorageScope.Main;
        }

        return Outposts.HomeOf(sim, world, entity, out Territory disc) != EntityId.None ? StorageScope.In(disc, Construction.GetTerritory(sim)) : StorageScope.Main;
    }

    // The members of the convoy of `outpost` (see the class remarks), and whether a soldier of its garrison is among them.
    private static List<EntityId> ConvoyMembers(Simulation sim, GameWorld world, EntityId outpost, out bool soldier)
    {
        var members = new List<EntityId>();
        soldier = false;
        ReadOnlySpan<EntityId> owners = world.Crews.Entities;
        Span<WorkCrew> crews = world.Crews.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            bool garrison = owners[i] == outpost;
            if (!garrison && (!world.Buildings.TryGet(owners[i], out Building building) || !WorkCrews.TryGetWork(sim.Content, building, out _, out _)
                || Outposts.OfWorkplace(sim, world, owners[i]) != outpost))
            {
                continue;
            }

            foreach (EntityId member in crews[i].Workers)
            {
                if (world.Residents.TryGet(member, out Resident resident) && !IsAway(resident))
                {
                    members.Add(member);
                    soldier |= garrison;
                }
            }
        }

        // Wave 4 (SIM-009): without a soldier of its own the convoy goes with one of a barracks.
        if (!soldier && BarracksEscortOf(sim, world, outpost) is var escort && escort != EntityId.None)
        {
            members.Add(escort);
            soldier = true;
        }

        return members;
    }

    // Where the hauls for `outpost` are: some member gathers (walks to it or waits there), some member is away with its load.
    private static (bool Gathering, bool Away) HaulsOf(GameWorld world, EntityId outpost)
    {
        (bool gathering, bool away) = (false, false);
        foreach (ResidentJob job in world.Jobs.Values)
        {
            if (job.Kind == JobKind.Haul && job.Building == outpost)
            {
                gathering |= job.Phase is JobPhase.ToSource or JobPhase.Waiting;
                away |= job.Phase == JobPhase.ToStorage;
            }
        }

        return (gathering, away);
    }

    // Full loads of the outpost's stock nobody has planned to take: the sum of ⌊free / capacity⌋ over its items.
    private static int FreeLoads(Simulation sim, GameWorld world, EntityId outpost)
    {
        int capacity = sim.Content.Economy.CarryCapacity;
        int loads = 0;
        var counted = new List<DefId>();
        foreach (ItemSlot slot in world.Inventories.Get(outpost).Backpack)
        {
            if (!slot.IsEmpty && !counted.Contains(slot.Item))
            {
                counted.Add(slot.Item);
                loads += Storages.AvailableFrom(sim, outpost, slot.Item) / capacity;
            }
        }

        return loads;
    }

    // The load a haul for `outpost` would take now: the item with the most free stock (at least one full load), how much of
    // it, and the main storage with room nearest to the outpost; false when there is nothing to haul or nowhere to put it.
    private static bool TryPlanHaul(Simulation sim, GameWorld world, EntityId entity, EntityId outpost, out DefId item, out int amount,
        out EntityId main, out int room)
    {
        (item, amount, main, room) = (default, 0, EntityId.None, 0);
        if (outpost == EntityId.None || !Storages.IsAvailableStorage(sim, outpost))
        {
            return false;
        }

        int capacity = sim.Content.Economy.CarryCapacity;
        int bestFree = 0;
        foreach (ItemSlot slot in world.Inventories.Get(outpost).Backpack)
        {
            if (slot.IsEmpty || slot.Item == item)
            {
                continue;
            }

            int free = Storages.AvailableFrom(sim, outpost, slot.Item);
            if (free >= capacity && (free > bestFree || (free == bestFree && slot.Item.Value < item.Value)))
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

    // True when a full load of the outpost's stock waits for `entity` and a main storage would take it (it may reach the outpost).
    private static bool HasLoadFor(Simulation sim, GameWorld world, EntityId entity, EntityId outpost) =>
        !world.Reservations.IsBanned(entity, ReservationTarget.OfBuilding(ReservationLayer.Stock, outpost), sim.Tick)
        && TryPlanHaul(sim, world, entity, outpost, out _, out _, out _, out _);

    // True when the convoy of `outpost` calls its member `entity` now (see the class remarks): a soldier among the members, a
    // full load for it, and the convoy gathers (not away) or, idle, finds a full load for every member.
    private static bool ConvoyCalls(Simulation sim, GameWorld world, EntityId entity, EntityId outpost)
    {
        if (outpost == EntityId.None || !HasLoadFor(sim, world, entity, outpost))
        {
            return false;
        }

        (bool gathering, bool away) = HaulsOf(world, outpost);
        if (away)
        {
            return false;
        }

        List<EntityId> members = ConvoyMembers(sim, world, outpost, out bool soldier);
        return soldier && (gathering || FreeLoads(sim, world, outpost) >= members.Count);
    }

    // True when a resident at work should leave it for its convoy (checked once in a think interval, so the members do not
    // scan the stock every tick).
    private static bool IsCalledByConvoy(Simulation sim, GameWorld world, EntityId entity) =>
        sim.Tick % sim.Content.Economy.ThinkIntervalTicks == 0 && ConvoyCalls(sim, world, entity, ConvoyOutpostOf(sim, world, entity));

    // Joins the convoy the resident belongs to when it calls (see the class remarks); false when it does not, or the outpost
    // cannot be reached (banned for the cooldown then).
    private static bool TryJoinConvoy(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        EntityId outpost = ConvoyOutpostOf(sim, world, entity);
        ReservationTarget take = ReservationTarget.OfBuilding(ReservationLayer.Stock, outpost);
        if (!ConvoyCalls(sim, world, entity, outpost)
            || !TryPlanHaul(sim, world, entity, outpost, out DefId best, out int amount, out EntityId main, out int room))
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

        // The idle members look in this tick or the next (an idle resident may wait long before its next look).
        foreach (EntityId member in ConvoyMembers(sim, world, outpost, out _))
        {
            Wake(sim, world, member);
        }

        return true;
    }

    // At the outpost: the reserved stock (what is still there, at most a load) comes into the member's hands, the stock
    // reservation goes, and it waits for the convoy; a late member whose convoy is away already leaves at once.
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

        job = job with { CarryItem = reserved.Item, CarryCount = taken, Phase = JobPhase.Waiting, WorkLeft = sim.Content.Economy.ConvoyWaitTicks };
        if (sim.Log.IsEnabled(LogLevel.Debug))
        {
            Log(sim, LogLevel.Debug, $"{entity} takes {taken} {sim.Content.Get(reserved.Item).Id} at outpost {job.Building} for storage {job.Storage}");
        }

        if (HaulsOf(world, job.Building).Away)
        {
            LeaveWithConvoy(sim, world, entity, ref job);
        }
    }

    // Before the residents act: every convoy whose members wait at their outpost leaves together when nobody else is expected,
    // the wait is over or a member is away already; otherwise the wait goes on (see the class remarks).
    private static void DispatchConvoys(Simulation sim, GameWorld world)
    {
        List<EntityId>? outposts = null;
        foreach (ResidentJob job in world.Jobs.Values)
        {
            if (job is { Kind: JobKind.Haul, Phase: JobPhase.Waiting } && (outposts is null || !outposts.Contains(job.Building)))
            {
                (outposts ??= []).Add(job.Building);
            }
        }

        if (outposts is null)
        {
            return;
        }

        foreach (EntityId outpost in outposts)
        {
            bool leave = HaulsOf(world, outpost).Away || !IsAnyMemberExpected(sim, world, outpost);
            ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
            Span<ResidentJob> jobs = world.Jobs.Values;
            for (int i = 0; i < owners.Length && !leave; i++)
            {
                leave = jobs[i] is { Kind: JobKind.Haul, Phase: JobPhase.Waiting, WorkLeft: <= 1 } && jobs[i].Building == outpost;
            }

            for (int i = 0; i < owners.Length; i++)
            {
                ref ResidentJob job = ref world.Jobs.Get(owners[i]);
                if (job is not { Kind: JobKind.Haul, Phase: JobPhase.Waiting } || job.Building != outpost)
                {
                    continue;
                }

                if (leave)
                {
                    LeaveWithConvoy(sim, world, owners[i], ref job);
                }
                else
                {
                    job = job with { WorkLeft = job.WorkLeft - 1 };
                }
            }
        }
    }

    // True when a member of the convoy of `outpost` is still expected: it walks to the outpost, or holds no haul there while
    // a full load waits for it.
    private static bool IsAnyMemberExpected(Simulation sim, GameWorld world, EntityId outpost)
    {
        foreach (EntityId member in ConvoyMembers(sim, world, outpost, out _))
        {
            ResidentJob job = world.Jobs.Get(member);
            bool hauls = job.Kind == JobKind.Haul && job.Building == outpost;
            if ((hauls && job.Phase == JobPhase.ToSource) || (!hauls && HasLoadFor(sim, world, member, outpost)))
            {
                return true;
            }
        }

        return false;
    }

    // A waiting member leaves for the main storage it reserved room at.
    private static void LeaveWithConvoy(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        if (!TryPlanTo(sim, world, entity, job.Storage, out int goal))
        {
            // The load stays with the member: it delivers it to a main storage it can reach.
            Fail(sim, world, entity, ref job, ReservationTarget.OfBuilding(ReservationLayer.Storage, job.Storage));
            return;
        }

        job = job with { Phase = JobPhase.ToStorage, GoalTile = goal, WorkLeft = 0 };
        if (sim.Log.IsEnabled(LogLevel.Debug))
        {
            Log(sim, LogLevel.Debug, $"{entity} leaves outpost {job.Building} with the convoy for storage {job.Storage}");
        }
    }

    // A haul's load that did not go in (the storage was full, gone or out of reach) goes on to another main storage as the
    // same haul, never back to the outpost's land; false (the job stays ended, the load in hand) when no main storage takes it.
    private static bool TryHaulOn(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job, EntityId outpost)
    {
        job = job with { Kind = JobKind.Haul, Building = outpost, TargetTile = -1 };
        if (TryHeadToStorage(sim, world, entity, ref job))
        {
            return true;
        }

        job = job.Cleared(sim.Tick);
        return false;
    }

    // True while the haul of `entity` may go on: it still belongs to the outpost's convoy (a load on its way is delivered anyway).
    private static bool IsHaulValid(Simulation sim, GameWorld world, EntityId entity, ResidentJob job) =>
        job.Phase == JobPhase.ToStorage || ConvoyOutpostOf(sim, world, entity) == job.Building;

    // Before the convoys and the residents act (audit C-1, 30.10.2026): a haul whose outpost is gone (demolished, destroyed) or
    // no longer the player's stops being a haul in the tick it went, whatever state its member is in, so no save holds a haul
    // without its outpost. One on its way home with a load goes on as an ordinary delivery to the same main storage (its
    // reservation stays; a refused load looks for another storage like any delivery); one walking to the outpost or waiting at
    // it ends (a load in hand stays with the member, which delivers it at its next look).
    private static void EndLostHauls(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (jobs[i].Kind != JobKind.Haul || TryGetOutpost(sim, world, jobs[i].Building, out _))
            {
                continue;
            }

            ref ResidentJob job = ref jobs[i];
            if (job.Phase == JobPhase.ToStorage)
            {
                job = job with { Kind = JobKind.Deliver, Building = EntityId.None };
                if (sim.Log.IsEnabled(LogLevel.Debug))
                {
                    Log(sim, LogLevel.Debug, $"{owners[i]} delivers its load to storage {job.Storage}: its outpost is gone");
                }
            }
            else
            {
                End(sim, world, owners[i], ref job, "its outpost is gone");
            }
        }
    }

    // The shape of a saved haul: walking to an outpost of the player with empty hands, waiting at it or walking from it to a
    // storage with a load (the convoy membership is checked by the next tick: the crews load after the jobs). A haul on its way
    // home may name an outpost that is gone: saves written before 30.10.2026 kept such hauls (audit C-1); the next tick makes
    // it a delivery (EndLostHauls).
    private static bool IsHaulShapeValid(Simulation sim, GameWorld world, ResidentJob job) =>
        job.Phase switch
        {
            JobPhase.ToSource => job.CarryCount == 0,
            JobPhase.Waiting or JobPhase.ToStorage => job.CarryCount > 0,
            _ => false,
        }
        && job.TargetTile == -1 && (job.Phase == JobPhase.ToStorage || TryGetOutpost(sim, world, job.Building, out _));
}
