using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Content;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Wave 1b (ADR 0021, plan §2.B, К12): the laborers' pool, the player's "want N", hands work (construction help, unloading a
/// yard, food help, owed saplings), "+" that never takes another trade silently, the picked resident and "−".
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class LaborTests
{
    private static string ProfessionOf(Simulation sim, EntityId resident) => sim.Content.Get(sim.World!.Residents.Get(resident).Profession).Id;

    private static void Want(Simulation sim, string trade, int count)
    {
        sim.Enqueue(new SetWantCommand(trade, count));
        sim.Step();
    }

    private static int WantOf(Simulation sim, string trade) => sim.World!.Wants[sim.Content.Labor.WantIndexOf(trade)];

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-NPC-02")]
    public void AShortTradeTakesTheBestLaborerAndALoweredWantSendsTheWorstBack()
    {
        (Simulation sim, _) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0)); // no hands work on the fields: the laborers stay where they are
        EntityId[] laborers = [Spawn(sim, Laborer), Spawn(sim, Laborer), Spawn(sim, Laborer)];
        int mining = SkillNames.All.ToList().IndexOf("mining");
        SetSkills(sim, laborers[0], 1);
        SetSkills(sim, laborers[1], 9);
        SetSkills(sim, laborers[2], 4);

        Want(sim, "stonemason", 2);
        Assert.Equal(["builder", "stonemason", "stonemason"], laborers.Select(r => ProfessionOf(sim, r)));
        ResidentEvent changed = sim.World!.ResidentEvents.Last(e => e.Kind == ResidentEventKind.ProfessionChanged);
        Assert.Equal((ProfessionChange.Want, "builder", "stonemason"), (changed.Change, changed.FormerProfession, changed.Profession));
        Assert.Equal(9, sim.World.Residents.Get(laborers[1]).Skills.Get(mining));

        // Lowered to one: the worse at its skill goes back to the laborers.
        Want(sim, "stonemason", 1);
        Assert.Equal(["builder", "stonemason", "builder"], laborers.Select(r => ProfessionOf(sim, r)));

        // A short trade takes a resident beyond another trade's want before a laborer: "Stonemason → lumberjack, as you wanted".
        sim.World.SetWant(sim.Content.Labor.WantIndexOf("stonemason"), 0); // as if lowered without the command's balance yet
        sim.Enqueue(new SetWantCommand("lumberjack", 1));
        sim.Step();
        Assert.Equal("lumberjack", ProfessionOf(sim, laborers[1]));
        Assert.Contains(sim.World.ResidentEvents, e => e.Kind == ResidentEventKind.ProfessionChanged && e.FormerProfession == "stonemason" && e.Profession == "lumberjack");

        // Bad wants are ignored.
        int[] before = [.. sim.World.Wants];
        Want(sim, "guard", 1);
        Want(sim, "farmer", -2);
        Want(sim, "miner", -1); // no automatic want for miners
        Want(sim, "farmer", sim.Content.Labor.MaxWant + 1);
        Assert.Equal(before, sim.World.Wants);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheWantsSurviveASaveAndAReplay()
    {
        (Simulation sim, _) = NewSettlement();
        Want(sim, "farmer", 3);
        Want(sim, "miner", 2);
        Simulation twin = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(sim.World!.Wants, twin.World!.Wants);
        Assert.Equal(sim.ComputeHashes().Combined, twin.ComputeHashes().Combined);
        Assert.Equal(3, WantOf(twin, "farmer"));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-BUILD-01")]
    public void LaborersHelpAtAConstructionSiteAndItIsDoneSooner()
    {
        // The same house twice: alone, and with three laborers helping (BuildHelpersPerSite).
        static long BuildTime(int helpers)
        {
            (Simulation sim, _) = NewSettlement();
            sim.Enqueue(new SetStockLimitCommand("food", 0));
            sim.Step();
            for (int i = 0; i < helpers; i++)
            {
                Spawn(sim, Laborer);
            }

            GiveCost(sim, "house", 1);
            (int x, int y) = FindSpot(sim, "house", minDistance: 2);
            EntityId house = Place(sim, "house", x, y, give: false);
            long start = sim.Tick;
            StepUntilActive(sim, house);
            return sim.Tick - start;
        }

        long alone = BuildTime(0);
        long helped = BuildTime(3);
        Assert.True(helped < alone, $"helped {helped} ticks, alone {alone}");
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AHelperHoldsAWorkSlotOfTheSiteAndTheStatusLineCountsIt()
    {
        (Simulation sim, _) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        EntityId laborer = Spawn(sim, Laborer);
        GiveCost(sim, "barracks", 1);
        GiveCost(sim, "house", 1);
        (int x, int y) = FindSpot(sim, "house", minDistance: 3);
        EntityId house = Place(sim, "house", x, y, give: false);
        StepUntil(sim, () => JobOf(sim, laborer) is { Kind: JobKind.Build, Phase: JobPhase.Working }, limit: 2000);
        Assert.Equal(house, JobOf(sim, laborer).Building);
        Assert.Equal(new BuildingStatus(BuildingStatusKind.Building, Count: 1), BuildingStatuses.Of(sim, house));

        // Saved and loaded in the middle of the help, it goes on the same way.
        Simulation twin = Core.Save.SaveGame.Read(Core.Save.SaveGame.ToBytes(sim), sim.Content).Simulation!;
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            twin.Step();
            Assert.Null(twin.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        StepUntilActive(sim, house);
        sim.Step(2);
        Assert.NotEqual(JobKind.Build, JobOf(sim, laborer).Kind);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    [Trait("Req", "FR-NPC-06")]
    public void ALaborerUnloadsAFullStoragesYardIntoAnotherStorageWithRoom()
    {
        (Simulation sim, EntityId first) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        Fill(sim, first, "stone", 50 * 20);
        DefId wood = Item(sim, "wood");
        sim.World!.AddToYard(first, wood, 25);
        EntityId second = Build(sim, "storage", minDistance: 6);
        EntityId laborer = Spawn(sim, Laborer);

        StepUntil(sim, () => JobOf(sim, laborer).Kind == JobKind.Tidy, limit: 2000);
        Assert.Equal((first, second), (JobOf(sim, laborer).Building, JobOf(sim, laborer).Storage));
        StepUntil(sim, () => sim.World.YardCount(first, wood) == 0, limit: 20_000);
        StepUntil(sim, () => Stored(sim, second, "wood") == 25, limit: 20_000);
        Assert.Empty(sim.World.Yard);
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void AYardOfAGoneStorageGoesToTheOtherStoragesOrTheirYards()
    {
        (Simulation sim, EntityId first) = NewSettlement();
        EntityId second = Build(sim, "storage", minDistance: 6);
        DefId wood = Item(sim, "wood");
        Fill(sim, second, "stone", 50 * 19);
        sim.World!.AddToYard(first, wood, 150);
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(first)).Result);
        sim.Step(2);

        // The second storage's last stack fills (with the demolition's refund too), the rest waits in its yard; nothing is lost.
        long refunded = sim.World.Ledger.Get(Core.Economy.LedgerFlow.Refunded, wood);
        Assert.Equal(100, Stored(sim, second, "wood"));
        Assert.Equal(150 + refunded - 100, sim.World.YardCount(second, wood));
        Assert.Equal(150L + refunded, StockLimits.Stored(sim, sim.Content.Labor.LimitIndexOf("wood")));
        Assert.Equal(0, sim.World.Ledger.Get(Core.Economy.LedgerFlow.Lost, wood));
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-NPC-06")]
    public void WithFieldHelpInTheDataALaborerHelpsOnAFieldWhileFoodIsShortAndStopsAtTheLimit()
    {
        // labor.json "fieldHelp": true (off by default: the owner's rule of 27.10.2026, fields are the farmers').
        ContentCatalog helping = WithLabor(text => text.Replace("\"fieldHelp\": false", "\"fieldHelp\": true", StringComparison.Ordinal));
        (Simulation sim, EntityId storage) = NewSettlement(helping);
        EntityId field = Build(sim, "field");
        EntityId laborer = Spawn(sim, Laborer);
        Assert.True(StockLimits.IsFoodShort(sim));
        StepUntil(sim, () => JobOf(sim, laborer) is { Kind: JobKind.Farm } job && job.Building == field, limit: 2000);
        Assert.Equal("builder", ProfessionOf(sim, laborer)); // it helps, it does not become a farmer

        // The food reaches its limit: the helper leaves the field and does not come back.
        Fill(sim, storage, "vegetable", 200);
        Assert.False(StockLimits.IsFoodShort(sim));
        StepUntil(sim, () => JobOf(sim, laborer).Kind != JobKind.Farm, limit: 10_000);
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Farm, JobOf(sim, laborer).Kind);
        }

        // A lumberjack (a trade) never helps on a field.
        Assert.False(WorkPriorities.Allows(sim.Content.Get<ProfessionDef>(sim.World!.Residents.Get(Spawn(sim, "lumberjack")).Profession), JobKind.Farm));
    }

    [Fact]
    [Trait("Req", "FR-ECO-10")]
    public void ByDefaultALaborerNeverWorksAFieldEvenWhenFoodIsShortButPicksBerries()
    {
        // The owner's rule of 27.10.2026 (AL2): the fields are the farmers'; a laborer without work gathers berries
        // ("жители без своей работы берут любую", 17.10.2026), never a crop.
        Assert.False(Core.Tests.Sim.SimTestData.Real.Labor.FieldHelp);
        (Simulation sim, _) = NewSettlement();
        Build(sim, "field");
        EntityId laborer = Spawn(sim, Laborer);
        Assert.True(StockLimits.IsFoodShort(sim));
        bool picked = false;
        for (int i = 0; i < 3000; i++)
        {
            sim.Step();
            Assert.NotEqual(JobKind.Farm, JobOf(sim, laborer).Kind);
            picked |= JobOf(sim, laborer).Kind == JobKind.Forage;
        }

        Assert.True(picked, "the laborer never picked berries while the food was short");
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-10")]
    public void TheFarmersWantIsAutomaticOnePerFiveResidentsMoreWhileFoodIsShortAndAFloorUntilThePlayerSetsANumber()
    {
        // A new game: the farmers' want follows the owner's rule (one farmer per about six residents; the data keeps one per
        // five for the walks and the raids), shown as automatic.
        (Simulation sim, EntityId storage) = NewSettlement();
        Want(sim, "farmer", LaborBalanceDef.AutoWant);
        int farmer = sim.Content.Labor.WantIndexOf("farmer");
        int per = sim.Content.Labor.Wants[farmer].PerResidents;
        Assert.True(Wants.IsAuto(sim, farmer));
        Assert.Equal(LaborBalanceDef.AutoWant, Wants.DefaultWants(sim.Content)[farmer]);
        Fill(sim, storage, "vegetable", 1000); // food for many days: no shortage margin
        EntityId[] laborers = [.. Enumerable.Range(0, 7).Select(_ => Spawn(sim, Laborer))];
        sim.Step();
        int rule = (7 + per - 1) / per;
        Assert.Equal(rule, Wants.WantOf(sim, farmer));
        Assert.Equal(rule, laborers.Count(r => ProfessionOf(sim, r) == "farmer"));
        Assert.Contains(Wants.Capture(sim), v => v.Profession == "farmer" && v.Auto && v.Want == rule && v.Have == rule);

        // Food below half its hold: half as many again.
        ref Core.Heroes.Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "vegetable"), 1000, out _);
        sim.Step();
        int shortWant = rule + ((rule + 1) / 2);
        Assert.Equal(shortWant, Wants.WantOf(sim, farmer));
        Assert.Equal(shortWant, laborers.Count(r => ProfessionOf(sim, r) == "farmer"));

        // A floor: one more farmer put in by hand stays.
        EntityId field = Build(sim, "field");
        EntityId extra = laborers.First(r => ProfessionOf(sim, r) == Laborer);
        Assert.Equal(Core.Buildings.BuildResult.Ok, Order(sim, new AssignResidentCommand(field, extra)).Result);
        sim.Step(5);
        Assert.Equal(shortWant + 1, laborers.Count(r => ProfessionOf(sim, r) == "farmer"));
        Assert.True(Wants.IsAuto(sim, farmer));

        // A number of the player's: exactly that many; back to automatic with -1 (the farmers it had stay).
        Want(sim, "farmer", 1);
        Assert.False(Wants.IsAuto(sim, farmer));
        Assert.Equal(1, laborers.Count(r => ProfessionOf(sim, r) == "farmer"));
        Want(sim, "farmer", LaborBalanceDef.AutoWant);
        sim.Step();
        Assert.Equal(shortWant, laborers.Count(r => ProfessionOf(sim, r) == "farmer"));
    }

    /// <summary>
    /// Step 1 of the concept rework (A1-01, CUT-02, P0-01): a new game fells and quarries by itself — the lumberjacks' and the
    /// stonemasons' wants are automatic (iteration 2 had 0: nobody but the hero brought wood in for 13 days). The automatic wants
    /// round up and grow by half while their stock is short, so without a bound a camp of four would put everybody into a trade:
    /// they never take the last <see cref="WantDef.MinLaborers"/> free laborers, the trades without a floor (food) go first, and
    /// a newcomer fills the laborers first. A number the player sets is obeyed as it is.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-10")]
    public void LumberjacksAndStonemasonsComeByThemselvesButLeaveTheLaborersToTheSites()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        LaborBalanceDef labor = sim.Content.Labor;
        int lumberjack = labor.WantIndexOf("lumberjack");
        int stonemason = labor.WantIndexOf("stonemason");
        Assert.Equal(LaborBalanceDef.AutoWant, Wants.DefaultWants(sim.Content)[lumberjack]);
        Assert.Equal(LaborBalanceDef.AutoWant, Wants.DefaultWants(sim.Content)[stonemason]);
        int floor = labor.Wants[lumberjack].MinLaborers;
        Assert.True(floor >= 2, "a camp keeps at least two laborers for its sites");
        Assert.Equal(floor, labor.Wants[stonemason].MinLaborers);
        Assert.Equal(0, labor.Wants[labor.WantIndexOf("farmer")].MinLaborers);
        foreach (string trade in new[] { "farmer", "lumberjack", "stonemason" })
        {
            Want(sim, trade, LaborBalanceDef.AutoWant);
        }

        // Four residents, an empty storage: every automatic want is short and asks for more than one, yet two laborers stay.
        EntityId[] residents = [.. Enumerable.Range(0, 4).Select(_ => Spawn(sim, Laborer))];
        sim.Step();
        Assert.True(Wants.WantOf(sim, lumberjack) + Wants.WantOf(sim, stonemason) + Wants.WantOf(sim, labor.WantIndexOf("farmer")) > residents.Length);
        Assert.Equal(floor, residents.Count(r => ProfessionOf(sim, r) == Laborer));
        Assert.Equal(residents.Length - floor, residents.Count(r => ProfessionOf(sim, r) == "farmer")); // food first
        Assert.Equal(floor, Wants.FreeLaborers(sim, sim.World!));

        // A newcomer takes the short trade the floor kept empty: the laborers are at the floor, the food trade is not short.
        Assert.Equal("lumberjack", sim.Content.Get(Wants.ProfessionForNewcomer(sim)).Id);
        EntityId fifth = Spawn(sim, string.Empty);
        Assert.Equal("lumberjack", ProfessionOf(sim, fifth));

        // The fifth mouth makes one farmer more (food goes first, it has no floor); below the floor a newcomer joins the laborers.
        Assert.Equal(residents.Length - floor + 1, residents.Count(r => ProfessionOf(sim, r) == "farmer"));
        Assert.Equal(floor - 1, Wants.FreeLaborers(sim, sim.World!));
        Assert.Equal(Laborer, sim.Content.Get(Wants.ProfessionForNewcomer(sim)).Id);
        EntityId sixth = Spawn(sim, string.Empty);
        Assert.Equal(Laborer, ProfessionOf(sim, sixth));
        Assert.Equal(floor, Wants.FreeLaborers(sim, sim.World!));

        // Wood above half its hold: the lumberjacks' want is one per perResidents again.
        Fill(sim, storage, "wood", sim.Content.Labor.StockLimits[labor.LimitIndexOf("wood")].Hold);
        int per = labor.Wants[lumberjack].PerResidents;
        Assert.Equal((residents.Length + 2 + per - 1) / per, Wants.WantOf(sim, lumberjack));

        // A number the player sets is obeyed past the floor.
        (Simulation manual, _) = NewSettlement();
        EntityId[] hands = [.. Enumerable.Range(0, 3).Select(_ => Spawn(manual, Laborer))];
        Want(manual, "lumberjack", hands.Length);
        Assert.All(hands, r => Assert.Equal("lumberjack", ProfessionOf(manual, r)));
        Assert.Equal(0, Wants.FreeLaborers(manual, manual.World!));
    }

    /// <summary>
    /// Step 1 of the concept rework (A1-05, CUT-03, UX-11): a finished workshop that would work but has nobody takes a free
    /// laborer by itself — it becomes a craftsman of its crew, the event says so — while at least
    /// <see cref="LaborBalanceDef.WorkshopMinLaborers"/> laborers stay free. A workshop without its inputs, one at its keep and
    /// one a free craftsman can walk to take nobody; "+" still picks by hand.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void AWorkshopTakesAFreeLaborerByItselfWhileTheSitesKeepTheirHands()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        int floor = sim.Content.Labor.WorkshopMinLaborers;
        Assert.True(floor >= 2);
        EntityId sawmill = Build(sim, "sawmill");
        EntityId[] laborers = [.. Enumerable.Range(0, floor + 1).Select(_ => Spawn(sim, Laborer))];

        // No wood: the sawmill waits for its input and takes nobody.
        sim.Step(5);
        Assert.Empty(WorkCrews.Of(sim.World!, sawmill));
        Assert.Equal(BuildingStatusKind.WaitsForInput, BuildingStatuses.Of(sim, sawmill).Kind);

        // Wood: one laborer becomes its craftsman; the others stay for the sites.
        Fill(sim, storage, "wood", 40);
        sim.Step();
        EntityId craftsman = Assert.Single(WorkCrews.Of(sim.World!, sawmill));
        Assert.Equal("craftsman", ProfessionOf(sim, craftsman));
        Assert.Equal(floor, laborers.Count(r => ProfessionOf(sim, r) == Laborer));
        Assert.Contains(sim.World!.ResidentEvents, e => e.Kind == ResidentEventKind.ProfessionChanged && e.Change == ProfessionChange.Staffed);
        Assert.DoesNotContain(sim.World.BuildingEvents, e => e.Building == sawmill && e.Command == AssignWorkerCommand.KindName);

        // A second workshop with its input finds only the floor of laborers: it waits; one laborer more and it takes it.
        EntityId stonecutter = Build(sim, "stonecutter");
        Fill(sim, storage, "stone", 40);
        sim.Step(5);
        Assert.Empty(WorkCrews.Of(sim.World, stonecutter));
        Assert.Equal(BuildingStatusKind.NoWorkers, BuildingStatuses.Of(sim, stonecutter).Kind);
        Spawn(sim, Laborer);
        sim.Step();
        EntityId cutter = Assert.Single(WorkCrews.Of(sim.World, stonecutter));
        Assert.Equal("craftsman", ProfessionOf(sim, cutter));
        Assert.Equal(floor, Wants.FreeLaborers(sim, sim.World));

        // With its keep reached the stonecutter takes nobody: "−" sends its craftsman back to the laborers for good.
        Send(sim, new SetWorkshopKeepCommand(stonecutter, 1));
        Fill(sim, storage, "stone_block", 1);
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(stonecutter, -1)).Result);
        sim.Step(5);
        Assert.Empty(WorkCrews.Of(sim.World, stonecutter));
        Assert.Equal(Laborer, ProfessionOf(sim, cutter));

        // A free craftsman walks to a workshop with work by itself: no laborer is made one.
        EntityId free = Spawn(sim, "craftsman");
        Send(sim, new SetWorkshopKeepCommand(stonecutter, 50));
        sim.Step(5);
        Assert.Empty(WorkCrews.Of(sim.World, stonecutter));
        Assert.Equal(floor + 1, Wants.FreeLaborers(sim, sim.World));
        Assert.Equal("craftsman", ProfessionOf(sim, free));
    }

    private static void Send(Simulation sim, ISimCommand command)
    {
        sim.Enqueue(command);
        sim.Step();
    }

    private static ContentCatalog WithLabor(Func<string, string> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Path == "balance/labor.json" ? edit(file.Text) : file.Text;
            Assert.True(file.Path != "balance/labor.json" || text != file.Text);
            source.Add(file.Path, text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);
        return result.Catalog ?? throw new InvalidOperationException(string.Join("\n", result.Errors));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void PlusNeverTakesAnotherTradeButThePickerDoesAndMinusSendsBackToTheLaborers()
    {
        (Simulation sim, _) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        EntityId mine = Build(sim, "sawmill");
        EntityId farmer = Spawn(sim, "farmer");
        Assert.Equal(EntityId.None, JobBoard.FreeWorkerFor(sim, mine));
        Assert.Equal([farmer], JobBoard.Candidates(sim, mine).Select(c => c.Resident));
        Assert.Equal(BuildResult.NoFreeLaborer, Order(sim, new AssignWorkerCommand(mine, 1)).Result);
        Assert.Equal("farmer", ProfessionOf(sim, farmer));

        // The player picks the farmer: it becomes a craftsman, the event says so.
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignResidentCommand(mine, farmer)).Result);
        Assert.Equal("craftsman", ProfessionOf(sim, farmer));
        Assert.Equal(1, WantOf(sim, "farmer")); // the farmers' want stays: the next free laborer becomes a farmer
        Assert.Contains(sim.World!.ResidentEvents, e => e.Kind == ResidentEventKind.ProfessionChanged && e.Change == ProfessionChange.Picked);
        Assert.Equal(BuildResult.SlotsFull, Order(sim, new AssignResidentCommand(mine, Spawn(sim, Laborer))).Result);

        // "−": back to the laborers.
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(mine, -1)).Result);
        Assert.Equal(Laborer, ProfessionOf(sim, farmer));
        Assert.Contains(sim.World.ResidentEvents, e => e.Kind == ResidentEventKind.ProfessionChanged && e.Change == ProfessionChange.Released);

        // A soldier, a gone resident, a non-workplace and a foreign building are refused.
        EntityId guard = SpawnIdle(sim, "guard");
        Assert.Equal(BuildResult.NoFreeResident, Order(sim, new AssignResidentCommand(mine, guard)).Result);
        Assert.Equal(BuildResult.NoFreeResident, Order(sim, new AssignResidentCommand(mine, new EntityId(999, 1))).Result);
        Assert.Equal(BuildResult.NotAWorkplace, Order(sim, new AssignResidentCommand(Construction.FindCenter(sim), farmer)).Result);
        Assert.Equal(BuildResult.NotABuilding, Order(sim, new AssignResidentCommand(new EntityId(998, 1), farmer)).Result);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void ATradeWithoutWorkRestsAndNamesItsLimitOrALaborerItsMissingHandsWork()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Enqueue(new SetStockLimitCommand("wood", 10));
        sim.Step();
        Fill(sim, storage, "wood", 20);
        EntityId lumberjack = Spawn(sim, "lumberjack");
        EntityId laborer = Spawn(sim, Laborer);
        sim.Step(20);
        Assert.Equal(new IdleReason(IdleCause.LimitReached, JobKind.Chop, sim.Content.Labor.LimitIndexOf("wood")), JobBoard.IdleReasonOf(sim, lumberjack));
        Assert.Equal(StorageRefusal.LimitReached, JobBoard.IdleRefusal(sim, lumberjack));
        Assert.Equal(IdleCause.NoHandsWork, JobBoard.IdleReasonOf(sim, laborer).Cause);
    }

    [Fact]
    [Trait("Req", "FR-ECO-06")]
    public void TheTreasuryHoldsTheGoldWithinItsBound()
    {
        (Simulation sim, _) = NewSettlement();
        sim.Enqueue(new GiveItemCommand("gold", 300));
        sim.Step();
        Assert.Equal(300, Treasury.GoldOf(sim));
        Assert.True(Treasury.IsGold(sim.Content, Item(sim, "gold")));
        Assert.False(Treasury.IsGold(sim.Content, Item(sim, "wood")));
        Assert.False(Treasury.IsGold(sim.Content, default));
        sim.World!.Treasury = Treasury.MaxGold - 5;
        sim.Enqueue(new GiveItemCommand("gold", 20));
        sim.Step();
        Assert.Equal(Treasury.MaxGold, sim.World.Treasury);
        Assert.Equal(0, Treasury.GoldOf(new Simulation(1, sim.Content)));
    }
}
