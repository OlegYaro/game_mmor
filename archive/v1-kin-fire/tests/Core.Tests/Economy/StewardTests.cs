using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Step 3a, wave 3а.6 (UX-09 «Староста», cut down): the steward's four courses — «ровно» does nothing, the others set the holds no pin holds
/// once an hour and send idle hands back to the laborers —, the pins of a hold and of a workshop, the day's line, the blueprints' shortfall on
/// top of the course's hold, determinism, saving and loading.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class StewardTests
{
    private const string Laborer = "builder";

    // The real data without arrivals, its trades taking laborers by themselves.
    private static readonly Lazy<ContentCatalog> _trades = new(() => Residents.ResidentTestWorld.WithEconomy(Residents.ResidentTestWorld.NoArrivals));

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void ANewGameIsSteadyAndItsStewardChangesNothing()
    {
        (Simulation sim, _) = NewTradeSettlement();
        (Simulation twin, _) = NewTradeSettlement();
        foreach (Simulation s in new[] { sim, twin })
        {
            for (int i = 0; i < 4; i++)
            {
                Spawn(s, Laborer);
            }
        }

        // «Ровно» chosen again on a new game is no change at all: the same hashes as the game nobody touched.
        twin.Enqueue(new SetStewardCourseCommand("steady"));
        long until = sim.Calendar.FirstTickOf(2, 0);
        Residents.ResidentTestWorld.StepTo(sim, until);
        Residents.ResidentTestWorld.StepTo(twin, until);

        Assert.Equal(StewardRules.DefaultCourse, sim.World!.StewardCourse);
        Assert.Equal(StockLimits.DefaultHolds(sim.Content), sim.World.StockHolds);
        Assert.DoesNotContain(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.StewardReport);
        Assert.DoesNotContain(sim.World.ResidentEvents, e => e.Change == ProfessionChange.Steward);
        // Every subsystem but the command queue's own sequence (the twin was sent one command more).
        Assert.Equal(sim.ComputeHashes().Entries.Where(e => e.Name != "commands"), twin.ComputeHashes().Entries.Where(e => e.Name != "commands"));
        Assert.Null(StewardRules.Capture(sim.World));
        Assert.DoesNotContain("\"steward\"", Encoding.UTF8.GetString(SaveGame.ToBytes(sim)), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void ACourseSetsTheHoldsAtOnceAndSteadyGivesTheDefaultsBack()
    {
        (Simulation sim, _) = NewSettlement();
        IReadOnlyList<StockLimitDef> limits = sim.Content.Labor.StockLimits;
        int wood = Limit(sim, "wood");
        int stone = Limit(sim, "stone");
        int food = Limit(sim, "food");

        // «Строить»: wood and stone half as much again, and the town hall that replaces the campfire (40 wood, 20 stone) on top.
        Course(sim, "build");
        Assert.Equal((200 * 3 / 2) + 40, sim.World!.StockHolds[wood]);
        Assert.Equal((120 * 3 / 2) + 20, sim.World.StockHolds[stone]);
        Assert.Equal(limits[Limit(sim, "lumber")].Hold * 3 / 2, sim.World.StockHolds[Limit(sim, "lumber")]);
        Assert.Equal(limits[food].Hold, sim.World.StockHolds[food]);
        Assert.Equal(40, StewardRules.ReserveOf(sim, wood));
        for (int i = 0; i < limits.Count; i++)
        {
            Assert.Equal(StewardRules.HoldFor(sim, i), sim.World.StockHolds[i]);
        }

        // «Запас»: food for half as long again; the stone goes back to its default, the reserve is not this course's.
        Course(sim, "stock");
        Assert.Equal(limits[food].Hold * 3 / 2, sim.World.StockHolds[food]);
        Assert.Equal(limits[stone].Hold, sim.World.StockHolds[stone]);
        Assert.Equal(250, sim.World.StockHolds[wood]);

        // «Ровно» again: every default back, and the steward stays out of it from now on.
        Course(sim, "steady");
        Assert.Equal(StockLimits.DefaultHolds(sim.Content), sim.World.StockHolds);
        Residents.ResidentTestWorld.StepTo(sim, NextHour(sim) + 1);
        Assert.Equal(StockLimits.DefaultHolds(sim.Content), sim.World.StockHolds);
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AHoldSetByHandIsPinnedAndTheStewardLeavesItAloneUntilItIsGivenBack()
    {
        (Simulation sim, _) = NewSettlement();
        int wood = Limit(sim, "wood");
        int stone = Limit(sim, "stone");

        sim.Enqueue(new SetStockLimitCommand("wood", 50));
        sim.Step();
        Assert.True(sim.World!.IsPinned(wood));
        Assert.Equal([wood], sim.World.PinnedLimits);

        Course(sim, "build");
        Residents.ResidentTestWorld.StepTo(sim, NextHour(sim) + 1);
        Assert.Equal(50, sim.World.StockHolds[wood]);
        Assert.Equal(StewardRules.HoldFor(sim, stone), sim.World.StockHolds[stone]);

        // A pin by the button: the stone keeps the hold it has now, whatever the course says next.
        sim.Enqueue(new PinCommand("stone", EntityId.None, On: true));
        sim.Step();
        int heldStone = sim.World.StockHolds[stone];
        Course(sim, "war");
        Assert.Equal(heldStone, sim.World.StockHolds[stone]);
        Assert.Equal(50, sim.World.StockHolds[wood]);

        // Given back: the steward sets it at once.
        sim.Enqueue(new PinCommand("wood", EntityId.None, On: false));
        sim.Step();
        Assert.False(sim.World.IsPinned(wood));
        Assert.Equal(StewardRules.HoldFor(sim, wood), sim.World.StockHolds[wood]);

        // An unknown limit and a building that is no workplace are ignored.
        EntityId house = Build(sim, "house");
        sim.Enqueue(new PinCommand("dragons", EntityId.None, On: true));
        sim.Enqueue(new PinCommand(string.Empty, house, On: true));
        sim.Step();
        Assert.Equal([stone], sim.World.PinnedLimits);
        Assert.Empty(sim.World.PinnedBuildings);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void TheCourseWantsMoreOfItsTrades()
    {
        (Simulation sim, _) = NewTradeSettlement();
        for (int i = 0; i < 9; i++)
        {
            Spawn(sim, Laborer);
        }

        int lumberjack = sim.Content.Labor.Wants.ToList().FindIndex(w => w.Profession == "lumberjack");
        int farmer = sim.Content.Labor.Wants.ToList().FindIndex(w => w.Profession == "farmer");
        int steady = Wants.WantOf(sim, lumberjack);
        int farmers = Wants.WantOf(sim, farmer);
        Course(sim, "build");
        Assert.Equal((steady * 3 + 1) / 2, Wants.WantOf(sim, lumberjack));
        Assert.Equal(farmers, Wants.WantOf(sim, farmer));
        Assert.Equal(8, StewardRules.ScaleWant(sim, "stonemason", 5)); // 5 × 1500 ‰, rounded up
        Assert.Equal(5, StewardRules.ScaleWant(sim, "farmer", 5));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-ECO-02")]
    public void AnIdleCraftsmanOfAFullWorkshopGoesBackToTheLaborersButAPinnedCrewStays()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Enqueue(new SetStockLimitCommand("lumber", 0)); // pinned by hand at 0: the sawmill has nothing to make
        sim.Step();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId other = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 40);
        EntityId[] crew = [Spawn(sim, Laborer), Spawn(sim, Laborer)];
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new AssignWorkerCommand(other, 1));
        sim.Step();
        EntityId craftsman = Assert.Single(WorkCrews.Of(sim.World!, sawmill));
        EntityId kept = Assert.Single(WorkCrews.Of(sim.World!, other));
        sim.Enqueue(new PinCommand(string.Empty, other, On: true));
        sim.Step(20);
        Assert.Equal(JobKind.None, JobOf(sim, craftsman).Kind);
        Assert.Contains(craftsman, crew);

        // «Ровно»: nobody is sent anywhere.
        Residents.ResidentTestWorld.StepTo(sim, NextHour(sim) + 1);
        Assert.Single(WorkCrews.Of(sim.World!, sawmill));

        // «Строить»: at the next look the idle craftsman of the free sawmill is a laborer again; the pinned crew stays.
        Course(sim, "build");
        Residents.ResidentTestWorld.StepTo(sim, NextHour(sim) + 1);
        Assert.Empty(WorkCrews.Of(sim.World!, sawmill));
        Assert.Equal(Laborer, sim.Content.Get(sim.World!.Residents.Get(craftsman).Profession).Id);
        Assert.Equal([kept], WorkCrews.Of(sim.World!, other));
        Assert.Contains(sim.World.ResidentEvents, e => e.Resident == craftsman && e.Change == ProfessionChange.Steward);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void APinnedEmptyWorkshopTakesNoLaborerByItself()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        EntityId sawmill = Build(sim, "sawmill");
        for (int i = 0; i <= sim.Content.Labor.WorkshopMinLaborers; i++)
        {
            Spawn(sim, Laborer);
        }

        sim.Enqueue(new PinCommand(string.Empty, sawmill, On: true));
        sim.Step();
        Assert.Equal([sawmill], sim.World!.PinnedBuildings);
        Fill(sim, storage, "wood", 40);
        sim.Step(5);
        Assert.Empty(WorkCrews.Of(sim.World, sawmill));

        sim.Enqueue(new PinCommand(string.Empty, sawmill, On: false));
        sim.Step(2);
        Assert.Single(WorkCrews.Of(sim.World, sawmill));

    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ADemolishedPinnedBuildingLosesItsPinAtOnceAndTheGameStillLoads()
    {
        (Simulation sim, _) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        sim.Enqueue(new PinCommand(string.Empty, sawmill, On: true));
        sim.Step();

        // Saved right after the demolition, before the steward's next look.
        sim.Enqueue(new DemolishBuildingCommand(sawmill));
        sim.Step();
        Assert.Empty(sim.World!.PinnedBuildings);
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);

        // The next building takes the freed entity slot: it is not pinned by itself, and pinning it leaves one entry.
        EntityId next = Build(sim, "sawmill");
        Assert.Empty(sim.World.PinnedBuildings);
        sim.Enqueue(new PinCommand(string.Empty, next, On: true));
        sim.Step();
        Assert.Equal([next], sim.World.PinnedBuildings);
        SaveLoadResult again = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(again.Succeeded, again.Error?.Message);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void AFullTradeGivesItsSurplusBackToTheLaborers()
    {
        (Simulation sim, EntityId storage) = NewTradeSettlement();
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Step();
        EntityId[] lumberjacks = [.. Enumerable.Range(0, 4).Select(_ => Spawn(sim, "lumberjack"))];
        Course(sim, "build");
        int lumberjack = sim.Content.Labor.Wants.ToList().FindIndex(w => w.Profession == "lumberjack");
        Assert.True(Wants.CountOf(sim.World!, DefOf(sim, "lumberjack")) > Wants.WantOf(sim, lumberjack));

        // The wood store is full: the surplus goes back, at most the data's number a look.
        Fill(sim, storage, "wood", (int)StockLimits.Target(sim, Limit(sim, "wood")));
        Residents.ResidentTestWorld.StepTo(sim, NextHour(sim) + 1);
        int left = lumberjacks.Count(r => sim.Content.Get(sim.World!.Residents.Get(r).Profession).Id == "lumberjack");
        Assert.True(left < lumberjacks.Length, "the steward sent a lumberjack back");
        Assert.True(lumberjacks.Length - left <= sim.Content.Steward.ReleasesPerLook);
        Assert.True(left >= Wants.WantOf(sim, lumberjack));
        Assert.Contains(sim.World!.ResidentEvents, e => e.Change == ProfessionChange.Steward && e.FormerProfession == "lumberjack");
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void TheDayIsToldInOneLineAtItsHour()
    {
        (Simulation sim, _) = NewSettlement();
        Course(sim, "build");
        long report = sim.Calendar.FirstTickOf(sim.Now.Hour < sim.Content.Steward.ReportHour ? sim.Now.Day : sim.Now.Day + 1, sim.Content.Steward.ReportHour);
        Residents.ResidentTestWorld.StepTo(sim, report - 1);
        Assert.DoesNotContain(sim.World!.EconomyEvents, e => e.Kind == EconomyEventKind.StewardReport);
        sim.Step();
        Assert.Equal(report, sim.Tick);
        EconomyEvent line = Assert.Single(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.StewardReport);
        Assert.Equal(("build", 0), (line.Item, line.Amount));
        Assert.True(line.Lost > 0); // the holds the course set

        // Nothing more was done: no line the next day.
        Residents.ResidentTestWorld.StepTo(sim, report + sim.Calendar.TicksPerDay + 1);
        Assert.Single(sim.World.EconomyEvents, e => e.Kind == EconomyEventKind.StewardReport);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-02")]
    public void TheBlueprintsShortfallStaysOnTopOfTheCoursesHoldFromOneSource()
    {
        (Simulation sim, _) = NewSettlement();
        Course(sim, "build");
        (int x, int y) = Core.Tests.Buildings.BlueprintTests.SpotWithoutMaterials(sim, "house");
        EntityId house = Place(sim, "house", x, y, give: false);
        Assert.True(Blueprints.IsWaiting(sim.World!, house));
        int wood = Limit(sim, "wood");
        Residents.ResidentTestWorld.StepTo(sim, NextHour(sim) + 1);

        // The steward's hold is the course's; the queue's lack is added by the target, not doubled into the hold.
        Assert.Equal(StewardRules.HoldFor(sim, wood), sim.World!.StockHolds[wood]);
        Assert.True(Blueprints.Shortfall(sim, wood) > 0);
        Assert.Equal(sim.World.StockHolds[wood] + Blueprints.Shortfall(sim, wood), StockLimits.Target(sim, wood));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheStewardIsDeterministicAndSurvivesASave()
    {
        Simulation sim = Played();
        Simulation twin = Played();
        Assert.Null(twin.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        byte[] first = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(first, _trades.Value);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation restored = loaded.Simulation!;
        Assert.Equal(sim.World!.StewardCourse, restored.World!.StewardCourse);
        Assert.Equal(sim.World.PinnedLimits, restored.World.PinnedLimits);
        Assert.Equal(sim.World.PinnedBuildings, restored.World.PinnedBuildings);
        Assert.Equal(first, SaveGame.ToBytes(restored));

        long until = sim.Calendar.FirstTickOf(sim.Now.Day + 1, 3);
        Residents.ResidentTestWorld.StepTo(sim, until);
        Residents.ResidentTestWorld.StepTo(restored, until);
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        // A file without the steward loads as a new game's.
        byte[] without = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["settlement"]!.AsObject().Remove("steward"));
        SaveLoadResult plain = SaveGame.Read(without, _trades.Value);
        Assert.True(plain.Succeeded, plain.Error?.Message);
        Assert.Equal(StewardRules.DefaultCourse, plain.Simulation!.World!.StewardCourse);
        Assert.Empty(plain.Simulation.World.PinnedLimits);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData("an unknown course")]
    [InlineData("an unknown limit")]
    [InlineData("limits out of order")]
    [InlineData("a building that is gone")]
    [InlineData("indices without generations")]
    public void ADamagedStewardIsRejected(string damage)
    {
        byte[] bytes = Edit(SaveGame.ToBytes(Played(), new SaveWriteOptions(Indented: true)), body =>
        {
            JsonObject steward = body["settlement"]!["steward"]!.AsObject();
            switch (damage)
            {
                case "an unknown course": steward["course"] = "panic"; break;
                case "an unknown limit": steward["limits"]!.AsArray().Add("dragons"); break;
                case "limits out of order": steward["limits"] = new JsonArray("food", "wood"); break;
                case "a building that is gone": steward["buildingIndices"]![0] = 9999; break;
                case "indices without generations": steward["buildingGenerations"] = new JsonArray(); break;
                default: throw new ArgumentOutOfRangeException(nameof(damage));
            }
        });

        Assert.False(SaveGame.Read(bytes, _trades.Value).Succeeded, damage);
    }

    // A settlement with laborers and a sawmill under «Строить», wood and stone pinned by hand, the sawmill pinned, a few hours played.
    private static Simulation Played()
    {
        (Simulation sim, EntityId storage) = NewTradeSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 30);
        for (int i = 0; i < 6; i++)
        {
            Spawn(sim, Laborer);
        }

        sim.Enqueue(new SetStockLimitCommand("stone", 60));
        sim.Enqueue(new SetStockLimitCommand("food", 6));
        sim.Enqueue(new PinCommand(string.Empty, sawmill, On: true));
        sim.Enqueue(new SetStewardCourseCommand("build"));
        Residents.ResidentTestWorld.StepTo(sim, sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour) + (3 * (sim.Calendar.TicksPerDay / 24)) + 7);
        Assert.Equal(sim.Content.Steward.IndexOf("build"), sim.World!.StewardCourse);
        return sim;
    }

    private static (Simulation Sim, EntityId Storage) NewTradeSettlement()
    {
        Simulation sim = Simulation.CreateNewGame(_trades.Value, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal), null, SharedMap);
        Build(sim, "campfire");
        return (sim, Build(sim, "storage"));
    }

    private static void Course(Simulation sim, string course)
    {
        sim.Enqueue(new SetStewardCourseCommand(course));
        sim.Step();
        Assert.Equal(sim.Content.Steward.IndexOf(course), sim.World!.StewardCourse);
    }

    private static int Limit(Simulation sim, string id) => sim.Content.Labor.LimitIndexOf(id);

    private static DefId DefOf(Simulation sim, string id)
    {
        Assert.True(sim.Content.TryGetId(id, out DefId def));
        return def;
    }

    // The first tick of the next game hour.
    private static long NextHour(Simulation sim)
    {
        long ticksPerHour = sim.Calendar.TicksPerDay / 24;
        long start = sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour);
        return start + ticksPerHour;
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
