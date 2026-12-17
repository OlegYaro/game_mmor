using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Pathfinding;
using Core.Sim;

namespace Core.Residents;

/// <summary>
/// The residents' rules (FR-NPC-01, FR-NPC-02, ADR 0009): newcomers, the console spawn, housing (moving in, eviction),
/// the reached era, walking, leaving the settlement and loading saved residents. Stateless: everything lives in the components, the world and
/// the content. Read-only rules for the game are in <see cref="Housing"/> and <see cref="Arrivals"/>.
/// </summary>
/// <remarks>
/// A resident is created at once (not through the entity command buffer), so the population, the reached era and the
/// free house places count it in the same tick; nothing iterates the stores while it happens.
/// </remarks>
internal static class ResidentRules
{
    /// <summary>Log category of resident events.</summary>
    public const string LogCategory = "residents";

    /// <summary>The name list residents take their first names from (the race id plus <c>_names</c>).</summary>
    public const string NameListId = "human_names";

    /// <summary>The era of an empty settlement: the era of population 0, which is the first era.</summary>
    public static DefId FirstEra(ContentCatalog content) => IdOf(content, Construction.EraFor(content, 0).Id);

    /// <summary>
    /// Resident system body: homeless residents move into free places, at the arrival hour (once a morning) newcomers may
    /// arrive (<see cref="Arrivals"/>), and the trades are balanced against the player's wants (<see cref="Wants.Balance"/>,
    /// wave 1b).
    /// </summary>
    public static void Update(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return;
        }

        HouseHomeless(sim, world);
        if (Arrivals.IsArrivalTick(sim))
        {
            TryArrive(sim, world);
        }

        Wants.Balance(sim);
        Army.LevyRules.Update(sim); // step 4, wave 4.5 (A3-22): Monday's recruits, the trained ones come out
        Army.WoundedRules.Update(sim); // step 4, wave 4.17 (A3-29): the wounded are cared for, rise again or die
    }

    /// <summary>One tick of a resident's walking (the movement system calls it for each resident in entity order).</summary>
    public static void Walk(Simulation sim, GameWorld world, EntityId entity, ref Mover mover)
    {
        if (!mover.IsMoving || !sim.Positions.Has(entity))
        {
            return;
        }

        int stepTicks = sim.Content.Economy.ResidentStepTicks;
        int rate = Mover.ProgressPerTick;
        AgentMovement.ApplyFollowPace(sim, world, entity, ref stepTicks, ref rate);
        WalkOutcome outcome = AgentMovement.Advance(sim, world, entity, ref mover, stepTicks, rate, LogCategory);
        ref Resident resident = ref world.Residents.Get(entity);
        if (outcome != WalkOutcome.Walking && resident.State == ResidentState.Leaving)
        {
            Gone(sim, world, entity, resident);
        }
        else if (outcome != WalkOutcome.Walking && resident.State == ResidentState.Arriving)
        {
            // Arrived at the center, or the way got blocked: the newcomer stays where it is and waits for work.
            resident = resident with { State = ResidentState.Idle };
            sim.Log.Write(sim.Tick, outcome == WalkOutcome.Arrived ? LogLevel.Info : LogLevel.Warning, LogCategory,
                "{name} ({entity}) {outcome}", LogField.Of("name", NameOf(sim.Content, resident)), LogField.Of("entity", entity.ToString()),
                LogField.Of("outcome", outcome == WalkOutcome.Arrived ? "reached the settlement" : "stopped on the way in: the way is blocked"));
        }
    }

    /// <summary>
    /// Executes <see cref="SpawnResidentCommand"/>: a resident of <paramref name="profession"/> (empty: as a newcomer, the
    /// trade that is short of the player's want or a laborer, <see cref="Wants.ProfessionForNewcomer"/>) appears next to the center, waiting for work, in the nearest house with a free place or
    /// homeless. Refused (logged) without a center, at the resident limit or for an unknown profession.
    /// </summary>
    public static void OrderSpawn(Simulation sim, string profession)
    {
        if (sim.World is not { } world)
        {
            Refuse(sim, "the simulation has no world");
            return;
        }

        EconomyBalanceDef economy = sim.Content.Economy;
        if (Construction.SettlementPopulation(sim) >= economy.MaxResidents)
        {
            Refuse(sim, $"the settlement already has {economy.MaxResidents} residents");
            return;
        }

        DefId professionId;
        if (string.IsNullOrEmpty(profession))
        {
            professionId = Wants.ProfessionForNewcomer(sim);
        }
        else if (!sim.Content.TryGetId(profession, out professionId) || sim.Content.Get(professionId) is not ProfessionDef)
        {
            Refuse(sim, $"'{profession}' is not a profession");
            return;
        }

        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        if (meeting.Count == 0)
        {
            Refuse(sim, Construction.FindCenter(sim) == EntityId.None ? "there is no settlement center" : "no free tile next to the center");
            return;
        }

        int tile = meeting[0];
        PassabilityGrid grid = world.Pathfinder.Grid;
        EntityId home = Housing.FindHome(sim, grid.XOf(tile), grid.YOf(tile));
        Spawn(sim, world, tile, Mover.Idle, ResidentState.Idle, professionId, home, ResidentEventKind.Spawned);
    }

    /// <summary>
    /// <paramref name="entity"/> leaves the settlement for good (food shortage, A5): its job ends and its load goes to the
    /// storages, it gives up its home and walks to where newcomers come from (<see cref="Arrivals.FindSpawnTile"/>),
    /// where it disappears; with no way out it disappears at once. It still counts for the population (and the era)
    /// until it is gone, but it no longer eats, pays tax or takes a house place.
    /// </summary>
    public static void Leave(Simulation sim, EntityId entity)
    {
        GameWorld world = sim.World!;
        int lost = JobRules.CancelForLeaving(sim, world, entity);
        ref Resident resident = ref world.Residents.Get(entity);
        resident = resident with { State = ResidentState.Leaving, Home = EntityId.None };
        Report(sim, world, ResidentEventKind.LeftHungry, entity, resident);
        if (lost > 0)
        {
            Log(sim, LogLevel.Warning, $"{entity} took {lost} items with it: no storage had room");
        }

        int exit = Arrivals.FindSpawnTile(sim, Arrivals.MeetingTiles(sim));
        if (exit >= 0 && AgentMovement.TryPlan(sim, world, entity, exit, 0, sprint: false, out Mover mover) && mover.IsMoving)
        {
            world.Movers.Get(entity) = mover;
            return;
        }

        Gone(sim, world, entity, resident);
    }

    /// <summary>
    /// <paramref name="entity"/> was killed (M4, FR-NPC-09, ADR 0014 b; called by <see cref="Combat.CombatRules"/>): death is
    /// final. Its job ends and frees its reservations, its assignment to a building and its home are given up at once, the
    /// load it carried is lost, and the entity is removed after the running system (the stores may be iterated). Reported
    /// as <see cref="ResidentEventKind.Killed"/>.
    /// </summary>
    public static void Die(Simulation sim, EntityId entity) => Remove(sim, entity, ResidentEventKind.Killed);

    /// <summary>
    /// Step 4, wave 4.17 (A3-29, <see cref="Army.WoundedRules"/>): <paramref name="entity"/> fell and is carried off wounded — its entity leaves
    /// exactly like a killed one's (<see cref="Die"/>: job, assignment, load, the levy's list), but its house stays kept by the wounded record;
    /// reported as <see cref="ResidentEventKind.Wounded"/>.
    /// </summary>
    internal static void CarryOff(Simulation sim, EntityId entity)
    {
        if (sim.World!.Residents.Has(entity))
        {
            // The record keeps the place in the barracks from now on: the leaving entity no longer counts there (RosterCount) in this tick.
            ref Resident resident = ref sim.World.Residents.Get(entity);
            resident = resident with { HomeBarracks = EntityId.None };
        }

        Remove(sim, entity, ResidentEventKind.Wounded);
    }

    /// <summary>
    /// Step 4, wave 4.17 (A3-29): a wounded fighter rises again as <paramref name="resident"/> on <paramref name="tile"/>, waiting for work (a new
    /// entity, the same person). No arrival: the chief's fame does not move; reported as <see cref="ResidentEventKind.Recovered"/>.
    /// </summary>
    internal static EntityId Rise(Simulation sim, GameWorld world, int tile, Resident resident)
    {
        PassabilityGrid grid = world.Pathfinder.Grid;
        EntityId entity = sim.Entities.Create();
        sim.Positions.Add(entity, Simulation.TileCenter(grid.XOf(tile), grid.YOf(tile)));
        world.Revealers.Add(entity, new Revealer(RevealerKind.Villager));
        world.Movers.Add(entity, Mover.Idle);
        world.Residents.Add(entity, resident);
        world.Jobs.Add(entity, ResidentJob.Idle(sim.Tick));
        world.Combatants.Add(entity, Combat.Combatants.ForResident(sim.Content, resident.Profession));
        Report(sim, world, ResidentEventKind.Recovered, entity, resident);
        return entity;
    }

    /// <summary>Step 4, wave 4.17 (A3-29): reports that a wounded fighter, <paramref name="resident"/>, died of its wounds at home.</summary>
    internal static void ReportDiedOfWounds(Simulation sim, GameWorld world, Resident resident)
    {
        string name = NameOf(sim.Content, resident);
        string profession = sim.Content.Get(resident.Profession).Id;
        world.AddResidentEvent(sim.Tick, ResidentEventKind.DiedOfWounds, EntityId.None, name, profession, resident.Home, -1, -1);
        sim.Log.Write(sim.Tick, LogLevel.Warning, LogCategory, "{name} ({profession}) died of the wounds", LogField.Of("name", name), LogField.Of("profession", profession));
    }

    private static void Remove(Simulation sim, EntityId entity, ResidentEventKind kind)
    {
        GameWorld world = sim.World!;
        if (!world.Residents.Has(entity))
        {
            return;
        }

        ref ResidentJob job = ref world.Jobs.Get(entity);
        if (job.IsCarrying)
        {
            world.Ledger.Add(Economy.LedgerFlow.Lost, job.CarryItem, job.CarryCount);
            job = job with { CarryItem = default, CarryCount = 0 };
        }

        JobRules.CancelForLeaving(sim, world, entity);
        Travel.TravelRules.LeaveParty(world, entity);
        world.Movers.Get(entity) = Mover.Idle;
        ref Resident resident = ref world.Residents.Get(entity);
        resident = resident with { Home = EntityId.None };
        Report(sim, world, kind, entity, resident);
        world.Levy.Forget(entity); // step 4, wave 4.5: a fallen serviceman serves no more
        sim.Buffer.Destroy(entity);
    }

    /// <summary>
    /// Step 4, wave 4.5 (A3-22, <see cref="Army.LevyRules"/>): a serviceman of <paramref name="profession"/> appears on <paramref name="tile"/>,
    /// waiting for work, without a house. Its name and skills come from <paramref name="roll"/> (a hash of the seed and the recruit, not the events
    /// stream). No arrival: the town's population, era and the chief's fame do not move; reported as <see cref="ResidentEventKind.Levied"/>.
    /// </summary>
    internal static EntityId SpawnServiceman(Simulation sim, GameWorld world, int tile, DefId profession, ulong roll)
    {
        int name = (int)(roll % (ulong)NameList(sim.Content).Names.Count);
        int[] skills = new int[SkillSet.Count];
        for (int i = 0; i < skills.Length; i++)
        {
            roll = SplitMix64.Mix(roll + SplitMix64.Gamma);
            skills[i] = (int)(roll % (ulong)(sim.Content.Economy.InitialSkillMax + 1));
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        var resident = new Resident(name, profession, SkillSet.From(skills), EntityId.None, ResidentState.Idle,
            WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(profession)));
        EntityId entity = sim.Entities.Create();
        sim.Positions.Add(entity, Simulation.TileCenter(grid.XOf(tile), grid.YOf(tile)));
        world.Revealers.Add(entity, new Revealer(RevealerKind.Villager));
        world.Movers.Add(entity, Mover.Idle);
        world.Residents.Add(entity, resident);
        world.Jobs.Add(entity, ResidentJob.Idle(sim.Tick));
        world.Combatants.Add(entity, Combat.Combatants.ForResident(sim.Content, profession));
        Report(sim, world, ResidentEventKind.Levied, entity, resident);
        return entity;
    }

    /// <summary>
    /// Step 4, wave 4.5 (Р1, <see cref="Combat.UnitOrder.Disband"/>): serviceman <paramref name="entity"/> goes home into the levy's pool: its job
    /// and assignment end, its load goes to the storages, and the entity is removed after the running system. Reported as
    /// <see cref="ResidentEventKind.Disbanded"/>.
    /// </summary>
    internal static void Dismiss(Simulation sim, GameWorld world, EntityId entity)
    {
        JobRules.CancelForLeaving(sim, world, entity);
        Travel.TravelRules.LeaveParty(world, entity);
        world.Movers.Get(entity) = Mover.Idle;
        Report(sim, world, ResidentEventKind.Disbanded, entity, world.Residents.Get(entity));
        world.Levy.Forget(entity);
        sim.Buffer.Destroy(entity);
    }

    /// <summary>Reports that resident <paramref name="entity"/> left the army and went back to work (<see cref="ResidentEventKind.Disbanded"/>).</summary>
    internal static void ReportDisbanded(Simulation sim, GameWorld world, EntityId entity) =>
        Report(sim, world, ResidentEventKind.Disbanded, entity, world.Residents.Get(entity));

    /// <summary>
    /// The residents of a demolished <paramref name="house"/> lose their home; each moves into the nearest house with a
    /// free place, if any (<see cref="Housing.FindHome"/>), and stays homeless otherwise. Called after the house is gone.
    /// </summary>
    public static void Evict(Simulation sim, EntityId house)
    {
        GameWorld world = sim.World!;
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].Home == house)
            {
                residents[i] = residents[i] with { Home = EntityId.None };
                Report(sim, world, ResidentEventKind.Evicted, owners[i], residents[i]);
            }
        }

        HouseHomeless(sim, world);
    }

    /// <summary>Loads the saved residents and the reached era after the buildings, validating them.</summary>
    /// <exception cref="ArgumentException">A saved resident or the reached era is inconsistent.</exception>
    public static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        if (state.ReachedEra.Value < 1 || state.ReachedEra.Value > content.Count || content.Get(state.ReachedEra) is not EraDef)
        {
            throw new ArgumentException($"Reached era {state.ReachedEra} is not an era.", nameof(state));
        }

        world.ReachedEra = state.ReachedEra;
        int names = NameList(content).Names.Count;
        foreach (ComponentEntry<Resident> entry in state.Residents)
        {
            Resident r = entry.Value;
            bool professionOk = r.Profession.Value >= 1 && r.Profession.Value <= content.Count && content.Get(r.Profession) is ProfessionDef;
            bool homeOk = r.Home == EntityId.None
                || (world.Buildings.TryGet(r.Home, out Building house) && Housing.CapacityOf(content, house) > 0);
            if (!sim.Entities.IsAlive(entry.Entity) || !sim.Positions.Has(entry.Entity) || !world.Movers.Has(entry.Entity))
            {
                throw new ArgumentException($"Resident {entry.Entity} must be alive and have a position and a mover.", nameof(state));
            }

            bool leavingOk = r.State != ResidentState.Leaving || r.Home == EntityId.None;

            // Format v11: a former profession is remembered only by a soldier, and it is no soldier's profession itself.
            bool formerOk = r.FormerProfession == default
                || (professionOk && WorkPriorities.IsSoldier(content.Get<ProfessionDef>(r.Profession)) && r.FormerProfession.Value >= 1
                    && r.FormerProfession.Value <= content.Count && content.Get(r.FormerProfession) is ProfessionDef former && !WorkPriorities.IsSoldier(former));
            bool trainOk = r.TrainCycles is >= 0 and <= Resident.MaxTrainCycles;
            if (r.Name < 0 || r.Name >= names || !professionOk || !r.Skills.IsValid() || !homeOk || !Enum.IsDefined(r.State) || !r.Priorities.IsValid()
                || !leavingOk || !formerOk || !trainOk)
            {
                throw new ArgumentException($"Resident of {entry.Entity} is invalid: {r}.", nameof(state));
            }

            world.Residents.Add(entry.Entity, r);
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            int occupants = Housing.CountOccupants(world, owners[i]);
            if (occupants > Housing.CapacityOf(content, buildings[i]))
            {
                throw new ArgumentException($"House {owners[i]} has {occupants} residents, more than its places.", nameof(state));
            }
        }
    }

    /// <summary>The first name of <paramref name="resident"/>.</summary>
    public static string NameOf(ContentCatalog content, Resident resident) => NameList(content).Names[resident.Name];

    // At the arrival hour (step 2, wave 2.3a): while a free place, food and quiet are all there, one roll from the events stream
    // brings the morning's newcomers (ArrivalOdds.People); they appear together and walk to the center. Without a reason nothing
    // is drawn from the stream.
    private static void TryArrive(Simulation sim, GameWorld world)
    {
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        if (odds.People == 0)
        {
            Log(sim, LogLevel.Info, $"Nobody arrives today (center {odds.HasCenter}, room {odds.Room}, fed {odds.Fed}, quiet {odds.Quiet}, population {odds.Population})");
            return;
        }

        int chance = odds.ChancePermille;
        if (!sim.Rng[RngStreamId.Events].ChancePermille(chance))
        {
            Log(sim, LogLevel.Info, $"Nobody arrives today (chance {chance}‰)");
            return;
        }

        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        int spawn = Arrivals.FindSpawnTile(sim, meeting);
        int goal = spawn < 0 ? -1 : Arrivals.NearestMeetingTile(world, spawn, meeting);
        PassabilityGrid grid = world.Pathfinder.Grid;
        for (int i = 0; i < odds.People; i++)
        {
            if (goal < 0 || !AgentMovement.TryPlanFrom(world, spawn, goal, 0, sprint: false, out Mover mover))
            {
                Log(sim, LogLevel.Warning, "A newcomer would arrive, but no tile it could walk in from reaches the center");
                return;
            }

            EntityId home = Housing.FindHome(sim, grid.XOf(goal), grid.YOf(goal));
            ResidentState state = mover.IsMoving ? ResidentState.Arriving : ResidentState.Idle;
            Spawn(sim, world, spawn, mover, state, Wants.ProfessionForNewcomer(sim), home, ResidentEventKind.Arrived);
        }
    }

    // Creates the resident at once: name and skills from the events stream, position on `tile`.
    private static EntityId Spawn(Simulation sim, GameWorld world, int tile, Mover mover, ResidentState state, DefId profession, EntityId home,
        ResidentEventKind kind)
    {
        Xoshiro256StarStar rng = sim.Rng[RngStreamId.Events];
        int name = rng.NextInt(NameList(sim.Content).Names.Count);
        int[] skills = new int[SkillSet.Count];
        for (int i = 0; i < skills.Length; i++)
        {
            skills[i] = rng.NextInt(sim.Content.Economy.InitialSkillMax + 1);
        }

        PassabilityGrid grid = world.Pathfinder.Grid;
        var resident = new Resident(name, profession, SkillSet.From(skills), home, state, WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(profession)));
        EntityId entity = sim.Entities.Create();
        sim.Positions.Add(entity, Simulation.TileCenter(grid.XOf(tile), grid.YOf(tile)));
        world.Revealers.Add(entity, new Revealer(RevealerKind.Villager));
        world.Movers.Add(entity, mover);
        world.Residents.Add(entity, resident);
        world.Jobs.Add(entity, ResidentJob.Idle(sim.Tick));
        world.Combatants.Add(entity, Combat.Combatants.ForResident(sim.Content, profession));
        world.ReachedEra = IdOf(sim.Content, Construction.CurrentEra(sim).Id);
        Report(sim, world, kind, entity, resident);
        if (kind == ResidentEventKind.Arrived)
        {
            Heroes.ChiefRules.OnDeed(sim, Heroes.ChiefDeeds.Resident); // wave 5a: the settlement's growth is its chief's fame
        }

        return entity;
    }

    // A leaving resident reached the edge (or has no way out): it is removed after the system (the stores are being
    // iterated), and reported now.
    private static void Gone(Simulation sim, GameWorld world, EntityId entity, Resident resident)
    {
        Report(sim, world, ResidentEventKind.Left, entity, resident);
        world.Levy.Forget(entity); // step 4, wave 4.5
        sim.Buffer.Destroy(entity);
    }

    // Homeless residents, in entity order, move into the nearest house with a free place; leaving ones stay homeless. Step 4, wave 4.5: a
    // serviceman of the levy takes no house (it lives at its barracks).
    private static void HouseHomeless(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        bool levy = world.Levy.Servicemen.Count > 0;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].Home != EntityId.None || residents[i].State == ResidentState.Leaving || (levy && world.Levy.IsServiceman(owners[i])))
            {
                continue;
            }

            Position position = sim.Positions.Get(owners[i]);
            EntityId home = Housing.FindHome(sim, position.TileX, position.TileY);
            if (home == EntityId.None)
            {
                return; // every house is full
            }

            residents[i] = residents[i] with { Home = home };
            Report(sim, world, ResidentEventKind.Housed, owners[i], residents[i]);
        }
    }

    private static NameListDef NameList(ContentCatalog content) =>
        content.TryGet(NameListId, out NameListDef list)
            ? list
            : throw new InvalidOperationException($"The name list '{NameListId}' is not in the content.");

    private static DefId IdOf(ContentCatalog content, string id) =>
        content.TryGetId(id, out DefId def) ? def : throw new InvalidOperationException($"'{id}' is not in the content.");

    private static void Report(Simulation sim, GameWorld world, ResidentEventKind kind, EntityId entity, Resident resident)
    {
        Position position = sim.Positions.Get(entity);
        string name = NameOf(sim.Content, resident);
        string profession = sim.Content.Get(resident.Profession).Id;
        world.AddResidentEvent(sim.Tick, kind, entity, name, profession, resident.Home, position.TileX, position.TileY);
        sim.Log.Write(sim.Tick, kind is ResidentEventKind.Evicted or ResidentEventKind.LeftHungry or ResidentEventKind.Killed ? LogLevel.Warning : LogLevel.Info, LogCategory,
            "{name} ({entity}, {profession}) {kind} at {x},{y}; home {home}",
            LogField.Of("name", name), LogField.Of("entity", entity.ToString()), LogField.Of("profession", profession),
            LogField.Of("kind", kind.ToString()), LogField.Of("x", position.TileX), LogField.Of("y", position.TileY),
            LogField.Of("home", resident.Home.ToString()));
    }

    /// <summary>Reports a change of trade (<see cref="ResidentEventKind.ProfessionChanged"/>, wave 1b) from <paramref name="former"/>.</summary>
    internal static void ReportChange(Simulation sim, GameWorld world, EntityId entity, DefId former, ProfessionChange change)
    {
        Resident resident = world.Residents.Get(entity);
        Position position = sim.Positions.Get(entity);
        string name = NameOf(sim.Content, resident);
        string profession = sim.Content.Get(resident.Profession).Id;
        string from = sim.Content.Get(former).Id;
        world.AddResidentEvent(sim.Tick, ResidentEventKind.ProfessionChanged, entity, name, profession, resident.Home, position.TileX, position.TileY, from, change);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{name} ({entity}) {from} -> {profession} ({change})",
            LogField.Of("name", name), LogField.Of("entity", entity.ToString()), LogField.Of("from", from), LogField.Of("profession", profession),
            LogField.Of("change", change.ToString()));
    }

    private static void Refuse(Simulation sim, string reason) =>
        Log(sim, LogLevel.Warning, $"{SpawnResidentCommand.KindName} ignored: {reason}");

    private static void Log(Simulation sim, LogLevel level, string message) =>
        sim.Log.Write(sim.Tick, level, LogCategory, "{message}", LogField.Of("message", message));
}
