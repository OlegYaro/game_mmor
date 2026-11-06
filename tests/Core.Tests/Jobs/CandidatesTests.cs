using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>Iteration 2 (I6): the "whom?" list of "+" puts the fitting free hands first and names what the others would lose.</summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class CandidatesTests
{
    private static void SetSkill(Simulation sim, EntityId resident, string skill, int level)
    {
        int[] levels = new int[SkillSet.Count];
        levels[SkillNames.All.ToList().IndexOf(skill)] = level;
        ref Resident r = ref sim.World!.Residents.Get(resident);
        r = r with { Skills = SkillSet.From(levels) };
    }

    private static void Working(Simulation sim, EntityId resident, JobKind kind)
    {
        ref ResidentJob job = ref sim.World!.Jobs.Get(resident);
        job = job with { Kind = kind };
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void CandidatesPutFreeFittingFirstAndBusyTradesLast()
    {
        (Simulation sim, _) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        EntityId workshop = Build(sim, "sawmill");
        EntityId other = Build(sim, "sawmill");

        // A craftsman in another workshop's crew, a free craftsman, a free laborer and a farmer at work with a high mining skill.
        EntityId crewed = Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignResidentCommand(other, crewed)).Result);
        EntityId free = SpawnIdle(sim, "craftsman");
        EntityId laborer = SpawnIdle(sim, Laborer);
        EntityId farmer = SpawnIdle(sim, "farmer");
        SetSkill(sim, farmer, "mining", 6);
        Working(sim, farmer, JobKind.Farm);

        IReadOnlyList<WorkerCandidate> candidates = JobBoard.Candidates(sim, workshop);

        Assert.Equal([free, crewed, laborer, farmer], candidates.Select(c => c.Resident));
        Assert.Equal([true, true, false, false], candidates.Select(c => c.Fits));
        Assert.Equal([false, false, true, false], candidates.Select(c => c.Laborer));
        Assert.Equal([true, false, true, false], candidates.Select(c => c.IsIdle));
        Assert.Equal(other, candidates[1].Workplace);
        Assert.Equal(JobKind.Farm, candidates[3].Activity);
        Assert.Equal(EntityId.None, candidates[3].Workplace);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void WorkshopCandidatesRankByRecipeSkill()
    {
        (Simulation sim, _) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        EntityId stonecutter = Build(sim, "stonecutter");
        EntityId sawmill = Build(sim, "sawmill");
        EntityId digger = SpawnIdle(sim, "craftsman");
        EntityId maker = SpawnIdle(sim, "craftsman");
        SetSkill(sim, digger, "mining", 8);
        SetSkill(sim, maker, "crafting", 8);

        // The stone block is cut by mining skill, the lumber sawn by crafting: the list and its number follow the recipe, not the profession.
        IReadOnlyList<WorkerCandidate> cutting = JobBoard.Candidates(sim, stonecutter);
        Assert.Equal([digger, maker], cutting.Select(c => c.Resident));
        Assert.Equal([8, 0], cutting.Select(c => c.Skill));

        IReadOnlyList<WorkerCandidate> sawing = JobBoard.Candidates(sim, sawmill);
        Assert.Equal([maker, digger], sawing.Select(c => c.Resident));
        Assert.Equal([8, 0], sawing.Select(c => c.Skill));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void TheNearestOfEqualCandidatesComesFirst()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId workshop = Build(sim, "sawmill");
        EntityId near = SpawnIdle(sim, "craftsman");
        EntityId far = SpawnIdle(sim, "craftsman");
        SetSkills(sim, near, 3);
        SetSkills(sim, far, 3);
        Building building = sim.World!.Buildings.Get(workshop);
        sim.Positions.Get(near) = Simulation.TileCenter(building.X + 1, building.Y);
        sim.Positions.Get(far) = Simulation.TileCenter(building.X + 9, building.Y);

        IReadOnlyList<WorkerCandidate> candidates = JobBoard.Candidates(sim, workshop);

        Assert.Equal([near, far], candidates.Select(c => c.Resident));
        Assert.True(candidates[0].Distance < candidates[1].Distance);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void FreeWorkerForNeverHandsOutAnotherTrade()
    {
        string[] trades = ["farmer", "lumberjack", "stonemason", "miner", "craftsman", Laborer];
        ulong state = 0x9E3779B97F4A7C15;
        int Next(int bound)
        {
            state = (state * 6364136223846793005UL) + 1442695040888963407UL;
            return (int)((state >> 33) % (ulong)bound);
        }

        for (int seed = 0; seed < 50; seed++)
        {
            (Simulation sim, _) = NewSettlement();
            sim.Enqueue(new SetStockLimitCommand("food", 0));
            sim.Step();
            EntityId workshop = Build(sim, "sawmill");
            int count = 1 + Next(6);
            for (int i = 0; i < count; i++)
            {
                EntityId resident = Spawn(sim, trades[Next(trades.Length)]);
                SetSkill(sim, resident, SkillNames.All[Next(SkillNames.All.Count)], Next(10));
            }

            sim.Step(Next(5));
            EntityId picked = JobBoard.FreeWorkerFor(sim, workshop);
            IReadOnlyList<WorkerCandidate> candidates = JobBoard.Candidates(sim, workshop);

            if (picked != EntityId.None)
            {
                WorkerCandidate who = candidates.Single(c => c.Resident == picked);
                Assert.True(who.Fits || who.Laborer, $"seed {seed}: '+' would take {sim.Content.Get(who.Profession).Id}");
            }

            // The list is sorted by group: fitting trades, laborers, the rest.
            int[] groups = [.. candidates.Select(c => c.Fits ? 0 : c.Laborer ? 1 : 2)];
            Assert.Equal(groups.Order(), groups);
        }
    }
}
