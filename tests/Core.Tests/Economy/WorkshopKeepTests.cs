using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Replay;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// «Держать N» of a workshop (iteration 2, В5, 04_ui_design.md §B2, question 3: every workshop keeps its own number): a new
/// workshop starts keeping the number of its data; the workshop makes its product up to the number in the main storages and
/// stops, and makes again what was taken without another order; orders and keeps replace each other; the keep survives a save
/// in the middle of the work (through <see cref="WorkshopKeepState"/>'s entries) and older saves load with a keep of 0.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class WorkshopKeepTests
{
    private const int Lots = 60;
    private const int SmallKeep = 3;

    // A resident of `profession` that does nothing but craft.
    private static EntityId SpawnCrafter(Simulation sim, string profession = "craftsman")
    {
        EntityId resident = Spawn(sim, profession);
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            sim.Enqueue(new SetWorkPriorityCommand(resident, JobKinds.NameOf(kind), kind == JobKind.Craft ? 1 : 0));
        }

        sim.Step();
        return resident;
    }

    private static Workshop ShopOf(Simulation sim, EntityId workshop) => sim.World!.Workshops.Get(workshop);

    private static void Send(Simulation sim, ISimCommand command)
    {
        sim.Enqueue(command);
        sim.Step();
    }

    // A sawmill keeping `keep` boards with plenty of wood and one craftsman.
    private static (Simulation Sim, EntityId Storage, EntityId Sawmill, EntityId Craftsman) KeepingSawmill(int keep)
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", Lots);
        Send(sim, new SetWorkshopKeepCommand(sawmill, keep));
        return (sim, storage, sawmill, SpawnCrafter(sim));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void ANewWorkshopStartsKeepingTheNumberOfItsData()
    {
        (Simulation sim, _) = NewSettlement();
        foreach (string id in new[] { "smelter", "forge", "mill", "bakery" })
        {
            EntityId workshop = Build(sim, id);
            int keep = sim.Content.Buildings.Single(b => b.Id == id).Levels[0].Work!.KeepDefault!.Value;
            Assert.True(keep > 0);
            Assert.Equal((0, 0, keep), (ShopOf(sim, workshop).Ordered, ShopOf(sim, workshop).Remaining, ShopOf(sim, workshop).Keep));
            Assert.True(ShopOf(sim, workshop).HasOrder);
            Assert.Equal(int.MaxValue, WorkshopRules.CyclesLeft(ShopOf(sim, workshop)));
            Assert.NotEqual(BuildingStatusKind.NoOrder, BuildingStatuses.Of(sim, workshop).Kind);
        }

        // Every workshop of the data starts with something to make (its own keep, or the hold of its product); nothing but a
        // workshop has a keep of its own.
        foreach (BuildingDef def in sim.Content.Buildings)
        {
            WorkDef? work = def.Levels[0].Work;
            Assert.True(work?.KeepDefault is null || work.IsCraft, def.Id);
            if (work is { IsCraft: true } && def.PlayerBuildable)
            {
                Assert.True(WorkshopKeepState.StartingKeep(sim, def) is > 0 or Workshop.Unlimited, def.Id);
            }
        }
    }

    /// <summary>
    /// Step 1 of the concept rework (CUT-02, P0-02: one hold per good). The sawmill and the stonecutter have no keep of their
    /// own: a new one keeps the settlement's hold of its product (labor.json), so the boards and blocks of the town hall never
    /// stop at a smaller workshop number (iteration 2 kept 20 boards while the town hall II asks for 60 and III for 120); a hold
    /// the player changed counts for the next workshop, "no limit" makes it an endless order, a hold of 0 leaves it without one.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-TECH-03")]
    public void TheBoardsAndBlocksWorkshopsKeepTheStockLimitSoTheTownHallGetsItsMaterials()
    {
        (Simulation sim, _) = NewSettlement();
        BuildingDef hall = sim.Content.Buildings.Single(b => b.Id == "town_hall");
        foreach ((string id, string item) in new[] { ("sawmill", "lumber"), ("stonecutter", "stone_block") })
        {
            Assert.Null(sim.Content.Buildings.Single(b => b.Id == id).Levels[0].Work!.KeepDefault);
            int hold = StockLimits.HoldOf(sim, StockLimits.IndexOf(sim.Content, Item(sim, item)));
            EntityId workshop = Build(sim, id);
            Assert.Equal((0, 0, hold), (ShopOf(sim, workshop).Ordered, ShopOf(sim, workshop).Remaining, ShopOf(sim, workshop).Keep));

            // Every level of the town hall gets its boards and blocks without the player touching «держать».
            int most = hall.Levels.SelectMany(l => l.Cost).Where(c => c.Item == item).Max(c => c.Count);
            Assert.True(ShopOf(sim, workshop).Keep >= most, $"{id} keeps {ShopOf(sim, workshop).Keep}, the town hall asks for {most}");
        }

        // The hold the player set is what the next sawmill keeps; "no limit" an endless order; 0 no order.
        Send(sim, new SetStockLimitCommand("lumber", 300));
        Assert.Equal(300, ShopOf(sim, Build(sim, "sawmill")).Keep);
        Send(sim, new SetStockLimitCommand("lumber", LaborBalanceDef.Unlimited));
        Workshop endless = ShopOf(sim, Build(sim, "sawmill"));
        Assert.Equal((Workshop.Unlimited, 0, int.MaxValue), (endless.Ordered, endless.Keep, WorkshopRules.CyclesLeft(endless)));
        Send(sim, new SetStockLimitCommand("lumber", 0));
        Assert.False(ShopOf(sim, Build(sim, "sawmill")).HasOrder);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void KeepNMakesUpToNInTheStoragesAndStops()
    {
        int keep = SmallKeep;
        (Simulation sim, EntityId storage, EntityId sawmill, EntityId craftsman) = KeepingSawmill(keep);
        DefId lumber = Item(sim, "lumber");

        StepUntil(sim, () => Stored(sim, storage, "lumber") >= keep, limit: 60_000);
        StepUntil(sim, () => JobOf(sim, craftsman).Kind == JobKind.None);
        sim.Step(3000);

        Assert.Equal(keep, Stored(sim, storage, "lumber"));
        Assert.Equal(keep, sim.World!.Ledger.Get(LedgerFlow.Produced, lumber));
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Equal(keep, ShopOf(sim, sawmill).Keep);
        Assert.Equal(0, WorkshopKeepState.CyclesWanted(sim, ShopOf(sim, sawmill), sim.Content.RecipeOf("sawmill")!));
        Assert.Equal(Lots - (2 * keep), Stored(sim, storage, "wood") + ShopOf(sim, sawmill).Buffer.Count(Item(sim, "wood")));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AKeepMakesAgainWhatWasTakenWithoutAnotherOrder()
    {
        int keep = SmallKeep;
        (Simulation sim, EntityId storage, EntityId sawmill, EntityId craftsman) = KeepingSawmill(keep);
        DefId lumber = Item(sim, "lumber");
        StepUntil(sim, () => Stored(sim, storage, "lumber") >= keep && JobOf(sim, craftsman).Kind == JobKind.None, limit: 60_000);

        // The settlement spends two boards (a build, the soldiers): the workshop makes them again, nobody orders anything.
        Assert.Equal(2, Storages.Withdraw(sim, storage, lumber, 2));
        long produced = sim.World!.Ledger.Get(LedgerFlow.Produced, lumber);
        StepUntil(sim, () => Stored(sim, storage, "lumber") >= keep && JobOf(sim, craftsman).Kind == JobKind.None, limit: 60_000);
        sim.Step(3000);

        Assert.Equal(keep, Stored(sim, storage, "lumber"));
        Assert.Equal(produced + 2, sim.World.Ledger.Get(LedgerFlow.Produced, lumber));
        Assert.Equal((0, 0, keep), (ShopOf(sim, sawmill).Ordered, ShopOf(sim, sawmill).Remaining, ShopOf(sim, sawmill).Keep));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void OrdersAndKeepsReplaceEachOtherAndBadOnesAreIgnored()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");

        Send(sim, new SetWorkshopOrderCommand(sawmill, 4));
        Assert.Equal((4, 4, 0), (ShopOf(sim, sawmill).Ordered, ShopOf(sim, sawmill).Remaining, ShopOf(sim, sawmill).Keep));
        Send(sim, new SetWorkshopKeepCommand(sawmill, 7));
        Assert.Equal((0, 0, 7), (ShopOf(sim, sawmill).Ordered, ShopOf(sim, sawmill).Remaining, ShopOf(sim, sawmill).Keep));
        Send(sim, new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
        Assert.Equal((Workshop.Unlimited, 0), (ShopOf(sim, sawmill).Ordered, ShopOf(sim, sawmill).Keep));
        Send(sim, new SetWorkshopKeepCommand(sawmill, 2));
        Send(sim, new SetWorkshopKeepCommand(sawmill, -1)); // not a stock
        Send(sim, new SetWorkshopKeepCommand(storage, 5)); // not a workshop
        Assert.Equal((0, 0, 2), (ShopOf(sim, sawmill).Ordered, ShopOf(sim, sawmill).Remaining, ShopOf(sim, sawmill).Keep));
        Assert.False(sim.World!.Workshops.Has(storage));
        Send(sim, new SetWorkshopKeepCommand(sawmill, 0)); // stops
        Assert.Equal((0, 0, 0), (ShopOf(sim, sawmill).Ordered, ShopOf(sim, sawmill).Remaining, ShopOf(sim, sawmill).Keep));
        Assert.False(ShopOf(sim, sawmill).HasOrder);
        Assert.Equal(BuildingStatusKind.NoOrder, BuildingStatuses.Of(sim, sawmill).Kind);

        var core = new Simulation(1, sim.Content);
        core.Enqueue(new SetWorkshopKeepCommand(sawmill, 1));
        core.Step(); // no world: ignored
        Assert.Equal(new SetWorkshopKeepCommand(sawmill, 3), new SetWorkshopKeepCommandDto(sawmill.Index, sawmill.Generation, 3).ToCommand());
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheStockOfAKeepCountsTheMainStoragesAndTheCyclesRoundUpByTheOutput()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId bakery = Build(sim, "bakery");
        DefId bread = Item(sim, "bread");
        RecipeDef recipe = sim.Content.RecipeOf("bakery")!;
        Assert.Equal(2, recipe.Output.Count);

        Send(sim, new SetWorkshopKeepCommand(bakery, 5));
        Assert.Equal(0, WorkshopKeepState.Stocked(sim, bread));
        Assert.Equal(3, WorkshopKeepState.CyclesWanted(sim, ShopOf(sim, bakery), recipe)); // 5 breads, 2 a cycle
        Fill(sim, storage, "bread", 4);
        Assert.Equal(4, WorkshopKeepState.Stocked(sim, bread));
        Assert.Equal(1, WorkshopKeepState.CyclesWanted(sim, ShopOf(sim, bakery), recipe));
        Fill(sim, storage, "bread", 1);
        Assert.Equal(0, WorkshopKeepState.CyclesWanted(sim, ShopOf(sim, bakery), recipe));

        // An order is counted as before: its remaining cycles, whatever the stock.
        Send(sim, new SetWorkshopOrderCommand(bakery, 2));
        Assert.Equal(2, WorkshopKeepState.CyclesWanted(sim, ShopOf(sim, bakery), recipe));
        Assert.Equal(0, WorkshopKeepState.Stocked(new Simulation(1, sim.Content), bread));
    }

    /// <summary>
    /// The keep goes into a save through <see cref="WorkshopKeepState.Write"/> and comes back through
    /// <see cref="WorkshopKeepState.Read"/> (what the save mapper does); a game saved in the middle of the work at a keep then
    /// continues tick for tick like the uninterrupted one.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfAKeepContinuesLikeTheUninterruptedGame()
    {
        (Simulation sim, EntityId storage, EntityId sawmill, _) = KeepingSawmill(6);
        var phases = new HashSet<JobPhase>();
        for (int round = 0; round < 10; round++)
        {
            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            IReadOnlyList<WorkshopKeepDto>? keeps = WorkshopKeepState.Write(sim.World!.Workshops.GetEntries());
            Assert.Equal([new WorkshopKeepDto(sawmill.Index, sawmill.Generation, 6)], keeps);
            foreach (ComponentEntry<Workshop> entry in WorkshopKeepState.Read(copy.World!.Workshops.GetEntries(), keeps))
            {
                copy.World.Workshops.Get(entry.Entity) = entry.Value;
            }

            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
            for (int tick = 0; tick < 173; tick++)
            {
                sim.Step();
                copy.Step();
                Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
                phases.UnionWith(sim.World.Jobs.Values.ToArray().Where(j => j.Kind == JobKind.Craft).Select(j => j.Phase));
            }
        }

        Assert.Contains(JobPhase.Working, phases);
        Assert.True(Stored(sim, storage, "lumber") > 0);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheKeepIsHashedOnlyWhenSetAndBadEntriesAreRejected()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId stonecutter = Build(sim, "stonecutter");
        Send(sim, new SetWorkshopOrderCommand(sawmill, 0));
        Send(sim, new SetWorkshopOrderCommand(stonecutter, 0));

        // A workshop without a keep hashes as before iteration 2; a keep changes the hash.
        Workshop plain = ShopOf(sim, sawmill);
        Assert.Equal(Hash(plain with { Keep = 0 }), Hash(new Workshop(plain.Recipe, plain.Ordered, plain.Remaining, plain.Buffer)));
        Assert.NotEqual(Hash(plain), Hash(plain with { Keep = 1 }));
        Assert.Null(WorkshopKeepState.Write(sim.World!.Workshops.GetEntries()));

        ComponentEntry<Workshop>[] entries = sim.World.Workshops.GetEntries();
        Assert.Equal(entries, WorkshopKeepState.Read(entries, null));
        Assert.Equal(4, WorkshopKeepState.Read(entries, [new WorkshopKeepDto(stonecutter.Index, stonecutter.Generation, 4)])
            .Single(e => e.Entity == stonecutter).Value.Keep);
        Assert.Throws<InvalidDataException>(() => WorkshopKeepState.Read(entries, [new WorkshopKeepDto(sawmill.Index, sawmill.Generation + 1, 4)]));
        Assert.Throws<InvalidDataException>(() => WorkshopKeepState.Read(entries, [new WorkshopKeepDto(sawmill.Index, sawmill.Generation, 0)]));
        Assert.Throws<InvalidDataException>(() => WorkshopKeepState.Read(entries, [null]));
        WorkshopKeepDto first = new(Math.Min(sawmill.Index, stonecutter.Index), sawmill.Index < stonecutter.Index ? sawmill.Generation : stonecutter.Generation, 2);
        WorkshopKeepDto second = new(Math.Max(sawmill.Index, stonecutter.Index), sawmill.Index < stonecutter.Index ? stonecutter.Generation : sawmill.Generation, 2);
        Assert.Throws<InvalidDataException>(() => WorkshopKeepState.Read(entries, [second, first]));
        Assert.Equal(2, WorkshopKeepState.Read(entries, [first, second]).Count(e => e.Value.Keep == 2));

        // The restore takes a keep without an order and refuses one beside an order.
        SimulationState state = sim.CaptureState();
        SimulationState keeping = state with { World = state.World! with { Workshops = entries.Select(e => e with { Value = e.Value with { Keep = 5 } }).ToArray() } };
        Assert.All(Simulation.Restore(sim.Content, keeping).World!.Workshops.GetEntries(), e => Assert.Equal(5, e.Value.Keep));
        SimulationState both = state with { World = state.World! with { Workshops = entries.Select(e => e with { Value = e.Value with { Ordered = 3, Remaining = 3, Keep = 5 } }).ToArray() } };
        Assert.Throws<ArgumentException>(() => Simulation.Restore(sim.Content, both));
        SimulationState negative = state with { World = state.World! with { Workshops = entries.Select(e => e with { Value = e.Value with { Keep = -2 } }).ToArray() } };
        Assert.Throws<ArgumentException>(() => Simulation.Restore(sim.Content, negative));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void OlderSavesLoadTheirWorkshopsWithAKeepOfZero()
    {
        int workshops = 0;
        for (int version = 6; version <= SaveFormat.CurrentVersion; version++)
        {
            string name = "save_v" + version.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".sav";
            if (!File.Exists(GoldenFiles.PathOf(name)))
            {
                continue;
            }

            SaveLoadResult loaded = SaveGame.Read(GoldenFiles.ReadBytes(name), SimTestData.Real);
            Assert.True(loaded.Succeeded, name + ": " + loaded.Error?.Message);
            foreach (ComponentEntry<Workshop> entry in loaded.Simulation!.World?.Workshops.GetEntries() ?? [])
            {
                Assert.Equal(0, entry.Value.Keep);
                workshops++;
            }
        }

        Assert.True(workshops > 0, "no sample has a workshop");
    }

    private static byte[] Hash(Workshop workshop)
    {
        var writer = new Core.Determinism.StateWriter();
        workshop.WriteState(writer);
        return writer.ToArray();
    }
}
