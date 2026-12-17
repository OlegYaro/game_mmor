using Core.Battle;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.War;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// The militia goes back to its own work (iteration 2, Б21, 03_combat_design §17.7): the call through the battle port keeps each
/// member's workplace (its work crew), the job board gives a member no other work while it stands in the militia, and at the dismissal —
/// by the player, or by itself at the battle's result — each one walks back to the very building it worked at.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class MilitiaReturnsToWorkplaceTests
{
    // The workplaces of the residents that have one.
    private static Dictionary<EntityId, EntityId> Workplaces(Simulation sim) =>
        sim.World!.Residents.Entities.ToArray().Select(r => (Resident: r, Work: WorkCrews.WorkplaceOf(sim.World, r)))
            .Where(p => p.Work != EntityId.None).ToDictionary(p => p.Resident, p => p.Work);

    // True when the resident works at its own workplace (its field) now.
    private static bool AtWork(Simulation sim, EntityId resident, EntityId workplace) =>
        JobTestWorld.JobOf(sim, resident) is { Kind: JobKind.Farm } job && job.Building == workplace;

    // Steps until each of `residents` has worked at its own workplace (they take turns hauling the harvest, so not all at once), and
    // checks that none of them farms another field meanwhile.
    private static void EachWorksAtItsOwnPlace(Simulation sim, IEnumerable<EntityId> residents, Dictionary<EntityId, EntityId> workplaces, int limit)
    {
        var waiting = new HashSet<EntityId>(residents);
        StepUntil(sim, () =>
        {
            foreach (EntityId r in waiting.ToArray())
            {
                ResidentJob job = JobTestWorld.JobOf(sim, r);
                Assert.False(job.Kind == JobKind.Farm && job.Building != workplaces[r], $"{r} farms another field than its own");
                if (AtWork(sim, r, workplaces[r]))
                {
                    waiting.Remove(r);
                }
            }

            return waiting.Count == 0;
        }, limit);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-NPC-06")]
    public void TheCalledKeepTheirWorkplacesTakeNoOtherWorkAndGoBackToThemWhenDismissed()
    {
        (Simulation sim, Dictionary<EntityId, EntityId> before) = FarmTown();
        EachWorksAtItsOwnPlace(sim, before.Keys, before, 3000);

        sim.Enqueue(new CallMilitiaCommand(true));
        Step(sim);
        MilitiaState militia = Assert.IsType<MilitiaState>(sim.World!.Combat.Militia);
        Assert.Equal(3, militia.Members.Count); // 300 ‰ of the 10 residents, all of them farmers of a crew
        Assert.All(militia.Members, m => Assert.True(before.ContainsKey(m)));
        for (int i = 0; i < 300; i++)
        {
            Step(sim);
            Assert.All(militia.Members, m =>
            {
                Assert.Equal(ResidentState.Defending, sim.World.Residents.Get(m).State);
                Assert.Equal(JobKind.None, JobTestWorld.JobOf(sim, m).Kind); // the board leaves the militia alone
                Assert.Equal(before[m], WorkCrews.WorkplaceOf(sim.World, m)); // and the call never took the workplace
            });
        }

        sim.Enqueue(new CallMilitiaCommand(false));
        Step(sim);
        Assert.Null(sim.World.Combat.Militia);
        EachWorksAtItsOwnPlace(sim, militia.Members, before, 2000);
        Assert.Equal(before, Workplaces(sim));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-COMBAT")]
    public void TheBattlesResultSendsTheMilitiaBackToTheirOwnWorkplaces()
    {
        (Simulation sim, Dictionary<EntityId, EntityId> before) = FarmTown();
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        StepTo(sim, party.WarnTick - 1);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.OpenDefense(sim, party.Id));
        StepTo(sim, party.ArriveTick - sim.Content.Battle.DeployLeadTicks);
        Assert.Equal(BattlePhase.Deploy, theatre.Phase);

        // In the deployment the player calls the militia (03 §17.7): through the port, into the ledger.
        sim.Enqueue(new CallMilitiaCommand(true));
        Step(sim);
        MilitiaState militia = Assert.IsType<MilitiaState>(sim.World!.Combat.Militia);
        Assert.Equal(militia.Members.OrderBy(m => m.Index), theatre.Ledger.Lines.Where(l => l.Kind == BattleLedgerKind.Drafted).Select(l => l.Subject).OrderBy(m => m.Index));

        StepUntil(sim, () => theatre.Phase == BattlePhase.Result, 3 * sim.Content.Raids.MaxSiegeTicks);
        Assert.Null(sim.World.Combat.Militia); // dismissed by the result itself
        EntityId[] alive = [.. militia.Members.Where(m => CombatRules.IsAlive(sim, m) && sim.World.Residents.Has(m))];
        Assert.Subset(theatre.Ledger.Lines.Where(l => l.Kind == BattleLedgerKind.Released).Select(l => l.Subject).ToHashSet(), alive.ToHashSet());
        Assert.False(Core.Raids.AlarmRules.IsOn(sim));
        Assert.All(alive, m => Assert.Equal(before[m], WorkCrews.WorkplaceOf(sim.World, m)));
        EachWorksAtItsOwnPlace(sim, alive, before, 2000);
    }

    // The quiet raid town with two guards and four fields, each worked by the two farmers assigned to it (10 residents in all).
    private static (Simulation Sim, Dictionary<EntityId, EntityId> Workplaces) FarmTown()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 0, guards: 2);
        EntityId[] fields = [.. Enumerable.Range(0, 4).Select(_ => BuildingTestWorld.Build(sim, "field"))];
        for (int i = 0; i < 8; i++)
        {
            JobTestWorld.Spawn(sim, JobTestWorld.Laborer); // they work: "+" makes them the fields' farmers
        }

        foreach (EntityId field in fields)
        {
            BuildingTestWorld.Order(sim, new AssignWorkerCommand(field, 1));
            BuildingTestWorld.Order(sim, new AssignWorkerCommand(field, 1));
        }

        Dictionary<EntityId, EntityId> workplaces = Workplaces(sim);
        Assert.Equal(8, workplaces.Count);
        return (sim, workplaces);
    }
}
