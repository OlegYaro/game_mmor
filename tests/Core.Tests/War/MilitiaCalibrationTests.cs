using Core.Combat;
using Core.Factions;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The militia helps and is no trap (wave 2b, SIM-011: «Все к оружию» killed about 23 villagers in 60 days; CON-033). Four towns of
/// 14–17 villagers and 3 guards meet one raid each; the player answers the warning with nothing (the alarm), «Все к оружию» or the
/// militia. Against a raid the guards can meet the militia saves the guards and the storages and loses at most one villager; against
/// a raid too strong for the town its members withdraw wounded, so it costs about what doing nothing costs — and far less than
/// everyone to arms.
/// </summary>
public sealed class MilitiaCalibrationTests(ITestOutputHelper output)
{
    private enum Answer
    {
        Alarm,
        Everyone,
        Militia,
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-NPC-10")]
    public void TheMilitiaSavesTheTownFromAMatchedRaidAndLosesAtMostTwoResidents()
    {
        (int lost, int stacks, int drafted) alarm = Raids(Answer.Alarm, 150);
        (int lost, int stacks, int drafted) everyone = Raids(Answer.Everyone, 150);
        (int lost, int stacks, int drafted) militia = Raids(Answer.Militia, 150);
        output.WriteLine($"150 points: alarm {alarm}, everyone {everyone}, militia {militia}");

        // Iteration 2 (Б1, step 3a-4, PROGRESS-3a-notes): one fighter a tile and at most four at a target — the villagers with their clubs no
        // longer strike an orc all at once from one tile, so the five orcs kill the three guards in front (7 in four raids, before 2) while
        // no drafted villager falls. The militia is no trap (SIM-011): at most two of its villagers fall in the four raids, the town loses
        // at most two residents a raid, and fewer than doing nothing and than everyone to arms. Its squads (Б11) and morale come in 3b.
        Assert.True(militia.drafted <= 2, $"the militia lost {militia.drafted} of its villagers in four raids");
        Assert.True(militia.lost <= 8, $"the militia lost {militia.lost} residents in four raids");
        Assert.True(militia.lost < alarm.lost && militia.lost < everyone.lost);
        Assert.True(militia.stacks < alarm.stacks, $"the militia let {militia.stacks} stacks go, doing nothing {alarm.stacks}");
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AgainstARaidTooStrongTheMilitiaWithdrawsAndCostsAboutWhatDoingNothingCosts()
    {
        (int lost, int stacks, int drafted) alarm = Raids(Answer.Alarm, 300);
        (int lost, int stacks, int drafted) everyone = Raids(Answer.Everyone, 300);
        (int lost, int stacks, int drafted) militia = Raids(Answer.Militia, 300);
        output.WriteLine($"300 points: alarm {alarm}, everyone {everyone}, militia {militia}");
        Assert.True(militia.lost <= alarm.lost + 4, $"the militia lost {militia.lost}, doing nothing {alarm.lost} (at most one more a town)");
        Assert.True(militia.lost * 3 <= everyone.lost * 2, $"the militia lost {militia.lost}, everyone to arms {everyone.lost}");
    }

    // Four towns, one raid of `points` each; the residents lost, the stacks carried off and the militia's villagers lost, summed.
    private static (int Lost, int Stacks, int Drafted) Raids(Answer answer, int points)
    {
        int lost = 0;
        int stacks = 0;
        int drafted = 0;
        for (int town = 0; town < 4; town++)
        {
            (Simulation sim, Core.Entities.EntityId storage) = NewTown(villagers: 14 + town, guards: 3);
            JobTestWorld.Fill(sim, storage, "wood", 200);
            ForceRaid(sim, points);
            GameWorld world = sim.World!;
            int before = world.Residents.Count;
            bool answered = false;
            var members = new HashSet<Core.Entities.EntityId>();
            for (int t = 0; t < 12_000 && world.Factions.Parties.Count > 0 && world.Factions.Parties[0].State != PartyState.Returning; t++)
            {
                members.UnionWith(world.Combat.Militia?.Members ?? []);
                if (!answered && world.Combat.Alarm.On)
                {
                    answered = true;
                    if (answer != Answer.Alarm)
                    {
                        sim.Enqueue(answer == Answer.Everyone ? new CallToArmsCommand(true) : new CallMilitiaCommand(true));
                    }
                }

                sim.Step();
            }

            Assert.True(answered, "the raid never raised the alarm");
            lost += before - world.Residents.Count;
            stacks += world.Factions.Parties.Count > 0 ? world.Factions.Parties[0].StacksTaken : 0;
            drafted += members.Count(m => !world.Residents.Has(m));
        }

        return (lost, stacks, drafted);
    }
}
