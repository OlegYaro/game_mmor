using System.Diagnostics;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// NFR-02 for the raid (slice C3, ADR 0014 "Бюджет производительности"): a raid of 40 orcs (the most a party takes)
/// enters the real 512² map, walks to a town of 8 villagers and 12 guards in the alarm and fights; the average tick of the
/// whole simulation from the arrival on stays within 2 ms, the tick of the arrival (40 fighters appear) and the worst tick
/// are reported. Excluded with <c>--filter "Category!=Benchmark"</c>; the budget is for Release.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class RaidBenchmarkTests(ITestOutputHelper output)
{
    private const int Ticks = 1500;
    private const double MaxAverageMilliseconds = 2.0;
    private const double MaxWorstMilliseconds = 30.0;

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Benchmark")]
    public void ARaidOfFortyOrcsKeepsTheTickWithinBudget()
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 200);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        for (int i = 0; i < 8; i++)
        {
            JobTestWorld.Spawn(sim, "farmer");
        }

        for (int i = 0; i < 12; i++)
        {
            JobTestWorld.Spawn(sim, "guard");
        }

        GameWorld world = sim.World!;
        sim.Enqueue(new DevForceRaidCommand("orc", 100_000));
        sim.Step();
        PartyRecord party = RaidTestWorld.Party(sim);
        Assert.Equal(sim.Content.Raids.MaxFighters, Raids.RaidParty.CountOf(party.Composition));
        FactionTestWorld.StepTo(sim, party.ArriveTick - 1);

        double total = 0;
        double worst = 0;
        double arrival = 0;
        int ticks = 0;
        string worstAt = string.Empty;
        for (int i = 0; i < Ticks && world.Factions.Parties.Count > 0 && world.Factions.Parties[0].State != PartyState.Returning; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            arrival = i == 0 ? elapsed : arrival;
            total += elapsed;
            if (elapsed > worst)
            {
                worst = elapsed;
                worstAt = $"tick {i} ({(world.Factions.Parties.Count > 0 ? world.Factions.Parties[0].State : PartyState.Returning)})";
            }

            ticks++;
        }

        double average = total / ticks;
        int killed = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled);
        int fallen = world.CombatEvents.Count(e => e.Kind == CombatEventKind.ResidentKilled);
        output.WriteLine($"40 orcs vs 12 guards, {ticks} ticks from the arrival: average {average:F3} ms, arrival tick {arrival:F2} ms, worst {worst:F2} ms at {worstAt}; "
            + $"{killed} orcs and {fallen} residents killed, {world.CombatEvents.Count(e => e.Kind == CombatEventKind.LootTaken)} stacks taken");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
        Assert.InRange(worst, 0.0, MaxWorstMilliseconds);
    }
}
