using Core.Combat;
using Core.Sim;
using Core.Tests.Sim.Strategies;

namespace Core.Tests.War;

/// <summary>
/// The stands of wave 5b-1 (ADR 0028; 06_siege_research §7.3 М2, М3, М6 in the form of 07_critic_siege С24, С29): the player's own
/// assault on a camp with the same forces and three tactics against three camps. The thresholds are in
/// <see cref="DesignAuditThresholds"/>. Category <c>Simulation</c>: run with <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class SiegeStandTests(ITestOutputHelper output)
{
    /// <summary>Runs per configuration and tactic (the combat stream shifted).</summary>
    private const int Seeds = 6;

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void TheBestTacticDependsOnTheCampAndNoneIsATrap()
    {
        CampConfig[] configs = [CampConfig.Palisade, CampConfig.Fortified, CampConfig.Away];
        AssaultTactic[] tactics = [AssaultTactic.Direct, AssaultTactic.Ladders, AssaultTactic.Combined];
        var wins = new int[configs.Length, tactics.Length];
        var losses = new int[configs.Length, tactics.Length];
        int placed = 0;
        int climbed = 0;
        int ramRuns = 0;
        int ramReached = 0;
        int ramRunsNoCauldron = 0;
        int ramReachedNoCauldron = 0;
        for (int c = 0; c < configs.Length; c++)
        {
            for (int t = 0; t < tactics.Length; t++)
            {
                var outcomes = new List<CampAssaultOutcome>();
                for (int seed = 0; seed < Seeds; seed++)
                {
                    CampAssaultOutcome o = new CampAssault(configs[c], tactics[t], seed).Run();
                    outcomes.Add(o);
                    placed += o.LaddersPlaced;
                    climbed += o.LaddersClimbed;
                    if (tactics[t] != AssaultTactic.Ladders)
                    {
                        ramRuns++;
                        ramReached += o.RamReachedGate ? 1 : 0;
                        if (configs[c] != CampConfig.Fortified)
                        {
                            ramRunsNoCauldron++;
                            ramReachedNoCauldron += o.RamReachedGate ? 1 : 0;
                        }
                    }
                }

                wins[c, t] = outcomes.Count(o => o.Won) * 1000 / Seeds;
                losses[c, t] = (int)outcomes.Average(o => o.PlayerLostPermille);
                output.WriteLine($"{configs[c],-9} {tactics[t],-8}: won {outcomes.Count(o => o.Won)}/{Seeds}, player lost {losses[c, t]}‰, "
                    + $"garrison lost {outcomes.Sum(o => o.GarrisonLost)}/{outcomes.Sum(o => o.Garrison)}, ladders {outcomes.Sum(o => o.LaddersPlaced)} up, "
                    + $"{outcomes.Sum(o => o.LaddersClimbed)} climbed, ram at the gate {outcomes.Count(o => o.RamReachedGate)}, pours {outcomes.Sum(o => o.Pours)}, "
                    + $"ticks {string.Join(" ", outcomes.Select(o => o.Ticks))}");
            }
        }

        // М2 (С24): the best tactic (most wins, then fewest losses) is not the same in every camp, and no tactic trails the best by more
        // than the margin in every camp (none is a trap).
        var best = new int[configs.Length];
        for (int c = 0; c < configs.Length; c++)
        {
            for (int t = 1; t < tactics.Length; t++)
            {
                bool better = wins[c, t] > wins[c, best[c]] || (wins[c, t] == wins[c, best[c]] && losses[c, t] < losses[c, best[c]]);
                best[c] = better ? t : best[c];
            }
        }

        output.WriteLine($"best: {string.Join(", ", configs.Select((cfg, c) => $"{cfg} {tactics[best[c]]}"))}");
        int ladderPermille = placed == 0 ? 0 : climbed * 1000 / placed;
        output.WriteLine($"М3 ladders climbed {climbed}/{placed} ({ladderPermille}‰); М6 ram at the gate {ramReached}/{ramRuns}, without a cauldron {ramReachedNoCauldron}/{ramRunsNoCauldron}");

        Assert.True(best.Distinct().Count() >= DesignAuditThresholds.SiegeMinDistinctBestTactics, "the same tactic is best in every camp: a calculator");
        for (int t = 0; t < tactics.Length; t++)
        {
            bool close = false;
            for (int c = 0; c < configs.Length; c++)
            {
                close |= wins[c, best[c]] - wins[c, t] <= DesignAuditThresholds.SiegeMaxTacticLagPermille;
            }

            Assert.True(close, $"{tactics[t]} trails the best tactic by more than {DesignAuditThresholds.SiegeMaxTacticLagPermille}‰ in every camp");
        }

        Assert.InRange(ladderPermille, DesignAuditThresholds.SiegeMinLadderClimbedPermille, DesignAuditThresholds.SiegeMaxLadderClimbedPermille);
        Assert.True(ramReachedNoCauldron * 1000 >= ramRunsNoCauldron * DesignAuditThresholds.SiegeMinRamReachesGatePermille, "the ram does not reach the gate");
        Assert.True(wins[Array.IndexOf(configs, CampConfig.Away), best[Array.IndexOf(configs, CampConfig.Away)]] >= DesignAuditThresholds.SiegeWeakenedCampTakenPermille,
            "the weakened camp is not taken");
    }

    /// <summary>
    /// М4 (CON-032, 07_critic_siege С22): the same raid with a ram and ladders against the palisade of the «лучше замок» stand; the
    /// passive defense only holds its posts, the active one has a cauldron over the gate and sorties against the ram at the gate once its
    /// escort is thinned out. The active one loses at most the threshold's share of the passive one's defenders. М12: the
    /// order «no walls > palisade > stone» of <see cref="SiegeSimulationTests"/> keeps with the ram in the raid.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Category", "Simulation")]
    public void TheActiveDefenseLosesFewerDefendersThanThePassiveOne()
    {
        var passive = new List<AssaultOutcome>();
        var active = new List<AssaultOutcome>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            passive.Add(Defense(Fortification.Palisade, seed, active: false));
            active.Add(Defense(Fortification.Palisade, seed, active: true));
        }

        int passiveLost = (int)passive.Average(o => o.DefendersLostPermille);
        int activeLost = (int)active.Average(o => o.DefendersLostPermille);
        output.WriteLine($"М4 passive: defenders lost {passiveLost}‰ ({string.Join(" ", passive.Select(o => o.DefendersLostPermille))}), gate broken {passive.Count(o => o.BreachTick >= 0)}/{Seeds}, "
            + $"raiders lost {passive.Sum(o => o.AttackersLost)}");
        output.WriteLine($"М4 active:  defenders lost {activeLost}‰ ({string.Join(" ", active.Select(o => o.DefendersLostPermille))}), gate broken {active.Count(o => o.BreachTick >= 0)}/{Seeds}, "
            + $"raiders lost {active.Sum(o => o.AttackersLost)}");
        Assert.True(passiveLost > 0, "the passive defense loses defenders at all");
        Assert.True(activeLost * 1000 <= passiveLost * DesignAuditThresholds.SiegeActiveDefenseMaxLossPermille,
            $"the active defense lost {activeLost}‰ against the passive {passiveLost}‰");

        int open = (int)Enumerable.Range(0, Seeds).Average(seed => Defense(Fortification.None, seed, active: false).DefendersLostPermille);
        int stone = (int)Enumerable.Range(0, Seeds).Average(seed => Defense(Fortification.Stone, seed, active: false).DefendersLostPermille);
        output.WriteLine($"М12 with a ram: no walls {open}‰ > palisade {passiveLost}‰ > stone {stone}‰");
        Assert.True(open > passiveLost && passiveLost > stone, "a better castle loses fewer defenders, ram or not");
    }

    // The corridors' raid (8 warriors, 4 archers) with a ram against 8 guards and 4 archers; the combat stream shifted by the seed.
    private static AssaultOutcome Defense(Fortification fortification, int seed, bool active)
    {
        Simulation sim = SiegeTestWorld.NewSiege(Core.Tests.Jobs.JobTestWorld.QuietArmed);
        Core.Determinism.Xoshiro256StarStar combat = sim.Rng[Core.Determinism.RngStreamId.Combat];
        for (int i = 0; i < seed * 7; i++)
        {
            combat.NextUInt64();
        }

        return new SiegeAssault(fortification, sim: sim, warriors: 8, archers: 4, rams: fortification == Fortification.None ? 0 : 1, cauldron: active, active: active)
            .Run();
    }
}
