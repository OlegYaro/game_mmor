using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Step 2 wave 2.3в (CUT-01, row 1 of the step 2 plan): one production knob. A workshop has no order and no «держать» of its
/// own; it makes its product while the settlement's stock of it is below the product's stock limit "hold N" (the storage
/// window's number, the same for every workshop of the good). A new workshop works at once by the data's hold; it stops at the
/// hold and makes again what was taken; «держать 0» switches it off without pulling it down; "no limit" never stops it.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class WorkshopHoldTests
{
    private const int Lots = 60;
    private const int SmallHold = 3;

    private static Workshop ShopOf(Simulation sim, EntityId workshop) => sim.World!.Workshops.Get(workshop);

    private static RecipeDef RecipeOf(Simulation sim, EntityId workshop) => sim.Content.Get<RecipeDef>(ShopOf(sim, workshop).Recipe);

    private static int CyclesWanted(Simulation sim, EntityId workshop) => JobBoard.CyclesWanted(sim, RecipeOf(sim, workshop));

    private static int LimitOf(Simulation sim, string item) => StockLimits.IndexOf(sim.Content, Item(sim, item));

    private static void Send(Simulation sim, ISimCommand command)
    {
        sim.Enqueue(command);
        sim.Step();
    }

    // A resident of `profession` that does nothing but craft.
    private static EntityId SpawnCrafter(Simulation sim)
    {
        EntityId resident = Spawn(sim, "craftsman");
        SetPriorities(sim, resident, (JobKind.Craft, 1));
        sim.Step();
        return resident;
    }

    // A sawmill holding `hold` boards with plenty of wood and one craftsman.
    private static (Simulation Sim, EntityId Storage, EntityId Sawmill, EntityId Craftsman) HoldingSawmill(int hold)
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", Lots);
        Send(sim, new SetStockLimitCommand("lumber", hold));
        return (sim, storage, sawmill, SpawnCrafter(sim));
    }

    /// <summary>
    /// Every workshop of the data has something to make as soon as it stands (the data's hold of its product is above 0), so a
    /// new workshop works without an order; the boards and blocks are held up to what every town hall level asks for.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-TECH-03")]
    public void ANewWorkshopWorksAtOnceByTheHoldOfItsProduct()
    {
        (Simulation sim, _) = NewSettlement();
        foreach (string id in new[] { "sawmill", "stonecutter", "smelter", "forge", "mill", "bakery" })
        {
            EntityId workshop = Build(sim, id);
            Assert.True(CyclesWanted(sim, workshop) > 0, id);
            Assert.NotEqual(BuildingStatusKind.LimitReached, BuildingStatuses.Of(sim, workshop).Kind);
        }

        foreach (StockLimitDef limit in sim.Content.Labor.StockLimits)
        {
            Assert.True(limit.Hold is > 0 or LaborBalanceDef.Unlimited, limit.Id);
        }

        BuildingDef hall = sim.Content.Buildings.Single(b => b.Id == "town_hall");
        foreach (string item in new[] { "lumber", "stone_block" })
        {
            int most = hall.Levels.SelectMany(l => l.Cost).Where(c => c.Item == item).Max(c => c.Count);
            Assert.True(StockLimits.HoldOf(sim, LimitOf(sim, item)) >= most, $"{item}: the town hall asks for {most}");
        }
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void HoldNMakesUpToNStopsAndMakesAgainWhatWasTaken()
    {
        (Simulation sim, EntityId storage, EntityId sawmill, EntityId craftsman) = HoldingSawmill(SmallHold);
        DefId lumber = Item(sim, "lumber");

        StepUntil(sim, () => Stored(sim, storage, "lumber") >= SmallHold && JobOf(sim, craftsman).Kind == JobKind.None, limit: 60_000);
        sim.Step(3000);
        Assert.Equal(SmallHold, Stored(sim, storage, "lumber"));
        Assert.Equal(SmallHold, sim.World!.Ledger.Get(LedgerFlow.Produced, lumber));
        Assert.Equal(0, CyclesWanted(sim, sawmill));
        Assert.Equal(new BuildingStatus(BuildingStatusKind.LimitReached, "lumber", Limit: LimitOf(sim, "lumber")), BuildingStatuses.Of(sim, sawmill));
        Assert.Equal(Lots - (2 * SmallHold), Stored(sim, storage, "wood") + ShopOf(sim, sawmill).Buffer.Count(Item(sim, "wood")));

        // The settlement spends two boards (a build, the soldiers): the workshop makes them again, nobody orders anything.
        Assert.Equal(2, Storages.Withdraw(sim, storage, lumber, 2));
        StepUntil(sim, () => Stored(sim, storage, "lumber") >= SmallHold && JobOf(sim, craftsman).Kind == JobKind.None, limit: 60_000);
        sim.Step(3000);
        Assert.Equal(SmallHold, Stored(sim, storage, "lumber"));
        Assert.Equal(SmallHold + 2, sim.World.Ledger.Get(LedgerFlow.Produced, lumber));
    }

    /// <summary>
    /// «Держать 0» switches a workshop off without pulling it down: it stands, its crew stays, its status names the limit; a
    /// hold raised again wakes the idle crew at once (no wait for its next look).
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void HoldZeroSwitchesTheWorkshopOffAndARaisedHoldWakesItsCrewAtOnce()
    {
        (Simulation sim, EntityId storage, EntityId sawmill, EntityId craftsman) = HoldingSawmill(0);
        Assert.Equal(Core.Buildings.BuildResult.Ok, Order(sim, new AssignWorkerCommand(sawmill, 1)).Result);
        sim.Step(500);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Equal(0, Stored(sim, storage, "lumber"));
        Assert.True(sim.World!.Workshops.Has(sawmill));
        Assert.Equal([craftsman], WorkCrews.Of(sim.World, sawmill));
        Assert.Equal(new BuildingStatus(BuildingStatusKind.LimitReached, "lumber", Limit: LimitOf(sim, "lumber")), BuildingStatuses.Of(sim, sawmill));

        // The craftsman would look again only in a while; the raised hold sends it to work in the same tick.
        ref ResidentJob idle = ref sim.World.Jobs.Get(craftsman);
        idle = idle with { NextThinkTick = sim.Tick + 10_000 };
        Send(sim, new SetStockLimitCommand("lumber", 1));
        Assert.Equal((JobKind.Craft, sawmill), (JobOf(sim, craftsman).Kind, JobOf(sim, craftsman).Building));
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 1, limit: 60_000);

        // "No limit": the workshop never stops by itself.
        Send(sim, new SetStockLimitCommand("lumber", LaborBalanceDef.Unlimited));
        Assert.Equal(int.MaxValue, CyclesWanted(sim, sawmill));
        StepUntil(sim, () => Stored(sim, storage, "lumber") >= 5, limit: 60_000);
    }

    /// <summary>
    /// The hold counts the main storages: the bakery's two loaves a cycle round its cycles up, so the stock never stays short of
    /// the hold by a part of a cycle. One hold serves every workshop of the good. Bread has a hold of its own in loaves (step 2
    /// wave 2.3в, as the bakery kept 20 before): the food limit's days count the farms' food.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheCyclesFollowTheMissingStockAndRoundUpByTheOutput()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId bakery = Build(sim, "bakery");
        EntityId second = Build(sim, "bakery");
        RecipeDef recipe = RecipeOf(sim, bakery);
        DefId bread = Item(sim, "bread");
        Assert.Equal(2, recipe.Output.Count);
        int limit = LimitOf(sim, "bread");
        Assert.False(sim.Content.Labor.StockLimits[limit].IsFoodDays);
        Assert.NotEqual(limit, LimitOf(sim, "vegetable"));

        Send(sim, new SetStockLimitCommand("bread", 5));
        Assert.Equal(5, StockLimits.Missing(sim, bread));
        Assert.Equal(3, CyclesWanted(sim, bakery)); // 5 loaves, 2 a cycle
        Assert.Equal(3, CyclesWanted(sim, second));

        Fill(sim, storage, "bread", 2);
        Assert.Equal(2, CyclesWanted(sim, bakery)); // 3 loaves short
        Fill(sim, storage, "bread", 2);
        Assert.Equal(1, CyclesWanted(sim, bakery)); // one loaf short: still a whole cycle
        Fill(sim, storage, "bread", 1);
        Assert.Equal(0, CyclesWanted(sim, bakery));
        Assert.Equal(BuildingStatusKind.LimitReached, BuildingStatuses.Of(sim, second).Kind);
    }

    /// <summary>A game saved in the middle of the work at a hold continues tick for tick like the uninterrupted one.</summary>
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfAHoldContinuesLikeTheUninterruptedGame()
    {
        (Simulation sim, EntityId storage, _, _) = HoldingSawmill(6);
        var phases = new HashSet<JobPhase>();
        for (int round = 0; round < 10; round++)
        {
            SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
            for (int tick = 0; tick < 173; tick++)
            {
                sim.Step();
                copy.Step();
                Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
                phases.UnionWith(sim.World!.Jobs.Values.ToArray().Where(j => j.Kind == JobKind.Craft).Select(j => j.Phase));
            }
        }

        Assert.Contains(JobPhase.Working, phases);
        Assert.True(Stored(sim, storage, "lumber") > 0);
    }

    /// <summary>The workshop's state is its recipe and its buffer only: nothing else is hashed or saved.</summary>
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheWorkshopStateIsItsRecipeAndItsBuffer()
    {
        (Simulation sim, _) = NewSettlement();
        Workshop shop = ShopOf(sim, Build(sim, "sawmill"));
        var expected = new Core.Determinism.StateWriter();
        expected.WriteInt32(shop.Recipe.Value);
        shop.Buffer.WriteState(expected);
        var actual = new Core.Determinism.StateWriter();
        shop.WriteState(actual);
        Assert.Equal(expected.ToArray(), actual.ToArray());
        Assert.Equal(["Recipe", "Buffer"], typeof(Workshop).GetProperties().Select(p => p.Name));
    }
}
