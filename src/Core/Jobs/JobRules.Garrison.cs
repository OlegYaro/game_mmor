using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The garrisons of the barracks and towers (M4, P-49, ADR 0014 г; slice C2): <see cref="AssignWorkerCommand"/> on a building
/// with a garrison assigns a soldier. The crew (<see cref="WorkCrew"/>) holds residents of the garrison's profession: the
/// command gives the picked resident that profession (its running job ends), taking one off the crew leaves its profession
/// as it is. Soldiers do no work at the barracks: they take other work by their priorities in peace and fight hostile
/// fighters they see (<see cref="Combat.CombatRules"/>).
/// </summary>
internal static partial class JobRules
{
    // +1: the free resident nearest to the building becomes a soldier of it; -1: the last assigned leaves the garrison.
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

            EntityId last = crew[^1];
            SetCrew(world, entity, crew.Take(crew.Count - 1));
            ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, last);
            return;
        }

        if (crew.Count >= slots)
        {
            ReportAssign(sim, world, BuildResult.SlotsFull, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        EntityId soldier = PickSoldier(sim, world, building, profession);
        if (soldier == EntityId.None)
        {
            ReportAssign(sim, world, BuildResult.NoFreeResident, entity, def.Id, building.X, building.Y, EntityId.None);
            return;
        }

        if (world.Residents.Get(soldier).Profession != profession)
        {
            ChangeProfession(sim, world, soldier, sim.Content.Get<ProfessionDef>(profession));
        }

        SetCrew(world, entity, crew.Append(soldier));
        ReportAssign(sim, world, BuildResult.Ok, entity, def.Id, building.X, building.Y, soldier);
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
}
