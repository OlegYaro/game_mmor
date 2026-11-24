using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim.Strategies;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Scenario 10 of 03_combat_design §12 «Враг растёт сам» (iteration 2, Б16, 05_progression P12; wave 4a, stream 4a-4): a game without an own
/// campaign, 60 days — the ram is learned in a war camp by day 40 on at least 3 of 4 seeds; with the player's gate of the second level seen
/// the ram comes earlier than with the gate of the first level. Category <c>Simulation</c> for the bot's runs: run with
/// <c>tools/test.sh --filter FullyQualifiedName~EnemyGrowthScenarioTests</c>.
/// </summary>
public sealed class EnemyGrowthScenarioTests(ITestOutputHelper output)
{
    /// <summary>Days of the runs: the plan says 60, the ram is asked for by day 40, so five days past it are enough (a run costs about a minute a ten days).</summary>
    private const int Days = 45;

    /// <summary>03 §12 сценарий 10: the ram is learned by this day.</summary>
    private const int RamByDay = 40;

    /// <summary>03 §12 сценарий 10: on at least this many of the seeds.</summary>
    private const int MinSeeds = 3;

    private static readonly ulong[] _seeds = [1001, 2002, 3003, 4004];

    private sealed record GrowthLog(long WarCampDay, long RamDay);

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Category", "Simulation")]
    public void TheOrcsLearnTheRamInAWarCampByDayFortyWithoutAnyCampaignOfTheirEnemy()
    {
        StrategyEntry entry = StrategyCatalog.All.Single(e => e.Name == "captives_keep");
        var logs = new GrowthLog[_seeds.Length];
        Parallel.For(0, _seeds.Length, i =>
        {
            long warCamp = -1;
            long ram = -1;
            StrategyRunner.Run(entry, _seeds[i], 512, Difficulty.Normal, Days, bot =>
            {
                RaceDef orc = FactionIds.RaceOf(bot.Content, Orc);
                foreach (SettlementRecord s in bot.World.Factions.Settlements.Where(s => s.Faction == Orc && s.State != SettlementState.Destroyed))
                {
                    warCamp = warCamp < 0 && s.Level >= 1 ? bot.Day : warCamp;
                    ram = ram < 0 && s.Level >= 1 && CampGrowth.Knows(bot.Sim, s.Id, orc, s.Level, "siege_ram") ? bot.Day : ram;
                }
            });
            logs[i] = new GrowthLog(warCamp, ram);
        });

        for (int i = 0; i < _seeds.Length; i++)
        {
            output.WriteLine($"seed {_seeds[i]}: a war camp on day {logs[i].WarCampDay}, the ram learned on day {logs[i].RamDay}");
        }

        int inTime = logs.Count(l => l.RamDay is >= 0 and <= RamByDay);
        Assert.True(inTime >= MinSeeds, $"the ram is learned by day {RamByDay} on {inTime} of {_seeds.Length} seeds, the plan wants {MinSeeds}");
    }

    // The orcs have seen four archers on the wall (the mantlet weighs twice the ram) and a gate of level `gate`; the day the war camp learns the ram.
    private static long RamDayWith(int gate)
    {
        Simulation sim = NewSmallGame();
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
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
        Assert.InRange(second, 1, RamByDay);
        Assert.True(second < first, $"the gate II did not hasten the ram: day {second} against day {first}");
    }
}
