using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The garrisons of the barracks, outposts and towers (M4, P-49, ADR 0014 г; slice C2; recruiting 24.10.2026; recruiting
/// costs a weapon, archers only by promotion, no disbanding right after a raid 24.10.2026, P-64…P-66).
/// </summary>
/// <remarks>
/// <para><b>Recruiting.</b> <see cref="AssignWorkerCommand"/> +1 on a building with a garrison takes a free resident (in no
/// crew, not arriving or leaving). A melee garrison (barracks, outpost: guards) takes a free guard first; otherwise an
/// ordinary resident that is no soldier, who is given the garrison's profession and a weapon
/// (<see cref="SoldierRulesDef.Weapon"/>, a sword): it is taken out of the storage nearest to the building
/// (<see cref="LedgerFlow.Spent"/>) and never given back. Without a weapon in a storage nobody but a free guard joins
/// (<see cref="BuildResult.NoWeapon"/>). A tower (archers) takes only free archers (<see cref="BuildResult.NoArcher"/>):
/// archers come only from a barracks of level <see cref="SoldierRulesDef.ArcherBarracksLevel"/>, which promotes a guard
/// whose skill is at least <see cref="SoldierRulesDef.ArcherSkill"/> (<see cref="PromoteArcherCommand"/>). The picked
/// resident remembers the profession it had (<see cref="Resident.FormerProfession"/>).</para>
/// <para><b>Leaving.</b> −1 (and a lower <see cref="SetGarrisonCommand"/> target) disbands the last guards of a melee
/// garrison: they get their former profession back (the first of <see cref="EconomyBalanceDef.AutoAssignPattern"/> for a
/// soldier that never had another one), the weapon is not returned. Disbanding is refused during the alarm, while a raid is
/// on the map and for <see cref="SoldierRulesDef.DisbandCooldownTicks"/> after a raid ended
/// (<see cref="BuildResult.DisbandForbidden"/>): the player cannot turn the army back into workers the moment a raid is
/// over. −1 on a tower only takes the archer down (it stays an archer, free for another tower).</para>
/// <para>The wanted size of a garrison is its <see cref="GarrisonOrder"/> (without one, as many as places, recruited by
/// hand). With <see cref="GarrisonOrder.AutoRecruit"/> the job system, once in <see cref="CombatBalanceDef.ThinkIntervalTicks"/>
/// ticks before anyone thinks, recruits one free resident per garrison below its target (the order of +1): a soldier killed
/// in a raid is replaced while there are weapons.</para>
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

        if (!world.Buildings.TryGet(entity, out Building building))
        {
            ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.NotABuilding, entity, null, -1, -1, EntityId.None);
            return;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.ForeignTerritory, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (!WorkCrews.TryGetGarrison(sim.Content, building, out DefId profession, out int slots))
        {
            ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        int wanted = Math.Clamp(target, 0, slots);
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        bool disbands = crew.Count > wanted && !IsArcherProfession(sim.Content, profession);
        if (disbands && DisbandCheck(sim, world) != BuildResult.Ok)
        {
            ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.DisbandForbidden, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        world.GarrisonOrders.Set(entity, new GarrisonOrder(wanted, autoRecruit));
        if (crew.Count > wanted)
        {
            for (int i = crew.Count - 1; i >= wanted; i--)
            {
                ReleaseSoldier(sim, world, crew[i], disband: disbands);
            }

            SetCrew(world, entity, crew.Take(wanted));
        }

        ReportGarrison(sim, world, SetGarrisonCommand.KindName, BuildResult.Ok, entity, def.Id, building.X, building.Y, EntityId.None);
    }

    /// <summary>
    /// Executes <see cref="PromoteArcherCommand"/> (see there): a guard of the barracks' crew becomes an archer; the outcome is
    /// a building event of the command's kind.
    /// </summary>
    public static void OrderPromoteArcher(Simulation sim, EntityId entity, EntityId soldier)
    {
        if (sim.World is not { } world)
        {
            Log(sim, LogLevel.Warning, $"{PromoteArcherCommand.KindName} ignored: the simulation has no world");
            return;
        }

        string kind = PromoteArcherCommand.KindName;
        if (!world.Buildings.TryGet(entity, out Building building))
        {
            ReportGarrison(sim, world, kind, BuildResult.NotABuilding, entity, null, -1, -1, EntityId.None);
            return;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        BuildResult check = PromotionCheck(sim, world, entity, building, soldier, out EntityId picked);
        if (check != BuildResult.Ok)
        {
            ReportGarrison(sim, world, kind, check, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        DefId former = world.Residents.Get(picked).FormerProfession;
        SetCrew(world, entity, WorkCrews.Of(world, entity).Where(w => w != picked));
        ProfessionDef archer = ArcherProfession(sim.Content)!; // PromotionCheck found it
        ChangeProfession(sim, world, picked, archer);
        ref Resident promoted = ref world.Residents.Get(picked);
        promoted = promoted with { FormerProfession = former };
        Wake(sim, world, picked);
        ReportGarrison(sim, world, kind, BuildResult.Ok, entity, def.Id, building.X, building.Y, picked);
    }

    /// <summary>The wanted soldiers of a garrison building with <paramref name="slots"/> places and whether it recruits by itself.</summary>
    public static GarrisonOrder GarrisonOrderOf(GameWorld world, EntityId building, int slots) =>
        world.GarrisonOrders.TryGet(building, out GarrisonOrder order) ? order with { Target = Math.Min(order.Target, slots) } : new GarrisonOrder(slots, false);

    /// <summary>
    /// Whether guards may be disbanded now (<see cref="JobBoard.DisbandCheck"/>): <see cref="BuildResult.DisbandForbidden"/>
    /// during the alarm, while a party against the player is on the map, or less than
    /// <see cref="SoldierRulesDef.DisbandCooldownTicks"/> after the last raid ended; <see cref="BuildResult.Ok"/> otherwise.
    /// </summary>
    internal static BuildResult DisbandCheck(Simulation sim, GameWorld world)
    {
        if (world.Combat.Alarm.On)
        {
            return BuildResult.DisbandForbidden;
        }

        long lastEnd = FactionTable.Never;
        foreach (FactionState state in world.Factions.States)
        {
            lastEnd = Math.Max(lastEnd, state.LastRaidEndTick);
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.State is PartyState.Engaged or PartyState.Retreating)
            {
                return BuildResult.DisbandForbidden;
            }
        }

        return lastEnd != FactionTable.Never && sim.Tick - lastEnd < sim.Content.Combat.SoldierRules.DisbandCooldownTicks
            ? BuildResult.DisbandForbidden
            : BuildResult.Ok;
    }

    /// <summary>
    /// Whether +1 on garrison <paramref name="entity"/> would take somebody now (<see cref="JobBoard.RecruitCheck"/>):
    /// <see cref="BuildResult.Ok"/>, or why not (<see cref="BuildResult.SlotsFull"/>, <see cref="BuildResult.NoWeapon"/>,
    /// <see cref="BuildResult.NoArcher"/>, <see cref="BuildResult.NoFreeResident"/>, <see cref="BuildResult.NotAWorkplace"/>).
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

        PickSoldier(sim, world, building, profession, out BuildResult refusal);
        return refusal;
    }

    /// <summary>
    /// Why <see cref="SetProfessionCommand"/> may not give <paramref name="profession"/> to <paramref name="entity"/>, or null
    /// when it may: only ordinary professions; never a soldier's (guards are recruited in a garrison, archers promoted in a
    /// barracks); a soldier is disbanded only when <see cref="DisbandCheck"/> allows it.
    /// </summary>
    internal static string? ProfessionRefusal(Simulation sim, GameWorld world, EntityId entity, string profession)
    {
        if (!sim.Content.TryGet(profession, out ProfessionDef def) || !string.Equals(def.Kind, "ordinary", StringComparison.Ordinal))
        {
            return $"'{profession}' is not an ordinary profession";
        }

        if (WorkPriorities.IsSoldier(def))
        {
            return $"'{profession}' is a soldier's profession: guards join a garrison with a weapon, archers are promoted in a barracks";
        }

        bool soldier = world.Residents.TryGet(entity, out Resident resident) && WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession));
        return soldier && DisbandCheck(sim, world) != BuildResult.Ok
            ? "a soldier cannot be disbanded during the alarm or right after a raid"
            : null;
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

    // +1: a free resident joins (see the class remarks; the target rises to the crew); -1: the last assigned leaves (a guard
    // is disbanded, an archer comes down from its tower; the target falls to the crew).
    private static void AssignGarrison(Simulation sim, GameWorld world, EntityId entity, Building building, BuildingDef def, DefId profession,
        int slots, int delta)
    {
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        GarrisonOrder order = GarrisonOrderOf(world, entity, slots);
        if (delta < 0)
        {
            if (crew.Count == 0)
            {
                ReportAssign(sim, world, BuildResult.NoAssignedWorker, entity, def.Id, building.X, building.Y, EntityId.None);
                return;
            }

            bool disband = !IsArcherProfession(sim.Content, profession);
            if (disband && DisbandCheck(sim, world) != BuildResult.Ok)
            {
                ReportAssign(sim, world, BuildResult.DisbandForbidden, entity, def.Id, building.X, building.Y, EntityId.None);
                return;
            }

            EntityId last = crew[^1];
            ReleaseSoldier(sim, world, last, disband);
            SetCrew(world, entity, crew.Take(crew.Count - 1));
            world.GarrisonOrders.Set(entity, order with { Target = Math.Min(order.Target, crew.Count - 1) });
            ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, last);
            return;
        }

        if (crew.Count >= slots)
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

        if (world.GarrisonOrders.TryGet(entity, out GarrisonOrder stored) && stored.Target < crew.Count + 1)
        {
            world.GarrisonOrders.Set(entity, stored with { Target = crew.Count + 1 });
        }

        ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, soldier);
    }

    // The free resident for the garrison joins it (PickSoldier) with the garrison's profession, an ordinary one paying the
    // weapon; None (and why) when there is none.
    private static EntityId Recruit(Simulation sim, GameWorld world, EntityId entity, Building building, DefId profession, out BuildResult refusal)
    {
        EntityId soldier = PickSoldier(sim, world, building, profession, out refusal);
        if (soldier == EntityId.None)
        {
            return EntityId.None;
        }

        Resident resident = world.Residents.Get(soldier);
        if (resident.Profession != profession)
        {
            // An ordinary resident: it is armed with a weapon out of the nearest storage (PickSoldier made sure there is one).
            DefId weapon = WeaponOf(sim.Content);
            EntityId store = Storages.FindNearestHolding(sim, building.X, building.Y, weapon, EntityId.None, out _);
            int taken = Storages.Withdraw(sim, store, weapon, 1);
            world.Ledger.Add(LedgerFlow.Spent, weapon, taken);
            ChangeProfession(sim, world, soldier, sim.Content.Get<ProfessionDef>(profession));
            ref Resident changed = ref world.Residents.Get(soldier);
            changed = changed with { FormerProfession = resident.Profession };
            Log(sim, LogLevel.Info, $"{soldier} is armed with {sim.Content.Get(weapon).Id} from storage {store}");
        }

        SetCrew(world, entity, WorkCrews.Of(world, entity).Append(soldier));
        Wake(sim, world, soldier);
        return soldier;
    }

    // A soldier leaves its garrison. A disbanded guard gets its former profession back, or the first automatic one (a
    // soldier from the start); an archer stays an archer. Either is put down from a tower it stands on.
    private static void ReleaseSoldier(Simulation sim, GameWorld world, EntityId soldier, bool disband)
    {
        if (!world.Residents.TryGet(soldier, out Resident resident) || resident.State == ResidentState.Leaving)
        {
            return;
        }

        StepOffTower(sim, world, soldier);
        if (!disband)
        {
            ref ResidentJob job = ref world.Jobs.Get(soldier);
            if (job.Kind == JobKind.Train)
            {
                End(sim, world, soldier, ref job, "it left the tower");
            }

            Log(sim, LogLevel.Info, $"{soldier} leaves the tower and is a free archer");
            return;
        }

        DefId back = resident.FormerProfession;
        if (back == default && !sim.Content.TryGetId(sim.Content.Economy.AutoAssignPattern[0], out back))
        {
            return;
        }

        ProfessionDef def = sim.Content.Get<ProfessionDef>(back);
        ChangeProfession(sim, world, soldier, def);
        Log(sim, LogLevel.Info, $"{soldier} leaves the garrison and is a {def.Id} again");
    }

    // Once in a think interval: every garrison that recruits by itself and is below its target takes one free resident.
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

    // A soldier of a garrison: a resident of the garrison's profession that is not leaving.
    private static bool IsGarrisonMember(GameWorld world, EntityId worker, DefId profession) =>
        world.Residents.TryGet(worker, out Resident resident) && resident.State != ResidentState.Leaving && resident.Profession == profession;

    // The free resident for a garrison (not arriving or leaving, in no crew): one of the garrison's profession first, then
    // (melee garrisons only, and only with a weapon in a storage) an ordinary resident that is no soldier; then one without
    // a job, then the nearest to the building (Chebyshev to its top-left tile), ties to the lower id. None with the reason.
    private static EntityId PickSoldier(Simulation sim, GameWorld world, Building building, DefId profession, out BuildResult refusal)
    {
        var assigned = new HashSet<EntityId>();
        foreach (WorkCrew crew in world.Crews.Values)
        {
            assigned.UnionWith(crew.Workers);
        }

        bool archers = IsArcherProfession(sim.Content, profession);
        EntityId best = EntityId.None;
        (int Trained, int Busy, long Distance) bestKey = (int.MaxValue, int.MaxValue, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (resident.State is ResidentState.Leaving or ResidentState.Arriving || assigned.Contains(owners[i]))
            {
                continue;
            }

            ProfessionDef own = sim.Content.Get<ProfessionDef>(resident.Profession);
            bool trained = resident.Profession == profession;
            if (!trained && (archers || !string.Equals(own.Kind, "ordinary", StringComparison.Ordinal) || WorkPriorities.IsSoldier(own)))
            {
                continue;
            }

            Position position = sim.Positions.Get(owners[i]);
            (int, int, long) key = (trained ? 0 : 1, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1,
                AgentMovement.Distance(position.TileX, position.TileY, building.X, building.Y));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        if (best == EntityId.None)
        {
            refusal = archers ? BuildResult.NoArcher : BuildResult.NoFreeResident;
            return EntityId.None;
        }

        if (bestKey.Trained != 0 && Storages.FindNearestHolding(sim, building.X, building.Y, WeaponOf(sim.Content), EntityId.None, out _) == EntityId.None)
        {
            refusal = BuildResult.NoWeapon;
            return EntityId.None;
        }

        refusal = BuildResult.Ok;
        return best;
    }

    // Why the barracks `entity` cannot promote now (Ok when it can) and whom it promotes: `soldier`, or (None) the guard of
    // its crew with the highest skill (ties to the earlier in the crew).
    private static BuildResult PromotionCheck(Simulation sim, GameWorld world, EntityId entity, Building building, EntityId soldier, out EntityId picked)
    {
        picked = EntityId.None;
        SoldierRulesDef rules = sim.Content.Combat.SoldierRules;
        if (building.Settlement != Building.PlayerSettlement)
        {
            return BuildResult.ForeignTerritory;
        }

        if (!WorkCrews.TryGetGarrison(sim.Content, building, out DefId profession, out _) || IsArcherProfession(sim.Content, profession)
            || Outposts.IsOutpost(Construction.DefOf(sim.Content, building)) || ArcherProfession(sim.Content) is null)
        {
            return BuildResult.NotAWorkplace;
        }

        if (!TryGetTrainingGround(sim, world, entity, out _))
        {
            return BuildResult.Busy;
        }

        int level = building.State == BuildingState.Upgrading ? building.Level - 1 : building.Level;
        if (level < rules.ArcherBarracksLevel)
        {
            return BuildResult.LevelTooLow;
        }

        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        if (crew.Count == 0 || (soldier != EntityId.None && !crew.Contains(soldier)))
        {
            return BuildResult.NoAssignedWorker;
        }

        int best = -1;
        foreach (EntityId member in crew)
        {
            Resident resident = world.Residents.Get(member);
            int skill = SkillIndex(sim.Content.Get<ProfessionDef>(resident.Profession).Skill);
            int skillLevel = skill < 0 ? 0 : resident.Skills.Get(skill);
            if ((soldier == EntityId.None || member == soldier) && skillLevel >= rules.ArcherSkill && skillLevel > best)
            {
                (picked, best) = (member, skillLevel);
            }
        }

        return picked == EntityId.None ? BuildResult.NotSkilled : BuildResult.Ok;
    }

    // The archers' profession: the first soldier's profession of the data whose unit shoots; null when there is none.
    private static ProfessionDef? ArcherProfession(ContentCatalog content)
    {
        foreach (ProfessionDef profession in content.Professions)
        {
            if (WorkPriorities.IsSoldier(profession) && content.UnitOfProfession(profession.Id) is { IsRanged: true })
            {
                return profession;
            }
        }

        return null;
    }

    // True for a garrison profession whose unit shoots (archers: a tower takes only them, they are never disbanded by −1).
    private static bool IsArcherProfession(ContentCatalog content, DefId profession) =>
        content.UnitOfProfession(content.Get<ProfessionDef>(profession).Id) is { IsRanged: true };

    private static DefId WeaponOf(ContentCatalog content) => ItemId(content, content.Combat.SoldierRules.Weapon);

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
