namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.4 (A3-06): the plan of the storm against a war camp — a small army with the engines of the town (the barracks'
/// ram, the workshop's catapult) takes the war camp, and at a smaller price in soldiers than a bigger army without engines. The engines are put
/// out next to the hero as the barracks and the workshop put a finished one out; the player has the town (its cap of fighters). The plan's second
/// half («32 without engines take it at most once in 6») is not met: the ladders of the campaign take the war camp 5 times in 6 — open, AX68.
/// Category <c>Simulation</c>: run with <c>tools/test.sh --filter FullyQualifiedName~CampaignPlanStandTests</c>.
/// </summary>
public sealed class CampaignPlanStandTests(ITestOutputHelper output)
{
    /// <summary>Runs per composition (the combat stream shifted).</summary>
    private const int Seeds = 6;

    /// <summary>The war camp (orc_warcamp of races.json): its level and its full garrison.</summary>
    private const int WarCamp = 1;

    private const int WarCampGarrison = 480;

    /// <summary>A3-06: the plan with engines takes the war camp in at least this many of <see cref="Seeds"/>.</summary>
    private const int MinTakenWithEngines = 4;

    private sealed record Row(int Taken, int SoldiersLost);

    private Row Play(string name, int guards, int archers, int rams, int catapults)
    {
        var outcomes = new List<CampaignStandOutcome>();
        var gates = new List<string>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            var stand = new CampaignStand(CampaignStandTactic.Storm, seed, guards, archers, WarCampGarrison, rams: rams, catapults: catapults, campLevel: WarCamp, era: "town");
            long start = stand.Sim.Tick;
            CampaignStandOutcome outcome = stand.Run();
            outcomes.Add(outcome);
            Combat.CombatEvent? broken = stand.Sim.World!.CombatEvents.FirstOrDefault(e => e.Kind == Combat.CombatEventKind.GateBroken && e.Tick >= start);
            int ladders = stand.Sim.World.CombatEvents.Count(e => e.Kind == Combat.CombatEventKind.LadderPlaced && e.Tick >= start);
            gates.Add($"{(broken is null ? "-" : (broken.Tick - start).ToString(System.Globalization.CultureInfo.InvariantCulture))}/{ladders}");
        }

        var row = new Row(outcomes.Count(o => o.Taken), outcomes.Sum(o => o.SoldiersLost));
        output.WriteLine($"{name,-22}: taken {row.Taken}/{Seeds}, soldiers lost {row.SoldiersLost}, engines lost {outcomes.Sum(o => o.EnginesLost)}, "
            + $"went {outcomes.Sum(o => o.Report.Out)}, slain {outcomes.Sum(o => o.Report.Slain)}, gate broken at tick / ladders placed {string.Join(" ", gates)}, "
            + $"outcomes {string.Join(" ", outcomes.Select(o => o.Report.Outcome))}");
        return row;
    }

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void TwentyFourWithARamAndACatapultTakeAWarCampAndLoseFewerThanThirtyTwoWithoutEngines()
    {
        Row planned = Play("24 + ram + catapult", guards: 18, archers: 6, rams: 1, catapults: 1);
        Row bare = Play("32 without engines", guards: 24, archers: 8, rams: 0, catapults: 0);
        Assert.True(planned.Taken >= MinTakenWithEngines, $"the plan with engines took the war camp in {planned.Taken} of {Seeds}, A3-06 wants {MinTakenWithEngines}");
        Assert.True(planned.Taken >= bare.Taken, $"the plan with engines took it {planned.Taken} times, 32 without engines {bare.Taken}");
        Assert.True(planned.SoldiersLost < bare.SoldiersLost, $"with the engines {planned.SoldiersLost} soldiers fell, without them {bare.SoldiersLost}");
    }
}
