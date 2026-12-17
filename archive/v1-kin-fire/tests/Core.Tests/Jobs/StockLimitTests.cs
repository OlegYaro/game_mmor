using Core.Content;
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
/// The stock limits "hold N" (wave 1b, ECO-003, CTRL-005, CTRL-006, <see cref="SetStockLimitCommand"/>; they replaced the
/// gathering toggles of P-77): while the stock of a limit's items reaches the hold nobody chops, quarries, forages, farms or
/// mines them; a running job of them ends when the player lowers the hold under the stock; the trade's people do hands work,
/// not another trade's gathering; a food limit counts days of the settlement's need. The holds are saved (format v22), hashed
/// and replayed.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StockLimitTests
{
    private static void SetHold(Simulation sim, string limit, int hold)
    {
        sim.Enqueue(new SetStockLimitCommand(limit, hold));
        sim.Step();
    }

    private static int HoldOf(Simulation sim, string limit) => sim.World!.StockHolds[sim.Content.Labor.LimitIndexOf(limit)];

    private static long Gathered(Simulation sim, string item) => sim.World!.Ledger.Get(LedgerFlow.Gathered, Item(sim, item));

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void ANewGameHasTheDataDefaultsAndEveryGatheredItemHasALimit()
    {
        (Simulation sim, _) = NewSettlement();
        LaborBalanceDef labor = sim.Content.Labor;
        Assert.Equal(labor.StockLimits.Select(l => l.Hold), sim.World!.StockHolds);
        Assert.Equal(200, HoldOf(sim, "wood"));
        Assert.Equal(120, HoldOf(sim, "stone"));
        Assert.Equal(12, HoldOf(sim, "food")); // wave 3 (К15): a winter of 7 days and the newcomers on top
        Assert.True(labor.StockLimits[labor.LimitIndexOf("food")].IsFoodDays);
        foreach (string item in new[] { "wood", "stone", "berries", "vegetable", "wheat", "ore", "bread" })
        {
            Assert.True(StockLimits.IndexOf(sim.Content, Item(sim, item)) >= 0, item);
        }

        // Wave 1b (CTRL-022): the workshops' products have limits too, gold never one. Step 2 wave 2.3в (CUT-01): the hold is a
        // workshop's only order, so every product has a limit of its own with a hold above 0 (a new workshop works at once).
        Assert.Equal(140, HoldOf(sim, "lumber")); // wave 5a: the boards of the castle (120) fit under the default hold
        Assert.Equal((20, 20, 10, 5, 5), (HoldOf(sim, "flour"), HoldOf(sim, "bread"), HoldOf(sim, "ingot"), HoldOf(sim, "sword"), HoldOf(sim, "bow")));
        Assert.Equal(-1, labor.LimitIndexOf("weapons"));
        Assert.True(StockLimits.IsWanted(sim, Item(sim, "sword")));
        Assert.All(sim.Content.Recipes, r => Assert.True(StockLimits.IndexOf(sim.Content, Item(sim, r.Output.Item)) >= 0, r.Id));
        Assert.Equal(-1, StockLimits.IndexOf(sim.Content, Item(sim, "gold")));
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ALumberjackStopsAtTheHoldAndGoesOnWhenTheStockFalls()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        SetHold(sim, "wood", 20);
        EntityId lumberjack = Spawn(sim, "lumberjack");
        StepUntil(sim, () => StockLimits.Stored(sim, sim.Content.Labor.LimitIndexOf("wood")) >= 20, 30_000);
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind is not (JobKind.Chop or JobKind.Deliver) && !JobOf(sim, lumberjack).IsCarrying, 5000);

        // At the hold: no more chopping (the last load may overshoot it by less than a load), and it never quarries instead.
        long chopped = Gathered(sim, "wood");
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            Assert.False(JobOf(sim, lumberjack).Kind is JobKind.Chop or JobKind.Quarry or JobKind.Mine);
        }

        Assert.Equal(chopped, Gathered(sim, "wood"));
        Assert.True(Stored(sim, storage, "wood") < 20 + sim.Content.Economy.CarryCapacity);
        Assert.True(JobOf(sim, lumberjack).Kind != JobKind.None || JobBoard.IdleReasonOf(sim, lumberjack).Cause == IdleCause.LimitReached);

        // The stock falls under the hold: it chops again.
        sim.World!.Inventories.Get(storage) = sim.World.Inventories.Get(storage).Remove(Item(sim, "wood"), 15, out _);
        StepUntil(sim, () => Gathered(sim, "wood") > chopped, 5000);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void HoldZeroEndsTheRunningJobAndNoLimitResumesIt()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId lumberjack = Spawn(sim, "lumberjack");
        StepUntil(sim, () => JobOf(sim, lumberjack) is { Kind: JobKind.Chop, Phase: JobPhase.Working });
        StepUntil(sim, () => JobOf(sim, lumberjack).CarryCount > 0);

        SetHold(sim, "wood", 0);
        Assert.Equal(0, HoldOf(sim, "wood"));
        Assert.NotEqual(JobKind.Chop, JobOf(sim, lumberjack).Kind);
        long chopped = Gathered(sim, "wood");
        StepUntil(sim, () => !JobOf(sim, lumberjack).IsCarrying, 5000);
        Assert.Equal(chopped, Stored(sim, storage, "wood"));

        SetHold(sim, "wood", LaborBalanceDef.Unlimited);
        StepUntil(sim, () => Gathered(sim, "wood") > chopped, 5000);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void TheFoodLimitCountsDaysOfTheNeedAndStopsTheFarmer()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Build(sim, "field");
        EntityId farmer = Spawn(sim, "farmer");
        int food = sim.Content.Labor.LimitIndexOf("food");

        // One eater, 4 a day: a hold of 2 days is 8 food units; set while the stock is over it, the farm job ends at once.
        Fill(sim, storage, "vegetable", 10);
        SetHold(sim, "food", 2);
        Assert.Equal(2L * sim.Content.Economy.FoodPerResidentPerDay, StockLimits.Target(sim, food));
        Assert.True(StockLimits.Capture(sim)[food].Reached);
        Assert.False(StockLimits.IsFoodShort(sim));
        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            Assert.False(JobOf(sim, farmer).Kind is JobKind.Farm or JobKind.Forage);
        }

        SetHold(sim, "food", 6);
        Assert.True(StockLimits.IsFoodShort(sim));
        StepUntil(sim, () => JobOf(sim, farmer).Kind is JobKind.Farm or JobKind.Forage, 5000);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AnUnknownLimitOrAHoldOutOfRangeIsIgnored()
    {
        (Simulation sim, _) = NewSettlement();
        int[] before = [.. sim.World!.StockHolds];
        SetHold(sim, "planks", 0);
        SetHold(sim, "nothing", 5);
        SetHold(sim, "wood", -2);
        SetHold(sim, "wood", sim.Content.Labor.StockLimits[0].Max + 1);
        Assert.Equal(before, sim.World.StockHolds);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-01")]
    public void TheHoldsSurviveASaveAndChangeTheStateHash()
    {
        (Simulation sim, _) = NewSettlement();
        ulong before = sim.ComputeHashes().Combined;
        SetHold(sim, "wood", 0);
        SetHold(sim, "ore", 300);
        sim.Enqueue(new SetStockLimitCommand("ore", -1)); // pending in the save

        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(sim.World!.StockHolds, twin.World!.StockHolds);
        Assert.Equal(sim.ComputeHashes().Combined, twin.ComputeHashes().Combined);
        string text = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        Assert.Matches("\"limit\": \"wood\",\\s*\"hold\": 0", text);
        twin.Step();
        Assert.Equal(-1, HoldOf(twin, "ore"));

        (Simulation plain, _) = NewSettlement();
        plain.Step(2);
        Assert.NotEqual(before, sim.ComputeHashes().Combined);
        Assert.NotEqual(plain.ComputeHashes().Combined, sim.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-ECO-01")]
    public void TheLimitCommandIsReplayed()
    {
        // A fresh game as the replay player starts it (the farmers' want automatic).
        Simulation sim = Simulation.CreateNewGame(Quiet, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal), null, SharedMap);
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new SetStockLimitCommand("wood", 0));
        recorder.Enqueue(new SetStockLimitCommand("stone", 40));
        sim.Step(20);
        recorder.Enqueue(new SetStockLimitCommand("wood", -1));
        sim.Step(20);
        ReplayFile replay = recorder.ToReplay();

        string json = replay.ToJson();
        Assert.Contains("{\"kind\":\"set_stock_limit\",\"limit\":\"wood\",\"hold\":0}", json, StringComparison.Ordinal);
        ReplayFile parsed = ReplayFile.Parse(json);
        Assert.Equal(json, parsed.ToJson());
        ReplayPlayer player = ReplayPlayer.Start(parsed, Quiet);
        player.RunToEnd();
        Assert.Equal(40, HoldOf(player.Simulation, "stone"));
        Assert.Equal(-1, HoldOf(player.Simulation, "wood"));
        Assert.Equal(sim.ComputeHashes().Combined, player.Simulation.ComputeHashes().Combined);
    }
}
