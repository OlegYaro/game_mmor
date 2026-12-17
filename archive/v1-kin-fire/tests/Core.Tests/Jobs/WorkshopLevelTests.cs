using Core.Buildings;
using Core.Content;
using Core.DevConsole;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Logging;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Jobs;

/// <summary>
/// Workshops and craftsmen (owner's decision of 25.10.2026, FR-ECO-02, FR-BUILD-09, FR-NPC-06): every workshop has one worker
/// at every level, an upgrade runs the same recipes faster by the level's <see cref="WorkDef.CraftSpeedPercent"/>, and a
/// craftsman works in workshops only: when its own has nothing to do it may go to another one, never to gathering, farming,
/// mining or planting.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class WorkshopLevelTests
{
    private readonly SimLog _log = new();

    private static int CraftingSkill => Array.IndexOf([.. SkillNames.All], "crafting");

    private ConsoleType Console(Simulation sim) =>
        new(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, SimTestData.Real, Path.GetTempPath()));

    private static void ReachEra(Simulation sim, string era)
    {
        Assert.True(sim.Content.TryGetId(era, out DefId id));
        sim.World!.ReachedEra = id;
    }

    // The work one tick of a running cycle does (thousandths of a tick at base speed).
    private static int OneTickOfWork(Simulation sim, EntityId worker)
    {
        StepUntil(sim, () => JobOf(sim, worker) is { Kind: JobKind.Craft, Phase: JobPhase.Working } && JobOf(sim, worker).WorkLeft > 4000);
        int before = JobOf(sim, worker).WorkLeft;
        sim.Step();
        Assert.Equal(JobPhase.Working, JobOf(sim, worker).Phase);
        return before - JobOf(sim, worker).WorkLeft;
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-BUILD-09")]
    public void AnUpgradedWorkshopRunsTheSameRecipeFasterByItsLevelsPercent()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 60);
        EntityId craftsman = Spawn(sim, "craftsman");
        sim.Enqueue(new SetStockLimitCommand("lumber", -1));
        sim.Step();
        BuildingDef def = sim.Content.Get<BuildingDef>(BuildingOf(sim, sawmill).Def);
        int own = JobBoard.SkillSpeedPermille(sim, sim.World!.Residents.Get(craftsman), CraftingSkill);

        // Level 1: the worker's own speed (100 percent).
        Assert.Equal(100, WorkshopRules.SpeedPercentOf(sim.Content, BuildingOf(sim, sawmill)));
        Assert.Equal(own, OneTickOfWork(sim, craftsman));

        // The upgrade: the workshop stops while it is upgraded (the cycle ends, its inputs stay), then works on at level 2.
        ReachEra(sim, "village");
        GiveCost(sim, "sawmill", 2);
        Assert.Equal(BuildResult.Ok, Order(sim, new UpgradeBuildingCommand(sawmill)).Result);
        Assert.NotEqual(JobKind.Craft, JobOf(sim, craftsman).Kind);
        StepUntilActive(sim, sawmill);
        int percent2 = def.Levels[1].Work!.CraftSpeedPercent!.Value;
        Assert.True(percent2 > 100);
        Assert.Equal(percent2, WorkshopRules.SpeedPercentOf(sim.Content, BuildingOf(sim, sawmill)));
        Assert.Equal(own * percent2 / 100, OneTickOfWork(sim, craftsman));
        Assert.Equal("recipe_lumber", sim.Content.Get(sim.World.Workshops.Get(sawmill).Recipe).Id); // the same recipe
        Assert.Equal(int.MaxValue, JobBoard.CyclesWanted(sim, sim.Content.Get<RecipeDef>(sim.World.Workshops.Get(sawmill).Recipe))); // and the same hold

        // Level 3 (town era): faster again, still one worker.
        ReachEra(sim, "town");
        GiveCost(sim, "sawmill", 3);
        Assert.Equal(BuildResult.Ok, Order(sim, new UpgradeBuildingCommand(sawmill)).Result);
        StepUntilActive(sim, sawmill);
        int percent3 = def.Levels[2].Work!.CraftSpeedPercent!.Value;
        Assert.True(percent3 > percent2);
        Assert.Equal(own * percent3 / 100, OneTickOfWork(sim, craftsman));
        Assert.True(WorkCrews.TryGetWork(sim.Content, BuildingOf(sim, sawmill), out JobKind kind, out int slots));
        Assert.Equal((JobKind.Craft, 1), (kind, slots));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheSpeedIsAnIntegerPercentOfTheWorkersOwn()
    {
        Assert.Equal(1500, WorkshopRules.SpeedPermille(1000, 150));
        Assert.Equal(2000, WorkshopRules.SpeedPermille(1000, 200));
        Assert.Equal(1000, WorkshopRules.SpeedPermille(1000, 100));
        Assert.Equal(1648, WorkshopRules.SpeedPermille(1099, 150)); // rounded down
        Assert.Equal(1, WorkshopRules.SpeedPermille(1, 1));
        Assert.Equal(int.MaxValue, WorkshopRules.SpeedPermille(int.MaxValue, 1000)); // no overflow

        (Simulation sim, _) = NewSettlement();
        Assert.Throws<InvalidOperationException>(() => WorkshopRules.SpeedPercentOf(sim.Content, BuildingOf(sim, Construction.FindCenter(sim))));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-07")]
    public void TheUpgradeConsoleCommandUpgradesAWorkshop()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId stonecutter = Build(sim, "stonecutter");
        ReachEra(sim, "village");
        GiveCost(sim, "stonecutter", 2);
        ConsoleType console = Console(sim);

        ConsoleResult result = console.Execute($"upgrade {stonecutter}");
        Assert.True(result.Success, result.Text);
        sim.Step();

        Assert.Equal((2, BuildingState.Upgrading), (BuildingOf(sim, stonecutter).Level, BuildingOf(sim, stonecutter).State));
        StepUntilActive(sim, stonecutter);
        Assert.Equal(150, WorkshopRules.SpeedPercentOf(sim.Content, BuildingOf(sim, stonecutter)));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void AWorkshopTakesOneWorkerOnly()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 40);
        EntityId first = Spawn(sim, "craftsman");
        EntityId second = Spawn(sim, "craftsman");

        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        Assert.Equal(BuildResult.SlotsFull, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        EntityId assigned = Assert.Single(WorkCrews.Of(sim.World!, sawmill));

        // With boards wanted and two idle craftsmen only one ever holds the work slot; the assigned one works.
        sim.Enqueue(new SetStockLimitCommand("lumber", -1));
        ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, sawmill);
        bool assignedWorked = false;
        for (int i = 0; i < 3000; i++)
        {
            sim.Step();
            Assert.InRange(sim.World!.Reservations.HolderCount(slot), 0, 1);
            assignedWorked |= JobOf(sim, assigned) is { Kind: JobKind.Craft, Phase: JobPhase.Working };
            EntityId other = assigned == first ? second : first;
            Assert.False(JobOf(sim, other) is { Kind: JobKind.Craft, Phase: JobPhase.Working } && JobOf(sim, assigned) is { Kind: JobKind.Craft, Phase: JobPhase.Working });
        }

        Assert.True(assignedWorked);
    }

    [Fact]
    [Trait("Req", "FR-NPC-07")]
    public void ACraftsmansDefaultsAreCraftAloneAndOtherProfessionsKeepTheirs()
    {
        ContentCatalog content = SimTestData.Real;
        ProfessionDef craftsman = content.Professions.Single(p => p.Id == "craftsman");
        WorkPriorities defaults = WorkPriorities.ForProfession(craftsman);

        Assert.True(WorkPriorities.IsCraftsman(craftsman));
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            Assert.Equal(kind == JobKind.Craft ? WorkPriorities.ProfessionDefault : 0, defaults.Get(kind));
            Assert.Equal(kind == JobKind.Craft, WorkPriorities.Allows(craftsman, kind));
        }

        foreach (ProfessionDef profession in content.Professions.Where(p => p.Id != "craftsman"))
        {
            Assert.False(WorkPriorities.IsCraftsman(profession), profession.Id);
            WorkPriorities own = WorkPriorities.ForProfession(profession);
            bool soldier = WorkPriorities.IsSoldier(profession);
            foreach (JobKind kind in JobKinds.WorkTypes)
            {
                // Soldiers train only; everybody else may take any work but training, and fields only as a farmer (27.10.2026);
                // by default only its own (wave 1b: no foreign work, hands work instead).
                bool farmer = profession.Id == "farmer";
                Assert.Equal(farmer, WorkPriorities.IsFarmer(profession));
                Assert.Equal(soldier ? kind == JobKind.Service : kind != JobKind.Service && (kind != JobKind.Farm || farmer),
                    WorkPriorities.Allows(profession, kind));
                Assert.Equal(WorkPriorities.Allows(profession, kind) && profession.JobTypes.Contains(JobKinds.NameOf(kind)), own.Get(kind) > 0);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-NPC-07")]
    [Trait("Req", "FR-NPC-06")]
    public void ACraftsmanNeverGathersEvenIdleWithAGatherPriority()
    {
        (Simulation sim, _) = NewSettlement();
        Build(sim, "field");
        EntityId craftsman = Spawn(sim, "craftsman");
        EntityId lumberjack = Spawn(sim, "lumberjack");

        // Its own priorities hold no gathering.
        WorkPriorities own = sim.World!.Residents.Get(craftsman).Priorities;
        Assert.All(new[] { JobKind.Chop, JobKind.Quarry, JobKind.Forage, JobKind.Farm, JobKind.Mine, JobKind.Plant }, kind => Assert.Equal(0, own.Get(kind)));

        // Even with every priority set behind the rules' back (an old save, a test), no workshop: the craftsman stays idle
        // while there is wood, stone, berries and a field to work.
        SetPriorities(sim, craftsman, (JobKind.Chop, 1), (JobKind.Plant, 1), (JobKind.Quarry, 1), (JobKind.Forage, 1), (JobKind.Farm, 1),
            (JobKind.Craft, 1), (JobKind.Mine, 1));
        bool lumberjackWorked = false;
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
            lumberjackWorked |= JobOf(sim, lumberjack).Kind == JobKind.Chop;
        }

        Assert.True(lumberjackWorked, "there was wood to chop");
        Assert.NotEqual(ResidentState.Working, sim.World.Residents.Get(craftsman).State);
    }

    [Fact]
    [Trait("Req", "FR-NPC-07")]
    [Trait("Req", "FR-NPC-06")]
    public void ACraftsmanWhoseWorkshopHasNothingToDoGoesToAnotherWorkshop()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId stonecutter = Build(sim, "stonecutter");
        Fill(sim, storage, "stone", 10);
        EntityId craftsman = Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        Assert.Equal([craftsman], WorkCrews.Of(sim.World!, sawmill));

        // No boards wanted, one block: the craftsman crafts at the stonecutter and stays in the sawmill's crew.
        sim.Enqueue(new SetStockLimitCommand("lumber", 0));
        sim.Enqueue(new SetStockLimitCommand("stone_block", 1));
        StepUntil(sim, () => JobOf(sim, craftsman) is { Kind: JobKind.Craft, Phase: JobPhase.Working });
        Assert.Equal(stonecutter, JobOf(sim, craftsman).Building);
        Assert.Equal([craftsman], WorkCrews.Of(sim.World!, sawmill));
        StepUntil(sim, () => Stored(sim, storage, "stone_block") == 1);

        // Once its own workshop has work, it works there again.
        Fill(sim, storage, "wood", 4);
        sim.Enqueue(new SetStockLimitCommand("lumber", 1));
        StepUntil(sim, () => JobOf(sim, craftsman) is { Kind: JobKind.Craft, Phase: JobPhase.Working } && JobOf(sim, craftsman).Building == sawmill);
    }

    [Fact]
    [Trait("Req", "FR-NPC-07")]
    public void AResidentPinnedToAWorkshopDropsItsGatheringAtOnce()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        sim.Enqueue(new SetStockLimitCommand("lumber", 0)); // nothing to make there
        EntityId resident = Spawn(sim, "lumberjack");
        StepUntil(sim, () => JobOf(sim, resident).Kind == JobKind.Chop && !JobOf(sim, resident).IsCarrying);

        Assert.Equal(BuildResult.Ok, Order(sim, new AssignResidentCommand(sawmill, resident)).Result);

        Assert.Equal("craftsman", sim.Content.Get(sim.World!.Residents.Get(resident).Profession).Id);
        Assert.Equal(JobKind.None, JobOf(sim, resident).Kind);
        for (int i = 0; i < 500; i++)
        {
            sim.Step();
            Assert.True(JobOf(sim, resident).Kind is JobKind.None or JobKind.Deliver);
        }
    }
}
