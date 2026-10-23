using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The soldiers' job <see cref="JobKind.Train"/> (24.10.2026, owner's notes after play: guards did any work before a raid).
/// </summary>
/// <remarks>
/// <para>A resident of a soldier's profession (<see cref="WorkPriorities.IsSoldier"/>: guard, archer) has priority 0 for
/// every other job type, so it takes no ordinary work. Assigned to a garrison building (barracks, tower) it walks to its
/// drill tile, the k-th free tile of the ring around the building's footprint for the k-th member of the crew (so a
/// squad does not stand on one tile), and trains there cycle after cycle (<see cref="CombatBalanceDef.TrainCycleTicks"/> at
/// base speed, slowed by a food shortage like any work). Every <see cref="CombatBalanceDef.TrainCyclesPerLevel"/> cycles
/// (<see cref="CombatBalanceDef.PostCyclesPerLevel"/> for a shooter: an archer only stands at its post) its profession's
/// skill grows by one, up to <see cref="CombatBalanceDef.TrainSkillCap"/>; the cycles are counted in
/// <see cref="Resident.TrainCycles"/> and kept over interruptions (a fight, the alarm, a save). The skill adds
/// skill / <see cref="CombatBalanceDef.SkillDivisor"/> to the soldier's Attack (<see cref="Combat.WeaponTiers"/>).</para>
/// <para>A soldier not assigned to any garrison has nothing to do: it waits at the center like an idle resident (and
/// fights as its profession's unit). The job holds no reservation and no load; it ends when the building is gone, is not
/// standing (under construction or moving), or the soldier left its crew.</para>
/// </remarks>
internal static partial class JobRules
{
    // A soldier of a garrison crew: its drill tile next to the building, then the training cycles.
    private static bool TryStartTrain(Simulation sim, GameWorld world, EntityId entity, Spot at, ref ResidentJob job)
    {
        EntityId garrison = WorkCrews.WorkplaceOf(world, entity);
        if (garrison == EntityId.None || !TryGetTrainingGround(sim, world, garrison, out Building building))
        {
            return false;
        }

        ReservationTarget target = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, garrison);
        if (world.Reservations.IsBanned(entity, target, sim.Tick))
        {
            return false;
        }

        int goal = DrillTile(sim, world, entity, garrison, building, at.Component);
        if (goal < 0 || !AgentMovement.TryPlan(sim, world, entity, goal, 0, sprint: false, out Mover mover))
        {
            world.Reservations.Ban(entity, target, sim.Tick + sim.Content.Economy.JobRetryCooldownTicks);
            return false;
        }

        world.Movers.Get(entity) = mover;
        job = job with { Kind = JobKind.Train, Phase = JobPhase.ToTarget, Building = garrison, TargetTile = -1, Storage = EntityId.None, GoalTile = goal, WorkLeft = 0 };
        return true;
    }

    // One training cycle is done: the cycle counts towards the next skill level (below the cap), the next cycle starts.
    private static void FinishTrainCycle(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        CombatBalanceDef balance = sim.Content.Combat;
        ref Resident resident = ref world.Residents.Get(entity);
        ProfessionDef profession = sim.Content.Get<ProfessionDef>(resident.Profession);
        int skill = SkillIndex(profession.Skill); // the data's skill pattern makes it known
        int level = skill < 0 ? SkillSet.MaxLevel : resident.Skills.Get(skill);
        if (level < Math.Min(balance.TrainSkillCap, SkillSet.MaxLevel))
        {
            int cycles = resident.TrainCycles + 1;
            int perLevel = TrainsAtPost(sim.Content, profession) ? balance.PostCyclesPerLevel : balance.TrainCyclesPerLevel;
            if (cycles >= perLevel)
            {
                resident = resident with { Skills = resident.Skills.With(skill, level + 1), TrainCycles = 0 };
                Log(sim, LogLevel.Info, $"{entity} trained {profession.Skill} up to {level + 1}");
            }
            else
            {
                resident = resident with { TrainCycles = cycles };
            }
        }

        job = job with { WorkLeft = balance.TrainCycleTicks * JobBoard.BaseSpeedPermille };
    }

    // A garrison building of the player's settlement that stands (active, or upgrading with its old level).
    private static bool TryGetTrainingGround(Simulation sim, GameWorld world, EntityId entity, out Building building) =>
        world.Buildings.TryGet(entity, out building) && building.Settlement == Building.PlayerSettlement
        && building.State is BuildingState.Active or BuildingState.Upgrading && WorkCrews.TryGetGarrison(sim.Content, building, out _, out _);

    // True while the training job of `entity` may go on: the building is a training ground and the soldier is in its crew.
    private static bool IsTrainingValid(Simulation sim, GameWorld world, EntityId entity, ResidentJob job) =>
        TryGetTrainingGround(sim, world, job.Building, out _) && world.Crews.TryGet(job.Building, out WorkCrew crew) && crew.Contains(entity);

    // The k-th member's tile of the ring around the footprint (passable, in the soldier's connectivity component), row by row;
    // with more members than such tiles they share them in turn. -1 when the ring has none.
    private static int DrillTile(Simulation sim, GameWorld world, EntityId entity, EntityId garrison, Building building, int component)
    {
        (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
        PassabilityGrid grid = world.Pathfinder.Grid;
        var tiles = new List<int>();
        for (int y = building.Y - 1; y <= building.Y + height; y++)
        {
            for (int x = building.X - 1; x <= building.X + width; x++)
            {
                bool ring = x == building.X - 1 || x == building.X + width || y == building.Y - 1 || y == building.Y + height;
                if (ring && grid.IsPassable(x, y) && world.Pathfinder.Connectivity.GetComponent(grid.Index(x, y)) == component)
                {
                    tiles.Add(grid.Index(x, y));
                }
            }
        }

        if (tiles.Count == 0)
        {
            return -1;
        }

        IReadOnlyList<EntityId> crew = WorkCrews.Of(world, garrison);
        int k = 0;
        while (k < crew.Count && crew[k] != entity)
        {
            k++;
        }

        return tiles[k % tiles.Count];
    }

    // An archer only stands at its post: its profession's unit shoots.
    private static bool TrainsAtPost(ContentCatalog content, ProfessionDef profession) => content.UnitOfProfession(profession.Id) is { IsRanged: true };
}
