using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim.Strategies;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Scenario 10 of 03_combat_design §12 «Враг растёт сам» (iteration 2, Б16, 05_progression P12; wave 4a, stream 4a-4), rewritten in step 4,
/// wave 4.4 (CUT-22, A3-01, AX67): the enemy grows by the player's readiness for war, not by the calendar — in a game without an own campaign
/// the camps learn the ram never before the player's town (and its readiness), and soon after it on at least 3 of 4 seeds; with the player's
/// gate of the second level seen the ram comes earlier than with the gate of the first level. Category <c>Simulation</c> for the bot's runs:
/// run with <c>tools/test.sh --filter FullyQualifiedName~EnemyGrowthScenarioTests</c>.
/// </summary>
public sealed class EnemyGrowthScenarioTests(ITestOutputHelper output)
{
    /// <summary>Days of the runs (a run costs about a minute a ten days).</summary>
    private const int Days = 60;

    /// <summary>Step 4, wave 4.4 (AX67): the ram is learned at most this many days after the player's town.</summary>
    private const int RamWithinDaysOfTheTown = 15;

    /// <summary>On at least this many of the seeds whose bot reached the town.</summary>
    private const int MinSeeds = 3;

    /// <summary>Of the era order: the town (camp 1, village 2, town 3, fortress 4).</summary>
    private const int TownOrder = 3;

    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    private sealed record GrowthLog(long TownDay, long WarCampDay, long RamDay, int RamReadiness);

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Category", "Simulation")]
    public void TheOrcsLearnTheRamNeverBeforeThePlayersTownAndSoonAfterIt()
    {
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == "captives_keep");
        var logs = new GrowthLog[_seeds.Length];
        Parallel.For(0, _seeds.Length, i =>
        {
            long town = -1;
            long warCamp = -1;
            long ram = -1;
            int readiness = -1;
            StrategyRunner.Run(entry, _seeds[i], 512, Difficulty.Normal, Days, bot =>
            {
                town = town < 0 && Construction.CurrentEra(bot.Sim).Order >= TownOrder ? bot.Day : town;
                RaceDef orc = FactionIds.RaceOf(bot.Content, Orc);
                foreach (SettlementRecord s in bot.World.Factions.Settlements.Where(s => s.Faction == Orc && s.State != SettlementState.Destroyed))
                {
                    warCamp = warCamp < 0 && s.Level >= 1 ? bot.Day : warCamp;
                    if (ram < 0 && s.Level >= 1 && CampGrowth.Knows(bot.Sim, s.Id, orc, s.Level, "siege_ram"))
                    {
                        ram = bot.Day;
                        readiness = WarReadiness.Of(bot.Sim);
                    }
                }
            });
            logs[i] = new GrowthLog(town, warCamp, ram, readiness);
        });

        for (int i = 0; i < _seeds.Length; i++)
        {
            output.WriteLine($"seed {_seeds[i]}: the town on day {logs[i].TownDay}, a war camp on day {logs[i].WarCampDay}, the ram learned on day {logs[i].RamDay} (readiness {logs[i].RamReadiness})");
        }

        Assert.All(logs, l => Assert.True(l.RamDay < 0 || (l.TownDay >= 0 && l.RamDay >= l.TownDay), $"the ram on day {l.RamDay} before the town (day {l.TownDay})"));
        GrowthLog[] towns = [.. logs.Where(l => l.TownDay >= 0 && l.TownDay + RamWithinDaysOfTheTown <= Days)];
        int inTime = towns.Count(l => l.RamDay >= 0 && l.RamDay <= l.TownDay + RamWithinDaysOfTheTown);
        Assert.True(inTime >= Math.Min(MinSeeds, towns.Length) && towns.Length >= MinSeeds,
            $"the ram is learned within {RamWithinDaysOfTheTown} days of the town on {inTime} of {towns.Length} seeds with a town, the plan wants {MinSeeds}");
    }

    // The orcs have seen four archers on the wall (the mantlet weighs twice the ram) and a gate of level `gate`; the day the war camp learns the ram.
    // Step 4, wave 4.4: without the readiness's gates (the order of the technologies is the point here; the gates have WarReadinessTests).
    private static long RamDayWith(int gate)
    {
        Simulation sim = NewSmallGame(content: Sim.SimTestData.WarReady);
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;
        RaceDef orc = FactionIds.RaceOf(sim.Content, Orc);
        world.Factions.Intel.Set(new IntelRecord(Orc, Building.PlayerSettlement, 0, 10, 10, 4, (byte)gate, 0, 0, false, [], 0, FactionTable.Never));
        for (long day = 1; day <= 60; day++)
        {
            StepTo(sim, day * TicksPerDay);
            SettlementRecord s = world.Factions.Settlements.First(x => x.Id == camp);
            if (CampGrowth.Knows(sim, camp, orc, s.Level, "siege_ram"))
            {
                return day;
            }
        }

        return -1;
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheRamComesEarlierToACampThatHasSeenAGateOfTheSecondLevel()
    {
        long second = RamDayWith(gate: 2);
        long first = RamDayWith(gate: 1);
        output.WriteLine($"the ram learned on day {second} after a gate II seen, on day {first} after a gate I seen (four archers seen in both)");
        Assert.InRange(second, 1, 40);
        Assert.True(second < first, $"the gate II did not hasten the ram: day {second} against day {first}");
    }
}
