using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The crews of the buildings (<see cref="WorkCrew"/>, FR-NPC-06): <see cref="AssignWorkerCommand"/>, the crew's first
/// look at its own building, the slots it keeps, and the rules that end an assignment.
/// </summary>
/// <remarks>
/// <para>An assignment ends when the building goes (demolition, cancelled construction: the component goes with the
/// entity), when the resident leaves or is gone, when its trade changes (a soldier's recruitment), when its priority for the
/// building's job becomes 0 or its profession can no longer do it, and when the building's level has fewer slots than the crew (a cancelled upgrade): the
/// last assigned go first. A move keeps the crew: the building keeps its entity, it only does not work while it moves, and
/// the crew takes other work meanwhile; the player would otherwise assign the same residents again after every move.</para>
/// <para>The job system checks every crew in each tick before any resident thinks (<see cref="PruneCrews"/>), so a save
/// never holds a broken crew, and loading rejects one (<see cref="RestoreCrews"/>).</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>Executes <see cref="AssignWorkerCommand"/> (see there); the outcome is a building event.</summary>
    public static void OrderAssign(Simulation sim, EntityId entity, int delta)
    {
        if (sim.World is not { } world)
        {
            Log(sim, LogLevel.Warning, $"{AssignWorkerCommand.KindName} ignored: the simulation has no world");
            return;
        }

        if (delta is not (1 or -1))
        {
            Log(sim, LogLevel.Warning, $"{AssignWorkerCommand.KindName} ignored: the delta must be +1 or -1, not {delta}");
            return;
        }

        if (!world.Buildings.TryGet(entity, out Building building))
        {
            ReportAssign(sim, world, BuildResult.NotABuilding, entity, null, -1, -1, EntityId.None);
            return;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            // Slice C6: residents work only in their own settlement, never in a faction camp's building.
            ReportAssign(sim, world, BuildResult.ForeignTerritory, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        if (WorkCrews.TryGetGarrison(sim.Content, building, out DefId garrison, out int places))
        {
            // M4 (P-49, slice C2): soldiers of a barracks or a tower are assigned like workers.
            AssignGarrison(sim, world, entity, building, def, garrison, places, delta);
            return;
        }

        if (!WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out int slots))
        {
            ReportAssign(sim, world, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (delta < 0)
        {
            if (crew.Count == 0)
            {
                ReportAssign(sim, world, BuildResult.NoAssignedWorker, entity, def.Id, building.X, building.Y, EntityId.None);
                return;
            }

            EntityId last = crew[^1];
            SetCrew(world, entity, crew.Take(crew.Count - 1));
            ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, last);
            Release(sim, world, last);
            return;
        }

        DefId specialist = WorkCrews.SpecialistOf(sim.Content, def);
        DefId profession = specialist;
        if (specialist == default && !WorkCrews.TryGetProfessionFor(sim.Content, kind, out profession))
        {
            ReportAssign(sim, world, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (crew.Count >= slots)
        {
            ReportAssign(sim, world, BuildResult.SlotsFull, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        EntityId worker = PickWorker(sim, world, building, def, kind, specialist);
        if (worker == EntityId.None)
        {
            // Wave 1b (CTRL-002): "+" never takes another trade's resident by itself; the player picks one (AssignResidentCommand).
            ReportAssign(sim, world, specialist != default ? BuildResult.NoFreeResident : BuildResult.NoFreeLaborer, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        Resident resident = world.Residents.Get(worker);
        if (!WorkCrews.CanWork(sim.Content, resident.Profession, def, kind))
        {
            ChangeTrade(sim, world, worker, sim.Content.Get<ProfessionDef>(profession), ProfessionChange.Assigned);
        }

        TakeIntoCrew(sim, world, entity, building, def, kind, worker, AssignWorkerCommand.KindName);
    }

    /// <summary>
    /// Step 1 of the concept rework (A1-05, CUT-03, UX-11): every tick, before anyone thinks, each finished workshop of the player
    /// that would work but has nobody (its status is <see cref="BuildingStatusKind.NoWorkers"/>: its product below its stock limit
    /// "hold N", its inputs at hand) and still asks for cycles takes the free laborer "+" would
    /// take, in entity order: it becomes a craftsman of the workshop's crew (<see cref="ProfessionChange.Staffed"/>). Nothing
    /// happens while "+" would take a free craftsman (one in no crew already walks to any workshop with work) or the workshop
    /// needs a specialist, and a laborer is taken only while at least <see cref="LaborBalanceDef.WorkshopMinLaborers"/> free
    /// laborers stay, so the construction sites keep their hands; -1 turns it off. The craftsman stays at its workshop (MVP: a
    /// craftsman works only in workshops); "−" or the picker change it as before.
    /// </summary>
    private static void StaffWorkshops(Simulation sim, GameWorld world)
    {
        int floor = sim.Content.Labor.WorkshopMinLaborers;
        if (floor < 0 || world.Workshops.Count == 0)
        {
            return;
        }

        int free = Residents.Wants.FreeLaborers(sim, world);
        foreach (EntityId entity in world.Workshops.Entities.ToArray())
        {
            if (free <= floor)
            {
                return;
            }

            // Step 3a, wave 3а.6 (UX-09): a workshop the player pinned keeps the crew he gave it, none included.
            if (world.Crews.Has(entity) || !world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
                || building.State != BuildingState.Active || !WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out int slots) || slots < 1
                || kind != JobKind.Craft || world.IsPinned(entity) || BuildingStatuses.Of(sim, entity).Kind != BuildingStatusKind.NoWorkers)
            {
                continue;
            }

            Economy.Workshop shop = world.Workshops.Get(entity);
            if (sim.Content.Get(shop.Recipe) is not RecipeDef recipe || Economy.WorkshopRules.CyclesWanted(sim, recipe) <= 0)
            {
                continue;
            }

            // A recipe's specialist is never made of a laborer; a free resident of the workshop's own trade (a craftsman in no
            // crew) already walks to any workshop with work, so a laborer is taken only when "+" would take one.
            BuildingDef def = Construction.DefOf(sim.Content, building);
            if (WorkCrews.SpecialistOf(sim.Content, def) != default || !WorkCrews.TryGetProfessionFor(sim.Content, kind, out DefId profession))
            {
                continue;
            }

            EntityId worker = PickWorker(sim, world, building, def, kind, default);
            if (worker == EntityId.None || !Residents.Wants.IsLaborer(sim.Content, world.Residents.Get(worker).Profession))
            {
                continue;
            }

            free--;
            ChangeTrade(sim, world, worker, sim.Content.Get<ProfessionDef>(profession), ProfessionChange.Staffed);

            // As "+" does, without the command's building event (nobody pressed anything): the work's priority if it was 0, the
            // crew, other work left.
            ref Resident staffed = ref world.Residents.Get(worker);
            if (staffed.Priorities.Get(kind) == 0)
            {
                staffed = staffed with { Priorities = staffed.Priorities.With(kind, WorkPriorities.ProfessionDefault) };
            }

            SetCrew(world, entity, [worker]);
            Redirect(sim, world, worker, entity);
            Log(sim, LogLevel.Info, $"{worker} works at {def.Id} ({entity}) by itself: the workshop had nobody");
        }
    }

    /// <summary>
    /// Step 3a, wave 3а.6 (UX-09 «Староста»): the craftsman of workshop <paramref name="building"/> stands idle — no job, no load — so the
    /// steward sends him back to the laborers (<see cref="ProfessionChange.Steward"/>): he does hands work until the workshop has work again
    /// and takes a free laborer by itself (<see cref="StaffWorkshops"/>). Only an ordinary craftsman of the workshop's own trade goes (a
    /// specialist, a soldier or a laborer stays); false when nobody went.
    /// </summary>
    internal static bool FreeIdleCraftsman(Simulation sim, GameWorld world, EntityId building)
    {
        foreach (EntityId member in WorkCrews.Of(world, building))
        {
            if (!world.Residents.TryGet(member, out Resident resident) || resident.State is ResidentState.Leaving or ResidentState.Travelling)
            {
                continue;
            }

            ResidentJob job = world.Jobs.Get(member);
            ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
            if (job.Kind != JobKind.None || job.IsCarrying || !string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) || WorkPriorities.IsSoldier(own)
                || !WorkPriorities.IsCraftsman(own) || Residents.Wants.IsLaborer(sim.Content, resident.Profession))
            {
                continue;
            }

            ChangeTrade(sim, world, member, sim.Content.Get<ProfessionDef>(Residents.Wants.LaborerId(sim.Content)), ProfessionChange.Steward);
            Wake(sim, world, member);
            Log(sim, LogLevel.Info, $"{member} left {building}: the steward sent the idle craftsman to the laborers");
            return true;
        }

        return false;
    }

    /// <summary>
    /// Step 3a, wave 3а.6 (UX-09): the steward sends <paramref name="member"/> of a trade back to the laborers (<see cref="ProfessionChange.Steward"/>);
    /// its job ends, it looks for work in this tick.
    /// </summary>
    internal static void FreeTradesman(Simulation sim, GameWorld world, EntityId member)
    {
        ChangeTrade(sim, world, member, sim.Content.Get<ProfessionDef>(Residents.Wants.LaborerId(sim.Content)), ProfessionChange.Steward);
        Wake(sim, world, member);
        Log(sim, LogLevel.Info, $"{member} went back to the laborers: the steward found its trade's stock full");
    }

    // "−" took `worker` off a workplace's crew (wave 1b): a trade's resident goes back to the laborers (a trade short of its
    // automatic want may take it again); a specialist keeps its profession.
    private static void Release(Simulation sim, GameWorld world, EntityId worker)
    {
        if (!world.Residents.TryGet(worker, out Resident resident) || resident.State == ResidentState.Leaving)
        {
            return;
        }

        ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
        if (!string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) || WorkPriorities.IsSoldier(own) || Residents.Wants.IsLaborer(sim.Content, resident.Profession))
        {
            return;
        }

        DefId laborer = Residents.Wants.LaborerId(sim.Content);
        ChangeTrade(sim, world, worker, sim.Content.Get<ProfessionDef>(laborer), ProfessionChange.Released);
    }

    /// <summary>The idle members of the crew of <paramref name="building"/> look for work in this tick (a new order waits for them).</summary>
    public static void WakeCrew(Simulation sim, GameWorld world, EntityId building)
    {
        foreach (EntityId member in WorkCrews.Of(world, building))
        {
            Wake(sim, world, member);
        }
    }

    /// <summary>Loads the saved crews after the buildings, the residents and the jobs, validating them (see <see cref="WorkCrew"/>).</summary>
    /// <exception cref="ArgumentException">A crew breaks a rule of <see cref="WorkCrew"/>.</exception>
    public static void RestoreCrews(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        var assigned = new HashSet<EntityId>();
        foreach (ComponentEntry<WorkCrew> entry in state.Crews)
        {
            IReadOnlyList<EntityId> workers = entry.Value.Workers ?? [];
            JobKind kind = JobKind.None;
            int slots = 0;
            DefId garrison = default;
            if (!world.Buildings.TryGet(entry.Entity, out Building building)
                || !(WorkCrews.TryGetGarrison(sim.Content, building, out garrison, out slots) || WorkCrews.TryGetWork(sim.Content, building, out kind, out slots))
                || workers.Count == 0 || workers.Count > slots)
            {
                throw new ArgumentException($"Crew of {entry.Entity} is invalid: it is no workplace, or it has no members or more than its slots.", nameof(state));
            }

            BuildingDef def = Construction.DefOf(sim.Content, building);
            foreach (EntityId worker in workers)
            {
                if (!assigned.Add(worker) || !(garrison != default ? IsGarrisonMember(sim, world, worker, entry.Entity, building) : IsCrewMember(sim, world, worker, def, kind)))
                {
                    throw new ArgumentException($"{worker} in the crew of {entry.Entity} is assigned twice, or is no resident that may work there.", nameof(state));
                }
            }

            world.Crews.Add(entry.Entity, entry.Value);
        }
    }

    // Takes a resident off its building's crew, if it is in one.
    private static void Unassign(Simulation sim, GameWorld world, EntityId resident, string why)
    {
        EntityId building = WorkCrews.WorkplaceOf(world, resident);
        if (building == EntityId.None)
        {
            return;
        }

        SetCrew(world, building, world.Crews.Get(building).Workers.Where(w => w != resident));
        Log(sim, LogLevel.Info, $"{resident} is no longer assigned to {building}: {why}");
    }

    // Every tick before anyone thinks: members that broke a rule are dropped, then the last assigned beyond the slots.
    private static void PruneCrews(Simulation sim, GameWorld world)
    {
        List<(EntityId Building, List<EntityId> Keep)>? changed = null;
        ReadOnlySpan<EntityId> owners = world.Crews.Entities;
        Span<WorkCrew> crews = world.Crews.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Building building = world.Buildings.Get(owners[i]);
            JobKind kind = JobKind.None;
            bool garrisoned = WorkCrews.TryGetGarrison(sim.Content, building, out _, out int slots);
            bool works = garrisoned || WorkCrews.TryGetWork(sim.Content, building, out kind, out slots);
            BuildingDef def = Construction.DefOf(sim.Content, building);
            IReadOnlyList<EntityId> workers = crews[i].Workers;
            List<EntityId>? keep = null;
            for (int w = 0; w < workers.Count; w++)
            {
                bool stays = works && (keep?.Count ?? w) < slots
                    && (garrisoned ? IsGarrisonMember(sim, world, workers[w], owners[i], building) : IsCrewMember(sim, world, workers[w], def, kind));
                if (!stays && keep is null)
                {
                    keep = [.. workers.Take(w)];
                }

                if (stays)
                {
                    keep?.Add(workers[w]);
                }
                else
                {
                    Log(sim, LogLevel.Info, $"{workers[w]} is no longer assigned to {owners[i]}: it may not work there any more, or the slots are taken");
                    if (garrisoned)
                    {
                        StepOffTower(sim, world, workers[w]); // an archer taken off its tower is put down at its foot
                    }
                }
            }

            if (keep is not null)
            {
                (changed ??= []).Add((owners[i], keep));
            }
        }

        foreach ((EntityId building, List<EntityId> keep) in changed ?? [])
        {
            SetCrew(world, building, keep);
        }
    }

    // A living resident of the settlement that is not leaving, whose profession can do the work and whose priority for it is above 0.
    private static bool IsCrewMember(Simulation sim, GameWorld world, EntityId worker, BuildingDef def, JobKind kind) =>
        world.Residents.TryGet(worker, out Resident resident) && resident.State != ResidentState.Leaving
        && WorkCrews.CanWork(sim.Content, resident.Profession, def, kind) && resident.Priorities.Get(kind) > 0;

    // The crew becomes `workers`; without any the building has no crew component.
    private static void SetCrew(GameWorld world, EntityId building, IEnumerable<EntityId> workers)
    {
        var crew = new WorkCrew(workers);
        if (crew.Workers.Count == 0)
        {
            world.Crews.Remove(building);
        }
        else
        {
            world.Crews.Set(building, crew);
        }
    }

    // A resident just assigned to `building` leaves other work in this tick: a job elsewhere ends (its reservations go, a
    // workshop keeps the inputs of a cancelled cycle in its buffer), and a load is delivered first, as an idle resident's
    // would be (Think); a job at that building and a load on its way to a storage (a delivery, a gatherer's full load) go
    // on. Then it looks for work in this tick, its building first (the job system runs after the commands).
    private static void Redirect(Simulation sim, GameWorld world, EntityId resident, EntityId building)
    {
        ref ResidentJob job = ref world.Jobs.Get(resident);
        if (job.Kind != JobKind.None && job.Phase != JobPhase.ToStorage && job.Building != building)
        {
            if (job.IsCarrying)
            {
                LeaveToDeliver(sim, world, resident, ref job, "it was assigned to another building; no storage has room for its load");
            }
            else
            {
                End(sim, world, resident, ref job, "it was assigned to another building");
            }
        }

        Wake(sim, world, resident);
    }

    // An idle resident looks for work in this tick (the job system runs after the commands).
    private static void Wake(Simulation sim, GameWorld world, EntityId resident)
    {
        ref ResidentJob job = ref world.Jobs.Get(resident);
        if (job.Kind == JobKind.None)
        {
            job = job with { NextThinkTick = sim.Tick, IdleLooks = 0 };
        }
    }

    // The free resident for an assignment (wave 1b, CTRL-002): in no crew, not leaving or away, and of the building's own trade
    // or a laborer (or the recipe's specialist, when it needs one); the own trade first, then one that can walk to the building,
    // then one without a job (an assignment takes a busy resident away from its work), then the best at the work's skill, then
    // the walking distance (Chebyshev, to the building's nearest approachable tile as the job board measures it), ties to
    // the lower id. Never another trade's resident.
    private static EntityId PickWorker(Simulation sim, GameWorld world, Building building, BuildingDef def, JobKind kind, DefId specialist)
    {
        int skill = JobKinds.SkillOf(sim.Content, kind);
        var assigned = new HashSet<EntityId>();
        foreach (WorkCrew crew in world.Crews.Values)
        {
            assigned.UnionWith(crew.Workers);
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        EntityId best = EntityId.None;
        (int Trade, int Unreachable, int Busy, int Skill, long Distance) bestKey = (int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            // Soldiers are never taken for work (24.10.2026, P-66) and never leave the army (25.10.2026: no disbanding).
            ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
            // Wave 4 (ECO-039): the smith at the forge is its own trade, picked before a laborer.
            bool eligible = specialist != default
                ? resident.Profession == specialist
                : WorkCrews.IsSmithAt(sim.Content, own, def) || (string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) && !WorkPriorities.IsSoldier(own)
                    && (Residents.Wants.IsLaborer(sim.Content, resident.Profession) || WorkCrews.CanWork(sim.Content, resident.Profession, def, kind)));
            if (!eligible || resident.State is ResidentState.Leaving or ResidentState.Travelling || assigned.Contains(owners[i]))
            {
                continue;
            }

            Position position = sim.Positions.Get(owners[i]);
            int component = grid.Contains(position.TileX, position.TileY)
                ? world.Pathfinder.Connectivity.GetComponent(grid.Index(position.TileX, position.TileY))
                : ConnectivityMap.NoComponent;
            int goal = component == ConnectivityMap.NoComponent
                ? -1
                : JobSearch.ApproachTile(sim.Content, world, building, position.TileX, position.TileY, component);
            long distance = goal < 0
                ? AgentMovement.Distance(position.TileX, position.TileY, building.X, building.Y)
                : AgentMovement.Distance(position.TileX, position.TileY, grid.XOf(goal), grid.YOf(goal));
            (int, int, int, int, long) key = (WorkCrews.CanWork(sim.Content, resident.Profession, def, kind) ? 0 : 1, goal < 0 ? 1 : 0,
                world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1, skill < 0 ? 0 : -resident.Skills.Get(skill), distance);
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    // The crew of the resident's building looks there first, as if that job had priority 1 there.
    private static bool TryStartAtWorkplace(Simulation sim, GameWorld world, EntityId entity, Resident resident, Spot at, ref ResidentJob job)
    {
        EntityId workplace = WorkCrews.WorkplaceOf(world, entity);
        if (workplace == EntityId.None || !WorkCrews.TryGetWork(sim.Content, world.Buildings.Get(workplace), out JobKind kind, out _))
        {
            return false;
        }

        return kind == JobKind.Craft
            ? TryStartCraft(sim, world, entity, resident, at, ref job, workplace)
            : TryStartCycleWork(sim, world, entity, resident, kind, at, ref job, workplace);
    }

    // True when `entity` may take a work slot of `building` now: a member of its crew while a slot is free; anybody else
    // only while the free slots exceed the members that hold none (the crew's slots wait for it).
    private static bool HasOpenSlot(GameWorld world, EntityId building, EntityId entity, int slots)
    {
        ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, building);
        int held = world.Reservations.HolderCount(slot);
        if (!world.Crews.TryGet(building, out WorkCrew crew) || crew.Contains(entity))
        {
            return held < slots;
        }

        int away = 0;
        foreach (EntityId member in crew.Workers)
        {
            away += world.Reservations.TryGet(member, slot, out _) ? 0 : 1;
        }

        return held + away < slots;
    }

    private static void ReportAssign(Simulation sim, GameWorld world, BuildResult result, EntityId building, string? buildingId, int x, int y,
        EntityId worker, string command = AssignWorkerCommand.KindName)
    {
        world.AddBuildingEvent(sim.Tick, command, result, building, buildingId ?? string.Empty, x, y, []);
        string who = worker == EntityId.None ? string.Empty : $" ({worker})";
        Log(sim, result == BuildResult.Ok ? LogLevel.Info : LogLevel.Warning,
            $"{command} {buildingId} ({building}): {Construction.NameOf(result)}{who}; crew {WorkCrews.Of(world, building).Count}");
    }
}
