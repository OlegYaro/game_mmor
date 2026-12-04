using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Workshops (M3b, FR-ECO-02, ADR 0009; step 2 wave 2.3в, CUT-01): a workshop makes its product while the product's stock limit
/// "hold N" asks for it (the one production knob, no order of its own); craft workers fetch the recipe's inputs from the
/// storages into the workshop's buffer, run the cycles at the recipe skill's speed and deliver the output like farmers.
/// Nothing is given at the hold, without an input or room for the output; demolitions and departures free every reservation.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class CraftJobTests
{
    // A settlement with a storage holding `wood` wood and a finished workshop of `building`, switched off by «держать 0» of its
    // product (these tests set the hold themselves; none of the products is in stock, so a hold of N makes N).
    private static (Simulation Sim, EntityId Storage, EntityId Workshop) NewWorkshop(string building = "sawmill", int wood = 10, ContentCatalog? content = null)
    {
        (Simulation sim, EntityId storage) = NewSettlement(content);
        EntityId workshop = Build(sim, building);
        Hold(sim, workshop, 0);
        Fill(sim, storage, "wood", wood);
        return (sim, storage, workshop);
    }

    // A resident of `profession` that does nothing but craft (ending a job it took when it came).
    private static EntityId SpawnCrafter(Simulation sim, string profession = "craftsman")
    {
        EntityId resident = Spawn(sim, profession);
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            SetPriority(sim, resident, kind, kind == JobKind.Craft ? 1 : 0);
        }

        sim.Step();
        Assert.False(JobOf(sim, resident).IsCarrying);
        return resident;
    }

    // The hold of the product of `workshop`'s recipe now (one tick).
    private static void Hold(Simulation sim, EntityId workshop, int hold)
    {
        sim.Enqueue(new SetStockLimitCommand(LimitOf(sim, workshop), hold));
        sim.Step();
    }

    private static string LimitOf(Simulation sim, EntityId workshop) =>
        sim.Content.Labor.StockLimits[StockLimits.IndexOf(sim.Content, WorkshopRules.OutputOf(sim.Content, sim.Content.Get<RecipeDef>(ShopOf(sim, workshop).Recipe)))].Id;

    private static int CyclesWanted(Simulation sim, EntityId workshop) => JobBoard.CyclesWanted(sim, sim.Content.Get<RecipeDef>(ShopOf(sim, workshop).Recipe));

    private static Workshop ShopOf(Simulation sim, EntityId workshop) => sim.World!.Workshops.Get(workshop);

    private static RecipeDef RecipeOf(Simulation sim, string building) => sim.Content.RecipeOf(building)!;

    // Items held minus the ledger's inflow and outflow, per item: constant while every move is counted (the tests put
    // items straight into storages, so it is not 0).
    private static long[] Drift(Simulation sim)
    {
        long[] held = BotSimulation.Census(sim);
        EconomyLedger ledger = sim.World!.Ledger;
        for (int value = 1; value < held.Length; value++)
        {
            held[value] -= ledger.Inflow(new DefId(value)) - ledger.Outflow(new DefId(value));
        }

        return held;
    }

    private static void AssertBalanced(Simulation sim, long[] drift) => Assert.Equal(drift, Drift(sim));

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void CycleProgressIsNullWithoutAWorkerAndGrowsWhileACycleRuns()
    {
        (Simulation sim, _, EntityId sawmill) = NewWorkshop();
        RecipeDef lumber = RecipeOf(sim, "sawmill");
        Assert.Null(WorkshopProgress.Of(sim, sawmill));
        Assert.Null(WorkshopProgress.Of(sim, EntityId.None));

        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 3);
        Assert.Null(WorkshopProgress.Of(sim, sawmill)); // fetching the input, not working yet

        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.Working);
        CycleProgress start = WorkshopProgress.Of(sim, sawmill)!.Value;
        Assert.InRange(start.Permille, 0, 1000 / lumber.CycleTicks + 1);
        Assert.InRange(start.TicksLeft, 1, lumber.CycleTicks);

        for (int i = 0; i < lumber.CycleTicks / 2; i++)
        {
            sim.Step();
        }

        CycleProgress half = WorkshopProgress.Of(sim, sawmill)!.Value;
        Assert.True(half.Permille > start.Permille);
        Assert.True(half.TicksLeft < start.TicksLeft);
        Assert.InRange(half.Permille, 300, 700);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AFinishedWorkshopGetsItsRecipeAndAnEmptyBufferForTwoInputSetsAndNothingElse()
    {
        (Simulation sim, _, EntityId sawmill) = NewWorkshop();
        RecipeDef lumber = RecipeOf(sim, "sawmill");

        Workshop shop = ShopOf(sim, sawmill);
        Assert.Equal(new Workshop(Item(sim, "recipe_lumber"), WorkshopRules.BufferFor(sim.Content, lumber)), shop);
        Assert.Single(shop.Buffer.Backpack); // 2 sets of 2 wood fit one stack of 100
        Assert.Empty(shop.Buffer.Equipment);
        Assert.Equal(0, shop.Buffer.UsedStacks);
        Assert.Equal(WorkshopRules.BufferFor(sim.Content, lumber), shop.Buffer);
        Assert.Null(WorkshopRules.RecipeOf(sim.Content, sim.Content.Get<BuildingDef>(sim.World!.Buildings.Get(Construction.FindCenter(sim)).Def)));

        // Only workshops have one; a workshop under construction has none yet.
        Assert.Equal([sawmill], sim.World.Workshops.Entities.ToArray());
        GiveCost(sim, "stonecutter", 1);
        (int x, int y) = FindSpot(sim, "stonecutter");
        EntityId stonecutter = Place(sim, "stonecutter", x, y, give: false);
        Assert.False(sim.World.Workshops.Has(stonecutter));
        StepUntilActive(sim, stonecutter);
        Assert.True(sim.World.Workshops.Has(stonecutter));
        Assert.Equal("recipe_stone_block", sim.Content.Get(ShopOf(sim, stonecutter).Recipe).Id);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheHoldOfTheProductSetsTheCyclesTheStockCountsAndBadHoldsAreIgnored()
    {
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop();

        Hold(sim, sawmill, 5);
        Assert.Equal(5, CyclesWanted(sim, sawmill));
        Hold(sim, sawmill, 2); // replaces the hold
        Assert.Equal(2, CyclesWanted(sim, sawmill));
        Hold(sim, sawmill, -2); // -1 is "no limit"
        Assert.Equal(2, CyclesWanted(sim, sawmill));
        Hold(sim, sawmill, int.MinValue);
        Assert.Equal(2, CyclesWanted(sim, sawmill));
        Fill(sim, storage, "lumber", 1); // the stock counts: one board more to make
        Assert.Equal(1, CyclesWanted(sim, sawmill));
        Fill(sim, storage, "lumber", 4); // past the hold: none
        Assert.Equal(0, CyclesWanted(sim, sawmill));
        Hold(sim, sawmill, 0);
        Assert.Equal(0, CyclesWanted(sim, sawmill));
        Hold(sim, sawmill, -1);
        Assert.Equal(int.MaxValue, CyclesWanted(sim, sawmill));

        var core = new Simulation(1, sim.Content);
        core.Enqueue(new SetStockLimitCommand("lumber", 1));
        core.Step(); // no world: ignored
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheBufferRulesCountSetsAndTheInputsOnTheirWay()
    {
        (Simulation sim, _, _) = NewWorkshop();
        ContentCatalog content = sim.Content;
        RecipeDef lumber = RecipeOf(sim, "sawmill");
        DefId wood = Item(sim, "wood");
        Inventory buffer = WorkshopRules.BufferFor(content, lumber).Add(wood, 3, 100, out _);

        Assert.True(WorkshopRules.HasInputSets(content, lumber, buffer, 1));
        Assert.False(WorkshopRules.HasInputSets(content, lumber, buffer, 2));
        Assert.True(WorkshopRules.HasInputSets(content, lumber, buffer, 0));
        Assert.True(WorkshopRules.TryFindMissingInput(content, lumber, buffer, 2, [0], out DefId item, out int missing));
        Assert.Equal((wood, 1), (item, missing));
        Assert.False(WorkshopRules.TryFindMissingInput(content, lumber, buffer, 2, [1], out _, out _)); // one on its way
        Assert.False(WorkshopRules.TryFindMissingInput(content, lumber, buffer, 1, [0], out _, out _));
        Assert.Equal(0, WorkshopRules.InputIndex(content, lumber, wood));
        Assert.Equal(-1, WorkshopRules.InputIndex(content, lumber, Item(sim, "stone")));
        Assert.True(WorkshopRules.IsInput(content, lumber, wood));
        Assert.Equal(Item(sim, "lumber"), WorkshopRules.OutputOf(content, lumber));
    }

    /// <summary>
    /// The whole chain of one hold: the craftsman fetches two input sets (reserving the stock), runs two cycles, delivers
    /// two boards, fetches the last set and delivers the third board. Every item is accounted for at every tick; the boards in
    /// the craftsman's load count towards the hold, so it never makes one too many.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-NPC-07")]
    public void AHoldOfThreeTurnsSixWoodIntoThreeBoardsInTheStorage()
    {
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop();
        RecipeDef lumber = RecipeOf(sim, "sawmill");
        EntityId craftsman = SpawnCrafter(sim);
        sim.Step(50);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind); // hold 0, no work

        Hold(sim, sawmill, 3);
        StepUntil(sim, () => JobOf(sim, craftsman).Kind == JobKind.Craft);

        // First a fetch: the storage's stock is reserved (2 sets of 2 wood) together with a work slot.
        ResidentJob fetch = JobOf(sim, craftsman);
        Assert.Equal((JobPhase.ToSource, sawmill, storage, 0), (fetch.Phase, fetch.Building, fetch.Storage, fetch.CarryCount));
        ReservationTarget stock = ReservationTarget.OfBuilding(ReservationLayer.Stock, storage);
        ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, sawmill);
        Assert.Equal(
            [new Reservation(slot, craftsman, default, 1), new Reservation(stock, craftsman, Item(sim, "wood"), 4)],
            sim.World!.Reservations.HeldBy(craftsman));
        Assert.Equal(6, Storages.AvailableFrom(sim, storage, Item(sim, "wood")));
        Assert.Equal(0, Storages.AvailableFrom(sim, storage, Item(sim, "stone")));

        // The wood leaves the storage; the stock reservation is used up, the slot stays.
        StepUntil(sim, () => JobOf(sim, craftsman).IsCarrying);
        Assert.Equal((JobPhase.ToTarget, EntityId.None, 4), (JobOf(sim, craftsman).Phase, JobOf(sim, craftsman).Storage, JobOf(sim, craftsman).CarryCount));
        Assert.Equal(6, Stored(sim, storage, "wood"));
        Assert.Equal([new Reservation(slot, craftsman, default, 1)], sim.World.Reservations.HeldBy(craftsman));

        // Handed in, the first cycle starts at once.
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.Working);
        Assert.Equal((0, 4), (JobOf(sim, craftsman).CarryCount, ShopOf(sim, sawmill).Buffer.Count(Item(sim, "wood"))));
        Assert.Equal(ResidentState.Working, sim.World.Residents.Get(craftsman).State);

        // A finished cycle consumes one set and puts a board into the load (it counts towards the hold); the next cycle follows.
        StepUntil(sim, () => JobOf(sim, craftsman).IsCarrying);
        Assert.Equal((JobKind.Craft, JobPhase.Working, Item(sim, "lumber"), 1), (JobOf(sim, craftsman).Kind, JobOf(sim, craftsman).Phase,
            JobOf(sim, craftsman).CarryItem, JobOf(sim, craftsman).CarryCount));
        Assert.Equal(lumber.CycleTicks * JobBoard.BaseSpeedPermille, JobOf(sim, craftsman).WorkLeft);
        Assert.Equal((2, 2), (ShopOf(sim, sawmill).Buffer.Count(Item(sim, "wood")), CyclesWanted(sim, sawmill)));
        Assert.Equal((2L, 1L), (sim.World.Ledger.Get(LedgerFlow.Consumed, Item(sim, "wood")), sim.World.Ledger.Get(LedgerFlow.Produced, Item(sim, "lumber"))));

        // Out of inputs: the slot goes and two boards are delivered.
        StepUntil(sim, () => JobOf(sim, craftsman).Kind == JobKind.Deliver);
        Assert.Equal((2, 1), (JobOf(sim, craftsman).CarryCount, CyclesWanted(sim, sawmill)));
        Assert.False(sim.World.Reservations.IsReserved(slot));

        // The last cycle needs one set only: two wood are fetched, not four.
        StepUntil(sim, () => JobOf(sim, craftsman) is { Kind: JobKind.Craft, Phase: JobPhase.ToSource });
        Assert.Contains(new Reservation(stock, craftsman, Item(sim, "wood"), 2), sim.World.Reservations.HeldBy(craftsman));
        long[] drift = Drift(sim);
        while (Stored(sim, storage, "lumber") < 3)
        {
            sim.Step();
            AssertBalanced(sim, drift);
            Assert.True(sim.Tick < 30_000, "the hold is not reached");
        }

        StepUntil(sim, () => JobOf(sim, craftsman).Kind == JobKind.None);
        Assert.Equal((0, 4, 0), (CyclesWanted(sim, sawmill), Stored(sim, storage, "wood"), ShopOf(sim, sawmill).Buffer.UsedStacks));
        Assert.Equal((6L, 3L), (sim.World.Ledger.Get(LedgerFlow.Consumed, Item(sim, "wood")), sim.World.Ledger.Get(LedgerFlow.Produced, Item(sim, "lumber"))));
        Assert.Empty(sim.World.Reservations.Reservations);
        sim.Step(200);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind); // the hold is reached

        // A board taken from the stock is made again: the hold is a stock, not a count of cycles.
        ref Inventory boards = ref sim.World.Inventories.Get(storage);
        boards = boards.Remove(Item(sim, "lumber"), 1, out _);
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 3 && JobOf(sim, craftsman).Kind == JobKind.None);
        Assert.Equal((8L, 4L), (sim.World.Ledger.Get(LedgerFlow.Consumed, Item(sim, "wood")), sim.World.Ledger.Get(LedgerFlow.Produced, Item(sim, "lumber"))));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void ACycleRunsAtTheSpeedOfTheRecipesSkillNotTheCraftsmans()
    {
        (Simulation sim, EntityId storage, EntityId stonecutter) = NewWorkshop("stonecutter");
        Fill(sim, storage, "stone", 10);
        EntityId mason = SpawnCrafter(sim);
        int mining = Array.IndexOf([.. SkillNames.All], "mining");
        int[] skills = new int[SkillNames.All.Count];
        skills[mining] = 10; // crafting stays 0
        ref Resident resident = ref sim.World!.Residents.Get(mason);
        resident = resident with { Skills = SkillSet.From(skills) };
        Hold(sim, stonecutter, 1);

        StepUntil(sim, () => JobOf(sim, mason).Phase == JobPhase.Working);
        int before = JobOf(sim, mason).WorkLeft;
        sim.Step();
        int speed = before - JobOf(sim, mason).WorkLeft;
        Assert.Equal(JobBoard.SkillSpeedPermille(sim, sim.World.Residents.Get(mason), mining), speed);
        Assert.Equal(JobBoard.BaseSpeedPermille + (10 * sim.Content.Economy.SkillSpeedPermillePerPoint), speed);
        Assert.NotEqual(JobBoard.WorkSpeedPermille(sim, sim.World.Residents.Get(mason), JobKind.Craft), speed); // the craft profession's skill

        StepUntil(sim, () => Stored(sim, storage, "stone_block") == 1);
        Assert.Equal(8, Stored(sim, storage, "stone"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void WithoutAnInputOrRoomForTheProductNobodyCraftsAndNothingStaysReserved()
    {
        // No wood anywhere: no fetch, no slot held.
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop(wood: 0);
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 2);
        sim.Step(300);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Empty(sim.World!.Reservations.Reservations);

        // Wood, but no room for boards (step 2 wave 2.3г: the storage holds its capacity in units): nothing is fetched either.
        Fill(sim, storage, "wood", 4);
        FillUp(sim, storage, "stone");
        sim.Step(1_000);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Equal(4, Stored(sim, storage, "wood"));
        Assert.Empty(sim.World.Reservations.Reservations);

        // Room for boards: the order is made.
        ref Core.Heroes.Inventory stock = ref sim.World.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "stone"), 100, out _);
        StepUntil(sim, () => Stored(sim, storage, "lumber") == 2);
        Assert.Equal(0, Stored(sim, storage, "wood"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-07")]
    public void TwoCraftsmenNeverPlanOnTheSameStockAndTheBufferNeverOverfills()
    {
        // Two sawmills (one worker each, 25.10.2026) take their wood from the same storage.
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop(wood: 9);
        EntityId other = Build(sim, "sawmill");
        EntityId[] crafters = [SpawnCrafter(sim), SpawnCrafter(sim), SpawnCrafter(sim)];
        Hold(sim, sawmill, 4); // one hold for both: boards
        DefId wood = Item(sim, "wood");
        ReservationTarget stock = ReservationTarget.OfBuilding(ReservationLayer.Stock, storage);
        bool bothWorked = false;
        long[] drift = Drift(sim);
        while (Stored(sim, storage, "lumber") < 4)
        {
            sim.Step();
            GameWorld world = sim.World!;
            Assert.InRange(world.Reservations.AmountReserved(stock, wood), 0, Stored(sim, storage, "wood"));
            foreach (EntityId shop in new[] { sawmill, other })
            {
                Assert.InRange(world.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, shop)), 0, 1); // one slot
                int inFlight = crafters.Sum(c => JobOf(sim, c) is { Kind: JobKind.Craft, Phase: JobPhase.ToTarget } j && j.Building == shop && j.CarryItem == wood ? j.CarryCount : 0)
                    + crafters.Sum(c => JobOf(sim, c) is { Kind: JobKind.Craft, Phase: JobPhase.ToSource } j && j.Building == shop
                        && world.Reservations.TryGet(c, stock, out Reservation r) ? r.Amount : 0);
                Assert.InRange(ShopOf(sim, shop).Buffer.Count(wood) + inFlight, 0, WorkshopRules.BufferSets * 2);
            }

            bothWorked |= crafters.Count(c => JobOf(sim, c).Phase == JobPhase.Working) == 2;
            AssertBalanced(sim, drift);
            Assert.True(sim.Tick < 40_000, "the order is not done");
        }

        Assert.True(bothWorked, "two cycles should run at once");
        Assert.Equal(1, Stored(sim, storage, "wood")); // 8 of 9 used
        StepUntil(sim, () => crafters.All(c => JobOf(sim, c).Kind == JobKind.None));
        Assert.Empty(sim.World!.Reservations.Reservations);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-07")]
    public void DemolishingTheWorkshopEndsTheJobsInThatTickAndReturnsItsInputs()
    {
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop();
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 5);
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.Working);
        Assert.Equal(4, ShopOf(sim, sawmill).Buffer.Count(Item(sim, "wood")));
        long[] drift = Drift(sim);

        sim.Enqueue(new DemolishBuildingCommand(sawmill));
        sim.Step();

        Assert.False(sim.World!.Workshops.Has(sawmill));
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Empty(sim.World.Reservations.Reservations);
        // The buffer went back to the storage, with the refund of the building.
        Assert.Equal(10 + sim.World.Ledger.Get(LedgerFlow.Refunded, Item(sim, "wood")), Stored(sim, storage, "wood"));
        Assert.Equal(0L, sim.World.Ledger.Get(LedgerFlow.Consumed, Item(sim, "wood"))); // the running cycle lost nothing
        AssertBalanced(sim, drift);

        // A save made right after loads.
        Assert.True(Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), Quiet).Succeeded);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-07")]
    public void ASourceStorageThatGoesEndsTheFetchAndTheCraftsmanTakesAnother()
    {
        (Simulation sim, EntityId first, EntityId sawmill) = NewWorkshop();
        EntityId second = Build(sim, "storage");
        Fill(sim, second, "wood", 10);
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 1);
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.ToSource);
        EntityId source = JobOf(sim, craftsman).Storage;
        EntityId other = source == first ? second : first;

        sim.Enqueue(new DemolishBuildingCommand(source));
        sim.Step();

        Assert.DoesNotContain(sim.World!.Reservations.Reservations, r => r.Target == ReservationTarget.OfBuilding(ReservationLayer.Stock, source));
        Assert.True(JobOf(sim, craftsman).Kind == JobKind.None || JobOf(sim, craftsman).Storage == other);
        Assert.True(Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), Quiet).Succeeded);
        StepUntil(sim, () => Stored(sim, other, "lumber") == 1);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-07")]
    public void AStorageThatIsEmptiedBeforeTheCraftsmanArrivesEndsTheFetchWithoutALoad()
    {
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop(wood: 4);
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 2);
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.ToSource);
        ref Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "wood"), 4, out _); // spent elsewhere (e.g. a construction) meanwhile

        StepUntil(sim, () => JobOf(sim, craftsman).Kind == JobKind.None);
        Assert.False(JobOf(sim, craftsman).IsCarrying);
        Assert.Empty(sim.World.Reservations.Reservations);
        Assert.Equal(0, ShopOf(sim, sawmill).Buffer.UsedStacks);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void PriorityZeroAndLeavingEndTheJobAndTheLoadReachesAStorage()
    {
        (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop();
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 4);
        StepUntil(sim, () => JobOf(sim, craftsman) is { Phase: JobPhase.ToTarget, CarryCount: > 0 });

        SetPriority(sim, craftsman, JobKind.Craft, 0);
        sim.Step();
        Assert.Equal(JobKind.Deliver, JobOf(sim, craftsman).Kind); // ended, then it delivers the wood it carried
        Assert.DoesNotContain(sim.World!.Reservations.HeldBy(craftsman), r => r.Target.Layer != ReservationLayer.Storage);
        StepUntil(sim, () => Stored(sim, storage, "wood") == 10);

        // Another one leaves while carrying wood to the workshop: the wood goes back to the storages.
        EntityId other = SpawnCrafter(sim);
        StepUntil(sim, () => JobOf(sim, other) is { Phase: JobPhase.ToTarget, CarryCount: > 0 });
        long[] drift = Drift(sim);
        ResidentRules.Leave(sim, other);
        Assert.Equal(JobKind.None, JobOf(sim, other).Kind);
        Assert.Empty(sim.World.Reservations.HeldBy(other));
        Assert.Equal(10, Stored(sim, storage, "wood"));
        AssertBalanced(sim, drift);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AnUpgradeOrAMoveOfTheWorkshopEndsTheJobAndKeepsTheBuffer()
    {
        (Simulation sim, _, EntityId sawmill) = NewWorkshop();
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 3);
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.Working);
        Workshop before = ShopOf(sim, sawmill);

        Building building = BuildingOf(sim, sawmill);
        (int x, int y) = FindSpot(sim, "sawmill", minDistance: 4, near: (building.X, building.Y), moving: sawmill);
        sim.Enqueue(new MoveBuildingCommand(sawmill, x, y, 0));
        sim.Step();

        Assert.Equal(BuildingState.Moving, BuildingOf(sim, sawmill).State);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Equal(before, ShopOf(sim, sawmill));
        StepUntilActive(sim, sawmill);
        Assert.Equal(before, ShopOf(sim, sawmill)); // the move keeps the recipe and the inputs
        StepUntil(sim, () => JobOf(sim, craftsman).Phase == JobPhase.Working);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-05")]
    public void ARecipeForASpecialistIsWorkedOnlyByThatProfession()
    {
        // recipe_lumber for blacksmiths only (no house: nobody arrives on their own).
        InMemoryContentSource source = new();
        foreach (ContentFile file in Content.TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Path == "recipes/recipes.json"
                ? file.Text.Replace("\"id\": \"recipe_lumber\",", "\"id\": \"recipe_lumber\", \"specialist\": \"blacksmith\",", StringComparison.Ordinal)
                : file.Text;
            source.Add(file.Path, text);
        }

        ContentCatalog content = ContentCatalog.Load(source).Catalog!;
        Assert.Equal("blacksmith", content.RecipeOf("sawmill")!.Specialist);

        (Simulation sim, _, EntityId sawmill) = NewWorkshop(content: content);
        EntityId craftsman = SpawnCrafter(sim);
        Hold(sim, sawmill, 1);
        sim.Step(200);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);

        EntityId smith = SpawnCrafter(sim, "blacksmith");
        StepUntil(sim, () => JobOf(sim, smith).Kind == JobKind.Craft);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfTheSameOrdersGiveIdenticalHashesEveryTick()
    {
        static Simulation Run()
        {
            (Simulation sim, EntityId storage, EntityId sawmill) = NewWorkshop(wood: 30);
            Fill(sim, storage, "stone", 20);
            EntityId stonecutter = Build(sim, "stonecutter");
            Spawn(sim, "craftsman");
            Spawn(sim, "craftsman");
            Spawn(sim, "lumberjack");
            sim.Enqueue(new SetStockLimitCommand("lumber", 6));
            sim.Enqueue(new SetStockLimitCommand("stone_block", 4));
            return sim;
        }

        Simulation a = Run();
        Simulation b = Run();
        for (int tick = 0; tick < 6_000; tick++)
        {
            a.Step();
            b.Step();
            Assert.Equal(a.ComputeHashes().Combined, b.ComputeHashes().Combined);
        }

        Assert.True(a.World!.Ledger.Get(LedgerFlow.Produced, Item(a, "lumber")) > 0);
        Assert.True(a.World.Ledger.Get(LedgerFlow.Produced, Item(a, "stone_block")) > 0);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheForgeSwitchesToBowsAndMakesThemFromBoards()
    {
        // 24.10.2026 (P-76): the bow is the forge's second recipe, 3 boards each (the forge makes swords from ingots first).
        (Simulation sim, EntityId storage, EntityId forge) = NewWorkshop("forge", wood: 0);
        Fill(sim, storage, "ingot", 40);
        long[] drift = Drift(sim);
        EntityId crafter = SpawnCrafter(sim);
        Hold(sim, forge, 3);
        StepUntil(sim, () => !ShopOf(sim, forge).Buffer.Backpack.All(s => s.IsEmpty));

        // The switch sends the waiting ingots back to the storage and ends the job there; the forge now follows the bows' hold.
        int waiting = ShopOf(sim, forge).Buffer.Count(Item(sim, "ingot"));
        int stored = Stored(sim, storage, "ingot");
        sim.Enqueue(new SetWorkshopRecipeCommand(forge, "recipe_bow"));
        sim.Step();
        Workshop shop = ShopOf(sim, forge);
        RecipeDef bow = sim.Content.RecipesOf("forge").Single(r => r.Id == "recipe_bow");
        Assert.Equal("recipe_bow", sim.Content.Get(shop.Recipe).Id);
        Assert.Equal("bow", LimitOf(sim, forge));
        Assert.Equal(WorkshopRules.BufferFor(sim.Content, bow), shop.Buffer);
        Assert.True(Stored(sim, storage, "ingot") >= stored + waiting - JobOf(sim, crafter).CarryCount);
        Assert.NotEqual(JobKind.Craft, JobOf(sim, crafter).Kind);
        AssertBalanced(sim, drift);

        // A recipe of another workshop, an unknown one and the same one again change nothing.
        foreach (string other in new[] { "recipe_stone_block", "recipe_nothing", "recipe_bow" })
        {
            sim.Enqueue(new SetWorkshopRecipeCommand(forge, other));
            sim.Step();
            Assert.Equal("recipe_bow", sim.Content.Get(ShopOf(sim, forge).Recipe).Id);
        }

        sim.Enqueue(new SetWorkshopRecipeCommand(storage, "recipe_bow")); // not a workshop: ignored
        sim.Step();

        // Two bows held, boards in the storage: they are made and stored.
        Hold(sim, forge, 2);
        Fill(sim, storage, "lumber", 6);
        drift = Drift(sim);
        StepUntil(sim, () => Stored(sim, storage, "bow") == 2, 20_000);
        Assert.Equal(0, Stored(sim, storage, "lumber"));
        Assert.Equal(2L, sim.World!.Ledger.Get(LedgerFlow.Produced, Item(sim, "bow")));
        AssertBalanced(sim, drift);

        // The choice is saved with the workshop, and back to swords works the same way.
        Simulation copy = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(ShopOf(sim, forge), ShopOf(copy, forge));
        copy.Enqueue(new SetWorkshopRecipeCommand(forge, "recipe_sword"));
        copy.Step();
        Assert.Equal("recipe_sword", copy.Content.Get(ShopOf(copy, forge).Recipe).Id);
    }
}
