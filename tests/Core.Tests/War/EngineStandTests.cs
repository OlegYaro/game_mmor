namespace Core.Tests.War;

/// <summary>
/// Scenario 11 of 03_combat_design §12 «Машины» and the stand of the mantlet (06_plan Б14, крит. К3, В4, В5; wave 4a, stream 4a-4): the
/// catapult against a stone wall of the second level, the ballista on the tower at a gate of the first level against a raid with a ram,
/// the mantlet under three archers. The thresholds are the plan's: the numbers are not tuned here. Category <c>Simulation</c>: run with
/// <c>tools/test.sh --filter FullyQualifiedName~EngineStandTests</c>.
/// </summary>
public sealed class EngineStandTests(ITestOutputHelper output)
{
    /// <summary>Runs per configuration (the combat stream shifted).</summary>
    private const int Seeds = 12;

    /// <summary>03 §12 сценарий 11: the wall II falls to at most this many stones (on average over the runs).</summary>
    private const int MaxStonesForWallII = 8;

    /// <summary>03 §12 сценарий 11: the ballista on the tower kills the ram before the gate I falls in at least this share of the raids.</summary>
    private const int MinBallistaKillsRamPermille = 600;

    /// <summary>03 §12 сценарий 11, 06 Б14: the mantlet under three archers cuts the ladder carriers' losses by at least this share.</summary>
    private const int MinMantletLossCutPermille = 400;

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-12")]
    [Trait("Category", "Simulation")]
    public void ACatapultBreaksAStoneWallIIWithinEightStones()
    {
        var stones = new List<int>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            stones.Add(CatapultStand.Run(seed).Stones);
        }

        double mean = stones.Average();
        output.WriteLine($"catapult against the wall II: stones {string.Join(" ", stones)}, mean {mean:0.0}, most {stones.Max()}");
        Assert.DoesNotContain(-1, stones);
        Assert.True(mean <= MaxStonesForWallII, $"the wall II takes {mean:0.0} stones on average, the plan says {MaxStonesForWallII}");
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void ABallistaOnTheTowerAtTheGateKillsTheRamBeforeTheGateIFalls()
    {
        var with = new List<BallistaOutcome>();
        var without = new List<BallistaOutcome>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            with.Add(new BallistaStand(ballista: true, seed).Run());
            without.Add(new BallistaStand(ballista: false, seed).Run());
        }

        output.WriteLine($"ballista: ram killed before the gate {with.Count(o => o.RamBeforeGate)}/{Seeds} (bolts {string.Join(" ", with.Select(o => o.Bolts))}, "
            + $"ram dead at {string.Join(" ", with.Select(o => o.RamKilledTick))}, gate fell at {string.Join(" ", with.Select(o => o.GateFellTick))})");
        output.WriteLine($"no ballista: ram killed before the gate {without.Count(o => o.RamBeforeGate)}/{Seeds} "
            + $"(ram dead at {string.Join(" ", without.Select(o => o.RamKilledTick))}, gate fell at {string.Join(" ", without.Select(o => o.GateFellTick))})");
        Assert.True(with.Count(o => o.RamBeforeGate) * 1000 >= Seeds * MinBallistaKillsRamPermille,
            $"the ballista killed the ram before the gate in {with.Count(o => o.RamBeforeGate)} of {Seeds}");
        Assert.True(with.Count(o => o.RamBeforeGate) > without.Count(o => o.RamBeforeGate), "the ballista changes nothing");
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void TheMantletCutsTheLossesOfTheLadderCarriersUnderThreeArchersByTwoFifths()
    {
        var none = new List<MantletOutcome>();
        var escort = new List<MantletOutcome>();
        var alone = new List<MantletOutcome>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            none.Add(new MantletStand(MantletUse.None, seed).Run());
            escort.Add(new MantletStand(MantletUse.Escort, seed).Run());
            alone.Add(new MantletStand(MantletUse.Alone, seed).Run());
        }

        int lostNone = none.Sum(o => o.Lost);
        int lostEscort = escort.Sum(o => o.Lost);
        int lostAlone = alone.Sum(o => o.Lost);
        output.WriteLine($"carriers' health lost, no mantlet: {lostNone}/{none.Sum(o => o.Health)} ({none.Sum(o => o.Fallen)} fallen), "
            + $"with a mantlet and an escort: {lostEscort} ({escort.Sum(o => o.Fallen)} fallen, mantlet lost {escort.Sum(o => o.MantletHp)}), "
            + $"mantlet alone: {lostAlone} ({alone.Sum(o => o.Fallen)} fallen, mantlet lost {alone.Sum(o => o.MantletHp)})");
        output.WriteLine($"per run, no mantlet: {string.Join(" ", none.Select(o => o.Lost))}; escort: {string.Join(" ", escort.Select(o => o.Lost))}; alone: {string.Join(" ", alone.Select(o => o.Lost))}");
        Assert.True(lostNone > 0, "the archers hurt nobody without a mantlet: the stand measures nothing");
        int cut = (lostNone - lostEscort) * 1000 / lostNone;
        output.WriteLine($"the mantlet cuts the losses by {cut} permille (the plan: {MinMantletLossCutPermille})");
        Assert.True(cut >= MinMantletLossCutPermille, $"the mantlet cuts the carriers' losses by {cut} ‰, the plan wants {MinMantletLossCutPermille} ‰");
    }
}
