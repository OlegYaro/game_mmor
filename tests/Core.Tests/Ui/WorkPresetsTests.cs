using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Residents;
using Game.Ui;

namespace Core.Tests.Ui;

/// <summary>
/// The presets of the hub «Люди» (UI v2 wave 5): the matrix of priorities RES-03 is gone, three presets and «как по ремеслу» set every
/// resident's priorities through the existing <see cref="SetWorkPriorityCommand"/>. The commands are a pure function of the simulation,
/// Core takes them all, they reach the preset in one step, the same simulation gives the same commands, and a preset pressed again goes
/// back to the trades.
/// </summary>
public sealed class WorkPresetsTests
{
    private static ContentCatalog Content => JobTestWorld.Quiet;

    private static ProfessionDef Profession(string id) => Content.TryGet(id, out ProfessionDef def) ? def : throw new InvalidOperationException(id);

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    public void APresetPutsItsFocusFirstTheTradeSecondAndNothingElse()
    {
        WorkPriorities lumberjack = WorkPresets.Target(Profession("lumberjack"), WorkPreset.Food);
        Assert.Equal(WorkPresets.FocusTier, lumberjack.Get(JobKind.Forage));
        Assert.Equal(WorkPresets.OwnTier, lumberjack.Get(JobKind.Chop));
        Assert.Equal(WorkPresets.OwnTier, lumberjack.Get(JobKind.Plant));
        Assert.Equal(0, lumberjack.Get(JobKind.Quarry));
        Assert.Equal(0, lumberjack.Get(JobKind.Farm)); // only farmers work fields

        WorkPriorities farmer = WorkPresets.Target(Profession("farmer"), WorkPreset.Build);
        Assert.Equal(WorkPresets.FocusTier, farmer.Get(JobKind.Chop));
        Assert.Equal(WorkPresets.FocusTier, farmer.Get(JobKind.Quarry));
        Assert.Equal(WorkPresets.OwnTier, farmer.Get(JobKind.Farm));
        Assert.Equal(0, farmer.Get(JobKind.Mine));
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    public void SoldiersCraftsmenAndLaborersKeepTheirTradeButLaborersForageForFood()
    {
        foreach (WorkPreset preset in WorkPresets.Offered)
        {
            Assert.Equal(WorkPriorities.ForProfession(Profession("guard")), WorkPresets.Target(Profession("guard"), preset));
            Assert.Equal(WorkPriorities.ForProfession(Profession("craftsman")), WorkPresets.Target(Profession("craftsman"), preset));
        }

        Assert.Equal(WorkPresets.FocusTier, WorkPresets.Target(Profession("builder"), WorkPreset.Food).Get(JobKind.Forage));
        Assert.Equal(0, WorkPresets.Target(Profession("builder"), WorkPreset.Build).Bits);
        Assert.Equal(0, WorkPresets.Target(Profession("builder"), WorkPreset.Defence).Bits);
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    [Trait("Req", "FR-SIM-02")]
    public void ThePresetsCommandsAreTakenByCoreAndAreTheSameForTheSameSimulation()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        EntityId lumberjack = ResidentTestWorld.Spawn(sim, "lumberjack");
        EntityId farmer = ResidentTestWorld.Spawn(sim, "farmer");
        EntityId laborer = ResidentTestWorld.Spawn(sim, "builder");
        Assert.Equal(WorkPreset.Trade, WorkPresets.Current(sim));

        foreach (WorkPreset preset in new[] { WorkPreset.Food, WorkPreset.Build, WorkPreset.Defence, WorkPreset.Trade })
        {
            IReadOnlyList<SetWorkPriorityCommand> commands = WorkPresets.Commands(sim, preset);
            Assert.NotEmpty(commands);
            Assert.Equal(commands, WorkPresets.Commands(sim, preset));
            foreach (SetWorkPriorityCommand command in commands)
            {
                sim.Enqueue(command);
            }

            sim.Step();
            Assert.Empty(WorkPresets.Commands(sim, preset));
            Assert.Equal(preset, WorkPresets.Current(sim));
        }

        Assert.Equal(WorkPriorities.ForProfession(Profession("lumberjack")), ResidentTestWorld.ResidentOf(sim, lumberjack).Priorities);
        Assert.Equal(WorkPriorities.ForProfession(Profession("farmer")), ResidentTestWorld.ResidentOf(sim, farmer).Priorities);
        Assert.Equal(0, ResidentTestWorld.ResidentOf(sim, laborer).Priorities.Bits);
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    public void AFoodPresetThenABuildPresetSendsTheLaborersBackToTheSites()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        EntityId laborer = ResidentTestWorld.Spawn(sim, "builder");
        Apply(sim, WorkPreset.Food);
        Assert.Equal(WorkPresets.FocusTier, ResidentTestWorld.ResidentOf(sim, laborer).Priorities.Get(JobKind.Forage));
        Apply(sim, WorkPreset.Build);
        Assert.Equal(0, ResidentTestWorld.ResidentOf(sim, laborer).Priorities.Bits);
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    public void PrioritiesOfNoPresetAreNoCurrentPreset()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        EntityId lumberjack = ResidentTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new SetWorkPriorityCommand(lumberjack, "quarry", 3));
        sim.Step();
        Assert.Null(WorkPresets.Current(sim));
        Assert.Equal(["food", "build", "defence"], WorkPresets.Offered.Select(WorkPresets.IdOf));
    }

    private static void Apply(Simulation sim, WorkPreset preset)
    {
        foreach (SetWorkPriorityCommand command in WorkPresets.Commands(sim, preset))
        {
            sim.Enqueue(command);
        }

        sim.Step();
    }
}
