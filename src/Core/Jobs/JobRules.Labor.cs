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
/// Wave 1b (ADR 0021, К12): the laborers' pool and the hands work. A resident without work of its own — a laborer, or a trade
/// whose stock reached its limit or whose building has no place — does hands work instead of another trade's: while the food
/// is short of its limit a laborer helps on a food field and anybody gathers berries; a former lumberjack plants the saplings
/// it owes; anybody helps at a construction or upgrade site (<see cref="JobKind.Build"/>) and unloads a storage's yard into a
/// storage with room (<see cref="JobKind.Tidy"/>). "+" at a workplace takes a free laborer only; the player picks anybody
/// else by hand (<see cref="AssignResidentCommand"/>).
/// </summary>
internal static partial class JobRules
{
    /// <summary>
    /// A resident's trade changes (wave 1b): the new profession's priorities, a running job ends (a load stays and is
    /// delivered), an assignment to a building ends, and a <see cref="ResidentEventKind.ProfessionChanged"/> event says why.
    /// </summary>
    internal static void ChangeTrade(Simulation sim, GameWorld world, EntityId entity, ProfessionDef def, ProfessionChange why)
    {
        DefId former = world.Residents.Get(entity).Profession;
        ChangeProfession(sim, world, entity, def);
        Unassign(sim, world, entity, "its trade changed");
        ResidentRules.ReportChange(sim, world, entity, former, why);
    }

    /// <summary>Executes <see cref="AssignResidentCommand"/> (see there); the outcome is a building event.</summary>
    public static void OrderAssignResident(Simulation sim, EntityId entity, EntityId worker)
    {
        if (sim.World is not { } world)
        {
            Log(sim, LogLevel.Warning, $"{AssignResidentCommand.KindName} ignored: the simulation has no world");
            return;
        }

        if (!world.Buildings.TryGet(entity, out Building building))
        {
            ReportAssign(sim, world, BuildResult.NotABuilding, entity, null, -1, -1, EntityId.None, AssignResidentCommand.KindName);
            return;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            ReportAssign(sim, world, BuildResult.ForeignTerritory, entity, def.Id, building.X, building.Y, EntityId.None, AssignResidentCommand.KindName);
            return;
        }

        DefId profession = default;
        if (WorkCrews.TryGetGarrison(sim.Content, building, out _, out _) || !WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out int slots)
            || (WorkCrews.SpecialistOf(sim.Content, def) is var specialist && specialist == default && !WorkCrews.TryGetProfessionFor(sim.Content, kind, out profession)))
        {
            // A garrison takes its soldiers through the recruit picker (RecruitSoldierCommand).
            ReportAssign(sim, world, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None, AssignResidentCommand.KindName);
            return;
        }

        profession = specialist != default ? specialist : profession;
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        if (crew.Contains(worker))
        {
            ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, worker, AssignResidentCommand.KindName);
            return;
        }

        if (crew.Count >= slots)
        {
            ReportAssign(sim, world, BuildResult.SlotsFull, entity, def.Id, building.X, building.Y, EntityId.None, AssignResidentCommand.KindName);
            return;
        }

        if (!IsPickable(sim, world, worker, specialist, def))
        {
            ReportAssign(sim, world, BuildResult.NoFreeResident, entity, def.Id, building.X, building.Y, EntityId.None, AssignResidentCommand.KindName);
            return;
        }

        Unassign(sim, world, worker, "the player assigned it to another building");
        Resident resident = world.Residents.Get(worker);
        if (!WorkCrews.CanWork(sim.Content, resident.Profession, def, kind))
        {
            ChangeTrade(sim, world, worker, sim.Content.Get<ProfessionDef>(profession), ProfessionChange.Picked);
            Residents.Wants.FollowHand(sim, world, resident.Profession, profession);
        }

        TakeIntoCrew(sim, world, entity, building, def, kind, worker, AssignResidentCommand.KindName);
    }

    /// <summary>
    /// The residents the player may pick for <paramref name="building"/> (wave 1b, CTRL-026: the "whom?" list when no laborer
    /// is free): ordinary residents who are no soldiers and not leaving or away (the building's specialist when its recipe needs
    /// one), not in its crew. Order (I6): those whose trade fits the work, then laborers, then the trades that would change;
    /// idle before busy; outside a crew before inside one; the best at the work's skill (a workshop's recipe skill, the one its
    /// speed goes by); the nearest; then by id. Read-only.
    /// </summary>
    internal static IReadOnlyList<WorkerCandidate> Candidates(Simulation sim, EntityId building)
    {
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || !WorkCrews.TryGetWork(sim.Content, b, out JobKind kind, out _))
        {
            return [];
        }

        BuildingDef def = Construction.DefOf(sim.Content, b);
        DefId specialist = WorkCrews.SpecialistOf(sim.Content, def);
        int skill = WorkSkillAt(sim, world, building, b, def, kind);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, building);
        var list = new List<(int Group, int Busy, int InCrew, int Skill, int Distance, int Index, WorkerCandidate Candidate)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (crew.Contains(owners[i]) || !IsPickable(sim, world, owners[i], specialist, def))
            {
                continue;
            }

            EntityId workplace = WorkCrews.WorkplaceOf(world, owners[i]);
            JobKind activity = world.Jobs.TryGet(owners[i], out ResidentJob job) ? job.Kind : JobKind.None;
            bool idle = workplace == EntityId.None && activity is JobKind.None or JobKind.Build or JobKind.Tidy;
            bool fits = WorkCrews.CanWork(sim.Content, residents[i].Profession, def, kind);
            bool laborer = Residents.Wants.IsLaborer(sim.Content, residents[i].Profession);
            Position at = sim.Positions.Get(owners[i]);
            int distance = (int)Math.Min(int.MaxValue, AgentMovement.Distance(at.TileX, at.TileY, b.X, b.Y));
            int level = skill < 0 ? 0 : residents[i].Skills.Get(skill);
            var candidate = new WorkerCandidate(owners[i], residents[i].Profession, workplace, activity, fits, laborer, idle, level, distance);
            list.Add((fits ? 0 : laborer ? 1 : 2, idle ? 0 : 1, workplace == EntityId.None ? 0 : 1, -level, distance, owners[i].Index, candidate));
        }

        list.Sort((a, c) => (a.Group, a.Busy, a.InCrew, a.Skill, a.Distance, a.Index).CompareTo((c.Group, c.Busy, c.InCrew, c.Skill, c.Distance, c.Index)));
        return [.. list.Select(e => e.Candidate)];
    }

    // The skill index the work at `building` goes by, -1 when none: a workshop's recipe skill (its active recipe, else the
    // type's main one, the skill CraftSpeedPermille uses), otherwise the job's skill.
    private static int WorkSkillAt(Simulation sim, GameWorld world, EntityId entity, Building b, BuildingDef def, JobKind kind)
    {
        if (kind == JobKind.Craft)
        {
            RecipeDef? recipe = world.Workshops.TryGet(entity, out Workshop shop) ? sim.Content.Get<RecipeDef>(shop.Recipe) : Economy.WorkshopRules.RecipeOf(sim.Content, def);
            if (recipe is not null)
            {
                return SkillIndex(recipe.Skill);
            }
        }

        return JobKinds.SkillOf(sim.Content, kind);
    }

    /// <summary>
    /// The resident "+" at <paramref name="building"/> would take now (a free laborer or a free resident of its own trade), or
    /// <see cref="EntityId.None"/> when it would be refused (no work there, slots full, nobody free). Read-only.
    /// </summary>
    internal static EntityId FreeWorkerFor(Simulation sim, EntityId building)
    {
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement
            || WorkCrews.TryGetGarrison(sim.Content, b, out _, out _) || !WorkCrews.TryGetWork(sim.Content, b, out JobKind kind, out int slots)
            || WorkCrews.Of(world, building).Count >= slots)
        {
            return EntityId.None;
        }

        BuildingDef def = Construction.DefOf(sim.Content, b);
        return PickWorker(sim, world, b, def, kind, WorkCrews.SpecialistOf(sim.Content, def));
    }

    // An ordinary resident who is no soldier (or the specialist the recipe needs; wave 4: or the smith at the forge), alive and
    // here (not leaving, not away).
    private static bool IsPickable(Simulation sim, GameWorld world, EntityId worker, DefId specialist, BuildingDef def)
    {
        if (!world.Residents.TryGet(worker, out Resident resident) || resident.State is ResidentState.Leaving or ResidentState.Travelling)
        {
            return false;
        }

        ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
        return specialist != default
            ? resident.Profession == specialist
            : WorkCrews.IsSmithAt(sim.Content, own, def) || (string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) && !WorkPriorities.IsSoldier(own));
    }

    // The resident joins the crew of `entity`: the work's priority if it was 0, the crew, other work left, the event.
    private static void TakeIntoCrew(Simulation sim, GameWorld world, EntityId entity, Building building, BuildingDef def, JobKind kind, EntityId worker, string command)
    {
        // The player asked for this work: a priority of 0 for it would end the assignment in the same tick.
        ref Resident assigned = ref world.Residents.Get(worker);
        if (assigned.Priorities.Get(kind) == 0)
        {
            assigned = assigned with { Priorities = assigned.Priorities.With(kind, WorkPriorities.ProfessionDefault) };
        }

        SetCrew(world, entity, WorkCrews.Of(world, entity).Append(worker));
        Redirect(sim, world, worker, entity);
        ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, worker, command);
    }

    // True for an ordinary resident who is no soldier and no craftsman: it does hands work when it has none of its own.
    private static bool MayDoHandsWork(ProfessionDef profession) =>
        string.Equals(profession.Kind, "ordinary", StringComparison.Ordinal) && !WorkPriorities.IsSoldier(profession) && !WorkPriorities.IsCraftsman(profession);

    // True while a running gathering, field or mine job of `kind` should go on for `item`: its stock is below the limit, and a
    // laborer's field help only while the food is short.
    private static bool StillWanted(Simulation sim, GameWorld world, EntityId entity, JobKind kind, DefId item)
    {
        if (!StockLimits.IsWanted(sim, item))
        {
            return false;
        }

        // Wave 3 (К15): the season ends field work and berry picking.
        if ((kind == JobKind.Farm && !Economy.Seasons.FieldsGrow(sim)) || (kind == JobKind.Forage && !Economy.Seasons.CanForage(sim)))
        {
            return false;
        }

        return kind != JobKind.Farm || WorkPriorities.IsFarmer(sim.Content.Get<ProfessionDef>(world.Residents.Get(entity).Profession)) || StockLimits.IsFoodShort(sim);
    }

    /// <summary>
    /// Hands work (wave 1b, К12) for a resident without work of its own, in this order: while the food is short of its limit a
    /// laborer helps on a food field and anybody gathers berries; a laborer plants the saplings it owes (from its days as a
    /// lumberjack); a construction or upgrade site gets
    /// help; goods in a yard go to a storage with room. A resident holding a load no storage takes only builds. A trade's
    /// resident whose every priority the player set to 0 is benched and does none.
    /// </summary>
    private static bool TryStartHandsWork(Simulation sim, GameWorld world, EntityId entity, Resident resident, ref ResidentJob job, ref int checkedTiles)
    {
        ProfessionDef profession = sim.Content.Get<ProfessionDef>(resident.Profession);
        bool laborer = Residents.Wants.IsLaborer(sim.Content, resident.Profession);

        // A trade's resident whose every priority the player set to 0 is benched: it does no hands work either.
        if (!MayDoHandsWork(profession) || (!laborer && resident.Priorities.Bits == 0) || !TrySpot(sim, world, entity, out Spot at))
        {
            return false;
        }

        if (!job.IsCarrying)
        {
            if (StockLimits.IsFoodShort(sim))
            {
                if (laborer && sim.Content.Labor.FieldHelp && TryStartCycleWork(sim, world, entity, resident, JobKind.Farm, at, ref job, foodOnly: true))
                {
                    return true;
                }

                if (TryStartGather(sim, world, entity, JobKind.Forage, at, ref job, ref checkedTiles))
                {
                    return true;
                }
            }

            // A former lumberjack (now a laborer) still plants the saplings it owes; a trade plants by its own priority (tiers).
            if (laborer && OwesSapling(sim, job) && TryStartPlant(sim, world, entity, at, ref job, ref checkedTiles))
            {
                return true;
            }
        }

        return TryStartBuild(sim, world, entity, at, ref job) || (!job.IsCarrying && TryStartTidy(sim, world, entity, ref job));
    }

    // The resident's tile and connectivity component; false off the map or on no component.
    private static bool TrySpot(Simulation sim, GameWorld world, EntityId entity, out Spot at)
    {
        Position position = sim.Positions.Get(entity);
        PassabilityGrid grid = world.Pathfinder.Grid;
        int component = grid.Contains(position.TileX, position.TileY)
            ? world.Pathfinder.Connectivity.GetComponent(grid.Index(position.TileX, position.TileY))
            : ConnectivityMap.NoComponent;
        at = new Spot(position.TileX, position.TileY, component);
        return component != ConnectivityMap.NoComponent;
    }

    // True for a site of the player that is being built or upgraded.
    private static bool IsBuildSite(GameWorld world, EntityId building) =>
        world.Buildings.TryGet(building, out Building site) && site.Settlement == Building.PlayerSettlement
        && site.State is BuildingState.Constructing or BuildingState.Upgrading;

    // Construction help: the nearest site with a free helper's place the resident can walk to (ties to the lower entity index).
    private static bool TryStartBuild(Simulation sim, GameWorld world, EntityId entity, Spot at, ref ResidentJob job)
    {
        int places = sim.Content.Labor.BuildHelpersPerSite;
        EntityId best = EntityId.None;
        int bestGoal = -1;
        int bestDistance = int.MaxValue;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement != Building.PlayerSettlement || buildings[i].State is not (BuildingState.Constructing or BuildingState.Upgrading))
            {
                continue;
            }

            ReservationTarget target = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, owners[i]);
            if (world.Reservations.HolderCount(target) >= places || world.Reservations.IsBanned(entity, target, sim.Tick))
            {
                continue;
            }

            int goal = JobSearch.ApproachTile(sim.Content, world, buildings[i], at.X, at.Y, at.Component);
            int distance = goal < 0 ? int.MaxValue : at.DistanceTo(world, goal);
            if (distance < bestDistance)
            {
                (best, bestGoal, bestDistance) = (owners[i], goal, distance);
            }
        }

        if (best == EntityId.None)
        {
            return false;
        }

        ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, best);
        if (!TryPlanAndReserve(sim, world, entity, bestGoal, slot, [new ReservationRequest(slot, default, 1, places)]))
        {
            return false;
        }

        job = job with { Kind = JobKind.Build, Phase = JobPhase.ToTarget, Building = best, TargetTile = -1, Storage = EntityId.None, GoalTile = bestGoal, WorkLeft = 0 };
        return true;
    }

    // One helper's action at a site is done: it takes construction ticks off the site (never below 1: the construction system
    // finishes the building), and the next action starts.
    private static void FinishBuildAction(Simulation sim, GameWorld world, ref ResidentJob job)
    {
        LaborBalanceDef labor = sim.Content.Labor;
        ref Building site = ref world.Buildings.Get(job.Building);
        int help = (int)((long)labor.BuildActionTicks * labor.BuildHelpPermille / JobBoard.BaseSpeedPermille);
        site = site with { TicksLeft = Math.Max(1, site.TicksLeft - help) };
        job = job with { WorkLeft = labor.BuildActionTicks * JobBoard.BaseSpeedPermille };
    }

    // Unloading a yard: the first yard entry (yard order) of an available storage that has no room for it (full, or its filter
    // refuses it now) whose goods another main storage takes with room; the resident reserves the goods and that room and walks
    // to the yard.
    private static bool TryStartTidy(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        int capacity = sim.Content.Economy.CarryCapacity;
        foreach (YardEntry entry in world.Yard)
        {
            ReservationTarget source = ReservationTarget.OfBuilding(ReservationLayer.Yard, entry.Storage);
            int free = entry.Count - world.Reservations.AmountReserved(source, entry.Item);
            if (free <= 0 || !Storages.IsAvailableStorage(sim, entry.Storage) || Storages.RoomFor(sim, entry.Storage, entry.Item) > 0
                || world.Reservations.IsBanned(entity, source, sim.Tick))
            {
                continue;
            }

            Building yard = world.Buildings.Get(entry.Storage);
            (int x, int y) = Storages.NearestTile(sim.Content, yard, yard.X, yard.Y);
            EntityId into = Storages.FindNearest(sim, x, y, entry.Item, entity, StorageScope.Main, out int room);
            if (into == EntityId.None || into == entry.Storage || !TryPlanTo(sim, world, entity, entry.Storage, out int goal))
            {
                continue;
            }

            int amount = Math.Min(capacity, Math.Min(free, room));
            ReservationTarget room2 = ReservationTarget.OfBuilding(ReservationLayer.Storage, into);
            if (!world.Reservations.TryReserveAll(entity,
                [
                    new ReservationRequest(source, entry.Item, amount, entry.Count),
                    new ReservationRequest(room2, entry.Item, amount, world.Reservations.AmountReserved(room2) + room),
                ]))
            {
                world.Movers.Get(entity) = world.Movers.Get(entity).Halt();
                continue;
            }

            job = job with { Kind = JobKind.Tidy, Phase = JobPhase.ToSource, Building = entry.Storage, TargetTile = -1, Storage = into, GoalTile = goal, WorkLeft = 0 };
            return true;
        }

        return false;
    }

    // At the yard: the reserved goods go into the resident's hands and it carries them to the storage with room.
    private static void TakeYardLoad(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        ReservationTarget source = ReservationTarget.OfBuilding(ReservationLayer.Yard, job.Building);
        if (!world.Reservations.TryGet(entity, source, out Reservation held))
        {
            End(sim, world, entity, ref job, "its yard reservation is gone");
            return;
        }

        int taken = Yards.Take(world, job.Building, held.Item, held.Amount);
        world.Reservations.Release(entity, source);
        if (taken == 0)
        {
            End(sim, world, entity, ref job, "the yard is empty");
            return;
        }

        job = job with { CarryItem = held.Item, CarryCount = taken, Building = EntityId.None };
        if (!TryPlanTo(sim, world, entity, job.Storage, out int goal))
        {
            // The load is delivered like any other (Think) once the job ends.
            End(sim, world, entity, ref job, "the storage it unloads to cannot be reached");
            return;
        }

        job = job with { Phase = JobPhase.ToStorage, GoalTile = goal };
    }
}

/// <summary>
/// A resident the player may pick for a workplace (<see cref="JobBoard.Candidates"/>, iteration 2, I6): read-only data for the
/// game's "whom?" picker.
/// </summary>
/// <param name="Resident">The resident.</param>
/// <param name="Profession">Its profession now.</param>
/// <param name="Workplace">The field, mine or workshop whose crew it is in, or <see cref="EntityId.None"/> for none.</param>
/// <param name="Activity">What it does now (<see cref="JobKind.None"/> when nothing); a farmer on a field without a crew shows <see cref="JobKind.Farm"/>.</param>
/// <param name="Fits">True when its trade does this work (it keeps its trade).</param>
/// <param name="Laborer">True for a laborer (it takes the trade without losing one).</param>
/// <param name="IsIdle">True when it has no crew and does nothing or hands work (build, tidy).</param>
/// <param name="Skill">Its level in the skill the work goes by (a workshop's recipe skill); 0 when the work has none.</param>
/// <param name="Distance">Tiles (Chebyshev) to the building.</param>
public readonly record struct WorkerCandidate(EntityId Resident, DefId Profession, EntityId Workplace, JobKind Activity, bool Fits, bool Laborer, bool IsIdle, int Skill, int Distance);
