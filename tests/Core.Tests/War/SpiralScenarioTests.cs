using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// Scenario 9 of 03_combat_design §12 «без спирали» (iteration 2, 06_plan 3b-4), its part «проигрывает оборону»: the town played by
/// design loses its defence on day <see cref="LossDay"/> — every soldier is gone (killed) and a raid of the formula's points comes at
/// once — and still has at least <see cref="MinResidentsPermille"/> ‰ of the residents of the same run without the loss by day
/// <see cref="Days"/>. The other parts (a lost campaign, the raid's growth capped by <c>mightGrowthCapPerDay</c>) need what the data
/// does not have yet: <c>docs/iteration2/_blockers.md</c> W3B4. Category <c>Simulation</c>: run with
/// <c>tools/test.sh --filter FullyQualifiedName~SpiralScenarioTests</c>.
/// </summary>
public sealed class SpiralScenarioTests(ITestOutputHelper output)
{
    /// <summary>The day the defence is lost (03 §12: the 25th).</summary>
    private const int LossDay = 25;

    /// <summary>The day the towns are compared (03 §12: the 40th).</summary>
    private const int Days = 40;

    /// <summary>03 §12: «жителей ≥ 85 % от прогона без поражения».</summary>
    private const int MinResidentsPermille = 850;

    private static readonly ulong[] _seeds = [1001, 2002];

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Category", "Simulation")]
    public void ALostDefenceOnDay25LeavesTheTownMostOfItsResidentsByDay40()
    {
        StrategyEntry design = StrategyCatalog.All.Single(e => e.Name == "design");
        var control = new AuditRun[_seeds.Length];
        var lost = new AuditRun[_seeds.Length];
        var removed = new int[_seeds.Length];
        Parallel.For(0, 2 * _seeds.Length, k =>
        {
            int i = k / 2;
            if (k % 2 == 0)
            {
                control[i] = StrategyRunner.Run(design, _seeds[i], 512, Difficulty.Normal, Days);
                return;
            }

            bool done = false;
            lost[i] = StrategyRunner.Run(design, _seeds[i], 512, Difficulty.Normal, Days, bot =>
            {
                if (!done && bot.Day >= LossDay)
                {
                    done = true;
                    removed[i] = LoseTheDefence(bot.Sim);
                }
            });
        });

        for (int i = 0; i < _seeds.Length; i++)
        {
            output.WriteLine($"seed {_seeds[i]}: residents on day {Days} {lost[i].Last.Long("population")} after the lost defence ({removed[i]} soldiers gone on day {LossDay}), "
                + $"{control[i].Last.Long("population")} without; raids after the loss: "
                + string.Join("; ", lost[i].Raids.Where(r => r.Warned >= (long)LossDay * AuditRun.TicksPerDay)
                    .Select(r => $"day {r.Warned / AuditRun.TicksPerDay} {r.Fighters} came, {r.Stacks} stacks, {r.CiviliansKilled} villagers killed")));
        }

        for (int i = 0; i < _seeds.Length; i++)
        {
            Assert.True(removed[i] > 0, $"seed {_seeds[i]}: the town had no soldier to lose on day {LossDay}");
            Assert.True(lost[i].Last.Long("population") * 1000 >= control[i].Last.Long("population") * MinResidentsPermille,
                $"seed {_seeds[i]}: {lost[i].Last.Long("population")} residents after the lost defence against {control[i].Last.Long("population")} without");
        }

        Assert.Empty(lost.SelectMany(r => r.Bugs));
    }

    // Every soldier of the town falls and the orcs raid it at once with the formula's points; the number of soldiers gone.
    private static int LoseTheDefence(Simulation sim)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        var soldiers = new List<EntityId>();
        ReadOnlySpan<EntityId> owners = world.Residents.Entities;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (Core.Jobs.WorkPriorities.IsSoldier(content.Get<ProfessionDef>(residents[i].Profession)))
            {
                soldiers.Add(owners[i]);
            }
        }

        foreach (EntityId soldier in soldiers)
        {
            CombatRules.Damage(sim, soldier, 100_000, EntityId.None);
        }

        sim.Enqueue(new DevForceRaidCommand("orc", 0));
        return soldiers.Count;
    }
}
