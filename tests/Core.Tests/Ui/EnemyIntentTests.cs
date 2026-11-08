using Core.Combat;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.War;
using Game.Ui;

namespace Core.Tests.Ui;

/// <summary>
/// «Замысел врага» (iteration 2, Б17, 03_combat_design §8.3): what an announced raid brings and what its fighters on the map are seen
/// doing, from the camp's character and the roles of the fighters shown, never from the commander's hidden plan.
/// </summary>
public sealed class EnemyIntentTests
{
    [Fact]
    public void AnAnnouncedRaidTellsTheCharacterOfItsCampAndTheRamItBringsOnly()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(guards: 1);
        RaidTestWorld.EndGrace(sim);
        PartyRecord party = RaidTestWorld.ForceRaid(sim);

        EnemyIntent.Line line = EnemyIntent.Of(sim, party);

        Assert.Equal(RaidTactics.PersonalityOf(sim, party).Id, line.Character);
        int rams = party.Composition.Where(c => sim.Content.Get<UnitDef>(c.Unit).Engine == "ram").Sum(c => c.Count);
        Assert.All(line.Parts, p => Assert.Equal(EnemyIntent.Kind.RamComing, p.What));
        Assert.Equal(rams, line.Parts.Sum(p => p.Count));
    }

    [Fact]
    public void ARaidOnTheMapIsToldByTheRolesOfItsFightersInSight()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(guards: 1);
        RaidTestWorld.EndGrace(sim);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        PartyRecord party = RaidTestWorld.ForceRaid(sim);
        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        sim.Step(5);
        party = RaidTestWorld.Party(sim);
        Assert.Equal(PartyState.Engaged, party.State);

        EnemyIntent.Line line = EnemyIntent.Of(sim, party);

        Assert.Equal(RaidTactics.PersonalityOf(sim, party).Id, line.Character);
        Assert.NotEmpty(line.Parts);
        Assert.DoesNotContain(line.Parts, p => p.What is EnemyIntent.Kind.RamComing or EnemyIntent.Kind.Retreat);

        // Every fighter counted is a living member of the party; the parts come in telling order, each once (ladders once a side).
        List<Core.Entities.EntityId> members = RaidTestWorld.Members(sim, party);
        int counted = line.Parts.Where(p => p.What is not EnemyIntent.Kind.Ladders and not EnemyIntent.Kind.Ram).Sum(p => p.Count);
        Assert.InRange(counted, 1, members.Count);
        Assert.Equal(line.Parts.OrderBy(p => p.What).ThenBy(p => p.Direction).ToList(), line.Parts);
        Assert.Equal(line.Parts.Count, line.Parts.Select(p => (p.What, p.Direction)).Distinct().Count());
        int roles = members.Count(m => sim.World!.PartyMembers.TryGet(m, out PartyMember pm) && pm.Role == PartyRole.Climber);
        Assert.Equal(roles, line.Parts.Where(p => p.What == EnemyIntent.Kind.Climbers).Sum(p => p.Count));
    }
}
