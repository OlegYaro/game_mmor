using System.Diagnostics;
using Core.Combat;
using Core.Sim;
using Core.Tests.Jobs;

namespace Core.Tests.War;

/// <summary>
/// NFR-02 for the siege (slice C4, ADR 0014 «Бюджет производительности», siege-walls.md «Производительность»): 60 defenders
/// against 60 raiders at a palisade with a gate and 4 ladders on a 512² map keep the average tick within 4 ms and the
/// 99th percentile within 8 ms in Release (Debug only gets a sanity bound). Excluded with <c>--filter "Category!=Benchmark"</c>.
/// Runs alone, after the parallel tests (<see cref="TickBudgetBenchmarkGroup"/>).
/// </summary>
[Collection(TickBudgetBenchmarkGroup.Name)]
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

    /// <summary>
    /// М13 of 06_siege_research §7.3 (wave 5b-1): 40 raiders with 4 rams and ladders against 36 defenders, a cauldron over the gate and
    /// the active defense (sorties against the rams) keep the same budget.
    /// </summary>
    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Benchmark")]
    public void FortyAgainstFortyWithRamsAndACauldronKeepTheTickBudget()
    {
        Simulation sim = Simulation.CreateNewGame(JobTestWorld.Quiet, new NewGameOptions(0x5B1, 512));
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "campfire");
        Core.Tests.Buildings.BuildingTestWorld.Build(sim, "storage");
        SiegeTestWorld.SendHeroAway(sim);
        var assault = new SiegeAssault(Fortification.Palisade, raidScale: 4, defenderScale: 3, sim: sim, maxLadders: 4, rams: 4, cauldron: true, active: true);
        Assert.Equal(40, assault.Raiders.Count);
        Assert.Equal(4, assault.Rams.Count);

        assault.Step();
        double[] ticks = new double[Ticks];
        int maxProjectiles = 0;
        for (int i = 0; i < Ticks; i++)
        {
            long start = Stopwatch.GetTimestamp();
            assault.Step();
            ticks[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            maxProjectiles = Math.Max(maxProjectiles, sim.World!.Combat.Projectiles.Count);
        }

        double average = ticks.Average();
        double p99 = ticks.Order().ElementAt((Ticks * 99 / 100) - 1);
        int pours = sim.World!.CombatEvents.Count(e => e.Kind == CombatEventKind.OilPoured);
        output.WriteLine($"40 v 36 with 4 rams and a cauldron, {Ticks} ticks: average {average:F3} ms, p99 {p99:F2} ms, worst {ticks.Max():F2} ms; "
            + $"most projectiles in flight {maxProjectiles}, last events {pours} pours");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
        Assert.InRange(p99, 0.0, MaxP99Milliseconds);
    }

    /// <summary>
    /// Scenario 13 of 03_combat_design §12 (ядро 3a, поток 3a-4): a raid of 40 led by the commander of the assault — fronts, roles, ladders,
    /// a look every <c>assault.json evaluateTicks</c>, the closed-gate paths and the jumps — against 40 guards of a walled town keeps the
    /// 99th percentile of the tick within 8 ms in Release, from the raid's arrival to its end. (The squads of 03 §12 come in wave 3b.)
    /// </summary>
    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Benchmark")]
    public void FortyAgainstFortyLedByTheCommanderKeepTheTickBudget()
    {
        (Simulation sim, GameWorld world, _, _, _) = AssaultCommanderTests.WalledTown(guards: 40, r: 8);
        RaidTestWorld.ForceRaid(sim, 1200);
        Core.Factions.PartyRecord party = RaidTestWorld.Party(sim);
        RaidTestWorld.StepUntil(sim, Core.Factions.PartyState.Engaged);
        int raiders = RaidTestWorld.Members(sim, party).Count;
        int guards = world.Combatants.Values.ToArray().Count(c => c.Faction == Core.Factions.FactionIds.Player && c.Hp > 0);
        Assert.True(raiders >= 40 && guards >= 40, $"{raiders} raiders against {guards} defenders");

        var ticks = new List<double>();
        int looks = 0;
        long review = -1;
        for (int i = 0; i < Ticks && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == Core.Factions.PartyState.Engaged); i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            ticks.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            long now = world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id)?.Assault?.ReviewTick ?? review;
            looks += now != review ? 1 : 0;
            review = now;
        }

        double average = ticks.Average();
        double p99 = ticks.Order().ElementAt((ticks.Count * 99 / 100) - 1);
        output.WriteLine($"{raiders} raiders led by the commander v {guards} guards, {ticks.Count} ticks: average {average:F3} ms, p99 {p99:F2} ms, "
            + $"worst {ticks.Max():F2} ms; the commander looked {looks} times");
        Assert.True(ticks.Count >= 100 && looks >= 2, "the commander led the raid for a while");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
        Assert.InRange(p99, 0.0, MaxP99Milliseconds);
    }
}

/// <summary>
/// Non-parallel collection of the war's tick-percentile benchmarks (the sieges, the campaign): the 99th percentile of a few hundred
/// ticks is the 4th to 15th worst tick, and the other benchmarks of the category (the 2048² worlds, the horde, the residents)
/// running beside it stall it with their collections and their threads — 9 to 11 ms where it measures 2 to 3 ms alone (night 25.11).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TickBudgetBenchmarkGroup
{
    public const string Name = "Tick budget benchmarks";
}
