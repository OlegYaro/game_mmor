using Core.Content;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Heroes;

/// <summary>
/// The goal «pacify the realm» (wave 6, plan «живой мир» п. 6): beat a raid, win a good faction's friendship, subjugate a camp,
/// leave no free evil camp. The state milestones <c>relation_at_least</c>, <c>camp_subjugated</c> and <c>camps_all_pacified</c> count
/// at the hour and at the moment a camp is subjugated; a milestone reached stays reached when the camp is released.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class PacifyRealmTests
{
    private const string GoalId = "pacify_realm";

    private static byte Orc(Simulation sim) => FactionIds.TryOfRace(sim.Content, "orc", out byte f) ? f : throw new InvalidOperationException("no orcs");

    private static byte Human(Simulation sim) => FactionIds.TryOfRace(sim.Content, "human", out byte f) ? f : throw new InvalidOperationException("no humans");

    private static Simulation Start()
    {
        Simulation sim = NewGame();
        sim.Enqueue(new ChooseGoalCommand(GoalId));
        sim.Step();
        Assert.Equal(GoalId, PartyRules.Goal(sim).Id);
        return sim;
    }

    // Exactly the camps given: all other settlements of the orcs are removed.
    private static void SetOrcCamps(Simulation sim, params (int Id, SettlementState State, bool Subjugated)[] camps)
    {
        GameWorld world = sim.World!;
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        foreach ((int id, SettlementState state, bool subjugated) in camps)
        {
            SettlementRecord camp = new(id, orc, 1, 1, 0, 0, 0, state, FactionTable.Never, AssaultMode.None, FactionTable.Never);
            world.Factions.SettlementsList.Add(subjugated ? camp with { SubjugatedSinceTick = sim.Tick } : camp);
        }
    }

    private static void Hold(Simulation sim, int id)
    {
        List<SettlementRecord> list = sim.World!.Factions.SettlementsList;
        int i = list.FindIndex(r => r.Id == id);
        list[i] = list[i] with { State = SettlementState.Subjugated, SubjugatedSinceTick = sim.Tick };
    }

    private static void Release(Simulation sim, int id)
    {
        List<SettlementRecord> list = sim.World!.Factions.SettlementsList;
        int i = list.FindIndex(r => r.Id == id);
        list[i] = list[i] with { State = SettlementState.Strategic, SubjugatedSinceTick = FactionTable.Never };
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheGoalIsInTheDataWithTheNewMilestonesAndTheDefaultStays()
    {
        ChiefBalanceDef chief = SimTestData.Real.Chief;
        Assert.Empty(chief.CheckConsistency());
        Assert.Equal("conquer_orcs", chief.DefaultGoal);
        PartyGoalDef goal = chief.GoalOf(GoalId)!;
        Assert.Equal(["beat_raid", "befriend_realm", "subjugate_camp", "pacify_all_camps"], goal.Milestones.Select(m => m.Id));
        Assert.Equal([MilestoneKinds.RaidRepelled, MilestoneKinds.RelationAtLeast, MilestoneKinds.CampSubjugated, MilestoneKinds.CampsAllPacified],
            goal.Milestones.Select(m => m.Kind));
        Assert.Equal(("good", 50), (goal.Milestones[1].Side, goal.Milestones[1].Count));

        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.RelationAtLeast).Problem()); // no side
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.CampsAllPacified).Problem()); // no side
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.RelationAtLeast, 101, "good").Problem()); // above the relation's range
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.CampSubjugated, Era: "village").Problem());
        Assert.Null(new MilestoneDef("x", MilestoneKinds.CampSubjugated).Problem());
        Assert.Null(new MilestoneDef("x", MilestoneKinds.RelationAtLeast, 50, "human").Problem());
        Assert.False(MilestoneKinds.IsDeed(MilestoneKinds.RelationAtLeast));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheMilestonesComeInOrderAndTheLastOneWinsTheParty()
    {
        Simulation sim = Start();
        GameWorld world = sim.World!;
        SetOrcCamps(sim, (901, SettlementState.Strategic, false), (902, SettlementState.Strategic, false));

        PartyRules.OnRaidRepelled(sim);
        Assert.Equal("befriend_realm", PartyRules.NextMilestone(sim)?.Id);

        // A relation below 50 does not count; the hour's look reaches it once a good faction is at 50.
        string human = FactionIds.NameOf(sim.Content, Human(sim));
        sim.Enqueue(new DevRelationCommand(human, 49 - RelationRules.Get(sim, FactionIds.Player, Human(sim))));
        sim.Step();
        PartyRules.Update(sim, world);
        Assert.Equal(1, PartyRules.Milestone(sim));
        Assert.Equal(new MilestoneProgress(49, 50, false), PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!));
        sim.Enqueue(new DevRelationCommand(human, 1));
        sim.Step();
        PartyRules.Update(sim, world);
        Assert.Equal(2, PartyRules.Milestone(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "befriend_realm" && e.Reason == GoalId);

        // One camp subjugated: reached at that moment (the hook), the other camp is free, so the realm is not pacified.
        Hold(sim, 901);
        PartyRules.OnCampSubjugated(sim);
        Assert.Equal(3, PartyRules.Milestone(sim));
        Assert.Equal(PartyRules.None, PartyRules.Outcome(sim));
        Assert.Equal(new MilestoneProgress(1, 2, false), PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!));
        PartyRules.Update(sim, world);
        Assert.Equal(3, PartyRules.Milestone(sim));

        // The other camp burnt: every camp is held or destroyed, one is held — the party is won.
        List<SettlementRecord> list = world.Factions.SettlementsList;
        int fallen = list.FindIndex(r => r.Id == 902);
        list[fallen] = list[fallen] with { State = SettlementState.Destroyed };
        PartyRules.Update(sim, world);
        Assert.Equal((PartyRules.Victory, 4), (PartyRules.Outcome(sim), PartyRules.Milestone(sim)));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Victory && e.Name == GoalId);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheRelationOfTheSideIsTheBestOfItsFactionsAndARaceIdNamesOneFaction()
    {
        Simulation sim = Start();
        MilestoneDef good = new("g", MilestoneKinds.RelationAtLeast, 100, "good");
        MilestoneDef orcs = new("o", MilestoneKinds.RelationAtLeast, 100, "orc");
        long human = PartyRules.Progress(sim, good).Current;
        Assert.Equal(RelationRules.Get(sim, FactionIds.Player, Human(sim)), human);
        sim.Enqueue(new DevRelationCommand("orc", 100));
        sim.Step();
        Assert.Equal(RelationRules.Get(sim, FactionIds.Player, Orc(sim)), PartyRules.Progress(sim, orcs).Current);
        // An evil faction's friendship is no good faction's (the humans even resent it): the side counts its own factions only.
        Assert.Equal(RelationRules.Get(sim, FactionIds.Player, Human(sim)), PartyRules.Progress(sim, good).Current);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void ReleasingACampDoesNotTakeAReachedMilestoneBackAndNothingIsPacifiedWhileACampIsFree()
    {
        Simulation sim = Start();
        GameWorld world = sim.World!;
        SetOrcCamps(sim, (901, SettlementState.Strategic, false), (902, SettlementState.Destroyed, false));

        // A destroyed camp and a free one: not pacified, and with no camp held even all-destroyed is not pacified.
        MilestoneDef all = PartyRules.Goal(sim).Milestones[3];
        Assert.Equal(new MilestoneProgress(0, 2, false), PartyRules.Progress(sim, all));

        Hold(sim, 901);
        PartyRules.OnCampSubjugated(sim);
        Assert.Equal(PartyRules.Victory, PartyRules.Outcome(sim)); // held + destroyed = every camp pacified

        // A second game: the milestone is reached, the camp released, the milestone stays.
        Simulation other = Start();
        SetOrcCamps(other, (903, SettlementState.Strategic, false), (904, SettlementState.Strategic, false));
        Hold(other, 903);
        PartyRules.OnCampSubjugated(other);
        Assert.Equal(3, PartyRules.Milestone(other)); // beat_raid and the friendship are marked by the later milestone
        Release(other, 903);
        PartyRules.Update(other, other.World!);
        Assert.Equal(3, PartyRules.Milestone(other));
        Assert.True(PartyRules.Progress(other, PartyRules.Goal(other).Milestones[2]).Met);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheGoalIsChosenOnlyBeforeItsFirstMilestoneAndSavesAndGoesOn()
    {
        Simulation sim = Start();
        Assert.Equal(GoalId, sim.World!.Chief.Goal);
        PartyRules.OnRaidRepelled(sim);
        Assert.False(PartyRules.CanChooseGoal(sim));
        sim.Enqueue(new ChooseGoalCommand("conquer_orcs"));
        sim.Step();
        Assert.Equal(GoalId, sim.World.Chief.Goal);
        Assert.Contains(sim.World.ChiefEvents, e => e.Kind == ChiefEventKind.Refused && e.Name == ChooseGoalCommand.KindName);

        SetOrcCamps(sim, (901, SettlementState.Strategic, false), (902, SettlementState.Strategic, false));
        Hold(sim, 901);
        PartyRules.OnCampSubjugated(sim);
        Assert.Equal(3, PartyRules.Milestone(sim));

        Simulation restored = SaveGame.Read(SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;
        Assert.Equal((GoalId, 3), (restored.World!.Chief.Goal, restored.World.Chief.Milestone));
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        for (int i = 0; i < 40; i++)
        {
            sim.Step();
            restored.Step();
        }

        // Win in both the same way.
        foreach (Simulation s in new[] { sim, restored })
        {
            List<SettlementRecord> all = s.World!.Factions.SettlementsList;
            Assert.Equal(PartyRules.None, PartyRules.Outcome(s));
            int free = all.FindIndex(r => r.Id == 902);
            all[free] = all[free] with { State = SettlementState.Destroyed };
            PartyRules.Update(s, s.World);
        }

        Assert.Equal((PartyRules.Victory, PartyRules.Victory), (PartyRules.Outcome(sim), PartyRules.Outcome(restored)));
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(restored));
    }
}
