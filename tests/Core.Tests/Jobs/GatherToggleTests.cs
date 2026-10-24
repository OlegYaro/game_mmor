using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The settlement's gathering toggles (24.10.2026, P-77, <see cref="SetGatherEnabledCommand"/>): a switched-off resource is
/// not chopped, quarried, foraged, farmed or mined; a job of it in hand ends, the resident takes other work or stands idle
/// naming the reason; switched on again, the work resumes. The toggles are saved (format v13), hashed and replayed.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class GatherToggleTests
{
    private static void SetGather(Simulation sim, string item, bool enabled)
    {
        sim.Enqueue(new SetGatherEnabledCommand(item, enabled));
        sim.Step();
    }

    private static long Gathered(Simulation sim, string item) => sim.World!.Ledger.Get(LedgerFlow.Gathered, Item(sim, item));

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void TheGatheredItemsAreTheNodesTheFieldsAndTheVeins()
    {
        Assert.Equal(["berries", "ore", "stone", "vegetable", "wheat", "wood"], GatherToggles.Items(SimTestData.Real));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void SwitchedOffWoodStopsALumberjackAndSwitchedOnAgainItResumes()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1)); // nothing else to fall back on, so it stands idle
        StepUntil(sim, () => JobOf(sim, lumberjack) is { Kind: JobKind.Chop, Phase: JobPhase.Working });
        StepUntil(sim, () => JobOf(sim, lumberjack).CarryCount > 0);

        // Off: the chopping ends at once, the load it has goes to the storage, and nothing more is chopped.
        SetGather(sim, "wood", enabled: false);
        Assert.False(GatherToggles.IsEnabled(sim.World!, Item(sim, "wood")));
        Assert.Equal([Item(sim, "wood")], sim.World!.DisabledGather);
        Assert.NotEqual(JobKind.Chop, JobOf(sim, lumberjack).Kind);
        long chopped = Gathered(sim, "wood");
        StepUntil(sim, () => !JobOf(sim, lumberjack).IsCarrying && JobOf(sim, lumberjack).Kind == JobKind.None);
        Assert.Equal(chopped, Stored(sim, storage, "wood"));
        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Chop, JobOf(sim, lumberjack).Kind);
        }

        Assert.Equal(chopped, Gathered(sim, "wood"));
        Assert.Equal(StorageRefusal.GatherDisabled, JobBoard.IdleRefusal(sim, lumberjack));

        // On again: it chops again.
        SetGather(sim, "wood", enabled: true);
        Assert.Empty(sim.World.DisabledGather);
        Assert.Equal(StorageRefusal.None, JobBoard.IdleRefusal(sim, lumberjack));
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Chop);
        StepUntil(sim, () => Gathered(sim, "wood") > chopped);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ASwitchedOffResourceLeavesTheOtherWork()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1), (JobKind.Quarry, 2));
        SetGather(sim, "wood", enabled: false);

        // It falls back on its next tier: quarrying.
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind == JobKind.Quarry);
        StepUntil(sim, () => Gathered(sim, "stone") > 0);
        Assert.Equal(0, Gathered(sim, "wood"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ASwitchedOffFieldItemStopsTheFarmer()
    {
        (Simulation sim, _) = NewSettlement();
        Build(sim, "field");
        EntityId farmer = Spawn(sim, "farmer");
        SetPriorities(sim, farmer, (JobKind.Farm, 1));
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm);

        SetGather(sim, "vegetable", enabled: false);
        Assert.NotEqual(JobKind.Farm, JobOf(sim, farmer).Kind);
        for (int i = 0; i < 1000; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Farm, JobOf(sim, farmer).Kind);
        }

        Assert.Equal(StorageRefusal.GatherDisabled, JobBoard.IdleRefusal(sim, farmer));
        SetGather(sim, "vegetable", enabled: true);
        StepUntil(sim, () => JobOf(sim, farmer).Kind == JobKind.Farm);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void SwitchedOffOreStopsTheMiner()
    {
        (Simulation sim, _, _) = MineJobTests.NewMine();
        EntityId miner = MineJobTests.SpawnMiner(sim);
        StepUntil(sim, () => JobOf(sim, miner).Kind == JobKind.Mine);

        SetGather(sim, "ore", enabled: false);
        Assert.NotEqual(JobKind.Mine, JobOf(sim, miner).Kind);
        long mined = Gathered(sim, "ore");
        sim.Step(1500);
        Assert.Equal(mined, Gathered(sim, "ore"));
        Assert.NotEqual(JobKind.Mine, JobOf(sim, miner).Kind);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AnUnknownOrUngatheredItemIsIgnored()
    {
        (Simulation sim, _) = NewSettlement();
        SetGather(sim, "lumber", enabled: false);
        SetGather(sim, "sawmill", enabled: false);
        SetGather(sim, "nothing", enabled: false);
        Assert.Empty(sim.World!.DisabledGather);

        // Twice off, once on: the set holds each item once, in order.
        SetGather(sim, "wood", enabled: false);
        SetGather(sim, "stone", enabled: false);
        SetGather(sim, "wood", enabled: false);
        Assert.Equal([Item(sim, "stone"), Item(sim, "wood")], sim.World.DisabledGather.OrderBy(d => d.Value).ToArray());
        SetGather(sim, "berries", enabled: true);
        Assert.Equal(2, sim.World.DisabledGather.Count);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-01")]
    public void TheTogglesSurviveASaveAndChangeTheStateHash()
    {
        (Simulation sim, _) = NewSettlement();
        ulong before = sim.ComputeHashes().Combined;
        SetGather(sim, "wood", enabled: false);
        SetGather(sim, "ore", enabled: false);
        sim.Enqueue(new SetGatherEnabledCommand("ore", true)); // pending in the save

        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(sim.World!.DisabledGather, twin.World!.DisabledGather);
        Assert.Equal(sim.ComputeHashes().Combined, twin.ComputeHashes().Combined);
        string text = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        Assert.Matches("\"disabledGather\": \\[\\s*\"ore\",\\s*\"wood\"\\s*\\]", text);
        twin.Step();
        Assert.Equal([Item(twin, "wood")], twin.World.DisabledGather);

        // Without the toggles the same state hashes differently.
        (Simulation plain, _) = NewSettlement();
        plain.Step(2);
        Assert.NotEqual(before, sim.ComputeHashes().Combined);
        Assert.NotEqual(plain.ComputeHashes().Combined, sim.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-ECO-01")]
    public void TheToggleCommandIsReplayed()
    {
        Simulation sim = NewGame(Quiet);
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new SetGatherEnabledCommand("wood", false));
        recorder.Enqueue(new SetGatherEnabledCommand("stone", false));
        sim.Step(20);
        recorder.Enqueue(new SetGatherEnabledCommand("wood", true));
        sim.Step(20);
        ReplayFile replay = recorder.ToReplay();

        string json = replay.ToJson();
        Assert.Contains("{\"kind\":\"set_gather_enabled\",\"item\":\"wood\",\"enabled\":false}", json, StringComparison.Ordinal);
        ReplayFile parsed = ReplayFile.Parse(json);
        Assert.Equal(json, parsed.ToJson());
        ReplayPlayer player = ReplayPlayer.Start(parsed, Quiet);
        player.RunToEnd();
        Assert.Equal([Item(sim, "stone")], player.Simulation.World!.DisabledGather);
        Assert.Equal(sim.ComputeHashes().Combined, player.Simulation.ComputeHashes().Combined);
    }
}
