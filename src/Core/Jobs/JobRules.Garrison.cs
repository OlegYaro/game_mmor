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
/// costs a weapon 24.10.2026, P-64; recruiting by choice, no disbanding, the archer in the barracks 25.10.2026).
/// </summary>
/// <remarks>
/// <para><b>Recruiting by choice</b> (<see cref="RecruitSoldierCommand"/>, the game's "+" on a barracks or an outpost): the
/// player picks a resident (<see cref="JobBoard.RecruitCandidates"/>) and a role of <see cref="SoldierRulesDef.Recruits"/>
/// the garrison takes (<see cref="GarrisonDef.Professions"/>: a barracks guards and archers, an outpost guards, a tower
/// archers). An ordinary resident is given the role's weapon (a sword or a bow) out of the storage nearest to the building
/// (<see cref="LedgerFlow.Spent"/>), never given back; without one it is refused (<see cref="BuildResult.NoWeapon"/>,
/// <see cref="BuildResult.NoBow"/>). A free soldier of that profession joins without one. The recruit remembers the
/// profession it had (<see cref="Resident.FormerProfession"/>) for the residents window; it never gets it back.</para>
/// <para><b>"+" without a choice</b> (<see cref="AssignWorkerCommand"/> +1, the console and the bot): a barracks or an outpost
/// takes a free soldier of its first profession, else an ordinary resident with its weapon; a tower takes a free archer,
/// else an archer of a barracks (it moves to the tower's crew; 25.10.2026), never an ordinary resident
/// (<see cref="BuildResult.NoArcher"/>).</para>
/// <para><b>No disbanding</b> (25.10.2026, owner's decision): −1, a lower <see cref="SetGarrisonCommand"/> target than the crew
/// and another profession for a soldier are refused (<see cref="BuildResult.NoDisband"/>). A soldier leaves a crew only when
/// it dies, its building goes, or "+" on a tower takes a barracks archer up there.</para>
/// <para>The wanted size of a garrison is its <see cref="GarrisonOrder"/> (without one, as many as places, recruited by
/// hand). With <see cref="GarrisonOrder.AutoRecruit"/> (the console's <c>garrison … auto</c> and the bot only; the game
/// recruits by choice) the job system, once in <see cref="CombatBalanceDef.ThinkIntervalTicks"/> ticks before anyone
/// thinks, recruits one resident per garrison below its target the way +1 does: a soldier killed in a raid is replaced while
/// there are weapons.</para>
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
        if (WorkCrews.Of(world, entity).Count > wanted)
        {
            // 25.10.2026: soldiers are never disbanded, so the target cannot fall below the crew.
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
        GrowTarget(world, entity);
        ReportGarrison(sim, world, Kind, BuildResult.Ok, entity, def.Id, building.X, building.Y, resident);
    }

    /// <summary>The wanted soldiers of a garrison building with <paramref name="slots"/> places and whether it recruits by itself.</summary>
    public static GarrisonOrder GarrisonOrderOf(GameWorld world, EntityId building, int slots) =>
        world.GarrisonOrders.TryGet(building, out GarrisonOrder order) ? order with { Target = Math.Min(order.Target, slots) } : new GarrisonOrder(slots, false);

    /// <summary>
    /// Whether +1 on garrison <paramref name="entity"/> would take somebody now (<see cref="JobBoard.RecruitCheck(Simulation, EntityId)"/>):
    /// <see cref="BuildResult.Ok"/>, or why not (<see cref="BuildResult.SlotsFull"/>, <see cref="BuildResult.NoWeapon"/>,
    /// <see cref="BuildResult.NoBow"/>, <see cref="BuildResult.NoArcher"/>, <see cref="BuildResult.NoFreeResident"/>,
    /// <see cref="BuildResult.NotAWorkplace"/>).
    /// </summary>
    internal static BuildResult RecruitCheck(Simulation sim, GameWorld world, EntityId entity)
    {
        if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
            || !WorkCrews.TryGetGarrison(sim.Content, building, out DefId profession, out int slots))
        {
            return BuildResult.NotAWorkplace;
        }

        if (WorkCrews.Of(world, entity).Count >= slots)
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
    /// <see cref="BuildResult.NoWeapon"/> or <see cref="BuildResult.NoBow"/>.
    /// </summary>
    internal static BuildResult RecruitCheck(Simulation sim, GameWorld world, EntityId entity, EntityId resident, string profession)
    {
        if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
            || Construction.LevelOf(sim.Content, building).Garrison is not { } garrison || !garrison.Takes(profession)
            || sim.Content.Combat.SoldierRules.WeaponFor(profession) is null || !sim.Content.TryGetId(profession, out DefId role))
        {
            return BuildResult.NotAWorkplace;
        }

        if (WorkCrews.Of(world, entity).Count >= garrison.Slots)
        {
            return BuildResult.SlotsFull;
        }

        bool armed = false;
        if (resident != EntityId.None)
        {
            if (!IsRecruitable(sim, world, resident, role, out armed))
            {
                return BuildResult.NotRecruitable;
            }
        }

        return armed || HasWeapon(sim, building, profession) ? BuildResult.Ok : NoWeaponFor(sim.Content, role);
    }

    /// <summary>
    /// The residents the player may recruit into garrison <paramref name="entity"/> (<see cref="JobBoard.RecruitCandidates"/>):
    /// free soldiers of a profession it takes, then ordinary residents (no specialist, no soldier) not arriving or leaving
    /// and in no garrison; idle ones before busy ones, then the nearest (Chebyshev to the building's top-left tile), then the
    /// lower id. Empty for anything but a garrison of the player.
    /// </summary>
    internal static List<RecruitCandidate> RecruitCandidates(Simulation sim, GameWorld world, EntityId entity)
    {
        var found = new List<(int Trained, int Busy, long Distance, int Index, RecruitCandidate Candidate)>();
        if (!world.Buildings.TryGet(entity, out Building building) || building.Settlement != Building.PlayerSettlement
            || Construction.LevelOf(sim.Content, building).Garrison is not { } garrison)
        {
            return [];
        }

        HashSet<EntityId> soldiers = GarrisonMembers(sim, world);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (resident.State is ResidentState.Leaving or ResidentState.Arriving || soldiers.Contains(owners[i]))
            {
                continue;
            }

            ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
            bool soldier = WorkPriorities.IsSoldier(own);
            if (soldier ? !garrison.Takes(own.Id) : !string.Equals(own.Kind, "ordinary", StringComparison.Ordinal))
            {
                continue;
            }

            Position p = sim.Positions.Get(owners[i]);
            int distance = AgentMovement.Distance(p.TileX, p.TileY, building.X, building.Y);
            var candidate = new RecruitCandidate(owners[i], resident.Profession, soldier, WorkCrews.WorkplaceOf(world, owners[i]), distance);
            found.Add((soldier ? 0 : 1, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1, distance, owners[i].Index, candidate));
        }

        found.Sort((a, b) => (a.Trained, a.Busy, a.Distance, a.Index).CompareTo((b.Trained, b.Busy, b.Distance, b.Index)));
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

    // +1: a resident joins (see the class remarks; the target rises to the crew); -1 is refused, soldiers are never disbanded.
    private static void AssignGarrison(Simulation sim, GameWorld world, EntityId entity, Building building, BuildingDef def, DefId profession,
        int slots, int delta)
    {
        if (delta < 0)
        {
            ReportAssign(sim, world, WorkCrews.Of(world, entity).Count == 0 ? BuildResult.NoAssignedWorker : BuildResult.NoDisband, entity, def.Id,
                building.X, building.Y, EntityId.None);
            return;
        }

        if (WorkCrews.Of(world, entity).Count >= slots)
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

        GrowTarget(world, entity);
        ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, soldier);
    }

    // A stored garrison target below the crew rises to it (a soldier joined by hand).
    private static void GrowTarget(GameWorld world, EntityId entity)
    {
        int crew = WorkCrews.Of(world, entity).Count;
        if (world.GarrisonOrders.TryGet(entity, out GarrisonOrder stored) && stored.Target < crew)
        {
            world.GarrisonOrders.Set(entity, stored with { Target = crew });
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
    // (the caller made sure there is a weapon) and leaves the crew of its workplace; a soldier of another garrison (a
    // barracks archer taken up a tower) leaves that one.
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
                || WorkCrews.Of(world, entity).Count >= Math.Min(order.Target, slots))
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

    // A soldier of a garrison: a resident not leaving whose profession the building's garrison takes.
    private static bool IsGarrisonMember(Simulation sim, GameWorld world, EntityId worker, Building building) =>
        world.Residents.TryGet(worker, out Resident resident) && resident.State != ResidentState.Leaving
        && Construction.LevelOf(sim.Content, building).Garrison is { } garrison && garrison.Takes(sim.Content.Get(resident.Profession).Id);

    // True when the player may recruit `resident` as `role` (not arriving or leaving, in no garrison; a free soldier of that
    // profession, `armed`, or an ordinary resident that is no soldier).
    private static bool IsRecruitable(Simulation sim, GameWorld world, EntityId resident, DefId role, out bool armed)
    {
        armed = false;
        if (!sim.Entities.IsAlive(resident) || !world.Residents.TryGet(resident, out Resident r) || r.State is ResidentState.Leaving or ResidentState.Arriving
            || GarrisonMembers(sim, world).Contains(resident))
        {
            return false;
        }

        ProfessionDef own = sim.Content.Get<ProfessionDef>(r.Profession);
        armed = r.Profession == role;
        return armed || (string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) && !WorkPriorities.IsSoldier(own));
    }

    // Everybody in the crew of a garrison building.
    private static HashSet<EntityId> GarrisonMembers(Simulation sim, GameWorld world)
    {
        var members = new HashSet<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Crews.Entities;
        Span<WorkCrew> crews = world.Crews.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (world.Buildings.TryGet(owners[i], out Building b) && Construction.LevelOf(sim.Content, b).Garrison is not null)
            {
                members.UnionWith(crews[i].Workers);
            }
        }

        return members;
    }

    // The resident +1 picks for garrison `entity` (not arriving or leaving). A tower: a free archer, else an archer of a
    // barracks' crew (25.10.2026); never anybody else. Any other garrison: a free soldier of `profession`, else an ordinary
    // resident that is no soldier and in no crew, with a weapon for it in a storage. Then one without a job, then the
    // nearest to the building (Chebyshev to its top-left tile), ties to the lower id. None with the reason.
    private static EntityId PickSoldier(Simulation sim, GameWorld world, EntityId entity, Building building, DefId profession, out BuildResult refusal)
    {
        var assigned = new HashSet<EntityId>();
        foreach (WorkCrew crew in world.Crews.Values)
        {
            assigned.UnionWith(crew.Workers);
        }

        bool tower = IsTowerPost(sim, building);
        EntityId best = EntityId.None;
        (int Trained, int Busy, long Distance) bestKey = (int.MaxValue, int.MaxValue, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (resident.State is ResidentState.Leaving or ResidentState.Arriving)
            {
                continue;
            }

            bool trained = resident.Profession == profession;
            EntityId garrison = assigned.Contains(owners[i]) ? WorkCrews.WorkplaceOf(world, owners[i]) : EntityId.None;
            int rank;
            if (tower)
            {
                // A free archer, then one of a barracks (not of another tower).
                rank = !trained ? -1 : garrison == EntityId.None ? 0
                    : garrison != entity && world.Buildings.TryGet(garrison, out Building from) && !IsTowerPost(sim, from) ? 1 : -1;
            }
            else
            {
                ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
                rank = garrison != EntityId.None ? -1 : trained ? 0
                    : string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) && !WorkPriorities.IsSoldier(own) ? 1 : -1;
            }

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
            refusal = tower ? BuildResult.NoArcher : BuildResult.NoFreeResident;
            return EntityId.None;
        }

        if (!tower && bestKey.Trained != 0 && !HasWeapon(sim, building, sim.Content.Get(profession).Id))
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
/// <param name="IsSoldier">True for a free soldier: it can only join as its own profession, without a weapon.</param>
/// <param name="Workplace">The field, mine or workshop it is assigned to (it leaves that crew), or <see cref="EntityId.None"/>.</param>
/// <param name="Distance">Tiles (Chebyshev) to the building.</param>
public readonly record struct RecruitCandidate(EntityId Resident, DefId Profession, bool IsSoldier, EntityId Workplace, int Distance);
