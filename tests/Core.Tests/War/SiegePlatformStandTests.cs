using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Siege;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 4, wave 4.12 (A3-09): the siege platform pays — a trebuchet built behind the field camp breaks the towers of the war camp
/// from beyond their archers' reach, and the stronghold falls to an army with a trebuchet more often and dearer without one. Category
/// <c>Simulation</c>.
/// </summary>
public sealed class SiegePlatformStandTests(ITestOutputHelper output)
{
    private const int Seeds = 6;

    private const int WarCamp = 1;

    private const int Stronghold = 2;

    private const string Trebuchet = "siege_trebuchet";

    private (int Taken, int TowersBroken, int Lost) Play(string name, int level, int garrison, int guards, int archers, IReadOnlyList<string> platform,
        IReadOnlyList<string> days)
    {
        int taken = 0;
        int broken = 0;
        int lost = 0;
        var lines = new List<string>();
        for (int seed = 0; seed < Seeds; seed++)
        {
            var stand = new CampaignStand(CampaignStandTactic.Storm, seed, guards, archers, garrison, campLevel: level, era: "town", wagon: WagonSize.Large,
                stone: 60, siegeDays: days, platform: platform, wood: 200);
            int towers = -1;
            int atStorm = -1;
            int shots = 0;
            long seen = 0;
            stand.OnStep = () =>
            {
                GameWorld w = stand.Sim.World!;
                foreach (CombatEvent e in w.CombatEvents.Where(e => e.Sequence > seen))
                {
                    seen = e.Sequence;
                    shots += e.Kind == CombatEventKind.EngineFired && e.Name == Trebuchet ? 1 : 0;
                }

                if (CampaignRules.TryGet(w, out PartyRecord p) && p.Phase is CampaignPhase.Camp or CampaignPhase.Assault)
                {
                    towers = towers < 0 ? Towers(stand.Sim, stand.CampId) : towers;
                    atStorm = atStorm < 0 && p.Phase == CampaignPhase.Assault ? Towers(stand.Sim, stand.CampId) : atStorm;
                }
            };
            CampaignStandOutcome outcome = stand.Run(90000);
            taken += outcome.Taken ? 1 : 0;
            broken += towers >= 0 && atStorm >= 0 && atStorm < towers ? 1 : 0;
            lost += outcome.SoldiersLost;
            lines.Add($"{outcome.Report.Outcome}/t{towers}->{atStorm}/s{shots}/p{outcome.Report.PlatformBuilt}/{outcome.Ticks}t/{string.Join("+", stand.SiegeDaysGiven)}");
        }

        output.WriteLine($"{name,-34}: taken {taken}/{Seeds}, towers broken {broken}/{Seeds}, lost {lost}: {string.Join(" ", lines)}");
        return (taken, broken, lost);
    }

    // The war camp's two towers shoot 11 tiles; the trebuchet stands behind the field camp, about 15 tiles off, and breaks them in a day of
    // bombardment (15 guards and 4 archers: 6 of 6 taken with it, 0 of 6 with no gun — the bombardment is refused — at wave 4.12).
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void ATrebuchetBreaksATowerOfTheWarCamp()
    {
        (_, int broken, _) = Play("war camp, trebuchet", WarCamp, 480, 15, 4, [Trebuchet], ["bombard"]);
        (_, int none, _) = Play("war camp, no platform", WarCamp, 480, 15, 4, [], ["bombard"]);
        Assert.True(broken >= 4, $"the trebuchet broke a tower {broken} times of {Seeds}");
        Assert.True(none < broken, $"without it {none} times");
    }

    // The stronghold (900 points, six towers): 27 guards and 7 archers take it 3 of 6 after two days of blockade (187 fallen); with a trebuchet and
    // two days of its stones 6 of 6 (50 fallen) at wave 4.12.
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void AStrongholdFallsToAnArmyWithATrebuchet()
    {
        (int without, _, int lostWithout) = Play("stronghold, blockade ×2", Stronghold, 900, 27, 7, [], ["blockade", "blockade"]);
        (int with, _, int lostWith) = Play("stronghold, trebuchet, bombard ×2", Stronghold, 900, 27, 7, [Trebuchet], ["bombard", "bombard"]);
        output.WriteLine($"lost {lostWith} with, {lostWithout} without");
        Assert.True(with >= 4, $"with a trebuchet the army took the stronghold {with} times of {Seeds}");
        Assert.True(with > without, $"with a trebuchet {with}, without {without}");
        Assert.True(lostWith < lostWithout, $"with a trebuchet {lostWith} fell, without {lostWithout}");
    }

    // The towers of the camp standing whole.
    private static int Towers(Simulation sim, int camp)
    {
        GameWorld world = sim.World!;
        return SettlementMaterializer.BuildingsOf(world, camp).Count(b => SiegeHooks.WorkingLevel(sim.Content, world.Buildings.Get(b))?.Defense is { Kind: "tower" }
            && world.Durabilities.TryGet(b, out Durability d) && d.Hp > 0);
    }
}
