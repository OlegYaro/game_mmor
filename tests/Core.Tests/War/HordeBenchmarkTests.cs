using System.Diagnostics;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.Tests.Sim.Strategies;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// NFR-02 for the final (wave 4b, Г7, 06_plan 4b-5 «бенчмарк Орды 80 на 80 на 2048»): the Great Horde of 80 orcs (its own cap) marches on a
/// town of 80 defenders (60 guards and 20 archers) and 8 villagers on the real 2048² map and fights; the average tick of the whole simulation
/// from the arrival on stays within <see cref="MaxAverageMilliseconds"/>, the arrival tick (80 fighters appear) and the worst tick are reported.
/// Excluded with <c>--filter "Category!=Benchmark"</c>; the budget is for Release.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class HordeBenchmarkTests(ITestOutputHelper output)
{
    private const int Size = 2048;
    private const ulong Seed = 1001;
    private const int Ticks = 2500;

    // The budgets of the raid of 40 (RaidBenchmarkTests); measured on 24.11.2026 (Release): average 0.54 ms, arrival tick 11.7 ms.
    private const double MaxAverageMilliseconds = 2.0;
    private const double MaxWorstMilliseconds = 30.0;

    // The real data with the Horde from day 0 and a day of warning (the rest as in data/).
    private static readonly Lazy<ContentCatalog> _content = new(() => SimTestData.WithFiles(
        ("balance/chief.json", json => json.Replace("\"minDay\": 45, \"warnDays\": 5,", "\"minDay\": 0, \"warnDays\": 1,", StringComparison.Ordinal))));

    [Fact]
    [Trait("Req", "NFR-02")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Category", "Benchmark")]
    public void TheHordeOfEightyAgainstEightyKeepsTheTickWithinBudgetOnTheBiggestMap()
    {
        ContentCatalog content = _content.Value;
        Simulation sim = Buildings.BuildingTestWorld.WithoutAutoWants(
            Simulation.CreateNewGame(content, new NewGameOptions(Seed, Size, Difficulty.Normal), null, StrategyRunner.Map(Seed, Size)));
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 400);
        JobTestWorld.Fill(sim, storage, "wood", 200);
        for (int i = 0; i < 8; i++)
        {
            JobTestWorld.Spawn(sim, "farmer");
        }

        for (int i = 0; i < 60; i++)
        {
            JobTestWorld.Spawn(sim, "guard");
        }

        for (int i = 0; i < 20; i++)
        {
            JobTestWorld.Spawn(sim, "archer");
        }

        sim.Step(); // the faction table sets up in the first tick
        GameWorld world = sim.World!;
        byte orc = FactionTestWorld.Orc;
        RaceDef race = FactionIds.RaceOf(content, orc);
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int at = settlements.FindIndex(s => s.Faction == orc);
        Assert.True(at >= 0, "the real map of the seed has an orc camp");
        settlements[at] = settlements[at] with { Level = race.SettlementLevels.Count - 1, Garrison = 20_000, Might = race.SettlementLevels[^1].Might };
        Assert.True(content.TryGetId(content.Factions.DebugReason, out DefId debug));
        int now = RelationRules.Get(sim, FactionIds.Player, orc);
        if (now != -80)
        {
            Assert.True(RelationRules.Add(sim, FactionIds.Player, orc, debug, 0, -80 - now));
        }
        world.Factions.GraceUntilTick = 0;
        int state = world.Factions.StatesList.FindIndex(s => s.Faction == orc);
        world.Factions.StatesList[state] = world.Factions.StatesList[state] with { CooldownUntilTick = 0 };

        HordeState horde = world.Factions.Horde;
        int limit = sim.Calendar.TicksPerDay * 3;
        for (int i = 0; i < limit && horde.Stage != HordeStage.Marching; i++)
        {
            sim.Step();
        }

        Assert.Equal(HordeStage.Marching, horde.Stage);
        PartyRecord party = world.Factions.Parties.Single(p => p.Id == horde.Party);
        Assert.Equal(content.Chief.Horde!.Cap, Raids.RaidParty.CountOf(party.Composition));
        FactionTestWorld.StepTo(sim, party.ArriveTick - 1);

        double total = 0;
        double worst = 0;
        double arrival = 0;
        int ticks = 0;
        string worstAt = string.Empty;
        for (int i = 0; i < Ticks && world.Factions.Parties.Any(p => p.Id == horde.Party && p.State != PartyState.Returning); i++)
        {
            long start = Stopwatch.GetTimestamp();
            sim.Step();
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            arrival = i == 0 ? elapsed : arrival;
            total += elapsed;
            if (elapsed > worst)
            {
                worst = elapsed;
                worstAt = $"tick {i}";
            }

            ticks++;
        }

        double average = total / Math.Max(1, ticks);
        int killed = world.CombatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled);
        int fallen = world.CombatEvents.Count(e => e.Kind == CombatEventKind.ResidentKilled);
        output.WriteLine($"Horde of {content.Chief.Horde.Cap} vs 80 defenders on {Size}², {ticks} ticks from the arrival: average {average:F3} ms, arrival tick {arrival:F2} ms, "
            + $"worst {worst:F2} ms at {worstAt}; {killed} orcs and {fallen} residents killed");
        Assert.True(ticks > 0, "the Horde came and fought");
        Assert.InRange(average, 0.0, MaxAverageMilliseconds);
        Assert.InRange(worst, 0.0, MaxWorstMilliseconds);
    }
}
