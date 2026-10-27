using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The garrisons of the barracks, outposts and towers (M4, P-49, ADR 0014 г; slice C2; recruiting 24.10.2026; recruiting
/// costs a weapon 24.10.2026, P-64; recruiting by choice, no disbanding, the archer in the barracks 25.10.2026; the
/// barracks keeps a place for its soldiers on a post 27.10.2026).
/// </summary>
/// <remarks>
/// <para><b>Barracks and posts</b> (27.10.2026, «казарма держит место»). A garrison building is either a barracks
/// (<see cref="IsBarracks"/>: a garrison without a territory radius or a defense) or a post (<see cref="IsPostGarrison"/>: an
/// outpost or a tower). Only a barracks makes soldiers: a recruit gets the barracks as its <see cref="Resident.HomeBarracks"/>.
/// A post takes soldiers out of a barracks (or free soldiers that have none): the soldier moves to the post's crew but keeps
/// its home, and the barracks counts it against its slots together with its crew (<see cref="RosterCount"/>), so the player
/// cannot recruit more soldiers than the barracks hold places and builds more barracks for more. "−" on a post sends the last
/// soldier home (it joins the barracks' crew again, <see cref="ReconcileGarrisons"/>); a post that goes sends them all home.
/// A barracks that goes leaves its soldiers without a home: the ones in its crew become free soldiers (they wait at the
/// center, fight as their unit, and a barracks takes them in again without a weapon), the ones on a post stay there.</para>
/// <para><b>Recruiting by choice</b> (<see cref="RecruitSoldierCommand"/>, the game's "+" on a barracks or an outpost): the
/// player picks a resident (<see cref="JobBoard.RecruitCandidates"/>) and a role of <see cref="SoldierRulesDef.Recruits"/>
/// the garrison takes (<see cref="GarrisonDef.Professions"/>: a barracks and an outpost guards and archers, a tower archers).
/// Into a barracks an ordinary resident is given the role's weapon (a sword or a bow) out of the storage nearest to the
/// building (<see cref="LedgerFlow.Spent"/>), never given back; without one it is refused (<see cref="BuildResult.NoWeapon"/>,
/// <see cref="BuildResult.NoBow"/>). A free soldier of that profession joins without one. The recruit remembers the
/// profession it had (<see cref="Resident.FormerProfession"/>) for the residents window; it never gets it back. Into a post
/// only soldiers of the role come: free ones and the ones of a barracks' crew, without a weapon.</para>
/// <para><b>"+" without a choice</b> (<see cref="AssignWorkerCommand"/> +1, the console and the bot): a barracks takes a free
/// soldier of its first profession, else an ordinary resident with its weapon; a post takes a free soldier of its first
/// profession, else one of a barracks (it moves to the post's crew; 25.10.2026), never an ordinary resident
/// (<see cref="BuildResult.NoArcher"/> for a tower, <see cref="BuildResult.NoSoldier"/> for an outpost).</para>
/// <para><b>No disbanding</b> (25.10.2026, owner's decision): −1 on a barracks, a lower <see cref="SetGarrisonCommand"/> target
/// than the roster and another profession for a soldier are refused (<see cref="BuildResult.NoDisband"/>). A soldier leaves
/// the army only when it dies.</para>
/// <para>The wanted size of a garrison is its <see cref="GarrisonOrder"/> (without one, as many as places, recruited by
/// hand). With <see cref="GarrisonOrder.AutoRecruit"/> (the console's <c>garrison … auto</c> and the bot only; the game
/// recruits by choice) the job system, once in <see cref="CombatBalanceDef.ThinkIntervalTicks"/> ticks before anyone
/// thinks, recruits one resident per garrison below its target the way +1 does: a soldier killed in a raid is replaced while
/// there are weapons.</para>
/// <para><b>Haulers</b> (<see cref="SendHaulersCommand"/>, 27.10.2026): the player sends soldiers of a barracks' crew to an
/// outpost; they carry its stock to the main storages (<see cref="JobKind.Haul"/>, <see cref="Resident.HaulFor"/>) and go
/// back to drilling when it holds nothing.</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>Executes <see cref="SetGarrisonCommand"/> (see there); the outcome is a building event.</summary>
    public static void OrderSetGarrison(Simulation sim, EntityId entity, int target, bool autoRecruit)
    {
        if (sim.World is not { } world)
        {
            Log(sim, LogLevel.Warning, $"{SetGarrisonCommand.KindName} ignored: the simulation has no world");
            return;
        }

        if (!TryGetOwnGarrison(sim, world, SetGarrisonCommand.KindName, entity, out Building building, out BuildingDef? def, out GarrisonDef? garrison))
        {
            return;
        }

        int wanted = Math.Clamp(target, 0, garrison.Slots);
        if (GarrisonCount(sim, world, entity, building) > wanted)
        {
            // 25.10.2026: soldiers are never disbanded, so the target cannot fall below the crew (or the barracks' roster).
            ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.NoDisband, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        world.GarrisonOrders.Set(entity, new GarrisonOrder(wanted, autoRecruit));
        ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.Ok, entity, def.Id, building.X, building.Y, EntityId.None);
    }

    /// <summary>Executes <see cref="RecruitSoldierCommand"/> (see there); the outcome is a building event of the command's kind.</summary>
    public static void OrderRecruitSoldier(Simulation sim, EntityId entity, EntityId resident, string profession)
    {
        if (sim.World is not { } world)
        {
            Log(sim, LogLevel.Warning, $"{RecruitSoldierCommand.KindName} ignored: the simulation has no world");
            return;
        }

        const string Kind = RecruitSoldierCommand.KindName;
        if (!TryGetOwnGarrison(sim, world, Kind, entity, out Building building, out BuildingDef? def, out _))
        {
            return;
        }

        BuildResult check = RecruitCheck(sim, world, entity, resident, profession ?? string.Empty);
        if (check != BuildResult.Ok)
        {
            ReportGarrison(sim, world, Kind, check, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        Enlist(sim, world, entity, building, resident, sim.Content.Get<ProfessionDef>(ProfessionId(sim.Content, profession!)));
        GrowTarget(sim, world, entity);
        ReportGarrison(sim, world, Kind, BuildResult.Ok, entity, def.Id, building.X, building.Y, resident);
    }

    /// <summary>
    /// Executes <see cref="SendHaulersCommand"/> (see there): up to <paramref name="count"/> soldiers of the outpost's first
    /// profession out of the barracks' crews (idle first, then the nearest to the outpost, then the lower id) are sent to haul
    /// its stock. The outcome is a building event of the command's kind: <see cref="BuildResult.Ok"/> when at least one went,
    /// <see cref="BuildResult.NoSoldier"/> when none could, <see cref="BuildResult.NotAWorkplace"/> for anything but an outpost.
    /// </summary>
    public static void OrderSendHaulers(Simulation sim, EntityId entity, int count)
    {
        if (sim.World is not { } world)
        {
            Log(sim, LogLevel.Warning, $"{SendHaulersCommand.KindName} ignored: the simulation has no world");
            return;
        }

        const string Kind = SendHaulersCommand.KindName;
        if (!TryGetOwnGarrison(sim, world, Kind, entity, out Building building, out BuildingDef? def, out GarrisonDef? garrison))
        {
            return;
        }

        if (!Outposts.IsOutpost(def))
        {
            ReportGarrison(sim, world, Kind, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (count < 1)
        {
            Log(sim, LogLevel.Warning, $"{Kind} ignored: the count must be 1 or more, not {count}");
            return;
        }

        DefId profession = ProfessionId(sim.Content, garrison.Profession);
        List<EntityId> haulers = HaulerCandidates(sim, world, building, profession);
        int sent = 0;
        foreach (EntityId soldier in haulers.Take(count))
        {
            ref Resident resident = ref world.Residents.Get(soldier);
            resident = resident with { HaulFor = entity };
            ref ResidentJob job = ref world.Jobs.Get(soldier);
            if (job.Kind != JobKind.None && job.Phase != JobPhase.ToStorage)
            {
                End(sim, world, soldier, ref job, "it is sent to haul for an outpost");
            }

            Wake(sim, world, soldier);
            sent++;
            Log(sim, LogLevel.Info, $"{soldier} is sent to haul for outpost {entity}");
        }

        ReportGarrison(sim, world, Kind, sent > 0 ? BuildResult.Ok : BuildResult.NoSoldier, entity, def.Id, building.X, building.Y, EntityId.None);
        Log(sim, LogLevel.Info, $"{Kind} {entity}: {sent} of {count} asked, {haulers.Count} could go");
    }

    /// <summary>The wanted soldiers of a garrison building with <paramref name="slots"/> places and whether it recruits by itself.</summary>
    public static GarrisonOrder GarrisonOrderOf(GameWorld world, EntityId building, int slots) =>
        world.GarrisonOrders.TryGet(building, out GarrisonOrder order) ? order with { Target = Math.Min(order.Target, slots) } : new GarrisonOrder(slots, false);

    /// <summary>
    /// True for a barracks (27.10.2026): a garrison building of the player that is no post (<see cref="IsPostGarrison"/>).
    /// Only a barracks makes soldiers and keeps a place for each of them.
    /// </summary>
    internal static bool IsBarracks(Simulation sim, Building building) =>
        building.Settlement == Building.PlayerSettlement && Construction.LevelOf(sim.Content, building).Garrison is not null && !IsPostGarrison(sim, building);

    /// <summary>
    /// True for a post (27.10.2026): a garrison building whose soldiers come out of a barracks and keep their place there, an
    /// outpost (a territory radius) or a tower (a defense). Decided by the data, whatever the building's state.
    /// </summary>
    internal static bool IsPostGarrison(Simulation sim, Building building)
    {
        BuildingDef def = Construction.DefOf(sim.Content, building);
        return Construction.LevelOf(sim.Content, building).Garrison is not null && (Outposts.IsOutpost(def) || Construction.LevelOf(sim.Content, building).Defense is not null);
    }

    /// <summary>
    /// The soldiers barracks <paramref name="barracks"/> holds a place for: the living residents not leaving whose
    /// <see cref="Resident.HomeBarracks"/> it is, in its crew or away on a post.
    /// </summary>
    internal static int RosterCount(GameWorld world, EntityId barracks)
    {
        int count = 0;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < residents.Length; i++)
        {
            if (residents[i].HomeBarracks == barracks && residents[i].State != ResidentState.Leaving)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The soldiers of barracks <paramref name="barracks"/> away on a post (its roster less its crew), in entity order.</summary>
    internal static List<EntityId> SoldiersAway(GameWorld world, EntityId barracks)
    {
        var away = new List<EntityId>();
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, barracks);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (residents[i].HomeBarracks == barracks && residents[i].State != ResidentState.Leaving && !crew.Contains(owners[i]))
            {
                away.Add(owners[i]);
            }
        }

        return away;
    }

    /// <summary>The soldiers counted against the slots of garrison <paramref name="entity"/>: a barracks' roster, a post's crew.</summary>
    internal static int GarrisonCount(Simulation sim, GameWorld world, EntityId entity, Building building) =>
        IsBarracks(sim, building) ? RosterCount(world, entity) : WorkCrews.Of(world, entity).Count;

    /// <summary>
    /// The soldiers of <paramref name="profession"/> in a barracks' crew that <see cref="SendHaulersCommand"/> may send to
    /// outpost <paramref name="outpost"/> (not sent already, not arriving or leaving): idle first, then the nearest to the
    /// outpost (Chebyshev to its top-left tile), then the lower id.
    /// </summary>
    internal static List<EntityId> HaulerCandidates(Simulation sim, GameWorld world, Building outpost, DefId profession)
    {
        Dictionary<EntityId, EntityId> workplaces = WorkplaceMap(world);
        var found = new List<(int Busy, int Distance, int Index, EntityId Soldier)>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (resident.Profession != profession || resident.HaulFor != EntityId.None || resident.State is ResidentState.Leaving or ResidentState.Arriving
                || !workplaces.TryGetValue(owners[i], out EntityId crew) || !world.Buildings.TryGet(crew, out Building from) || !IsBarracks(sim, from))
            {
                continue;
            }

            Position p = sim.Positions.Get(owners[i]);
            found.Add((world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1, AgentMovement.Distance(p.TileX, p.TileY, outpost.X, outpost.Y), owners[i].Index, owners[i]));
        }

        found.Sort((a, b) => (a.Busy, a.Distance, a.Index).CompareTo((b.Busy, b.Distance, b.Index)));
        return [.. found.Select(f => f.Soldier)];
    }

    /// <summary>
    /// Whether +1 on garrison <paramref name="entity"/> would take somebody now (<see cref="JobBoard.RecruitCheck(Simulation, EntityId)"/>):
    /// <see cref="BuildResult.Ok"/>, or why not (<see cref="BuildResult.SlotsFull"/>, <see cref="BuildResult.NoWeapon"/>,
    /// <see cref="BuildResult.NoBow"/>, <see cref="BuildResult.NoArcher"/>, <see cref="BuildResult.NoSoldier"/>,
    /// <see cref="BuildResult.NoFreeResident"/>, <see cref="BuildResult.NotAWorkplace"/>).
    /// </summary>
    internal static BuildResult RecruitCheck(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
            || !WorkCrews.TryGetGarrison(sim.Content, building, out DefId profession, out int slots))
        {
            return BuildResult.NotAWorkplace;
        }

        if (GarrisonCount(sim, world, entity, building) >= slots)
        {
            return BuildResult.SlotsFull;
        }

        PickSoldier(sim, world, entity, building, profession, out BuildResult refusal);
        return refusal;
    }

    /// <summary>
    /// Whether <paramref name="resident"/> can be recruited as <paramref name="profession"/> into garrison <paramref name="entity"/>
    /// now (<see cref="JobBoard.RecruitCheck(Simulation, EntityId, EntityId, string)"/>, <see cref="RecruitSoldierCommand"/>);
    /// <paramref name="resident"/> <see cref="EntityId.None"/> asks only about the building and the role (the slots, the
    /// weapon). <see cref="BuildResult.Ok"/>, or <see cref="BuildResult.NotAWorkplace"/> (no garrison of the player, or it does
    /// not take the profession), <see cref="BuildResult.SlotsFull"/>, <see cref="BuildResult.NotRecruitable"/>,
    /// <see cref="BuildResult.NoWeapon"/> or <see cref="BuildResult.NoBow"/> (a barracks only: a post takes soldiers, who
    /// have their weapon).
    /// </summary>
    internal static BuildResult RecruitCheck(Simulation sim, GameWorld world, EntityId entity, EntityId resident, string profession)
    {
        if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
            || Construction.LevelOf(sim.Content, building).Garrison is not { } garrison || !garrison.Takes(profession)
            || sim.Content.Combat.SoldierRules.WeaponFor(profession) is null || !sim.Content.TryGetId(profession, out DefId role))
        {
            return BuildResult.NotAWorkplace;
        }

        if (GarrisonCount(sim, world, entity, building) >= garrison.Slots)
        {
            return BuildResult.SlotsFull;
        }

        bool post = IsPostGarrison(sim, building);
        bool armed = false;
        if (resident != EntityId.None)
        {
            if (!sim.Entities.IsAlive(resident) || !world.Residents.TryGet(resident, out Resident r)
                || RecruitRank(sim, world, WorkplaceMap(world), resident, r, post, garrison, role, byChoice: true) is var rank && rank < 0)
            {
                return BuildResult.NotRecruitable;
            }

            armed = rank != OrdinaryRank;
        }

        return post || armed || HasWeapon(sim, building, profession) ? BuildResult.Ok : NoWeaponFor(sim.Content, role);
    }

    /// <summary>
    /// The residents the player may recruit into garrison <paramref name="entity"/> (<see cref="JobBoard.RecruitCandidates"/>).
    /// A barracks: free soldiers of a profession it takes, then ordinary residents (no specialist, no soldier) not arriving or
    /// leaving. A post: free soldiers of a profession it takes, then the soldiers of the barracks' crews. Idle ones before busy
    /// ones, then the nearest (Chebyshev to the building's top-left tile), then the lower id. Empty for anything but a
    /// garrison of the player.
    /// </summary>
    internal static List<RecruitCandidate> RecruitCandidates(Simulation sim, GameWorld world, EntityId entity)
    {
        var found = new List<(int Rank, int Busy, long Distance, int Index, RecruitCandidate Candidate)>();
        if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
            || Construction.LevelOf(sim.Content, building).Garrison is not { } garrison)
        {
            return [];
        }

        bool post = IsPostGarrison(sim, building);
        Dictionary<EntityId, EntityId> workplaces = WorkplaceMap(world);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            int rank = RecruitRank(sim, world, workplaces, owners[i], resident, post, garrison, default, byChoice: true);
            if (rank < 0)
            {
                continue;
            }

            Position p = sim.Positions.Get(owners[i]);
            int distance = AgentMovement.Distance(p.TileX, p.TileY, building.X, building.Y);
            var candidate = new RecruitCandidate(owners[i], resident.Profession, rank != OrdinaryRank, workplaces.GetValueOrDefault(owners[i]), distance);
            found.Add((rank, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1, distance, owners[i].Index, candidate));
        }

        found.Sort((a, b) => (a.Rank, a.Busy, a.Distance, a.Index).CompareTo((b.Rank, b.Busy, b.Distance, b.Index)));
        return [.. found.Select(f => f.Candidate)];
    }

    /// <summary>
    /// Why <see cref="SetProfessionCommand"/> may not give <paramref name="profession"/> to <paramref name="entity"/>, or null
    /// when it may: only ordinary professions; never a soldier's (soldiers are recruited, <see cref="RecruitSoldierCommand"/>);
    /// and a soldier keeps its profession for good (25.10.2026: no disbanding).
    /// </summary>
    internal static string? ProfessionRefusal(Simulation sim, GameWorld world, EntityId entity, string profession)
    {
        if (!sim.Content.TryGet(profession, out ProfessionDef def) || !string.Equals(def.Kind, "ordinary", StringComparison.Ordinal))
        {
            return $"'{profession}' is not an ordinary profession";
        }

        if (WorkPriorities.IsSoldier(def))
        {
            return $"'{profession}' is a soldier's profession: soldiers are recruited in a garrison with a weapon";
        }

        bool soldier = world.Residents.TryGet(entity, out Resident resident) && WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession));
        return soldier ? "a soldier serves for good: it is never disbanded" : null;
    }

    /// <summary>Loads the saved garrison orders after the buildings, validating them.</summary>
    /// <exception cref="ArgumentException">An order belongs to no building, or its target is out of range.</exception>
    public static void RestoreGarrisonOrders(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        foreach (ComponentEntry<GarrisonOrder> entry in state.GarrisonOrders)
        {
            if (!world.Buildings.Has(entry.Entity) || entry.Value.Target < 0 || entry.Value.Target > GarrisonOrder.MaxTarget)
            {
                throw new ArgumentException($"Garrison order of {entry.Entity} is invalid: {entry.Value}.", nameof(state));
            }

            world.GarrisonOrders.Add(entry.Entity, entry.Value);
        }
    }

    /// <summary>
    /// Checks the saved homes and haul assignments of the residents after the crews (format v16): a home is a barracks of the
    /// player and belongs to a soldier, no barracks has more soldiers than places, a haul outpost is an outpost of the player
    /// and belongs to a soldier.
    /// </summary>
    /// <exception cref="ArgumentException">A home or a haul assignment breaks a rule.</exception>
    public static void RestoreHomes(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        var rosters = new Dictionary<EntityId, int>();
        foreach (ComponentEntry<Resident> entry in state.Residents)
        {
            Resident r = entry.Value;
            bool soldier = WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(r.Profession));
            if (r.HomeBarracks != EntityId.None)
            {
                if (!soldier || !world.Buildings.TryGet(r.HomeBarracks, out Building barracks) || !IsBarracks(sim, barracks)
                    || Construction.LevelOf(sim.Content, barracks).Garrison is not { } garrison)
                {
                    throw new ArgumentException($"Resident {entry.Entity} has home barracks {r.HomeBarracks}, which is no barracks of the player, or it is no soldier.", nameof(state));
                }

                int count = rosters.GetValueOrDefault(r.HomeBarracks) + (r.State == ResidentState.Leaving ? 0 : 1);
                if (count > garrison.Slots)
                {
                    throw new ArgumentException($"Barracks {r.HomeBarracks} has more soldiers than its {garrison.Slots} places.", nameof(state));
                }

                rosters[r.HomeBarracks] = count;
            }

            if (r.HaulFor != EntityId.None && (!soldier || !TryGetOutpost(sim, world, r.HaulFor, out _)))
            {
                throw new ArgumentException($"Resident {entry.Entity} hauls for {r.HaulFor}, which is no outpost of the player, or it is no soldier.", nameof(state));
            }
        }
    }

    // +1: a resident joins (see the class remarks; the target rises to the crew). -1 on a barracks is refused (soldiers are
    // never disbanded); on a post it sends the last soldier home (27.10.2026).
    private static void AssignGarrison(Simulation sim, GameWorld world, EntityId entity, Building building, BuildingDef def, DefId profession,
        int slots, int delta)
    {
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        if (delta < 0)
        {
            if (crew.Count == 0)
            {
                ReportAssign(sim, world, BuildResult.NoAssignedWorker, entity, def.Id, building.X, building.Y, EntityId.None);
                return;
            }

            if (!IsPostGarrison(sim, building))
            {
                ReportAssign(sim, world, BuildResult.NoDisband, entity, def.Id, building.X, building.Y, EntityId.None);
                return;
            }

            EntityId last = crew[^1];
            SetCrew(world, entity, crew.Take(crew.Count - 1));
            StepOffTower(sim, world, last);
            ref ResidentJob job = ref world.Jobs.Get(last);
            if (job.Kind != JobKind.None && job.Phase != JobPhase.ToStorage)
            {
                End(sim, world, last, ref job, "it was taken off its post");
            }

            Wake(sim, world, last);
            Log(sim, LogLevel.Info, $"{last} is taken off post {entity}; it goes home to {world.Residents.Get(last).HomeBarracks}");
            ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, last);
            return;
        }

        if (GarrisonCount(sim, world, entity, building) >= slots)
        {
            ReportAssign(sim, world, BuildResult.SlotsFull, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        EntityId soldier = Recruit(sim, world, entity, building, profession, out BuildResult refusal);
        if (soldier == EntityId.None)
        {
            ReportAssign(sim, world, refusal, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        GrowTarget(sim, world, entity);
        ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, soldier);
    }

    // A stored garrison target below the count rises to it (a soldier joined by hand).
    private static void GrowTarget(Simulation sim, GameWorld world, EntityId entity)
    {
        int count = GarrisonCount(sim, world, entity, world.Buildings.Get(entity));
        if (world.GarrisonOrders.TryGet(entity, out GarrisonOrder stored) && stored.Target < count)
        {
            world.GarrisonOrders.Set(entity, stored with { Target = count });
        }
    }

    // The resident +1 picks (PickSoldier) joins with the garrison's first profession; None (and why) when there is none.
    private static EntityId Recruit(Simulation sim, GameWorld world, EntityId entity, Building building, DefId profession, out BuildResult refusal)
    {
        EntityId soldier = PickSoldier(sim, world, entity, building, profession, out refusal);
        if (soldier != EntityId.None)
        {
            Enlist(sim, world, entity, building, soldier, sim.Content.Get<ProfessionDef>(profession));
        }

        return soldier;
    }

    // `soldier` joins the crew of garrison `entity` as `profession`: an ordinary resident is armed out of the nearest storage
    // (the caller made sure there is a weapon) and leaves the crew of its workplace; a soldier of a barracks taken to a post
    // leaves the barracks' crew but keeps it as its home. A barracks becomes the home of whoever joins it.
    private static void Enlist(Simulation sim, GameWorld world, EntityId entity, Building building, EntityId soldier, ProfessionDef profession)
    {
        Resident resident = world.Residents.Get(soldier);
        sim.Content.TryGetId(profession.Id, out DefId id);
        EntityId from = WorkCrews.WorkplaceOf(world, soldier);
        if (from != EntityId.None)
        {
            SetCrew(world, from, WorkCrews.Of(world, from).Where(w => w != soldier));
            Log(sim, LogLevel.Info, $"{soldier} leaves the crew of {from}");
        }

        if (resident.Profession != id)
        {
            DefId weapon = ItemId(sim.Content, sim.Content.Combat.SoldierRules.WeaponFor(profession.Id)!);
            EntityId store = Storages.FindNearestHolding(sim, building.X, building.Y, weapon, EntityId.None, out _);
            int taken = Storages.Withdraw(sim, store, weapon, 1);
            world.Ledger.Add(LedgerFlow.Spent, weapon, taken);
            ChangeProfession(sim, world, soldier, profession);
            ref Resident changed = ref world.Residents.Get(soldier);
            changed = changed with { FormerProfession = resident.Profession };
            Log(sim, LogLevel.Info, $"{soldier} is armed with {sim.Content.Get(weapon).Id} from storage {store} and becomes a {profession.Id}");
        }
        else
        {
            ref ResidentJob job = ref world.Jobs.Get(soldier);
            if (job.Kind != JobKind.None)
            {
                End(sim, world, soldier, ref job, "it joins another garrison");
            }
        }

        if (IsBarracks(sim, building))
        {
            ref Resident homed = ref world.Residents.Get(soldier);
            homed = homed with { HomeBarracks = entity, HaulFor = EntityId.None };
        }

        SetCrew(world, entity, WorkCrews.Of(world, entity).Append(soldier));
        Wake(sim, world, soldier);
    }

    // Once in a think interval: every garrison that recruits by itself and is below its target takes one resident.
    private static void RecruitGarrisons(Simulation sim, GameWorld world)
    {
        if (world.GarrisonOrders.Count == 0 || sim.Tick % sim.Content.Combat.ThinkIntervalTicks != 0)
        {
            return;
        }

        foreach (EntityId entity in world.GarrisonOrders.Entities.ToArray())
        {
            GarrisonOrder order = world.GarrisonOrders.Get(entity);
            if (!order.AutoRecruit || !world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
                || !WorkCrews.TryGetGarrison(sim.Content, building, out DefId profession, out int slots)
                || GarrisonCount(sim, world, entity, building) >= Math.Min(order.Target, slots))
            {
                continue;
            }

            EntityId soldier = Recruit(sim, world, entity, building, profession, out _);
            if (soldier != EntityId.None)
            {
                Log(sim, LogLevel.Info, $"{soldier} joins the garrison of {entity} by itself; crew {WorkCrews.Of(world, entity).Count}");
            }
        }
    }

    // Every tick after the crews are pruned (27.10.2026): a home that is no barracks of the player any more, or belongs to
    // no soldier, or beyond the barracks' places (a cancelled upgrade; the later residents lose it) goes; a soldier at home in
    // no crew (taken off a post, its post gone) joins its barracks' crew again; a haul assignment to a vanished outpost goes.
    private static void ReconcileGarrisons(Simulation sim, GameWorld world)
    {
        var rosters = new Dictionary<EntityId, int>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            ref Resident resident = ref world.Residents.Get(owners[i]);
            bool soldier = WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) && resident.State != ResidentState.Leaving;
            if (resident.HomeBarracks != EntityId.None)
            {
                EntityId home = resident.HomeBarracks;
                int slots = soldier && world.Buildings.TryGet(home, out Building barracks) && IsBarracks(sim, barracks)
                    ? Construction.LevelOf(sim.Content, barracks).Garrison!.Slots
                    : 0;
                int count = rosters.GetValueOrDefault(home);
                if (count >= slots)
                {
                    resident = resident with { HomeBarracks = EntityId.None };
                    Log(sim, LogLevel.Info, $"{owners[i]} has no home barracks any more: {home} is gone, holds no place for it, or it is no soldier");
                }
                else
                {
                    rosters[home] = count + 1;
                }
            }

            if (resident.HaulFor != EntityId.None && (!soldier || !TryGetOutpost(sim, world, resident.HaulFor, out _)))
            {
                resident = resident with { HaulFor = EntityId.None };
            }
        }

        Dictionary<EntityId, EntityId> workplaces = WorkplaceMap(world);
        for (int i = 0; i < owners.Length; i++)
        {
            ref Resident resident = ref world.Residents.Get(owners[i]);
            if (resident.HomeBarracks == EntityId.None || workplaces.ContainsKey(owners[i]))
            {
                continue;
            }

            EntityId home = resident.HomeBarracks;
            IReadOnlyList<EntityId> crew = WorkCrews.Of(world, home);
            if (crew.Count >= Construction.LevelOf(sim.Content, world.Buildings.Get(home)).Garrison!.Slots)
            {
                resident = resident with { HomeBarracks = EntityId.None };
                Log(sim, LogLevel.Info, $"{owners[i]} finds no place in its barracks {home} and stays a free soldier");
                continue;
            }

            SetCrew(world, home, crew.Append(owners[i]));
            Wake(sim, world, owners[i]);
            Log(sim, LogLevel.Info, $"{owners[i]} returns to its barracks {home}");
        }
    }

    // Every tick: an outpost whose stock has just filled up gives the "outpost full" event once; it is given again only
    // after the stock went below one load (presentation, not state).
    private static void WatchOutposts(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!Outposts.IsOutpost(Construction.DefOf(sim.Content, buildings[i])) || !Construction.IsAvailableStorage(world, owners[i], buildings[i]))
            {
                continue;
            }

            bool full = Storages.IsEveryStackUsed(world, owners[i]);
            bool emptied = Storages.TotalStored(world, owners[i]) < sim.Content.Economy.CarryCapacity;
            if (world.TryMarkOutpostFull(owners[i], full, emptied))
            {
                int stacks = world.Inventories.Get(owners[i]).UsedStacks;
                world.AddEconomyEvent(sim.Tick, EconomyEventKind.OutpostFull, string.Empty, stacks, 0, 0, owners[i]);
                Log(sim, LogLevel.Warning, $"Outpost {owners[i]} is full: {stacks} stacks; its miners wait for the stock to be carried away");
            }
        }
    }

    // A soldier of a garrison: a resident not leaving whose profession the building's garrison takes; in a barracks also one
    // whose home the barracks is (27.10.2026).
    private static bool IsGarrisonMember(Simulation sim, GameWorld world, EntityId worker, EntityId entity, Building building) =>
        world.Residents.TryGet(worker, out Resident resident) && resident.State != ResidentState.Leaving
        && Construction.LevelOf(sim.Content, building).Garrison is { } garrison && garrison.Takes(sim.Content.Get(resident.Profession).Id)
        && (!IsBarracks(sim, building) || resident.HomeBarracks == entity);

    // The rank of an ordinary resident among the recruits (soldiers come first).
    private const int OrdinaryRank = 2;

    // The rank of `entity` as a recruit for a garrison (`post`: an outpost or a tower; else a barracks) as `role` (default:
    // any profession the garrison takes): -1 not eligible; 0 a free soldier (in no crew); 1 a soldier of a barracks' crew
    // (a post only); OrdinaryRank an ordinary resident that is no soldier (a barracks only; `byChoice`: also one assigned
    // to a field, a mine or a workshop, which leaves that crew). Nobody arriving, leaving or sent to haul.
    private static int RecruitRank(Simulation sim, GameWorld world, Dictionary<EntityId, EntityId> workplaces, EntityId entity, Resident resident,
        bool post, GarrisonDef garrison, DefId role, bool byChoice)
    {
        if (resident.State is ResidentState.Leaving or ResidentState.Arriving || resident.HaulFor != EntityId.None)
        {
            return -1;
        }

        ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
        EntityId crew = workplaces.GetValueOrDefault(entity);
        if (WorkPriorities.IsSoldier(own))
        {
            if (role == default ? !garrison.Takes(own.Id) : resident.Profession != role)
            {
                return -1;
            }

            if (crew == EntityId.None)
            {
                return 0;
            }

            return post && world.Buildings.TryGet(crew, out Building from) && IsBarracks(sim, from) ? 1 : -1;
        }

        if (post || !string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) || (!byChoice && crew != EntityId.None))
        {
            return -1;
        }

        return OrdinaryRank;
    }

    // Every crew member mapped to its building.
    private static Dictionary<EntityId, EntityId> WorkplaceMap(GameWorld world)
    {
        var map = new Dictionary<EntityId, EntityId>();
        ReadOnlySpan<EntityId> owners = world.Crews.Entities;
        Span<WorkCrew> crews = world.Crews.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            foreach (EntityId member in crews[i].Workers)
            {
                map[member] = owners[i];
            }
        }

        return map;
    }

    // The resident +1 picks for garrison `entity` (not arriving or leaving): a free soldier of `profession`, then (a post)
    // one of a barracks' crew or (a barracks) an ordinary resident that is no soldier and in no crew, with a weapon for it in
    // a storage. Then one without a job, then the nearest to the building (Chebyshev to its top-left tile), ties to the
    // lower id. None with the reason.
    private static EntityId PickSoldier(Simulation sim, GameWorld world, EntityId entity, Building building, DefId profession, out BuildResult refusal)
    {
        bool post = IsPostGarrison(sim, building);
        GarrisonDef garrison = Construction.LevelOf(sim.Content, building).Garrison!;
        Dictionary<EntityId, EntityId> workplaces = WorkplaceMap(world);
        EntityId best = EntityId.None;
        (int Rank, int Busy, long Distance) bestKey = (int.MaxValue, int.MaxValue, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            int rank = RecruitRank(sim, world, workplaces, owners[i], residents[i], post, garrison, profession, byChoice: false);
            if (rank < 0)
            {
                continue;
            }

            Position position = sim.Positions.Get(owners[i]);
            (int, int, long) key = (rank, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1,
                AgentMovement.Distance(position.TileX, position.TileY, building.X, building.Y));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        if (best == EntityId.None)
        {
            refusal = post ? (IsArcherProfession(sim.Content, profession) ? BuildResult.NoArcher : BuildResult.NoSoldier) : BuildResult.NoFreeResident;
            return EntityId.None;
        }

        if (bestKey.Rank == OrdinaryRank && !HasWeapon(sim, building, sim.Content.Get(profession).Id))
        {
            refusal = NoWeaponFor(sim.Content, profession);
            return EntityId.None;
        }

        refusal = BuildResult.Ok;
        return best;
    }

    // True when a storage holds the weapon a resident recruited as `profession` is given.
    private static bool HasWeapon(Simulation sim, Building building, string profession) =>
        sim.Content.Combat.SoldierRules.WeaponFor(profession) is { } weapon && sim.Content.TryGetId(weapon, out DefId item)
        && Storages.FindNearestHolding(sim, building.X, building.Y, item, EntityId.None, out _) != EntityId.None;

    // The refusal for a missing weapon: no bow for a profession whose unit shoots, no sword for any other.
    private static BuildResult NoWeaponFor(ContentCatalog content, DefId profession) =>
        IsArcherProfession(content, profession) ? BuildResult.NoBow : BuildResult.NoWeapon;

    // The player's garrison building `entity` (reported as a refusal of `kind` when it is none).
    private static bool TryGetOwnGarrison(Simulation sim, GameWorld world, string kind, EntityId entity, out Building building,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BuildingDef? def, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GarrisonDef? garrison)
    {
        def = null;
        garrison = null;
        if (!world.Buildings.TryGet(entity, out building))
        {
            ReportGarrison(sim, world, kind, BuildResult.NotABuilding, entity, null, -1, -1, EntityId.None);
            return false;
        }

        def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            ReportGarrison(sim, world, kind, BuildResult.ForeignTerritory, entity, def.Id, building.X, building.Y, EntityId.None);
            return false;
        }

        garrison = Construction.LevelOf(sim.Content, building).Garrison;
        if (garrison is null || !WorkCrews.TryGetGarrison(sim.Content, building, out _, out _))
        {
            ReportGarrison(sim, world, kind, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None);
            return false;
        }

        return true;
    }

    // A standing outpost of the player (any state but gone).
    private static bool TryGetOutpost(Simulation sim, GameWorld world, EntityId entity, out Building building) =>
        world.Buildings.TryGet(entity, out building) && building.Settlement == Building.PlayerSettlement
        && Outposts.IsOutpost(Construction.DefOf(sim.Content, building));

    private static DefId ProfessionId(ContentCatalog content, string profession) => content.TryGetId(profession, out DefId id) ? id : default;

    // True for a soldier's profession whose unit shoots (archers).
    private static bool IsArcherProfession(ContentCatalog content, DefId profession) =>
        content.UnitOfProfession(content.Get<ProfessionDef>(profession).Id) is { IsRanged: true };

    private static void ReportGarrison(Simulation sim, GameWorld world, string kind, BuildResult result, EntityId building, string? buildingId, int x, int y,
        EntityId worker)
    {
        world.AddBuildingEvent(sim.Tick, kind, result, building, buildingId ?? string.Empty, x, y, []);
        string who = worker == EntityId.None ? string.Empty : $" ({worker})";
        string order = world.GarrisonOrders.TryGet(building, out GarrisonOrder o) ? $"; target {o.Target}, auto {(o.AutoRecruit ? "on" : "off")}" : string.Empty;
        Log(sim, result == BuildResult.Ok ? LogLevel.Info : LogLevel.Warning,
            $"{kind} {buildingId} ({building}): {Construction.NameOf(result)}{who}; crew {WorkCrews.Of(world, building).Count}{order}");
    }
}

/// <summary>
/// A resident the player may recruit into a garrison (<see cref="JobBoard.RecruitCandidates"/>, 25.10.2026): read-only data
/// for the game's picker.
/// </summary>
/// <param name="Resident">The resident.</param>
/// <param name="Profession">Its profession now.</param>
/// <param name="IsSoldier">True for a soldier: it can only join as its own profession, without a weapon (a free one, or one of a barracks going to a post).</param>
/// <param name="Workplace">The field, mine or workshop it is assigned to (it leaves that crew), or the barracks a soldier comes out of; <see cref="EntityId.None"/> for none.</param>
/// <param name="Distance">Tiles (Chebyshev) to the building.</param>
public readonly record struct RecruitCandidate(EntityId Resident, DefId Profession, bool IsSoldier, EntityId Workplace, int Distance);
