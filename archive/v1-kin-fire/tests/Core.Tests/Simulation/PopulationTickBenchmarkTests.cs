using System.Diagnostics;
using System.Globalization;
using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.Sim;

/// <summary>
/// The stand of the 250 residents (concept rework step 3a, wave 3a.0; the criterion of the roadmap: one tick within 8 ms with 250 residents).
/// The bot <c>max_pop</c> (growth only, peaceful) builds a town on a 512 map with the residents' limit raised to <see cref="Target"/> in
/// the in-memory data (data/ itself is untouched); when its own population is below the target the rest is filled with settled-in
/// arrivals (<see cref="SpawnResidentCommand"/>) so the stand always has the target's load. Then the bot goes on and the time of every
/// <see cref="Simulation.Step"/> is measured: average, median, 95th percentile, 99th, worst. The numbers go to the test output.
/// The 8 ms bound of the median is checked only at night (<c>STAND_NIGHT=1</c>, tools/analysis); otherwise a gross bound of 40 ms
/// catches only a collapse. Category <c>Benchmark</c>, excluded from the quick set.
/// </summary>
public sealed class PopulationTickBenchmarkTests(ITestOutputHelper output)
{
    /// <summary>The residents of the stand.</summary>
    public const int Target = 250;

    private const int Size = 512;
    private const ulong Seed = 1001;
    private const int GrowDays = 60;
    private const int MeasuredTicks = 3000;
    private const double NightMedianMilliseconds = 8.0;
    private const double GrossMedianMilliseconds = 40.0;

    [Fact]
    [Trait("Req", "NFR-01")]
    [Trait("Req", "NFR-02")]
    [Trait("Category", "Benchmark")]
    public void ATownOf250ResidentsTicksWithinTheBudget()
    {
        var content = SimTestData.WithFile("balance/economy.json", text => text.Replace("\"maxResidents\": 100", $"\"maxResidents\": {Target}", StringComparison.Ordinal));
        Assert.Equal(Target, content.Economy.MaxResidents);

        Simulation sim = Simulation.CreateNewGame(content, new NewGameOptions(Seed, Size, Difficulty.Peaceful), null, StrategyRunner.Map(Seed, Size));
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == "max_pop");
        var bot = new BotContext(sim, Seed * 1_000_003UL);
        IStrategy strategy = entry.Create();

        long growEnd = (long)GrowDays * sim.Calendar.TicksPerDay;
        int natural = 0;
        long end = long.MaxValue;
        var times = new List<double>(MeasuredTicks);
        while (sim.Tick < end)
        {
            if (sim.Tick % StrategyRunner.HeroTicks == 0)
            {
                bot.UpdateHero();
            }

            if (sim.Tick % StrategyRunner.DecisionTicks == 0)
            {
                bot.BeginDecision();
                strategy.Act(bot);
            }

            if (sim.Tick == growEnd)
            {
                natural = sim.World!.Residents.Count;
                for (int i = natural; i < Target; i++)
                {
                    sim.Enqueue(new SpawnResidentCommand());
                }

                end = sim.Tick + 1 + MeasuredTicks;
            }

            long start = Stopwatch.GetTimestamp();
            sim.Step();
            if (sim.Tick > growEnd + 1)
            {
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }

        GameWorld world = sim.World!;
        double[] sorted = [.. times.Order()];
        double Percentile(double p) => sorted[Math.Min(sorted.Length - 1, (int)(p * sorted.Length))];
        double average = sorted.Average();
        double median = Percentile(0.5);
        string line = string.Create(CultureInfo.InvariantCulture,
            $"stand {Target}: map {Size}, seed {Seed}, max_pop peaceful, {GrowDays} days; residents {world.Residents.Count} (the bot's own {natural}), buildings {world.Buildings.Count}; "
            + $"{sorted.Length} ticks: average {average:F3} ms, median {median:F3} ms, p95 {Percentile(0.95):F3} ms, p99 {Percentile(0.99):F3} ms, worst {sorted[^1]:F2} ms");
        output.WriteLine(line);
        Console.WriteLine(line);

        Assert.True(world.Residents.Count >= Target - 5, $"The stand has {world.Residents.Count} residents, wanted about {Target}.");
        bool night = Environment.GetEnvironmentVariable("STAND_NIGHT") == "1";
        Assert.InRange(median, 0.0, night ? NightMedianMilliseconds : GrossMedianMilliseconds);
    }
}
