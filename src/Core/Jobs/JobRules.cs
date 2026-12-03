using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The job board's rules that change the state (FR-NPC-06, FR-NPC-07, ADR 0009): residents look for jobs, reserve the
/// targets, walk, work, carry loads to storages; the work orders; loading saved jobs. Stateless: everything lives in the
/// <see cref="ResidentJob"/> components, the <see cref="ReservationManager"/>, the movers, the tiles and the storages.
/// Read-only rules are in <see cref="JobBoard"/>.
/// </summary>
/// <remarks>
/// <para>The job system runs once per tick after the movement. Residents are handled in entity order: a job is checked
/// (target gone: the job ends) and moved on (arrived, a work action or cycle done, the load handed in); an idle resident
/// whose <see cref="ResidentJob.NextThinkTick"/> has come looks for a job while the tick's search budget lasts
/// (<see cref="JobSearch.TilesPerTick"/>), and one that finds none walks to a free tile next to the center.</para>
/// <para>Reservations end in <see cref="End"/> (done or cancelled), with two exceptions inside a running job: a worker of a
/// building (field, mine, workshop) with a full load releases all of them when it turns to delivering, and a craft worker
/// releases the stock reservation it has just used up (<see cref="ReservationManager.Release"/>). A resident that cannot
/// reach a target bans it for <see cref="EconomyBalanceDef.JobRetryCooldownTicks"/>. The workshop job is in
/// <c>JobRules.Craft.cs</c>.</para>
/// <para>Idle residents spread out around the center (decision of wave 2b): an idle resident stays on its tile when the
/// tile lies within the parking rings around the center's footprint (as many rings as the population needs, one tile per
/// resident) and no resident with a lower id stands still on it; otherwise it walks to the first free tile of those
/// rings, ring by ring, row by row. So residents never stack on the meeting tiles, and a resident that ends work far
/// away walks back. A placement over a standing resident is still refused with <c>unit_in_the_way</c>; the player sees
/// who stands where, and a resident leaves the spot as soon as it gets work.</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>Log category of job events.</summary>
    public const string LogCategory = "jobs";

    // The largest load a saved job may hold: the upper bound of EconomyBalanceDef.CarryCapacity in the data's range check.
    private const int MaxSavedLoad = 1000;

    /// <summary>A resident works from a tile next to its target (Chebyshev distance 1): geometry, not balance.</summary>
    public const int WorkRange = 1;

    /// <summary>Job system body: every resident's job is moved on, idle residents look for work (see the class remarks).</summary>
    public static void Update(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return;
        }

        world.Reservations.Prune(sim.Tick, sim.Entities.Registry);
        Yards.Update(sim);
        PruneCrews(sim, world);
        ReconcileGarrisons(sim, world);
        RecruitGarrisons(sim, world);
        StaffWorkshops(sim, world);
        WatchOutposts(sim, world);
        EndLostHauls(sim, world);
        DispatchConvoys(sim, world);
        int checkedTiles = 0;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId entity = owners[i];
            ref Resident resident = ref world.Residents.Get(entity);
            // Newcomers and leavers walk; in an alarm (M4, slice C3) the sheltered and the defenders take no work.
            // M5 slice C5: a companion travelling with the hero is off the map.
            if (resident.State is ResidentState.Arriving or ResidentState.Leaving or ResidentState.Sheltering or ResidentState.Sheltered
                or ResidentState.Defending or ResidentState.Travelling)
            {
                continue;
            }

            ref ResidentJob job = ref world.Jobs.Get(entity);
            if (job.Kind != JobKind.None)
            {
                Advance(sim, world, entity, resident, ref job);
            }

            if (job.Kind == JobKind.None && sim.Tick >= job.NextThinkTick && checkedTiles < JobSearch.TilesPerTick)
            {
                Think(sim, world, entity, resident, ref job, ref checkedTiles);
            }

            ResidentState state = job.Phase is JobPhase.Working or JobPhase.Waiting ? ResidentState.Working
                : world.Movers.Get(entity).IsMoving ? ResidentState.Walking
                : ResidentState.Idle;
            if (resident.State != state)
            {
                resident = resident with { State = state };
            }
        }
    }

    /// <summary>Executes <see cref="SetWorkPriorityCommand"/>: a priority of 0 also ends a running job of that type.</summary>
    public static void OrderSetPriority(Simulation sim, EntityId entity, string jobType, int priority)
    {
        if (!TryGetResident(sim, SetWorkPriorityCommand.KindName, entity, out GameWorld? world))
        {
            return;
        }

        if (!JobKinds.TryParseWorkType(jobType, out JobKind kind) || priority < 0 || priority > WorkPriorities.Max)
        {
            Log(sim, LogLevel.Warning, $"{SetWorkPriorityCommand.KindName} ignored: '{jobType}' {priority} is not a job type with a priority 0..{WorkPriorities.Max}");
            return;
        }

        ref Resident resident = ref world.Residents.Get(entity);
        ProfessionDef profession = sim.Content.Get<ProfessionDef>(resident.Profession);
        if (priority > 0 && !WorkPriorities.Allows(profession, kind))
        {
            // 24.10.2026: a soldier trains and does nothing else; nobody else trains. 25.10.2026: a craftsman only crafts.
            // 27.10.2026: only farmers work fields.
            string why = WorkPriorities.IsSoldier(profession) ? "a soldier takes no work but train"
                : WorkPriorities.IsCraftsman(profession) ? "a craftsman takes no work but craft"
                : kind == JobKind.Farm ? "only farmers work fields"
                : "only soldiers train";
            Log(sim, LogLevel.Warning, $"{SetWorkPriorityCommand.KindName} ignored: {why}");
            return;
        }

        resident = resident with { Priorities = resident.Priorities.With(kind, priority) };
        ref ResidentJob job = ref world.Jobs.Get(entity);
        if (priority == 0 && job.Kind == kind)
        {
            End(sim, world, entity, ref job, "its priority is now 0");
        }

        Log(sim, LogLevel.Info, $"{entity} priority of {JobKinds.NameOf(kind)}: {priority}");
    }

    /// <summary>
    /// Executes <see cref="SetProfessionCommand"/>: an ordinary profession only; the priorities become the new
    /// profession's defaults, a running job ends (the load stays with the resident) and an assignment to a building ends.
    /// </summary>
    public static void OrderSetProfession(Simulation sim, EntityId entity, string profession)
    {
        if (!TryGetResident(sim, SetProfessionCommand.KindName, entity, out GameWorld? world))
        {
            return;
        }

        string? refusal = ProfessionRefusal(sim, world, entity, profession);
        if (refusal is not null || !sim.Content.TryGet(profession, out ProfessionDef def))
        {
            Log(sim, LogLevel.Warning, $"{SetProfessionCommand.KindName} ignored: {refusal}");
            return;
        }

        DefId former = world.Residents.Get(entity).Profession;
        ChangeProfession(sim, world, entity, def);
        Unassign(sim, world, entity, "its profession was changed by hand");
        StepOffTower(sim, world, entity);
        sim.Content.TryGetId(def.Id, out DefId now);
        Residents.Wants.FollowHand(sim, world, former, now);
        ResidentRules.ReportChange(sim, world, entity, former, ProfessionChange.ByHand);
        Log(sim, LogLevel.Info, $"{entity} is now a {profession}");
    }

    // A new profession: its default priorities, a running job ends (the load stays with the resident; a delivery under way goes
    // on, wave 1b). The former profession and the training cycles belong to the old one (a garrison sets the former profession
    // again after this).
    private static void ChangeProfession(Simulation sim, GameWorld world, EntityId entity, ProfessionDef def)
    {
        sim.Content.TryGetId(def.Id, out DefId id);
        ref Resident resident = ref world.Residents.Get(entity);
        resident = resident with { Profession = id, Priorities = WorkPriorities.ForProfession(def), FormerProfession = default, TrainCycles = 0 };
        ref ResidentJob job = ref world.Jobs.Get(entity);
        if (job.Kind is not (JobKind.None or JobKind.Deliver))
        {
            End(sim, world, entity, ref job, "its profession changed");
        }
    }

    /// <summary>
    /// Ends the job and the assignment of a resident that leaves the settlement and takes its load from it: the load goes
    /// into the storages that accept it, what does not fit into a yard (wave 1b); what no storage takes is lost (returned for
    /// the log).
    /// </summary>
    public static int CancelForLeaving(Simulation sim, GameWorld world, EntityId entity)
    {
        Unassign(sim, world, entity, "it leaves the settlement");
        ref ResidentJob job = ref world.Jobs.Get(entity);
        if (job.Kind != JobKind.None)
        {
            End(sim, world, entity, ref job, "it leaves the settlement");
        }

        int lost = 0;
        if (job.IsCarrying)
        {
            // Wave 1b (ECO-053): what fits no stack waits in the yard of the first main storage that takes it; only without one
            // is it lost.
            lost = job.CarryCount - Storages.DeliverToStorages(sim, job.CarryItem, job.CarryCount);
            EntityId yard = lost > 0 ? Yards.FirstYard(sim, world, job.CarryItem) : EntityId.None;
            if (yard != EntityId.None)
            {
                Yards.Leave(world, yard, job.CarryItem, lost);
                lost = 0;
            }

            world.Ledger.Add(Economy.LedgerFlow.Lost, job.CarryItem, lost);
        }

        job = ResidentJob.Idle(sim.Tick);
        return lost;
    }

    /// <summary>Loads the saved jobs, reservations and crews after the residents and the buildings, validating them.</summary>
    /// <exception cref="ArgumentException">A job, a reservation, a ban or a crew is inconsistent.</exception>
    public static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        foreach (ComponentEntry<ResidentJob> entry in state.Jobs)
        {
            if (!sim.Entities.IsAlive(entry.Entity) || !world.Residents.TryGet(entry.Entity, out Resident resident))
            {
                throw new ArgumentException($"Job belongs to {entry.Entity}, which is not a living resident.", nameof(state));
            }

            if (!IsValid(sim, world, entry.Value, resident))
            {
                throw new ArgumentException($"Job of {entry.Entity} is invalid: {entry.Value}.", nameof(state));
            }

            world.Jobs.Add(entry.Entity, entry.Value);
        }

        foreach (EntityId resident in world.Residents.Entities)
        {
            if (!world.Jobs.Has(resident))
            {
                throw new ArgumentException($"Resident {resident} has no job component.", nameof(state));
            }
        }

        world.Reservations.Load(state.Reservations);
        foreach (Reservation reservation in world.Reservations.Reservations)
        {
            if (!world.Jobs.TryGet(reservation.Holder, out ResidentJob job) || !Requires(sim, job, reservation))
            {
                throw new ArgumentException($"Reservation {reservation} does not belong to its holder's job.", nameof(state));
            }
        }

        foreach (ComponentEntry<ResidentJob> entry in state.Jobs)
        {
            foreach (ReservationTarget target in RequiredTargets(entry.Value))
            {
                if (!world.Reservations.HeldBy(entry.Entity).Any(r => r.Target == target))
                {
                    throw new ArgumentException($"Job of {entry.Entity} lacks its reservation of {target}.", nameof(state));
                }
            }
        }

        foreach (JobBan ban in world.Reservations.Bans)
        {
            if (!world.Residents.Has(ban.Holder) || ban.UntilTick <= sim.Tick)
            {
                throw new ArgumentException($"Ban {ban} belongs to no resident or has ended.", nameof(state));
            }
        }

        CheckRunningCycles(sim, world, state);
        RestoreCrews(sim, state);
        RestoreHomes(sim, state);
        RestoreGarrisonOrders(sim, state);
    }

    // A running job: target check, then the step of its phase.
    private static void Advance(Simulation sim, GameWorld world, EntityId entity, Resident resident, ref ResidentJob job)
    {
        if (!IsTargetValid(sim, world, entity, job))
        {
            EndHaulOrJob(sim, world, entity, ref job, "its target is gone");
            return;
        }

        if (job.Kind == JobKind.Train && !IsTrainingValid(sim, world, entity, job))
        {
            End(sim, world, entity, ref job, "it is no longer a soldier of that garrison");
            return;
        }

        if (job.Kind != JobKind.Haul && job.Phase != JobPhase.ToStorage && IsCalledByConvoy(sim, world, entity))
        {
            // A member of an outpost's convoy leaves its work (a drill, a mine) when the convoy calls (28.10.2026); a miner
            // delivers the ore in its hands first.
            if (job.IsCarrying)
            {
                LeaveToDeliver(sim, world, entity, ref job, "its convoy calls and no storage has room for its load");
            }
            else
            {
                End(sim, world, entity, ref job, "its outpost's convoy calls");
            }

            return;
        }

        if (job.Kind == JobKind.Haul && !IsHaulValid(sim, world, entity, job))
        {
            End(sim, world, entity, ref job, "it no longer hauls for that outpost");
            return;
        }

        bool walking = world.Movers.Get(entity).IsMoving;
        switch (job.Phase)
        {
            case JobPhase.ToTarget when !walking:
                if (IsNear(sim, world, entity, job.GoalTile))
                {
                    Arrive(sim, world, entity, ref job);
                }
                else
                {
                    Fail(sim, world, entity, ref job, TargetOf(job));
                }

                break;
            case JobPhase.Working:
                Work(sim, world, entity, resident, ref job);
                break;
            case JobPhase.ToStorage when !walking:
                if (IsNear(sim, world, entity, job.GoalTile))
                {
                    HandIn(sim, world, entity, ref job);
                }
                else
                {
                    Fail(sim, world, entity, ref job, ReservationTarget.OfBuilding(ReservationLayer.Storage, job.Storage));
                }

                break;
            case JobPhase.ToSource when !walking:
                if (!IsNear(sim, world, entity, job.GoalTile))
                {
                    Fail(sim, world, entity, ref job, job.Kind == JobKind.Tidy
                        ? ReservationTarget.OfBuilding(ReservationLayer.Yard, job.Building)
                        : ReservationTarget.OfBuilding(ReservationLayer.Stock, job.Kind == JobKind.Haul ? job.Building : job.Storage));
                }
                else if (job.Kind == JobKind.Haul)
                {
                    TakeHaulLoad(sim, world, entity, ref job);
                }
                else if (job.Kind == JobKind.Tidy)
                {
                    TakeYardLoad(sim, world, entity, ref job);
                }
                else
                {
                    TakeInput(sim, world, entity, ref job);
                }

                break;
        }
    }

    // Next to the target: gathering, farming, mining and planting start to work; a craft worker hands in its input or
    // starts a cycle.
    private static void Arrive(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        switch (job.Kind)
        {
            case JobKind.Farm or JobKind.Mine:
                job = job with { Phase = JobPhase.Working, WorkLeft = CycleTicksOf(WorkOf(sim, world, job.Building)) * JobBoard.BaseSpeedPermille };
                return;
            case JobKind.Craft:
                ArriveAtWorkshop(sim, world, entity, ref job);
                return;
            case JobKind.Plant:
                job = job with { Phase = JobPhase.Working, WorkLeft = sim.Content.Regrowth.PlantActionTicks * JobBoard.BaseSpeedPermille };
                return;
            case JobKind.Train:
                ArriveTrain(sim, world, entity, ref job);
                return;
            case JobKind.Build:
                job = job with { Phase = JobPhase.Working, WorkLeft = sim.Content.Labor.BuildActionTicks * JobBoard.BaseSpeedPermille };
                return;
            default:
                job = job with { Phase = JobPhase.Working, WorkLeft = GatherWorkLeft(sim, GatherDefOf(sim, job.Kind)) };
                return;
        }
    }

    // One tick of work at the resident's speed; at the end of an action or cycle its yield.
    private static void Work(Simulation sim, GameWorld world, EntityId entity, Resident resident, ref ResidentJob job)
    {
        // Wave 3 (К15): when the season stops the fields, a field cycle in progress gives nothing; the farmer takes its load home.
        if (job.Kind == JobKind.Farm && !Economy.Seasons.FieldsGrow(sim))
        {
            if (job.IsCarrying)
            {
                LeaveToDeliver(sim, world, entity, ref job, "the fields sleep this season");
            }
            else
            {
                End(sim, world, entity, ref job, "the fields sleep this season");
            }

            return;
        }

        int speed = job.Kind switch
        {
            JobKind.Craft => CraftSpeedPermille(sim, world, resident, job.Building),
            JobKind.Train => JobBoard.SkillSpeedPermille(sim, resident, -1), // a drill takes its time whatever the skill
            _ => JobBoard.WorkSpeedPermille(sim, resident, job.Kind),
        };
        int left = job.WorkLeft - speed;
        if (left > 0)
        {
            job = job with { WorkLeft = left };
            return;
        }

        if (job.Kind == JobKind.Train)
        {
            FinishTrainCycle(sim, world, entity, ref job);
            return;
        }

        if (job.Kind == JobKind.Build)
        {
            FinishBuildAction(sim, world, ref job);
            return;
        }

        if (job.Kind == JobKind.Plant)
        {
            PassabilityGrid plantGrid = world.Pathfinder.Grid;
            bool planted = world.Tiles.Plant(plantGrid.XOf(job.TargetTile), plantGrid.YOf(job.TargetTile));
            if (planted)
            {
                job = job with { FelledTrees = Math.Max(0, job.FelledTrees - sim.Content.Regrowth.TreesPerSapling) };
            }

            End(sim, world, entity, ref job, planted ? "the sapling is planted" : "the tile was taken");
            return;
        }

        if (job.Kind == JobKind.Farm)
        {
            Harvest(sim, world, entity, ref job);
            return;
        }

        if (job.Kind == JobKind.Mine)
        {
            MineCycle(sim, world, entity, ref job);
            return;
        }

        if (job.Kind == JobKind.Craft)
        {
            FinishCycle(sim, world, entity, ref job);
            return;
        }

        GatherDef def = GatherDefOf(sim, job.Kind);
        int capacity = sim.Content.Economy.CarryCapacity;
        PassabilityGrid grid = world.Pathfinder.Grid;
        int x = grid.XOf(job.TargetTile);
        int y = grid.YOf(job.TargetTile);
        int taken = world.Tiles.TakeResource(x, y, Math.Min(JobBoard.ResidentGatherYield(sim, def.YieldPerAction), Math.Max(0, capacity - job.CarryCount)));
        job = job with { CarryItem = ItemId(sim.Content, def.Item), CarryCount = job.CarryCount + taken, WorkLeft = 0 };
        world.Ledger.Add(Economy.LedgerFlow.Gathered, job.CarryItem, taken);
        if (job.Kind == JobKind.Chop && taken > 0 && world.Tiles.GetFlora(x, y) == Tiles.FloraState.Stump)
        {
            // The tree is felled (P-70): one more to replant, near this tile.
            job = job with { FelledTrees = Math.Min(job.FelledTrees + 1, sim.Content.Regrowth.MaxFelledTrees), ReplantTile = job.TargetTile };
        }

        if (taken > 0 && job.CarryCount < capacity && world.Tiles.GetEffectiveAmount(x, y) > 0 && StillWanted(sim, world, entity, job.Kind, job.CarryItem))
        {
            job = job with { WorkLeft = GatherWorkLeft(sim, def) };
        }
        else if (!TryHeadToStorage(sim, world, entity, ref job))
        {
            End(sim, world, entity, ref job, "no storage has room for the load");
        }
    }

    // A field cycle is done: the farmer takes the yield into its own load and works the next cycle while one more yield
    // fits; then it leaves the field (the slot is released, another farmer may take it) and delivers the load as a
    // Deliver job. When no storage takes the load the job ends and the load stays with the farmer (the residents window
    // shows why, JobBoard.LoadRefusal).
    private static void Harvest(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        WorkDef def = WorkOf(sim, world, job.Building);
        FieldCycle work = FieldCycleOf(sim, def);
        int capacity = sim.Content.Economy.CarryCapacity;
        int harvested = Math.Min(work.Yield, Math.Max(0, capacity - job.CarryCount));
        job = job with { CarryItem = work.Item, CarryCount = job.CarryCount + harvested, WorkLeft = 0 };
        world.Ledger.Add(Economy.LedgerFlow.Harvested, work.Item, harvested);
        if (job.CarryCount + work.Yield <= capacity && StillWanted(sim, world, entity, JobKind.Farm, work.Item))
        {
            job = job with { WorkLeft = work.CycleTicks * JobBoard.BaseSpeedPermille };
            return;
        }

        LeaveToDeliver(sim, world, entity, ref job, "no storage has room for the harvest");
    }

    // A mine cycle is done: the miner takes the yield from the vein tiles under the mine (Mines) into its own load and
    // works the next cycle while the vein still holds the carried item and one more yield fits; then it delivers the
    // load like a farmer.
    private static void MineCycle(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        Building building = world.Buildings.Get(job.Building);
        WorkDef work = WorkOf(sim, world, job.Building);
        int yield = work.Yield ?? throw new InvalidOperationException($"Work '{work.Job}' has no yield.");
        int capacity = sim.Content.Economy.CarryCapacity;
        (WorldGen.ResourceKind vein, _) = Mines.VeinUnder(sim.Content, world, building);
        DefId item = Mines.ItemOf(sim.Content, vein);
        if (!job.IsCarrying || job.CarryItem == item)
        {
            int taken = Mines.Take(sim.Content, world, building, vein, Math.Min(yield, Math.Max(0, capacity - job.CarryCount)));
            job = job with { CarryItem = item, CarryCount = job.CarryCount + taken, WorkLeft = 0 };
            world.Ledger.Add(Economy.LedgerFlow.Gathered, item, taken);
        }

        (WorldGen.ResourceKind next, _) = Mines.VeinUnder(sim.Content, world, building);
        if (next == vein && job.CarryItem == item && job.CarryCount + yield <= capacity && StillWanted(sim, world, entity, JobKind.Mine, item))
        {
            job = job with { WorkLeft = work.CycleTicks!.Value * JobBoard.BaseSpeedPermille };
            return;
        }

        LeaveToDeliver(sim, world, entity, ref job, "no storage has room for the load");
    }

    // A worker of a building (field, mine, workshop) with a full load: it releases the work slot (another worker may take it)
    // and delivers the load as a Deliver job, or ends the job keeping the load when no storage takes it.
    private static void LeaveToDeliver(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job, string why)
    {
        world.Reservations.ReleaseAll(entity);
        job = job with { Kind = JobKind.Deliver, Phase = JobPhase.None, Building = EntityId.None, TargetTile = -1, GoalTile = -1, WorkLeft = 0 };
        if (!TryHeadToStorage(sim, world, entity, ref job))
        {
            End(sim, world, entity, ref job, why);
        }
    }

    // At the storage: what fits goes in; a rest stays with the resident and is delivered again (a haul's to a main storage).
    private static void HandIn(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        int added = Storages.Deposit(sim, job.Storage, job.CarryItem, job.CarryCount);
        int left = job.CarryCount - added;
        if (left > 0 && job.Kind != JobKind.Haul && Yards.TakesIntoYard(sim, job.Storage, job.CarryItem))
        {
            // Wave 1b (ECO-053): what does not fit waits in the storage's yard, not in the resident's hands.
            Yards.Leave(world, job.Storage, job.CarryItem, left);
            left = 0;
        }

        job = left == 0 ? job with { CarryItem = default, CarryCount = 0 } : job with { CarryCount = left };
        EndHaulOrJob(sim, world, entity, ref job, left == 0 ? "the load is stored" : "the storage was full");
    }

    // Ends the job; a haul with a load in hand goes on to another main storage (TryHaulOn).
    private static void EndHaulOrJob(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job, string why)
    {
        (bool haul, EntityId outpost) = (job.Kind == JobKind.Haul && job.IsCarrying, job.Building);
        End(sim, world, entity, ref job, why);
        if (haul)
        {
            TryHaulOn(sim, world, entity, ref job, outpost);
        }
    }

    // An idle resident looks for work: its own load first, then the job types tier by tier.
    private static void Think(Simulation sim, GameWorld world, EntityId entity, Resident resident, ref ResidentJob job, ref int checkedTiles)
    {
        bool started;
        if (job.IsCarrying)
        {
            started = TryHeadToStorage(sim, world, entity, ref job);
            if (started)
            {
                job = job with { Kind = JobKind.Deliver };
            }
            else
            {
                // No storage takes the load at all (none built, every filter refuses it, or the outpost waits for its convoy):
                // the residents window shows why (JobBoard.LoadRefusal). It keeps the load and still builds or plants (wave 1b).
                EconomyRules.WarnIfNowhereToPut(sim, world, job.CarryItem, job.CarryCount);
                started = TryStartHandsWork(sim, world, entity, resident, ref job, ref checkedTiles);
            }
        }
        else
        {
            started = TryTakeJob(sim, world, entity, resident, ref job, ref checkedTiles);
        }

        if (started)
        {
            job = job with { IdleLooks = 0 };
            if (sim.Log.IsEnabled(LogLevel.Debug))
            {
                Log(sim, LogLevel.Debug, $"{entity} takes {JobKinds.NameOf(job.Kind)}: {DescribeTarget(job)}");
            }

            return;
        }

        // Nothing found: the wait before the next look doubles with every such look, up to the cap (decision of M3a wave
        // 3: dozens of residents without work re-scanning the whole territory every few ticks cost the bot simulation most
        // of its time).
        EconomyBalanceDef economy = sim.Content.Economy;
        if (TendWounded(sim, world, entity))
        {
            // Wave 4 (ECO-039): a healer with someone to treat looks again soon, as the wounded move and heal.
            job = job with { NextThinkTick = sim.Tick + economy.ThinkIntervalTicks, IdleLooks = 0 };
            return;
        }

        int looks = Math.Min(job.IdleLooks + 1, ResidentJob.MaxIdleLooks);
        long wait = Math.Min((long)economy.ThinkIntervalTicks << (looks - 1), economy.IdleThinkMaxIntervalTicks);
        job = job with { NextThinkTick = sim.Tick + wait, IdleLooks = looks };
        Park(sim, world, entity);
    }

    // Wave 4 (ECO-039, Combat.Healing): an idle healer walks to the most wounded and stands within reach of it; false when it is
    // no healer or nobody is wounded (it parks like anyone).
    private static bool TendWounded(Simulation sim, GameWorld world, EntityId entity)
    {
        if (sim.Content.Combat.Specialists is not { } work || !Combat.Healing.IsHealer(sim, entity))
        {
            return false;
        }

        EntityId patient = Combat.Healing.PatientOf(sim, entity);
        if (patient == EntityId.None)
        {
            return false;
        }

        Position at = sim.Positions.Get(entity);
        Position to = sim.Positions.Get(patient);
        ref Mover mover = ref world.Movers.Get(entity);
        if (AgentMovement.Distance(at.TileX, at.TileY, to.TileX, to.TileY) > work.HealRangeTiles
            && (!mover.IsMoving || AgentMovement.Distance(world.Pathfinder.Grid.XOf(mover.Goal), world.Pathfinder.Grid.YOf(mover.Goal), to.TileX, to.TileY) > work.HealRangeTiles)
            && AgentMovement.TryPlan(sim, world, entity, world.Pathfinder.Grid.Index(to.TileX, to.TileY), Math.Max(1, work.HealRangeTiles - 1), sprint: false,
                out Mover planned))
        {
            mover = planned;
        }

        return true;
    }

    private static bool TryTakeJob(Simulation sim, GameWorld world, EntityId entity, Resident resident, ref ResidentJob job, ref int checkedTiles)
    {
        Position position = sim.Positions.Get(entity);
        PassabilityGrid grid = world.Pathfinder.Grid;
        if (!grid.Contains(position.TileX, position.TileY))
        {
            return false;
        }

        int component = world.Pathfinder.Connectivity.GetComponent(grid.Index(position.TileX, position.TileY));
        if (component == ConnectivityMap.NoComponent)
        {
            return false;
        }

        var at = new Spot(position.TileX, position.TileY, component);
        // A member of an outpost's convoy joins it before any work, its workplace's too (28.10.2026: a miner does not go back
        // into the mine while its convoy gathers).
        if (TryJoinConvoy(sim, world, entity, ref job) || TryStartAtWorkplace(sim, world, entity, resident, at, ref job))
        {
            return true;
        }

        ProfessionDef profession = sim.Content.Get<ProfessionDef>(resident.Profession);

        // Planting is owed work (P-70): only a resident that felled trees plants, and then before the rest of that tier,
        // so a lumberjack alternates felling and replanting instead of planting only when nothing is left to fell.
        // A job type the profession may not take is never given, whatever the priorities say (soldiers, craftsmen:
        // WorkPriorities.Allows).
        bool owesSapling = OwesSapling(sim, job) && WorkPriorities.Allows(profession, JobKind.Plant);
        for (int tier = 1; tier <= WorkPriorities.Max; tier++)
        {
            if (owesSapling && resident.Priorities.Get(JobKind.Plant) == tier && TryStartPlant(sim, world, entity, at, ref job, ref checkedTiles))
            {
                return true;
            }

            foreach (JobKind kind in JobKinds.TierOrder)
            {
                if (resident.Priorities.Get(kind) != tier || !WorkPriorities.Allows(profession, kind))
                {
                    continue;
                }

                bool started = kind switch
                {
                    JobKind.Farm or JobKind.Mine => TryStartCycleWork(sim, world, entity, resident, kind, at, ref job),
                    JobKind.Craft => TryStartCraft(sim, world, entity, resident, at, ref job),
                    JobKind.Chop or JobKind.Quarry or JobKind.Forage => TryStartGather(sim, world, entity, kind, at, ref job, ref checkedTiles),
                    JobKind.Train => TryStartTrain(sim, world, entity, at, ref job),
                    _ => false, // planting was tried above
                };
                if (started)
                {
                    return true;
                }
            }
        }

        // Wave 1b (К12): nothing of its own (no work, or its stock reached the limit): hands work, not another trade's.
        return TryStartHandsWork(sim, world, entity, resident, ref job, ref checkedTiles);
    }

    private static bool TryStartGather(Simulation sim, GameWorld world, EntityId entity, JobKind kind, Spot at, ref ResidentJob job, ref int checkedTiles)
    {
        // Nothing is gathered that no storage could take: the load would stay with the resident and block it (decision of
        // M3a wave 3, found by the bot simulation); nor what reached its stock limit (wave 1b, ECO-003). An outpost's resident counts
        // the storages on the outpost's land only (27.10.2026).
        DefId item = ItemId(sim.Content, GatherDefOf(sim, kind).Item);
        if ((kind == JobKind.Forage && !Economy.Seasons.CanForage(sim)) || !StockLimits.IsWanted(sim, item) || WorkTerritory(sim, world, entity) is not { } territory
            || Storages.FindNearest(sim, at.X, at.Y, item, entity, DeliveryScope(sim, world, entity, world.Residents.Get(entity), item), out _) == EntityId.None)
        {
            return false;
        }

        int tile = JobSearch.FindNode(sim, world, entity, JobKinds.ResourceOf(kind), at.X, at.Y, territory, sim.Content.Economy.JobSearchMarginTiles,
            at.Component, ref checkedTiles);
        if (tile < 0)
        {
            return false;
        }

        ReservationTarget target = ReservationTarget.OfTile(tile);
        if (!AgentMovement.TryPlan(sim, world, entity, tile, WorkRange, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        if (!world.Reservations.TryReserveAll(entity, [new ReservationRequest(target, default, 1, 1)]))
        {
            return false;
        }

        world.Movers.Get(entity) = mover;
        job = job with { Kind = kind, Phase = JobPhase.ToTarget, Building = EntityId.None, TargetTile = tile, Storage = EntityId.None, GoalTile = tile, WorkLeft = 0 };
        return true;
    }

    /// <summary>
    /// The stock of <paramref name="item"/> reached the hold the player just set (wave 1b, <see cref="StockLimits.OrderSet"/>):
    /// every chop, quarry, forage, farm and mine job of it ends now. A worker with a load leaves to deliver it (or keeps it when no storage takes it), one without looks for
    /// other work at once.
    /// </summary>
    internal static void StopGathering(Simulation sim, GameWorld world, DefId item)
    {
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            ref ResidentJob job = ref world.Jobs.Get(owners[i]);
            if (!GathersItem(sim, world, job, item))
            {
                continue;
            }

            if (job.IsCarrying)
            {
                LeaveToDeliver(sim, world, owners[i], ref job, "its stock limit is reached and no storage takes the load");
            }
            else
            {
                End(sim, world, owners[i], ref job, "its stock limit is reached");
            }
        }
    }

    // True for a gathering, field or mine job that yields `item`.
    private static bool GathersItem(Simulation sim, GameWorld world, ResidentJob job, DefId item)
    {
        if (JobKinds.IsGathering(job.Kind))
        {
            return ItemId(sim.Content, GatherDefOf(sim, job.Kind).Item) == item;
        }

        return job.Kind is JobKind.Farm or JobKind.Mine && world.Buildings.TryGet(job.Building, out Building building)
            && Construction.LevelOf(sim.Content, building).Work is { } work && TryCycleOf(sim, world, building, work, out FieldCycle cycle)
            && cycle.Item == item;
    }

    // True when the resident owes a sapling: it felled at least TreesPerSapling trees since its last planting.
    private static bool OwesSapling(Simulation sim, ResidentJob job) =>
        job.ReplantTile >= 0 && job.FelledTrees >= sim.Content.Regrowth.TreesPerSapling;

    // Planting (FR-WORLD-04, P-70): a free tile near the last felled tree inside the territory, reserved like a node. Step 1 of
    // the concept rework (A1-17): with no forest edge away from the buildings there, the debt is forgiven (cleared land stays clear).
    private static bool TryStartPlant(Simulation sim, GameWorld world, EntityId entity, Spot at, ref ResidentJob job, ref int checkedTiles)
    {
        if (WorkTerritory(sim, world, entity) is not { } territory)
        {
            return false;
        }

        int tile = JobSearch.FindPlantTile(sim, world, entity, job.ReplantTile, territory, at.Component, ref checkedTiles);
        if (tile < 0)
        {
            Log(sim, LogLevel.Info, $"{entity} plants none of its {job.FelledTrees} felled trees: no forest edge away from the buildings near the last one");
            job = job with { FelledTrees = 0 };
            return false;
        }

        ReservationTarget target = ReservationTarget.OfTile(tile);
        if (!AgentMovement.TryPlan(sim, world, entity, tile, WorkRange, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        if (!world.Reservations.TryReserveAll(entity, [new ReservationRequest(target, default, 1, 1)]))
        {
            return false;
        }

        world.Movers.Get(entity) = mover;
        job = job with { Kind = JobKind.Plant, Phase = JobPhase.ToTarget, Building = EntityId.None, TargetTile = tile, Storage = EntityId.None, GoalTile = tile, WorkLeft = 0 };
        return true;
    }

    // A field or a mine (`kind`): the building with a free slot and something to yield that is nearest by weight; `only`:
    // the building the resident is assigned to (its crew looks there first), or None for every building.
    private static bool TryStartCycleWork(Simulation sim, GameWorld world, EntityId entity, Resident resident, JobKind kind, Spot at, ref ResidentJob job,
        EntityId only = default, bool foodOnly = false)
    {
        EntityId best = EntityId.None;
        int bestGoal = -1;
        long bestWeight = long.MaxValue;
        int slots = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if ((only != EntityId.None && owners[i] != only)
                || !TryGetWorkplace(sim, world, owners[i], kind, out Building building, out WorkDef? work)
                || !TryCycleOf(sim, world, building, work, out FieldCycle cycle) || !StockLimits.IsWanted(sim, cycle.Item)
                || (foodOnly && sim.Content.Get<ItemDef>(cycle.Item).FoodValue <= 0))
            {
                continue;
            }

            // A worker carries its yield itself: it may come with a load of the building's item while one more yield fits.
            ReservationTarget target = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, owners[i]);
            bool loadFits = !job.IsCarrying
                || (job.CarryItem == cycle.Item && job.CarryCount + cycle.Yield <= sim.Content.Economy.CarryCapacity);
            if (!loadFits || !HasOpenSlot(world, owners[i], entity, work.Slots) || world.Reservations.IsBanned(entity, target, sim.Tick))
            {
                continue;
            }

            int goal = JobSearch.ApproachTile(sim.Content, world, building, at.X, at.Y, at.Component);
            long weight = goal < 0 ? long.MaxValue : JobBoard.Weight(sim, resident, kind, at.DistanceTo(world, goal), cycle.CycleTicks);

            // Like gathering: nothing is harvested or mined that no storage could take (the load would only block the
            // worker); a field whose item has no room does not keep the worker from another field's.
            if (weight < bestWeight
                && Storages.FindNearest(sim, at.X, at.Y, cycle.Item, entity, DeliveryScope(sim, world, entity, resident, cycle.Item), out _) != EntityId.None)
            {
                (best, bestGoal, bestWeight, slots) = (owners[i], goal, weight, work.Slots);
            }
        }

        if (best == EntityId.None)
        {
            return false;
        }

        ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, best);
        if (!TryPlanAndReserve(sim, world, entity, bestGoal, slot, [new ReservationRequest(slot, default, 1, slots)]))
        {
            return false;
        }

        job = job with { Kind = kind, Phase = JobPhase.ToTarget, Building = best, TargetTile = -1, Storage = EntityId.None, GoalTile = bestGoal, WorkLeft = 0 };
        return true;
    }

    // Plans the walk to `goal`, then reserves every request; a path that cannot be planned bans `target`.
    private static bool TryPlanAndReserve(Simulation sim, GameWorld world, EntityId entity, int goal, ReservationTarget target, ReadOnlySpan<ReservationRequest> requests)
    {
        if (!AgentMovement.TryPlan(sim, world, entity, goal, WorkRange, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        if (!world.Reservations.TryReserveAll(entity, requests))
        {
            return false;
        }

        world.Movers.Get(entity) = mover;
        return true;
    }

    // The load goes to the nearest storage with room (among the storages the resident delivers to, DeliveryScope): reserve
    // the room, walk there. False (nothing changed but a ban of an unreachable storage) when no storage takes it.
    private static bool TryHeadToStorage(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        // A haul's load goes to the main storages only, whoever carries it (28.10.2026: a miner of the convoy too).
        Position position = sim.Positions.Get(entity);
        StorageScope scope = job.Kind == JobKind.Haul ? StorageScope.Main : DeliveryScope(sim, world, entity, world.Residents.Get(entity), job.CarryItem);
        EntityId storage = Storages.FindNearest(sim, position.TileX, position.TileY, job.CarryItem, entity, scope, out int room);
        if (storage == EntityId.None && job.Kind != JobKind.Haul && scope.Within is null)
        {
            // Wave 1b (ECO-053): no stack has room, so the load goes to the yard of the nearest main storage that takes it and
            // waits there; an outpost's people wait for their convoy instead (28.10.2026).
            storage = Yards.FindNearest(sim, position.TileX, position.TileY, job.CarryItem, entity);
            room = job.CarryCount;
        }

        if (storage == EntityId.None)
        {
            return false;
        }

        ReservationTarget into = ReservationTarget.OfBuilding(ReservationLayer.Storage, storage);
        if (!TryPlanTo(sim, world, entity, storage, out int goal))
        {
            world.Reservations.Ban(entity, into, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        int amount = Math.Min(room, job.CarryCount);
        if (!world.Reservations.TryReserveAll(entity, [new ReservationRequest(into, job.CarryItem, amount, world.Reservations.AmountReserved(into) + room)]))
        {
            return false;
        }

        job = job with { Phase = JobPhase.ToStorage, Storage = storage, GoalTile = goal, WorkLeft = 0 };
        return true;
    }

    // Plans the resident's walk to the building's nearest approachable footprint tile and sets its mover.
    private static bool TryPlanTo(Simulation sim, GameWorld world, EntityId entity, EntityId building, out int goal)
    {
        Position position = sim.Positions.Get(entity);
        PassabilityGrid grid = world.Pathfinder.Grid;
        goal = -1;
        if (!grid.Contains(position.TileX, position.TileY) || !world.Buildings.TryGet(building, out Building target))
        {
            return false;
        }

        int component = world.Pathfinder.Connectivity.GetComponent(grid.Index(position.TileX, position.TileY));
        goal = component == ConnectivityMap.NoComponent
            ? -1
            : JobSearch.ApproachTile(sim.Content, world, target, position.TileX, position.TileY, component);
        if (goal < 0 || !AgentMovement.TryPlan(sim, world, entity, goal, WorkRange, sprint: false, out Mover mover))
        {
            return false;
        }

        world.Movers.Get(entity) = mover;
        return true;
    }

    // An idle resident without work stands on a free tile next to the center, or next to its outpost (P-58; see the class remarks).
    private static void Park(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId center = ParkingBuilding(sim, world, entity);
        if (center == EntityId.None || world.Movers.Get(entity).IsMoving)
        {
            return;
        }

        Building building = world.Buildings.Get(center);
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        Position position = sim.Positions.Get(entity);
        if (!grid.Contains(position.TileX, position.TileY))
        {
            return;
        }

        int here = grid.Index(position.TileX, position.TileY);
        int rings = ParkingRings(width, height, world.Residents.Count);
        var taken = new List<int>();
        bool shared = false;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            if (owners[i] == entity)
            {
                continue;
            }

            Mover other = world.Movers.Get(owners[i]);
            Position at = sim.Positions.Get(owners[i]);
            int tile = other.IsMoving ? other.Goal : grid.Contains(at.TileX, at.TileY) ? grid.Index(at.TileX, at.TileY) : -1;
            taken.Add(tile);
            shared |= !other.IsMoving && tile == here && owners[i].Index < entity.Index;
        }

        // Nobody parks in a river (it is waded, not stood in).
        WorldGen.TerrainMap terrain = world.Map.Terrain;
        int ring = RingOf(building, width, height, position.TileX, position.TileY);
        if (ring >= 1 && ring <= rings && !shared && !terrain.IsRiver(position.TileX, position.TileY))
        {
            return;
        }

        taken.Sort();
        int component = world.Pathfinder.Connectivity.GetComponent(here);
        int maxRing = Math.Max(rings, Construction.CurrentEra(sim).TerritoryRadius);
        for (int r = 1; r <= maxRing; r++)
        {
            for (int y = building.Y - r; y < building.Y + height + r; y++)
            {
                for (int x = building.X - r; x < building.X + width + r; x++)
                {
                    if (RingOf(building, width, height, x, y) != r || !grid.Contains(x, y) || terrain.IsRiver(x, y))
                    {
                        continue;
                    }

                    int tile = grid.Index(x, y);
                    if (component != ConnectivityMap.NoComponent && world.Pathfinder.Connectivity.GetComponent(tile) == component
                        && taken.BinarySearch(tile) < 0 && AgentMovement.TryPlan(sim, world, entity, tile, 0, sprint: false, out Mover mover))
                    {
                        world.Movers.Get(entity) = mover;
                        return;
                    }
                }
            }
        }
    }

    // Rings around a w × h footprint needed for one tile per resident: ring r has 2(w + 2r) + 2(h + 2r) − 4 tiles.
    private static int ParkingRings(int width, int height, int population)
    {
        int rings = 1;
        long tiles = (2L * (width + 2)) + (2L * (height + 2)) - 4;
        while (tiles < population)
        {
            rings++;
            tiles += (2L * (width + (2 * rings))) + (2L * (height + (2 * rings))) - 4;
        }

        return rings;
    }

    // Chebyshev distance from a tile to the footprint rectangle (0 inside it).
    private static int RingOf(Building building, int width, int height, int x, int y)
    {
        int dx = Math.Max(Math.Max(building.X - x, 0), x - (building.X + width - 1));
        int dy = Math.Max(Math.Max(building.Y - y, 0), y - (building.Y + height - 1));
        return Math.Max(dx, dy);
    }

    // The single release point: the job's reservations end, a walk towards it stops, the load stays.
    private static void End(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job, string why)
    {
        world.Reservations.ReleaseAll(entity);
        ref Mover mover = ref world.Movers.Get(entity);
        if (mover.IsMoving)
        {
            mover = mover.Halt();
        }

        if (sim.Log.IsEnabled(LogLevel.Debug))
        {
            Log(sim, LogLevel.Debug, $"{entity} ends {JobKinds.NameOf(job.Kind)}: {why}");
        }

        job = job.Cleared(sim.Tick);
    }

    // The target could not be reached: banned for the cooldown, the job ends (a haul with a load tries another main storage).
    private static void Fail(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job, ReservationTarget target)
    {
        world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
        Log(sim, LogLevel.Info, $"{entity} cannot reach {target}; banned for {sim.Content.Economy.JobRetryCooldownTicks} ticks");
        EndHaulOrJob(sim, world, entity, ref job, "the target cannot be reached");
    }

    private static bool IsTargetValid(Simulation sim, GameWorld world, EntityId entity, ResidentJob job)
    {
        if (job.Phase == JobPhase.ToStorage)
        {
            return Storages.Accepts(sim, job.Storage, job.CarryItem);
        }

        if (JobKinds.IsGathering(job.Kind))
        {
            PassabilityGrid grid = world.Pathfinder.Grid;
            return world.Tiles.GetEffectiveResource(grid.XOf(job.TargetTile), grid.YOf(job.TargetTile)) == JobKinds.ResourceOf(job.Kind);
        }

        if (job.Kind == JobKind.Plant)
        {
            PassabilityGrid grid = world.Pathfinder.Grid;
            return world.Tiles.CanPlant(grid.XOf(job.TargetTile), grid.YOf(job.TargetTile));
        }

        if (job.Kind == JobKind.Craft)
        {
            return IsCraftTargetValid(sim, world, job);
        }

        if (job.Kind == JobKind.Mine)
        {
            return TryGetWorkplace(sim, world, job.Building, JobKind.Mine, out Building mine, out _)
                && Mines.VeinUnder(sim.Content, world, mine).Kind != WorldGen.ResourceKind.None;
        }

        if (job.Kind == JobKind.Train)
        {
            return TryGetTrainingGround(sim, world, job.Building, out _);
        }

        if (job.Kind == JobKind.Build)
        {
            return IsBuildSite(world, job.Building);
        }

        if (job.Kind == JobKind.Tidy)
        {
            // On the way to the yard: the goods still wait there and the storage it carries them to still takes them.
            return world.Buildings.TryGet(job.Building, out Building yard) && Construction.IsAvailableStorage(world, job.Building, yard)
                && world.Reservations.TryGet(entity, ReservationTarget.OfBuilding(ReservationLayer.Yard, job.Building), out Reservation held)
                && world.YardCount(job.Building, held.Item) > 0 && Storages.Accepts(sim, job.Storage, held.Item);
        }

        if (job.Kind == JobKind.Haul)
        {
            // On the way to the outpost (ToSource): it still holds stock and the main storage still stands; waiting there with
            // the load: the main storage still takes it.
            return job.Phase == JobPhase.Waiting
                ? Storages.Accepts(sim, job.Storage, job.CarryItem)
                : Storages.IsAvailableStorage(sim, job.Building) && IsStorageBuilding(sim, world, job.Storage);
        }

        return job.Kind == JobKind.Farm && TryGetWorkplace(sim, world, job.Building, JobKind.Farm, out _, out _);
    }

    // An active building of the player's settlement where residents do `kind`.
    private static bool TryGetWorkplace(Simulation sim, GameWorld world, EntityId entity, JobKind kind, out Building building,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WorkDef? work)
    {
        work = null;
        if (!world.Buildings.TryGet(entity, out building) || building.State != BuildingState.Active || building.Settlement != Building.PlayerSettlement)
        {
            return false;
        }

        work = Construction.LevelOf(sim.Content, building).Work;
        return work is not null && string.Equals(work.Job, JobKinds.NameOf(kind), StringComparison.Ordinal);
    }

    private static bool IsNear(Simulation sim, GameWorld world, EntityId entity, int tile)
    {
        Position position = sim.Positions.Get(entity);
        PassabilityGrid grid = world.Pathfinder.Grid;
        return AgentMovement.Distance(position.TileX, position.TileY, grid.XOf(tile), grid.YOf(tile)) <= WorkRange;
    }

    private static ReservationTarget TargetOf(ResidentJob job) => job.Kind switch
    {
        JobKind.Farm or JobKind.Craft or JobKind.Mine or JobKind.Train or JobKind.Build => ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, job.Building),
        _ => ReservationTarget.OfTile(job.TargetTile),
    };

    // The targets a job must hold in its phase.
    private static IEnumerable<ReservationTarget> RequiredTargets(ResidentJob job)
    {
        if (JobKinds.IsGathering(job.Kind) || job.Kind == JobKind.Plant)
        {
            yield return ReservationTarget.OfTile(job.TargetTile);
        }
        else if (job.Kind is JobKind.Farm or JobKind.Craft or JobKind.Mine or JobKind.Build)
        {
            yield return ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, job.Building);
        }

        // The room for a load on its way (a convoy member waiting with its load holds it too), or the stock a craft worker goes
        // to take; a hauler on its way to the outpost holds both the outpost's stock and the room at the main storage.
        if (job.Phase is JobPhase.ToStorage or JobPhase.Waiting)
        {
            yield return ReservationTarget.OfBuilding(ReservationLayer.Storage, job.Storage);
        }
        else if (job.Phase == JobPhase.ToSource && job.Kind == JobKind.Tidy)
        {
            yield return ReservationTarget.OfBuilding(ReservationLayer.Yard, job.Building);
            yield return ReservationTarget.OfBuilding(ReservationLayer.Storage, job.Storage);
        }
        else if (job.Phase == JobPhase.ToSource && job.Kind == JobKind.Haul)
        {
            yield return ReservationTarget.OfBuilding(ReservationLayer.Stock, job.Building);
            yield return ReservationTarget.OfBuilding(ReservationLayer.Storage, job.Storage);
        }
        else if (job.Phase == JobPhase.ToSource)
        {
            yield return ReservationTarget.OfBuilding(ReservationLayer.Stock, job.Storage);
        }
    }

    // True when `reservation` is one of the targets `job` holds, with a fitting item and amount.
    private static bool Requires(Simulation sim, ResidentJob job, Reservation reservation)
    {
        bool counted = ReservationManager.IsCounted(reservation.Target.Layer);
        bool itemOk = counted
            ? reservation.Item.Value >= 1 && reservation.Item.Value <= sim.Content.Count && sim.Content.Get(reservation.Item) is ItemDef
            : reservation.Item == default && reservation.Amount == 1;
        return itemOk && RequiredTargets(job).Contains(reservation.Target);
    }

    private static bool IsValid(Simulation sim, GameWorld world, ResidentJob job, Resident resident)
    {
        int tiles = world.Size * world.Size;
        // The load is bounded by the highest carryCapacity the data may give, not the current one: a save made before the
        // capacity went down (20 to 10, 23.10.2026) still loads, and the oversized load is delivered as it is.
        bool carryOk = job.CarryCount == 0
            ? job.CarryItem == default
            : job.CarryCount > 0 && job.CarryCount <= MaxSavedLoad && job.CarryItem.Value >= 1
                && job.CarryItem.Value <= sim.Content.Count && sim.Content.Get(job.CarryItem) is ItemDef;
        // Live play ends a job whose storage is gone in the tick it went (IsTargetValid), so a saved job heading for a
        // storage (with a load, or empty-handed to take a recipe input) always names a storage building.
        bool storageOk = job.Phase switch
        {
            JobPhase.ToStorage or JobPhase.Waiting => job.CarryCount > 0 && IsStorageBuilding(sim, world, job.Storage),
            JobPhase.ToSource => job.CarryCount == 0 && IsStorageBuilding(sim, world, job.Storage),
            _ => job.Storage == EntityId.None,
        };
        bool workOk = job.Phase is JobPhase.Working or JobPhase.Waiting ? job.WorkLeft > 0 : job.WorkLeft == 0;
        bool goalOk = job.Kind == JobKind.None ? job.GoalTile == -1 : job.GoalTile >= 0 && job.GoalTile < tiles;
        bool shapeOk = job.Kind switch
        {
            JobKind.None => job.Phase == JobPhase.None && job.Building == EntityId.None && job.TargetTile == -1,
            JobKind.Chop or JobKind.Quarry or JobKind.Forage => job.Phase is JobPhase.ToTarget or JobPhase.Working or JobPhase.ToStorage
                && job.Building == EntityId.None && job.TargetTile >= 0 && job.TargetTile < tiles,
            JobKind.Plant => job.Phase is JobPhase.ToTarget or JobPhase.Working && job.Building == EntityId.None && job.CarryCount == 0
                && job.TargetTile >= 0 && job.TargetTile < tiles,
            JobKind.Farm => job.Phase is JobPhase.ToTarget or JobPhase.Working && job.TargetTile == -1
                && TryGetWorkplace(sim, world, job.Building, JobKind.Farm, out _, out WorkDef? work)
                && (job.CarryCount == 0 || job.CarryItem == FieldCycleOf(sim, work).Item),
            JobKind.Craft => job.TargetTile == -1 && IsCraftShapeValid(sim, world, job),
            // The vein may be empty in a save (another miner of a lower id took the last of it in the tick of the save);
            // the job ends in the next tick then, as it would have without the save.
            JobKind.Mine => job.Phase is JobPhase.ToTarget or JobPhase.Working && job.TargetTile == -1
                && TryGetWorkplace(sim, world, job.Building, JobKind.Mine, out _, out _)
                && (job.CarryCount == 0 || Mines.IsMineItem(sim.Content, job.CarryItem)),
            JobKind.Deliver => job.Phase == JobPhase.ToStorage && job.Building == EntityId.None && job.TargetTile == -1,
            JobKind.Train => IsTrainShapeValid(sim, world, job, resident),
            JobKind.Haul => IsHaulShapeValid(sim, world, job),
            // A site may have been finished in the tick of the save; the job ends in the next tick then.
            JobKind.Build => job.Phase is JobPhase.ToTarget or JobPhase.Working && job.TargetTile == -1 && world.Buildings.TryGet(job.Building, out Building site)
                && site.Settlement == Building.PlayerSettlement,
            JobKind.Tidy => job.TargetTile == -1 && (job.Phase == JobPhase.ToSource
                ? IsStorageBuilding(sim, world, job.Building)
                : job.Phase == JobPhase.ToStorage && job.Building == EntityId.None),
            _ => false,
        };
        bool leavingOk = resident.State != ResidentState.Leaving || (job.Kind == JobKind.None && job.CarryCount == 0);
        bool looksOk = job.IdleLooks >= 0 && job.IdleLooks <= ResidentJob.MaxIdleLooks && (job.Kind == JobKind.None || job.IdleLooks == 0);
        // Bounded by the most the data may give, not the current cap (like the load): live play clamps it.
        bool replantOk = job.FelledTrees is >= 0 and <= RegrowthBalanceDef.MaxSavedFelledTrees && job.ReplantTile >= -1 && job.ReplantTile < tiles;
        return Enum.IsDefined(job.Kind) && Enum.IsDefined(job.Phase) && carryOk && storageOk && workOk && goalOk && shapeOk && leavingOk
            && looksOk && replantOk && job.NextThinkTick >= 0;
    }

    private static bool IsStorageBuilding(Simulation sim, GameWorld world, EntityId entity) =>
        world.Buildings.TryGet(entity, out Building building) && Construction.IsStorage(Construction.DefOf(sim.Content, building));

    private static string DescribeTarget(ResidentJob job) => job.Phase == JobPhase.ToStorage
        ? $"load to storage {job.Storage}"
        : job.Phase == JobPhase.ToSource ? $"input from storage {job.Storage} for building {job.Building}"
        : job.Building != EntityId.None ? $"building {job.Building}" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"tile {job.TargetTile}");

    private static WorkDef WorkOf(Simulation sim, GameWorld world, EntityId building) =>
        Construction.LevelOf(sim.Content, world.Buildings.Get(building)).Work
            ?? throw new InvalidOperationException($"Building {building} has no work at its level.");

    // The cycle of a building's own work (every job but craft and mine gives it; the content check makes sure).
    private static FieldCycle FieldCycleOf(Simulation sim, WorkDef work) =>
        work is { CycleTicks: { } cycle, Item: { } item, Yield: { } yield }
            ? new FieldCycle(cycle, ItemId(sim.Content, item), yield)
            : throw new InvalidOperationException($"Work '{work.Job}' takes its cycle from a recipe or a vein.");

    // The next cycle of a field, or of a mine from its vein: false for a mine whose vein is empty.
    private static bool TryCycleOf(Simulation sim, GameWorld world, Building building, WorkDef work, out FieldCycle cycle)
    {
        if (!work.IsMine)
        {
            // Wave 3 (К15): a season without harvest has no field work.
            cycle = FieldCycleOf(sim, work);
            return Economy.Seasons.FieldsGrow(sim);
        }

        (WorldGen.ResourceKind vein, _) = Mines.VeinUnder(sim.Content, world, building);
        cycle = vein == WorldGen.ResourceKind.None ? default : new FieldCycle(CycleTicksOf(work), Mines.ItemOf(sim.Content, vein), work.Yield ?? 0);
        return vein != WorldGen.ResourceKind.None;
    }

    // Ticks of one cycle of a field or a mine (the content check makes sure they are given).
    private static int CycleTicksOf(WorkDef work) =>
        work.CycleTicks ?? throw new InvalidOperationException($"Work '{work.Job}' takes its cycle from a recipe.");

    // Work left at the start of one resident gathering action (JobBoard.ResidentGatherTicks: the hero's ticks, longer where the
    // scaled yield rounds up to one item, wave 3).
    private static int GatherWorkLeft(Simulation sim, GatherDef def) => JobBoard.ResidentGatherTicks(sim, def) * JobBoard.BaseSpeedPermille;

    private static GatherDef GatherDefOf(Simulation sim, JobKind kind) =>
        HeroRules.FindGatherDef(sim.Content.Hero, JobKinds.ResourceOf(kind))
            ?? throw new InvalidOperationException($"No gathering rule for the job {JobKinds.NameOf(kind)}.");

    private static DefId ItemId(ContentCatalog content, string item) =>
        content.TryGetId(item, out DefId id) ? id : throw new InvalidOperationException($"Item '{item}' is not in the content.");

    private static bool TryGetResident(Simulation sim, string kind, EntityId entity, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameWorld? world)
    {
        world = sim.World;
        if (world is not null && world.Residents.TryGet(entity, out Resident resident) && resident.State != ResidentState.Leaving)
        {
            return true;
        }

        Log(sim, LogLevel.Warning, $"{kind} ignored: {entity} is not a resident of the settlement");
        world = null;
        return false;
    }

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, LogCategory, "{message}", LogField.Of("message", message));

    // One cycle of a building's own work: ticks at base speed, the item and how many of it.
    private readonly record struct FieldCycle(int CycleTicks, DefId Item, int Yield);

    // Where a resident looks from: its tile and connectivity component.
    private readonly record struct Spot(int X, int Y, int Component)
    {
        public int DistanceTo(GameWorld world, int tile) =>
            AgentMovement.Distance(X, Y, world.Pathfinder.Grid.XOf(tile), world.Pathfinder.Grid.YOf(tile));
    }
}
