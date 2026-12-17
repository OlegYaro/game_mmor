using Core.Raids;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.11 (A3-05): the days of the siege pay — a small army before the war camp takes it after days of blockade and
/// bombardment and not when it storms at once. Category <c>Simulation</c>.
/// </summary>
public sealed class SiegeDaysStandTests(ITestOutputHelper output)
{
    private const int Seeds = 6;

    private const int WarCamp = 1;

    private const int WarCampGarrison = 480;

    private (int Taken, int Lost) Play(string name, int guards, int archers, IReadOnlyList<string> days)
    {
        int taken = 0;
        int lost = 0;
        var lines = new List<string>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            var stand = new CampaignStand(CampaignStandTactic.Storm, seed, guards, archers, WarCampGarrison, rams: 0, catapults: 1, campLevel: WarCamp, era: "town",
                wagon: Core.Raids.WagonSize.Medium, stone: 60, siegeDays: days);
            int garrison = -1;
            int atStorm = -1;
            int shots = 0;
            int breaches = 0;
            int sorties = 0;
            long seen = 0;
            stand.OnStep = () =>
            {
                Core.Sim.GameWorld w = stand.Sim.World!;
                foreach (Core.Combat.CombatEvent e in w.CombatEvents.Where(e => e.Sequence > seen))
                {
                    seen = e.Sequence;
                    shots += e.Kind == Core.Combat.CombatEventKind.EngineFired ? 1 : 0;
                    breaches += e.Kind == Core.Combat.CombatEventKind.WallBreached ? 1 : 0;
                    sorties += e.Kind == Core.Combat.CombatEventKind.Sortie ? 1 : 0;
                }

                if (SiegeDayRules.Of(stand.Sim) is { } view)
                {
                    garrison = garrison < 0 ? view.Garrison : garrison;
                    bool storming = CampaignRules.TryGet(w, out Core.Factions.PartyRecord p) && p.Phase == Core.Factions.CampaignPhase.Assault;
                    atStorm = atStorm < 0 && storming ? view.Garrison : atStorm;
                }
            };
            CampaignStandOutcome outcome = stand.Run();
            taken += outcome.Taken ? 1 : 0;
            lost += outcome.SoldiersLost;
            lines.Add($"{outcome.Report.Outcome}/g{garrison}->{atStorm}/s{shots}/b{breaches}/x{sorties}/{outcome.Ticks}t/{string.Join("+", stand.SiegeDaysGiven)}");
        }

        output.WriteLine($"{name,-30}: taken {taken}/{Seeds}, lost {lost}: {string.Join(" ", lines)}");
        return (taken, lost);
    }

    // The war camp keeps 16 fighters on the map; the army is 15 guards and 4 archers (19, about 1.2 times) with a catapult and a medium train
    // (60 stone). Stormed at once it does not take the camp; after a day of blockade and a day of bombardment it does.
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void AnArmyOfAFifthMoreTakesTheWarCampAfterTwoDaysOfBlockadeAndBombardmentButNotAtOnce()
    {
        (int atOnce, int lostAtOnce) = Play("19 at once", 15, 4, []);
        (int prepared, int lostPrepared) = Play("19 blockade, bombard", 15, 4, ["blockade", "bombard"]);
        Assert.True(prepared >= 4, $"after two days of siege the army took the war camp {prepared} times of {Seeds}");
        Assert.True(atOnce <= 1, $"stormed at once the army took the war camp {atOnce} times of {Seeds}");
        Assert.True(lostPrepared < lostAtOnce, $"with the siege days {lostPrepared} soldiers fell, at once {lostAtOnce}");
    }
}
