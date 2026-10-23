using System.Diagnostics;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// NFR-02 for the fight (slice C2, ADR 0014 "Бюджет производительности"): a brawl of 100 fighters, 50 guards against 50 orc
/// warriors and archers, keeps the average tick of the whole simulation within 2 ms. Excluded with
/// <c>--filter "Category!=Benchmark"</c>; the numbers of the budget are for Release.
/// </summary>
public sealed class CombatBenchmarkTests(ITestOutputHelper output)
{
    private const int Ticks = 400;
    private const int PerSide = 50;
    private const double MaxAverageMilliseconds = 2.0;

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Category", "Benchmark")]
    public void AHundredFightersBrawlWithinTwoMillisecondsATick()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(1, 256));
        GameWorld world = sim.World!;
        Position heroAt = sim.Positions.Get(world.HeroEntity);
        (int cx, int cy) = (heroAt.TileX, heroAt.TileY);
        for (int i = 0; i < PerSide; i++)
        {
            (int gx, int gy) = PassableNear(sim, cx - 6 + (i % 5), cy - 5 + (i / 5));
            Spawn(sim, "unit_guard", FactionIds.Player, gx, gy);
            (int ox, int oy) = PassableNear(sim, cx + 6 - (i % 5), cy - 5 + (i / 5));
            Spawn(sim, i % 4 == 3 ? "orc_archer" : "orc_warrior", Orc, ox, oy);
        }

        sim.Step(); // the connectivity map and the first targets
        double total = 0;
        double worst = 0;
        for (int i = 0; i < Ticks; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            total += elapsed;
            worst = Math.Max(worst, elapsed);
        }

        int dead = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled);
        int alive = world.Combatants.Count - 1;
        double average = total / Ticks;
        output.WriteLine($"{PerSide * 2} fighters, {Ticks} ticks: average {average:F3} ms, worst {worst:F2} ms; {dead} killed, {alive} still standing, "
            + $"{world.Combat.NextProjectileId - 1} arrows shot");
        Assert.True(dead >= PerSide / 2, $"The brawl should kill many fighters ({dead}).");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
    }
}
