using System.Diagnostics;
using Core.Combat;
using Core.Sim;
using Core.Tests.Jobs;

namespace Core.Tests.War;

/// <summary>
/// NFR-02 for the siege (slice C4, ADR 0014 «Бюджет производительности», siege-walls.md «Производительность»): 60 defenders
/// against 60 raiders at a palisade with a gate and 4 ladders on a 512² map keep the average tick within 4 ms and the
/// 99th percentile within 8 ms in Release (Debug only gets a sanity bound). Excluded with <c>--filter "Category!=Benchmark"</c>.
/// </summary>
public sealed class SiegeBenchmarkTests(ITestOutputHelper output)
{
    private const int Ticks = 1500;

#if DEBUG
    private const double MaxAverageMilliseconds = 12.0;
    private const double MaxP99Milliseconds = 40.0;
#else
    private const double MaxAverageMilliseconds = 4.0;
    private const double MaxP99Milliseconds = 8.0;
#endif

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Benchmark")]
    public void SixtyAgainstSixtyAtAPalisadeKeepTheTickBudget()
    {
        Simulation sim = Simulation.CreateNewGame(JobTestWorld.Quiet, new NewGameOptions(0x51E6E, 512));
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "campfire");
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "storage"); // the archers' arrows (wave 3, К10)
        SiegeTestWorld.SendHeroAway(sim);
        var assault = new SiegeAssault(Fortification.Palisade, raidScale: 6, defenderScale: 5, sim: sim, maxLadders: 4);
        Assert.Equal(60, assault.Defenders.Count);
        Assert.Equal(60, assault.Raiders.Count);

        assault.Step(); // the grids, the connectivity and the first targets
        double[] ticks = new double[Ticks];
        int laddersUp = 0;
        for (int i = 0; i < Ticks; i++)
        {
            long start = Stopwatch.GetTimestamp();
            assault.Step();
            ticks[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            laddersUp = Math.Max(laddersUp, sim.World!.Ladders.Values.ToArray().Count(l => l.State == Core.Siege.LadderState.Up));
        }

        double average = ticks.Average();
        double p99 = ticks.Order().ElementAt((Ticks * 99 / 100) - 1);
        int killed = sim.World!.CombatEvents.Count(e => e.Kind is CombatEventKind.EnemyKilled or CombatEventKind.ResidentKilled);
        output.WriteLine($"60 v 60 at a palisade, {Ticks} ticks: average {average:F3} ms, p99 {p99:F2} ms, worst {ticks.Max():F2} ms; "
            + $"ladders up {laddersUp}, {sim.World.Combat.NextProjectileId - 1} arrows, last events {killed} deaths");
        Assert.True(laddersUp >= 1, "the raid sets up ladders");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
        Assert.InRange(p99, 0.0, MaxP99Milliseconds);
    }
}
