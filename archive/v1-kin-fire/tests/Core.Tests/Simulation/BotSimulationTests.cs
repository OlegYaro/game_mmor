using System.Globalization;
using Core.Tests.Replay;

namespace Core.Tests.Sim;

/// <summary>
/// The bot simulation (docs/research/economy-six-chains.md, FR-ECO-01, FR-ECO-06, FR-ECO-10, FR-NPC-06, NFR-04): the
/// scenario <c>bot_scenario.json</c> with 5, 12 and 40 residents runs 100 game days without orders, and with 12 residents
/// once more with the building orders of its <c>build</c> section (<see cref="BotBuildDemand"/>: wood and stone are
/// spent, so felling, planting, saplings growing and roads go on over the whole run), once more with the workshops of its
/// <c>craft</c> section (<see cref="BotCraftDemand"/>) and once more with the chains of its <c>chains</c> section
/// (<see cref="BotChainsDemand"/>); the daily metrics must match the golden
/// CSV (<c>UPDATE_GOLDEN=1</c> rewrites it), a second run in the same process gives the same CSV, and the invariants
/// hold every day (<see cref="BotSimulation.CheckInvariants"/>). The runs take seconds, so the full hundred days are the
/// regular run (no shorter CI variant is needed). Category <c>Simulation</c>: excluded from the coverage run, run on its
/// own (<c>tools/test.sh --filter Category=Simulation</c>).
/// </summary>
public sealed class BotSimulationTests(ITestOutputHelper output)
{
    public static TheoryData<int> Sizes => [.. BotScenario.Load().Residents];

    public static TheoryData<int> BuildSizes => [.. BotScenario.Load().Build!.Residents];

    public static TheoryData<int> CraftSizes => [.. BotScenario.Load().Craft!.Residents];

    public static TheoryData<int> ChainSizes => [.. BotScenario.Load().Chains!.Residents];

    public static TheoryData<int> RaidSizes => [.. BotScenario.Load().Raid!.Residents];

    [Theory]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "NFR-04")]
    [MemberData(nameof(Sizes))]
    public void TheSettlementRunsOnItsOwnAndMatchesItsGolden(int residents)
    {
        BotScenario scenario = BotScenario.Load();
        RunAndCompare(scenario, residents, check: NobodyGoesHungry);
    }

    // 27.10.2026 (about 6 residents per farmer, fields for farmers only): with its fields and farmers the settlement never
    // runs out of food and nobody leaves hungry on any of the hundred days.
    private static void NobodyGoesHungry(BotRun run)
    {
        Assert.All(run.Days, d => Assert.Equal(0, d.ZeroFoodDays));
        Assert.All(run.Days, d => Assert.Equal(0, d.Departures));
    }

    [Theory]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-ECO-10")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-WORLD-04")]
    [Trait("Req", "FR-WORLD-15")]
    [Trait("Req", "NFR-04")]
    [MemberData(nameof(BuildSizes))]
    public void TheSettlementWithABuildingDemandKeepsGatheringAndMatchesItsGolden(int residents)
    {
        BotScenario scenario = BotScenario.Load();
        BotRun run = RunAndCompare(scenario, residents, scenario.Build);

        // The demand lasts: the last third of the run still spends, fells and plants, and saplings grow into trees.
        IReadOnlyList<BotDay> late = [.. run.Days.Skip(run.Days.Count * 2 / 3)];
        Assert.True(late.Sum(d => d.SpentWood) > 0 && late.Sum(d => d.SpentStone) > 0, "Nothing was spent late in the run.");
        Assert.True(late.Sum(d => d.GatheredWood) > 0 && late.Sum(d => d.GatheredStone) > 0, "Nothing was gathered late in the run.");
        Assert.True(run.Days.Sum(d => d.GrownSaplings) > 0, "No sapling grew into a tree.");
        Assert.True(late.Max(d => d.Saplings) > 0, "Nothing was planted late in the run.");
    }

    /// <summary>
    /// The workshop variant (M3b, FR-ECO-02): a sawmill and a stonecutter turn wood and stone into boards and blocks every day
    /// until the products reach their stock limits (wave 1b, CTRL-022; step 2 wave 2.3в: the hold "hold N" is the workshops'
    /// only order; nothing is made that no storage takes);
    /// every item is accounted for every day (consumed inputs, produced outputs, <see cref="BotSimulation.CheckInvariants"/>).
    /// </summary>
    [Theory]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "NFR-04")]
    [MemberData(nameof(CraftSizes))]
    public void TheSettlementWithBusyWorkshopsMakesBoardsAndBlocksAndMatchesItsGolden(int residents)
    {
        BotScenario scenario = BotScenario.Load();
        BotRun run = RunAndCompare(scenario, residents, craft: scenario.Craft);

        // Wave 1b (CTRL-022): the workshops run until the products reach their "hold N" (nothing consumes them here), then they
        // pause; until then the sawmill makes boards every day.
        Core.Content.LaborBalanceDef labor = SimTestData.Real.Labor;
        int lumberHold = labor.StockLimits[labor.LimitIndexOf("lumber")].Hold;
        int blockHold = labor.StockLimits[labor.LimitIndexOf("stone_block")].Hold;
        int carry = SimTestData.Real.Economy.CarryCapacity;
        long boards = run.Days.Sum(d => d.MadeLumber);
        long blocks = run.Days.Sum(d => d.MadeStoneBlocks);
        Assert.InRange(boards, lumberHold, lumberHold + carry);
        Assert.InRange(blocks, blockHold, blockHold + carry);
        int reached = -1;
        long made = 0;
        for (int day = 0; day < run.Days.Count && reached < 0; day++)
        {
            made += run.Days[day].MadeLumber;
            reached = made >= lumberHold ? day : -1;
        }

        Assert.True(reached > 0, "The boards never reached their hold.");
        Assert.All(run.Days.Take(reached + 1), d => Assert.True(d.MadeLumber > 0, $"Day {d.Day}: the sawmill made nothing below its hold."));
        Assert.All(run.Days.Skip(reached + 1), d => Assert.Equal(0, d.MadeLumber));
    }

    /// <summary>
    /// The chains variant (M3b, FR-ECO-02; the leather and cloth chains left the MVP on 22.10.2026, P-42): a wheat field, a
    /// mine on the ore vein next to the start and the mill, bakery, smelter and forge, kept busy with orders, make flour,
    /// bread, ingots and swords (the smelter burns wood since coal left on 24.10.2026, P-74; coal is no longer handed in);
    /// every item is accounted for every day.
    /// </summary>
    [Theory]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "NFR-04")]
    [MemberData(nameof(ChainSizes))]
    public void TheSettlementWithTheChainsMakesEveryProductAndMatchesItsGolden(int residents)
    {
        BotScenario scenario = BotScenario.Load();
        BotRun run = RunAndCompare(scenario, residents, chains: scenario.Chains);

        Assert.True(run.Days.Sum(d => d.HarvestedWheat) > 0, "No wheat was harvested.");
        Assert.True(run.Days.Sum(d => d.MinedOre) > 0, "The mine yielded no ore.");
        foreach ((string product, Func<BotDay, long> made) in new (string, Func<BotDay, long>)[]
        {
            ("flour", d => d.MadeFlour), ("bread", d => d.MadeBread), ("ingot", d => d.MadeIngot), ("sword", d => d.MadeSword),
        })
        {
            Assert.True(run.Days.Sum(made) > 0, $"No {product} was made.");
        }

        // Eras (FR-TECH-03): the town hall that replaced the campfire made the settlement a village, and nobody went
        // hungry on any of the hundred days.
        Assert.NotNull(run.Era);
        Assert.True(run.Era.Order >= 2, $"The settlement ended in era '{run.Era.Id}', not the second one or later.");
        Assert.All(run.Days, d => Assert.Equal(0, d.ZeroFoodDays));
        Assert.All(run.Days, d => Assert.Equal(0, d.Departures));
    }

    /// <summary>
    /// The raid variant (M4 slice C3, FR-WAR-05, raid-decision.md "Как проверить"): 100 days of the 12-resident settlement on
    /// a 512² map with an orc camp, normal difficulty, relation −80. The first raid comes no earlier than day 10, there are
    /// 8 to 16 raids, two raids are at least two days apart, each warning comes exactly 3 hours before its arrival and the
    /// strength grows with the days. Every item stays accounted for (the stacks the raiders carry off are lost).
    /// </summary>
    [Theory]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    [Trait("Req", "NFR-04")]
    [MemberData(nameof(RaidSizes))]
    public void OrcsRaidTheSettlementOnTheirOwnAndMatchTheGolden(int residents)
    {
        BotScenario scenario = BotScenario.Load();
        RunAndCompare(scenario, residents, raid: scenario.Raid, check: CheckRaids);
    }

    private void CheckRaids(BotRun run)
    {
        foreach (BotRaid r in run.Raids!)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"raid: warned day {r.Warned / 9000.0:F2}, arrived {r.Arrived}, {r.Fighters} fighters, {r.Points} points, ended {r.Ended}, stacks {r.Stacks}, looted {r.Looted}, beaten {r.Beaten}, soldiers {r.SoldiersAtWarning} at the warning, {r.SoldiersAtEnd} left, step {r.Tier}, turned back: {r.Why}"));
        }

        // 24.10.2026 (S8): the economy holds with a garrison that does not work: at least 10 residents on day 100, never a
        // day without food, and soldiers still alive at the end of at least half of the raids.
        BotDay last = run.Days[^1];
        Assert.True(last.Population >= 10, $"Population {last.Population} on day {last.Day}.");
        Assert.Equal(0, last.ZeroFoodDays);
        Assert.All(run.Days, d => Assert.Equal(0, d.Departures)); // nobody leaves hungry (27.10.2026)
        List<BotRaid> ended = [.. run.Raids!.Where(r => r.Ended >= 0)];
        Assert.True(2 * ended.Count(r => r.SoldiersAtEnd > 0) >= ended.Count,
            $"Soldiers were alive at the end of {ended.Count(r => r.SoldiersAtEnd > 0)} of {ended.Count} raids.");

        // A raid announced in the last hours of the run that has not arrived yet does not count.
        List<BotRaid> raids = [.. run.Raids!.Where(r => r.Arrived >= 0)];
        int ticksPerDay = Core.Tests.Factions.FactionTestWorld.TicksPerDay;
        long warning = SimTestData.Real.Raids.WarningTicks;
        Assert.InRange(raids.Count, 8, 16);
        Assert.True(raids[0].Arrived >= 10L * ticksPerDay, $"The first raid arrived on tick {raids[0].Arrived}, before day 10.");
        Assert.All(raids, r => Assert.Equal(warning, r.Arrived - r.Warned));
        Assert.All(raids.Take(raids.Count - 1), r => Assert.True(r.Ended > r.Arrived, "A raid never ended."));
        // The raiders reach the storages (wave 2: the guards chase the thieves, so what they take may come back — MOT-021).
        Assert.Contains(raids, r => r.Looted > 0);
        for (int i = 1; i < raids.Count; i++)
        {
            Assert.True(raids[i].Arrived - raids[i - 1].Arrived >= 2L * ticksPerDay,
                $"Raids {i - 1} and {i} arrived {raids[i].Arrived - raids[i - 1].Arrived} ticks apart, less than two days.");
        }

        Assert.True(raids[^1].Points > raids[0].Points, "The raids did not grow stronger.");
    }

    /// <summary>The same settlement on the peaceful difficulty: no raid in 100 days (raid-decision.md).</summary>
    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-WAR-05")]
    public void OnThePeacefulDifficultyNobodyRaids()
    {
        BotScenario scenario = BotScenario.Load();
        BotRaidDemand peaceful = scenario.Raid! with { Difficulty = Core.Sim.Difficulty.Peaceful };
        BotRun run = BotSimulation.Run(scenario, peaceful.Residents[0], scenario.Days, raid: peaceful);
        Assert.Empty(run.Raids!);
    }

    private BotRun RunAndCompare(BotScenario scenario, int residents, BotBuildDemand? build = null, BotCraftDemand? craft = null, BotChainsDemand? chains = null,
        BotRaidDemand? raid = null, Action<BotRun>? check = null)
    {
        BotRun run = BotSimulation.Run(scenario, residents, scenario.Days, build, craft, chains, raid);
        Report(residents, scenario.Days, run);
        check?.Invoke(run); // the run's own checks first: a changed golden still shows what changed
        string name = BotScenario.CsvName(residents,
            build is not null ? "build" : craft is not null ? "craft" : chains is not null ? "chains" : raid is not null ? "raid" : null);
        if (GoldenFiles.Updating)
        {
            GoldenFiles.WriteText(name, run.Csv);
        }

        BotRun again = BotSimulation.Run(scenario, residents, scenario.Days, build, craft, chains, raid);
        Assert.Equal(run.Csv, again.Csv);
        Assert.Equal(scenario.Days, run.Days.Count);
        Assert.Equal(GoldenFiles.ReadText(name), run.Csv);
        return run;
    }

    private void Report(int residents, int days, BotRun run)
    {
        BotDay last = run.Days[^1];
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{residents} residents, {days} days: {run.Seconds:F1} s, setup {run.SetupTicks} ticks; at the end population {last.Population}, food {last.Food}, "
            + $"days with a shortage {last.ZeroFoodDays}, gold {last.Gold}, wood {last.Wood}, stone {last.Stone}, trails {last.Trails}, roads {last.Roads}"));
        output.WriteLine(run.Csv);
    }
}
