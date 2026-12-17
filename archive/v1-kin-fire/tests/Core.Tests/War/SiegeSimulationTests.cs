using Core.Combat;
using Core.Determinism;
using Core.Siege;
using Core.Sim;

namespace Core.Tests.War;

/// <summary>
/// «Лучше замок» (slice C4, <c>docs/research/siege-walls.md</c>, P-51; M4 balance, ADR 0014 "Баланс M4"): the same raid
/// against 8 guards and 4 archers with the weapons of a level 2 forge. Since the guard balance of 25.10.2026 (ADR 0014
/// «Баланс боя 25.10.2026») the raid is 360 points (<see cref="Warriors"/> warriors, <see cref="Archers"/> archers) instead of
/// the research's 300: the guards got stronger, and the corridors are about a raid that the open field cannot hold. Corridors of the research: defenders
/// lost without walls 50–70%, behind a palisade 25–40%, behind stone at most 15%; the palisade's gate holds at least 60 s
/// (600 ticks) from the first blow, the stone's at least 150 s. The fight of 22 fighters is chaotic, so every corridor holds
/// for the plain run (seed 0) and for the mean of <see cref="Seeds"/> runs whose combat rolls are shifted. Run with
/// <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class SiegeSimulationTests(ITestOutputHelper output)
{
    /// <summary>Runs per fortification: the plain one and seven with the combat stream shifted.</summary>
    private const int Seeds = 8;

    /// <summary>Combat draws skipped per seed before the raid starts.</summary>
    private const int DrawsPerSeed = 7;

    /// <summary>Orc warriors of the corridors' raid (25.10.2026: 8 instead of 6).</summary>
    private const int Warriors = 8;

    /// <summary>Orc archers of the corridors' raid.</summary>
    private const int Archers = 4;

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Category", "Simulation")]
    public void ABetterCastleLosesFewerDefendersAndHoldsItsGateLonger()
    {
        AssaultOutcome[] open = Report(Fortification.None);
        AssaultOutcome[] palisade = Report(Fortification.Palisade);
        AssaultOutcome[] stone = Report(Fortification.Stone);

        // The gate's time: the same raid against an undefended gate, striking until it breaks.
        AssaultOutcome palisadeGate = Run(Fortification.Palisade, 0, retreat: false, defended: false, research: true);
        AssaultOutcome stoneGate = Run(Fortification.Stone, 0, retreat: false, defended: false, research: true);
        output.WriteLine($"gate without defenders: palisade {palisadeGate.BreachTicks} ticks (>= 600), stone {stoneGate.BreachTicks} (>= 1500)");

        Assert.True(palisade[0].LaddersUp >= 1, "the orcs set up a ladder");
        Assert.True(palisade[0].FirstGateBlowTick >= 0, "the orcs strike the gate");
        Assert.All(palisade.Concat(stone), o => Assert.True(o.AttackersLost * 2 >= Warriors + Archers, "behind walls the raid is beaten back (half of it falls)"));

        // In the open the raid of 25.10.2026 (stronger than the garrison there) may win now and then (one run in eight).
        Assert.True(open.Count(o => o.AttackersLost * 2 >= Warriors + Archers) >= Seeds - 1, "in the open the raid is beaten back in most runs");

        // The corridors: the plain run and the mean.
        // Wave 2 (the calibration 1:1, weaker orc warriors): every corridor lower, the order kept (M12, «лучше замок»).
        // Iteration 2 (Б1, ADR 0033, PROGRESS-3a-notes): one fighter a tile and at most four on a target — the raid no longer strikes one
        // defender from one tile all at once, so the open field costs the defenders less (the mean 447 → 353 ‰, inside its corridor; the
        // plain run 333 ‰). The plain run's floor follows the design's shift; the mean's corridor and the order «лучше замок» stay.
        Assert.InRange(open[0].DefendersLostPermille, 300, 550);
        Assert.InRange(palisade[0].DefendersLostPermille, 100, 300);
        Assert.InRange(stone[0].DefendersLostPermille, 0, 150);
        Assert.InRange(Mean(open), 350, 550);
        Assert.InRange(Mean(palisade), 100, 300);
        Assert.InRange(Mean(stone), 0, 150);
        Assert.True(Mean(open) > Mean(palisade) && Mean(palisade) > Mean(stone), "a better castle loses fewer defenders");
        // Iteration 2 (Б1, 03 §16 п. 14, крит. М1; step 3a-4): the gate of 2×1 tiles is struck by two raiders from right in front of it, no
        // longer by every one in the tile in front and at the corners, so an undefended palisade gate holds 1521 ticks (before 710). The
        // research's floor (60 s) stays; the ceiling, a bound of sense, follows the two strikers.
        Assert.InRange(palisadeGate.BreachTicks, 600, 1800);
        Assert.InRange(stoneGate.BreachTicks, 1500, 12_000);
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "NFR-04")]
    [Trait("Category", "Simulation")]
    public void TheAssaultIsTheSameEveryRun()
    {
        var first = new SiegeAssault(Fortification.Palisade);
        var second = new SiegeAssault(Fortification.Palisade);
        for (int i = 0; i < 1500; i++)
        {
            first.Step();
            second.Step();
        }

        Assert.Equal(first.Sim.ComputeHashes().Entries, second.Sim.ComputeHashes().Entries);
        Assert.Contains(first.Sim.World!.CombatEvents, e => e.Kind is CombatEventKind.EnemyKilled or CombatEventKind.ResidentKilled or CombatEventKind.LadderPlaced);
    }

    private static int Mean(AssaultOutcome[] outcomes) => (int)outcomes.Average(o => o.DefendersLostPermille);

    private AssaultOutcome[] Report(Fortification fortification)
    {
        var outcomes = new AssaultOutcome[Seeds];
        for (int seed = 0; seed < Seeds; seed++)
        {
            outcomes[seed] = Run(fortification, seed);
        }

        AssaultOutcome plain = outcomes[0];
        output.WriteLine($"{fortification}: defenders lost {plain.DefendersLost}/{plain.Defenders} ({plain.DefendersLostPermille}‰), raiders lost {plain.AttackersLost}/{Warriors + Archers}, "
            + $"gate first blow {plain.FirstGateBlowTick}, breach {plain.BreachTick}, ladders up {plain.LaddersUp}, ended at {plain.EndTick}; "
            + $"{Seeds} runs: mean {Mean(outcomes)}‰, {string.Join(" ", outcomes.Select(o => o.DefendersLostPermille))}");
        return outcomes;
    }

    // The assault of `fortification` with the combat stream shifted by `seed` × DrawsPerSeed draws.
    // `research`: the research's 300-point raid (6 warriors, 4 archers), which the gate corridors are about.
    private static AssaultOutcome Run(Fortification fortification, int seed, bool retreat = true, bool defended = true, bool research = false)
    {
        Simulation sim = SiegeTestWorld.NewSiege(Core.Tests.Jobs.JobTestWorld.QuietArmed); // wave 4: the stand's forge II arms as with its smith
        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        return new SiegeAssault(fortification, defenderScale: defended ? 1 : 0, sim: sim, warriors: research ? SiegeAssault.DefaultWarriors : Warriors,
            archers: research ? SiegeAssault.DefaultArchers : Archers).Run(retreat: retreat);
    }
}
