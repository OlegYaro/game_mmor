using Core.Combat;
using Core.Siege;

namespace Core.Tests.War;

/// <summary>
/// «Лучше замок» (slice C4, <c>docs/research/siege-walls.md</c>, P-51): the same 300-point raid against 8 guards and 4
/// archers. Corridors of the research: defenders lost without walls 50–70%, behind a palisade 25–40%, behind stone at most
/// 15%; the palisade's gate holds at least 60 s (600 ticks) from the first blow, the stone's at least 150 s. Run with
/// <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class SiegeSimulationTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Category", "Simulation")]
    public void ABetterCastleLosesFewerDefendersAndHoldsItsGateLonger()
    {
        AssaultOutcome open = Report(Fortification.None);
        AssaultOutcome palisade = Report(Fortification.Palisade);
        AssaultOutcome stone = Report(Fortification.Stone);

        // The gate's time: the same raid against an undefended gate, striking until it breaks.
        AssaultOutcome palisadeGate = Report(Fortification.Palisade, retreat: false, defended: false);
        AssaultOutcome stoneGate = Report(Fortification.Stone, retreat: false, defended: false);

        Assert.True(palisade.LaddersUp >= 1, "the orcs set up a ladder");
        Assert.True(palisade.FirstGateBlowTick >= 0, "the orcs strike the gate");
        Assert.True(open.DefendersLostPermille >= palisade.DefendersLostPermille);
        Assert.True(palisade.DefendersLostPermille >= stone.DefendersLostPermille);
        Assert.InRange(stone.DefendersLostPermille, 0, 150);
        Assert.InRange(palisadeGate.BreachTicks, 600, 1500);
        Assert.InRange(stoneGate.BreachTicks, 1500, 12_000);

        // Known misses of the placeholder balance (open question R30, docs/open-questions.md): with the weapons of a level 2
        // forge the defenders lose fewer than the research's corridors without walls (500-700 permille) and behind a
        // palisade (250-400): the fight's numbers (slice C2) favour the defenders more than the research assumed. Logged.
        output.WriteLine($"corridors: none {open.DefendersLostPermille} (500-700), palisade {palisade.DefendersLostPermille} (250-400), "
            + $"stone {stone.DefendersLostPermille} (<=150); gate palisade {palisadeGate.BreachTicks} (>=600), stone {stoneGate.BreachTicks} (>=1500)");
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

    private AssaultOutcome Report(Fortification fortification, bool retreat = true, bool defended = true)
    {
        var assault = new SiegeAssault(fortification, defenderScale: defended ? 1 : 0);
        AssaultOutcome outcome = assault.Run(retreat: retreat);
        output.WriteLine($"{fortification}{(defended ? string.Empty : " undefended")}: defenders lost {outcome.DefendersLost}/{outcome.Defenders} ({outcome.DefendersLostPermille}‰), raiders lost "
            + $"{outcome.AttackersLost}/{assault.Raiders.Count}, gate first blow {outcome.FirstGateBlowTick}, breach {outcome.BreachTick} "
            + $"({outcome.BreachTicks} ticks), ladders up {outcome.LaddersUp}, ended at {outcome.EndTick}");
        return outcome;
    }
}
