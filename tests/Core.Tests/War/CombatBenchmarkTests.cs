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
        var fighters = new List<EntityId>(PerSide * 2);
        for (int i = 0; i < PerSide; i++)
        {
            (int gx, int gy) = PassableNear(sim, cx - 6 + (i % 5), cy - 5 + (i / 5));
            fighters.Add(Spawn(sim, "unit_guard", FactionIds.Player, gx, gy));
            (int ox, int oy) = PassableNear(sim, cx + 6 - (i % 5), cy - 5 + (i / 5));
            fighters.Add(Spawn(sim, i % 4 == 3 ? "orc_archer" : "orc_warrior", Orc, ox, oy));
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

        // Iteration 2 (Б8, wave 3b): squads have morale; a broken squad flees and is cut down by the pursuers, so either side may win the
        // brawl. The load is the fighting of both sides: every fallen fighter counts (EnemyKilled only reports the orcs).
        int orcsKilled = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled);
        int fallen = fighters.Count(f => !world.Combatants.TryGet(f, out Combatant c) || c.Hp <= 0);
        int routs = world.CombatEvents.Count(e => e.Kind == CombatEventKind.SquadRouted);
        double average = total / Ticks;
        output.WriteLine($"{PerSide * 2} fighters, {Ticks} ticks: average {average:F3} ms, worst {worst:F2} ms; {fallen} fell ({orcsKilled} orcs), "
            + $"{fighters.Count - fallen} still standing, {routs} squads routed, {world.Combat.NextProjectileId - 1} arrows shot");
        Assert.True(fallen >= PerSide, $"The brawl should kill many fighters, half of them at least ({fallen}).");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
    }
}
