using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The garrisons of the barracks and towers (M4, P-49, ADR 0014 г; slice C2; recruiting 24.10.2026):
/// <see cref="AssignWorkerCommand"/> on a building with a garrison assigns a soldier. The crew (<see cref="WorkCrew"/>)
/// holds residents of the garrison's profession: the command gives the picked resident that profession (its running job
/// ends) and remembers the profession it had (<see cref="Resident.FormerProfession"/>); taking one off the crew gives that
/// profession back, or the first of <see cref="EconomyBalanceDef.AutoAssignPattern"/> for a soldier that never had another
/// one (so soldiers without a garrison do not pile up). Soldiers take no other work: they train at their building
/// (<see cref="JobKind.Train"/>) and fight hostile fighters they see (<see cref="Combat.CombatRules"/>).
/// </summary>
/// <remarks>
/// The wanted size of a garrison is its <see cref="GarrisonOrder"/> (<see cref="SetGarrisonCommand"/>; without one, as many
/// as places, recruited by hand). With <see cref="GarrisonOrder.AutoRecruit"/> the job system, once in
/// <see cref="CombatBalanceDef.ThinkIntervalTicks"/> ticks before anyone thinks, recruits one free resident per garrison
/// below its target (the order of <see cref="AssignWorkerCommand"/> +1): a soldier killed in a raid is replaced.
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
            ReportGarrison(sim, world, BuildResult.NotABuilding, entity, null, -1, -1, EntityId.None);
            return;
        }

        BuildingDef def = Construction.DefOf(sim.Content, building);
        if (building.Settlement != Building.PlayerSettlement)
        {
            ReportGarrison(sim, world, BuildResult.ForeignTerritory, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (!WorkCrews.TryGetGarrison(sim.Content, building, out _, out int slots))
        {
            ReportGarrison(sim, world, BuildResult.NotAWorkplace, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        int wanted = Math.Clamp(target, 0, slots);
        world.GarrisonOrders.Set(entity, new GarrisonOrder(wanted, autoRecruit));
        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, entity);
        if (crew.Count > wanted)
        {
            for (int i = crew.Count - 1; i >= wanted; i--)
            {
                ReleaseSoldier(sim, world, crew[i]);
            }

            SetCrew(world, entity, crew.Take(wanted));
        }

        ReportGarrison(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, EntityId.None);
    }

    /// <summary>The wanted soldiers of a garrison building with <paramref name="slots"/> places and whether it recruits by itself.</summary>
    public static GarrisonOrder GarrisonOrderOf(GameWorld world, EntityId building, int slots) =>
        world.GarrisonOrders.TryGet(building, out GarrisonOrder order) ? order with { Target = Math.Min(order.Target, slots) } : new GarrisonOrder(slots, false);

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

    // +1: the free resident nearest to the building becomes a soldier of it (the target rises to the crew); -1: the last
    // assigned leaves the garrison with its former profession (the target falls to the crew).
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

            EntityId last = crew[^1];
            ReleaseSoldier(sim, world, last);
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

        EntityId soldier = Recruit(sim, world, entity, building, profession);
        if (soldier == EntityId.None)
        {
            ReportAssign(sim, world, BuildResult.NoFreeResident, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (world.GarrisonOrders.TryGet(entity, out GarrisonOrder stored) && stored.Target < crew.Count + 1)
        {
            world.GarrisonOrders.Set(entity, stored with { Target = crew.Count + 1 });
        }

        ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, soldier);
    }

    // The free resident for the garrison joins it (PickSoldier) with the garrison's profession; None when there is none.
    private static EntityId Recruit(Simulation sim, GameWorld world, EntityId entity, Building building, DefId profession)
    {
        EntityId soldier = PickSoldier(sim, world, building, profession);
        if (soldier == EntityId.None)
        {
            return EntityId.None;
        }

        Resident resident = world.Residents.Get(soldier);
        if (resident.Profession != profession)
        {
            // An unassigned soldier of another garrison keeps the profession it had before it became one.
            DefId former = WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) ? resident.FormerProfession : resident.Profession;
            ChangeProfession(sim, world, soldier, sim.Content.Get<ProfessionDef>(profession));
            ref Resident changed = ref world.Residents.Get(soldier);
            changed = changed with { FormerProfession = former };
        }

        SetCrew(world, entity, WorkCrews.Of(world, entity).Append(soldier));
        Wake(sim, world, soldier);
        return soldier;
    }

    // A soldier leaves its garrison: it gets its former profession back, or the first automatic one (a soldier from the start).
    private static void ReleaseSoldier(Simulation sim, GameWorld world, EntityId soldier)
    {
        if (!world.Residents.TryGet(soldier, out Resident resident) || resident.State == ResidentState.Leaving)
        {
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

            EntityId soldier = Recruit(sim, world, entity, building, profession);
            if (soldier != EntityId.None)
            {
                Log(sim, LogLevel.Info, $"{soldier} joins the garrison of {entity} by itself; crew {WorkCrews.Of(world, entity).Count}");
            }
        }
    }

    // A soldier of a garrison: a resident of the garrison's profession that is not leaving.
    private static bool IsGarrisonMember(GameWorld world, EntityId worker, DefId profession) =>
        world.Residents.TryGet(worker, out Resident resident) && resident.State != ResidentState.Leaving && resident.Profession == profession;

    // The free resident for a garrison: ordinary, not arriving or leaving, in no crew; one of the garrison's profession first,
    // then one without a job, then the nearest to the building (Chebyshev to its top-left tile), ties to the lower id.
    private static EntityId PickSoldier(Simulation sim, GameWorld world, Building building, DefId profession)
    {
        var assigned = new HashSet<EntityId>();
        foreach (WorkCrew crew in world.Crews.Values)
        {
            assigned.UnionWith(crew.Workers);
        }

        EntityId best = EntityId.None;
        (int Trained, int Busy, long Distance) bestKey = (int.MaxValue, int.MaxValue, long.MaxValue);
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            Resident resident = residents[i];
            if (resident.State is ResidentState.Leaving or ResidentState.Arriving || assigned.Contains(owners[i])
                || !string.Equals(sim.Content.Get<ProfessionDef>(resident.Profession).Kind, "ordinary", StringComparison.Ordinal))
            {
                continue;
            }

            Position position = sim.Positions.Get(owners[i]);
            (int, int, long) key = (resident.Profession == profession ? 0 : 1, world.Jobs.Get(owners[i]).Kind == JobKind.None ? 0 : 1,
                AgentMovement.Distance(position.TileX, position.TileY, building.X, building.Y));
            if (key.CompareTo(bestKey) < 0)
            {
                (best, bestKey) = (owners[i], key);
            }
        }

        return best;
    }

    private static void ReportGarrison(Simulation sim, GameWorld world, BuildResult result, EntityId building, string? buildingId, int x, int y,
        EntityId worker)
    {
        world.AddBuildingEvent(sim.Tick, SetGarrisonCommand.KindName, result, building, buildingId ?? string.Empty, x, y, []);
        string who = worker == EntityId.None ? string.Empty : $" ({worker})";
        string order = world.GarrisonOrders.TryGet(building, out GarrisonOrder o) ? $"; target {o.Target}, auto {(o.AutoRecruit ? "on" : "off")}" : string.Empty;
        Log(sim, result == BuildResult.Ok ? LogLevel.Info : LogLevel.Warning,
            $"{SetGarrisonCommand.KindName} {buildingId} ({building}): {Construction.NameOf(result)}{who}; crew {WorkCrews.Of(world, building).Count}{order}");
    }
}
