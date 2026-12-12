using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Heroes;

/// <summary>
/// The party (wave 5b, ADR 0027; plan §2.K, owner's decision Q2; step 2 wave 2.5, CUT-27): the one arc «Летопись в трёх актах» in the
/// data — the founding (a town), the raids (a raid beaten, its camp found and punished), the war (the Great Horde beaten off, its
/// stronghold taken) — its milestones strictly in order (a deed counts only when it is the next milestone, a state as soon as it is next
/// and holds), the victory at its end and the game going on after it, the peaceful difficulty playing the founding only; the mode on the
/// first day, the fall of the center with nobody left (the soft mode's setback, the hard mode's end), the hero's fall in the hard mode,
/// the ruin of an empty settlement (the bot «idle»), and all of it through a save.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class PartyTests
{
    private static readonly string[] _arcIds = ["found_town", "beat_raid", "find_camp", "punish_camp", "beat_horde", "take_stronghold"];

    private static ChiefBalanceDef Chief => SimTestData.Real.Chief;

    private static byte Orc(Simulation sim) => FactionIds.TryOfRace(sim.Content, "orc", out byte f) ? f : throw new InvalidOperationException("no orcs");

    private static byte Human(Simulation sim) => FactionIds.TryOfRace(sim.Content, "human", out byte f) ? f : throw new InvalidOperationException("no humans");

    // The test game of NewGame on the peaceful difficulty (raids.json: no raids at all).
    private static Simulation PeacefulGame()
    {
        Simulation normal = NewGame();
        return Simulation.Restore(normal.Content, normal.CaptureState() with { Difficulty = Difficulty.Peaceful });
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheArcModesAndTheFallHaveTheAgreedShape()
    {
        Assert.Empty(Chief.CheckConsistency());
        Assert.Equal(["founding", "raids", "war"], Chief.Arc.Select(a => a.Id));
        Assert.Equal([false, true, true], Chief.Arc.Select(a => a.Raids)); // the first act is played on every difficulty
        Assert.Equal(["found_town"], Chief.Arc[0].Milestones.Select(m => m.Id));
        Assert.Equal(["beat_raid", "find_camp", "punish_camp"], Chief.Arc[1].Milestones.Select(m => m.Id));
        Assert.Equal(["beat_horde", "take_stronghold"], Chief.Arc[2].Milestones.Select(m => m.Id));
        MilestoneDef[] all = [.. Chief.Arc.SelectMany(a => a.Milestones)];
        Assert.Equal([MilestoneKinds.Era, MilestoneKinds.RaidRepelled, MilestoneKinds.CampFound, MilestoneKinds.CampPlundered, MilestoneKinds.HordeBeaten,
            MilestoneKinds.StrongholdTaken], all.Select(m => m.Kind));
        Assert.Equal([null, null, "evil", "evil", "evil", "evil"], all.Select(m => m.Side));
        Assert.Equal("town", all[0].Era);
        Assert.Equal(["soft", "hard"], Chief.Modes.Select(m => m.Id));
        Assert.True(Chief.ModeOf("soft")!.Setback);
        Assert.False(Chief.ModeOf("soft")!.HeroFallEnds);
        Assert.True(Chief.ModeOf("hard")!.HeroFallEnds);
        Assert.Equal((4, 4, 500, 500, 500), (Chief.Defeat.GraceDays, Chief.Defeat.RuinDays, Chief.Defeat.SetbackStockPermille, Chief.Defeat.SetbackGoldPermille,
            Chief.Defeat.SetbackBuildingsPermille));
        Assert.True(MilestoneKinds.IsDeed(MilestoneKinds.RaidRepelled));
        Assert.True(MilestoneKinds.IsDeed(MilestoneKinds.CampPlundered));
        Assert.False(MilestoneKinds.IsDeed(MilestoneKinds.Era));
        Assert.False(MilestoneKinds.IsDeed(MilestoneKinds.CampFound));

        // Shapes the rules cannot use are rejected.
        Assert.NotEmpty((Chief with { Modes = [new PartyModeDef("hard", false, true)] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Modes = [.. Chief.Modes, Chief.Modes[0]] }).CheckConsistency());
        Assert.Contains((Chief with { Arc = [.. Chief.Arc, new ArcActDef("raids", true, [new MilestoneDef("again", MilestoneKinds.RaidRepelled)])] }).CheckConsistency(),
            e => e.Path == "arc[3].id"); // a repeated act
        Assert.Single((Chief with { Arc = [.. Chief.Arc, new ArcActDef("more", true, [new MilestoneDef("beat_raid", MilestoneKinds.RaidRepelled)])] }).CheckConsistency()); // a milestone of another act
        Assert.Contains((Chief with { Arc = [Chief.Arc[1], Chief.Arc[0], Chief.Arc[2]] }).CheckConsistency(), e => e.Path == "arc[0].raids"); // no act without raids first
        ArcActDef bad = new("bad", true, [new MilestoneDef("a", MilestoneKinds.CampFound), new MilestoneDef("a", MilestoneKinds.Era)]);
        Assert.Equal(3, (Chief with { Arc = [.. Chief.Arc, bad] }).CheckConsistency().Count()); // no side, a repeated id, no era
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.RaidRepelled, Side: "evil").Problem());
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.HordeBeaten, Era: "town").Problem());
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.CampPlundered).Problem());
        Assert.Null(new MilestoneDef("x", MilestoneKinds.StrongholdTaken, Side: "evil").Problem());
        Assert.Null(new MilestoneDef("x", MilestoneKinds.Era, Era: "village").Problem());
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheMilestonesComeStrictlyInOrderAndTheLastOneWinsThePartyWhichGoesOn()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.True(world.Chief.IsDefault);
        Assert.True(PartyRules.HasRaids(sim));
        Assert.Equal(_arcIds, PartyRules.Arc(sim).Select(s => s.Milestone.Id));
        Assert.Equal(["founding", "raids", "war"], PartyRules.Acts(sim).Select(a => a.Id));
        Assert.Equal(("soft", PartyRules.None, 0), (PartyRules.Mode(sim).Id, PartyRules.Outcome(sim), PartyRules.Milestone(sim)));
        Assert.Equal(("founding", "found_town"), (PartyRules.NextStep(sim)?.Act.Id, PartyRules.NextMilestone(sim)?.Id));

        // The orc camps of this test only: two, nobody knows of them yet.
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Strategic));
        world.Factions.SettlementsList.Add(Camp(902, orc, SettlementState.Strategic));
        Assert.False(Scouting.IsKnownCamp(sim, 901));

        // Before the town no deed counts: a raid repelled and an orc camp plundered are not the next milestone.
        PartyRules.OnRaidRepelled(sim);
        PartyRules.OnCampPlundered(sim, orc);
        PartyRules.Update(sim, world);
        Assert.Equal(0, PartyRules.Milestone(sim));
        Assert.False(PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!).Met);

        // The town: the hour's look reaches the founding's milestone.
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(sim, world);
        Assert.Equal(1, PartyRules.Milestone(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "found_town" && e.Reason == "founding" && e.Amount == 1);
        Assert.Equal(("raids", "beat_raid"), (PartyRules.NextStep(sim)?.Act.Id, PartyRules.NextMilestone(sim)?.Id));

        // A plunder is no repelled raid; the raid repelled now counts. No camp is known, so the act waits for the track.
        PartyRules.OnCampPlundered(sim, orc);
        Assert.Equal(1, PartyRules.Milestone(sim));
        PartyRules.OnRaidRepelled(sim);
        Assert.Equal(2, PartyRules.Milestone(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "beat_raid" && e.Reason == "raids" && e.Amount == 2);
        Assert.Equal(new MilestoneProgress(0, 1, false), PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!));
        PartyRules.OnCampPlundered(sim, orc); // the camp is not found yet: no punishment counts
        PartyRules.Update(sim, world);
        Assert.Equal(2, PartyRules.Milestone(sim));

        // The word of camp 901 (a scout's report): found at the hour's look.
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, 901, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.True(Scouting.IsKnownCamp(sim, 901));
        PartyRules.Update(sim, world);
        Assert.Equal(3, PartyRules.Milestone(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "find_camp" && e.Reason == "raids");

        // The punishment: a human town plundered is none, an orc camp plundered is.
        PartyRules.OnCampPlundered(sim, Human(sim));
        Assert.Equal(3, PartyRules.Milestone(sim));
        PartyRules.OnCampPlundered(sim, orc);
        Assert.Equal(4, PartyRules.Milestone(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "punish_camp" && e.Reason == "raids" && e.Amount == 4);

        // The war: the Great Horde is next, and the hour does not win; the stronghold before the Horde counts nothing.
        Assert.Equal(("war", "beat_horde"), (PartyRules.NextStep(sim)?.Act.Id, PartyRules.NextMilestone(sim)?.Id));
        Assert.Equal(new MilestoneProgress(0, 1, false), PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!));
        PartyRules.Update(sim, world);
        Assert.Equal((PartyRules.None, 4), (PartyRules.Outcome(sim), PartyRules.Milestone(sim)));

        // The Horde beaten (the console's step here: HordeRulesTests beats it off for real); then the last camp falls: nobody is left to call
        // a Horde, so the stronghold counts — the party is won, in that tick.
        Assert.True(PartyRules.Step(sim));
        Assert.Equal("take_stronghold", PartyRules.NextMilestone(sim)?.Id);
        foreach (int id in new[] { 901, 902 })
        {
            int at = world.Factions.SettlementsList.FindIndex(r => r.Id == id);
            world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { State = SettlementState.Destroyed };
        }

        PartyRules.OnCampDestroyed(sim, orc);
        Assert.Equal((PartyRules.Victory, sim.Tick, 6), (world.Chief.Outcome, world.Chief.OutcomeTick, world.Chief.Milestone));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Victory && e.Name == "war");
        Assert.Null(PartyRules.NextMilestone(sim));
        Assert.True(PartyRules.Progress(sim, Chief.Arc[0].Milestones[0]).Met);

        // The game goes on: nothing more counts, nothing ends it; the console's victory and step are refused.
        int events = world.ChiefEvents.Count;
        PartyRules.OnRaidRepelled(sim);
        PartyRules.Update(sim, world);
        Assert.False(PartyRules.Win(sim));
        Assert.False(PartyRules.Step(sim));
        Assert.Equal(events, world.ChiefEvents.Count);
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Step();
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Refused && e.Reason == "no_center"); // decrees still work after a victory
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void AStateThatAlreadyHoldsCountsAtOnceWhenItsMilestoneComesUp()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Strategic));

        // A camp known long before its turn: nothing counts, the town is first.
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, 901, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        PartyRules.Update(sim, world);
        Assert.Equal(0, PartyRules.Milestone(sim));

        // The town, then the raid repelled: the camp is found in the same tick (the state holds as soon as it is next).
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(sim, world);
        Assert.Equal(1, PartyRules.Milestone(sim));
        PartyRules.OnRaidRepelled(sim);
        Assert.Equal(3, PartyRules.Milestone(sim));
        Assert.Equal(2, world.ChiefEvents.Count(e => e.Kind == ChiefEventKind.MilestoneReached && e.Tick == sim.Tick && e.Reason == "raids"));
        Assert.Equal("punish_camp", PartyRules.NextMilestone(sim)?.Id);

        // A camp burnt counts as a plunder too (the punishment), and a destroyed camp stays found though it leaves the map. It was the last
        // camp of the evil side: nobody is left to call a Great Horde, so the war's two milestones count in the same tick and the arc cannot
        // stall on a Horde that never comes (step 2 wave 2.5).
        Assert.Equal(1, PartyRules.Camps(sim, "evil"));
        int at = world.Factions.SettlementsList.FindIndex(r => r.Id == 901);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { State = SettlementState.Destroyed };
        Assert.False(Scouting.IsKnownCamp(sim, 901));
        PartyRules.OnCampDestroyed(sim, orc);
        Assert.True(PartyRules.Progress(sim, Chief.Arc[1].Milestones[1]).Met);
        Assert.Equal((PartyRules.Victory, 6), (world.Chief.Outcome, world.Chief.Milestone));
        Assert.Equal(["punish_camp", "beat_horde", "take_stronghold"],
            world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.MilestoneReached && e.Tick == sim.Tick && e.Amount >= 4).Select(e => e.Name));
        Assert.False(Core.Factions.HordeRules.IsBeaten(sim)); // no Horde was ever beaten: the milestone counts the empty field
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void EveryEvilCampDestroyedBeforeTheTownLetsTheArcRunToTheVictoryAfterIt()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Destroyed));
        world.Factions.SettlementsList.Add(Camp(902, orc, SettlementState.Destroyed));
        Assert.Equal(PartyRules.Camps(sim, "evil"), PartyRules.CampsDestroyed(sim, "evil"));

        // Burnt before the town: no raid can come and no camp is left to plunder. The deeds hold as states, but the town is first.
        PartyRules.OnCampDestroyed(sim, orc);
        PartyRules.Update(sim, world);
        Assert.Equal((PartyRules.None, 0), (world.Chief.Outcome, world.Chief.Milestone));
        Assert.Equal(new MilestoneProgress(1, 1, false), PartyRules.Progress(sim, Chief.Arc[1].Milestones[0]));
        Assert.Equal(new MilestoneProgress(1, 1, false), PartyRules.Progress(sim, Chief.Arc[1].Milestones[2]));

        // The town: the hour's look reaches every milestone in order, the deeds nobody can do any more among them, and wins the party.
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(sim, world);
        Assert.Equal((PartyRules.Victory, 6, sim.Tick), (world.Chief.Outcome, world.Chief.Milestone, world.Chief.OutcomeTick));
        Assert.Equal(_arcIds, world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.MilestoneReached).Select(e => e.Name));
        Assert.Equal([1, 2, 3, 4, 5, 6], world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.MilestoneReached).Select(e => e.Amount));

        // A camp of the side still standing keeps the deeds deeds: the arc waits at the raid until one is repelled.
        Simulation live = NewGame();
        live.World!.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        live.World.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Destroyed));
        live.World.Factions.SettlementsList.Add(Camp(902, orc, SettlementState.Strategic));
        live.World.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(live, live.World);
        Assert.Equal((PartyRules.None, "beat_raid"), (live.World.Chief.Outcome, PartyRules.NextMilestone(live)?.Id));
        Assert.Equal(new MilestoneProgress(0, 1, false), PartyRules.Progress(live, PartyRules.NextMilestone(live)!));
    }

    // Step 4, wave 4.13 (A3-21): a taken camp never raids, calls or joins the Horde, so the last camp of the side taken (the rest burnt) lets
    // the arc run on like the last one burnt; taken back by its clan it holds the arc again.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheLastEvilCampTakenLetsTheArcRunOnLikeTheLastOneBurnt()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Destroyed));
        world.Factions.SettlementsList.Add(Camp(902, orc, SettlementState.Subjugated) with { SubjugatedSinceTick = sim.Tick });
        Assert.NotEqual(PartyRules.Camps(sim, "evil"), PartyRules.CampsDestroyed(sim, "evil"));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        Simulation free = NewGame();
        free.World!.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        free.World.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Destroyed));
        free.World.Factions.SettlementsList.Add(Camp(902, orc, SettlementState.Strategic));
        free.World.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");

        PartyRules.Update(sim, world);
        PartyRules.Update(free, free.World);

        Assert.Equal((PartyRules.Victory, 6), (world.Chief.Outcome, world.Chief.Milestone));
        Assert.Equal((PartyRules.None, "beat_raid"), (free.World.Chief.Outcome, PartyRules.NextMilestone(free)?.Id));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void ThePunishmentCountsOnceTheLastEvilCampFellWhileTheRaidWasNext()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Strategic));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(sim, world);
        Assert.Equal("beat_raid", PartyRules.NextMilestone(sim)?.Id);

        // The camp burnt while the raid is next: its plunder is no repelled raid, but no camp is left to raid or be punished, so the act
        // and the war are played through in that tick, in order.
        int at = world.Factions.SettlementsList.FindIndex(r => r.Id == 901);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { State = SettlementState.Destroyed };
        PartyRules.OnCampDestroyed(sim, orc);
        Assert.Equal((PartyRules.Victory, 6), (world.Chief.Outcome, world.Chief.Milestone));
        Assert.Equal(["beat_raid", "find_camp", "punish_camp", "beat_horde", "take_stronghold"],
            world.ChiefEvents.Where(e => e.Kind == ChiefEventKind.MilestoneReached && e.Amount >= 2).Select(e => e.Name));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "FR-WAR-05")]
    public void AStandFoundAndBurntCountsForTheCampToFindAndPunishButALeftStandDoesNot()
    {
        // Step 3b, wave 3б.9 (P-314): the arc's «find_camp» and «punish_camp» count a raid's stand («stands» in chief.json).
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        byte orc = Orc(sim);
        world.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Strategic));
        world.Factions.SettlementsList.Add(Stand(903, 901, orc, SettlementState.Strategic, leave: 5000));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(sim, world);
        PartyRules.OnRaidRepelled(sim);
        Assert.Equal("find_camp", PartyRules.NextMilestone(sim)?.Id);
        MilestoneDef find = PartyRules.NextMilestone(sim)!;
        Assert.True(find.Stands);

        // The stand seen (a scout's word): found for the milestone that counts stands, not for one that does not.
        world.Factions.Intel.Set(new IntelRecord(FactionIds.Player, 903, sim.Tick, 4, 4, 0, 0, 0, 0, false, [], 0, sim.Tick));
        Assert.False(PartyRules.Progress(sim, find with { Stands = false }).Met);
        PartyRules.Update(sim, world);
        Assert.Equal("punish_camp", PartyRules.NextMilestone(sim)?.Id);

        // Its punishment: a stand plundered counts for «punish_camp», not for a milestone without stands.
        MilestoneDef punish = PartyRules.NextMilestone(sim)!;
        Assert.False(PartyRules.Progress(sim, punish with { Stands = false }).Met);
        PartyRules.OnCampPlundered(sim, orc, stand: true);
        Assert.Equal("beat_horde", PartyRules.NextMilestone(sim)?.Id);

        // A stand taken before its turn stays taken: both milestones count in the tick the raid is repelled. A stand its clan left counts nothing.
        Simulation early = NewGame();
        GameWorld w = early.World!;
        w.Factions.SettlementsList.RemoveAll(r => r.Faction == orc);
        w.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Strategic));
        w.Factions.SettlementsList.Add(Stand(903, 901, orc, SettlementState.Destroyed, leave: 5000));
        w.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(early, w);
        PartyRules.OnRaidRepelled(early);
        Assert.Equal("find_camp", PartyRules.NextMilestone(early)?.Id);
        Assert.False(StandRules.IsTaken(w.Factions.Settlements.Single(s => s.Id == 903)));

        int at = w.Factions.SettlementsList.FindIndex(r => r.Id == 903);
        w.Factions.SettlementsList[at] = w.Factions.SettlementsList[at] with { LeaveTick = FactionTable.Never };
        Assert.True(StandRules.IsTaken(w.Factions.Settlements.Single(s => s.Id == 903)));
        PartyRules.Update(early, w);
        Assert.Equal("beat_horde", PartyRules.NextMilestone(early)?.Id);
        Assert.Equal(["find_camp", "punish_camp"], w.ChiefEvents.Where(e => e.Kind == ChiefEventKind.MilestoneReached && e.Tick == early.Tick && e.Amount >= 3)
            .Select(e => e.Name));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void APeacefulPartyPlaysTheFoundingOnlyAndTheTownWinsItForFreePlay()
    {
        Simulation sim = PeacefulGame();
        GameWorld world = sim.World!;
        Assert.False(PartyRules.HasRaids(sim));
        Assert.Equal(["founding"], PartyRules.Acts(sim).Select(a => a.Id));
        Assert.Equal(["found_town"], PartyRules.Arc(sim).Select(s => s.Milestone.Id));

        // A raid repelled counts nothing (and none comes on this difficulty: RaidDecisionTests); the town wins the party in the hour's look.
        PartyRules.OnRaidRepelled(sim);
        PartyRules.Update(sim, world);
        Assert.Equal(0, PartyRules.Milestone(sim));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("town");
        PartyRules.Update(sim, world);
        Assert.Equal((PartyRules.Victory, 1), (world.Chief.Outcome, world.Chief.Milestone));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "found_town" && e.Reason == "founding" && e.Amount == 1);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Victory && e.Name == "founding");

        // Free play: nothing more counts, the console's step is refused, the game runs on.
        int events = world.ChiefEvents.Count(e => e.Kind is ChiefEventKind.MilestoneReached or ChiefEventKind.Victory);
        Assert.False(PartyRules.Step(sim));
        Assert.False(PartyRules.Win(sim));
        sim.Step(10);
        Assert.Equal(PartyRules.Victory, PartyRules.Outcome(sim));
        Assert.Equal(events, world.ChiefEvents.Count(e => e.Kind is ChiefEventKind.MilestoneReached or ChiefEventKind.Victory));

        // A peaceful save holds at most the founding's milestone.
        Assert.True(Load(sim, c => c));
        Assert.False(Load(sim, c => c with { Milestone = 2 }));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-05")]
    public void TheModeIsChosenOnTheFirstDayOnly()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.True(PartyRules.CanChooseMode(sim));
        sim.Enqueue(new ChooseModeCommand("hard"));
        sim.Enqueue(new ChooseModeCommand("hard"));
        sim.Enqueue(new ChooseModeCommand("iron"));
        sim.Step();
        Assert.Equal("hard", PartyRules.Mode(sim).Id);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.ModeChosen && e.Name == "hard");
        Assert.Equal(2, world.ChiefEvents.Count(e => e.Kind == ChiefEventKind.Refused && e.Name == ChooseModeCommand.KindName));

        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, sim.Calendar.TicksPerDay + 1);
        Assert.False(PartyRules.CanChooseMode(sim));
        sim.Enqueue(new ChooseModeCommand("soft"));
        sim.Step();
        Assert.Equal("hard", PartyRules.Mode(sim).Id);
        Assert.Equal("the mode is chosen at the start", world.ChiefEvents[^1].Reason);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void AHeroWhoNeverFoundsASettlementLosesToTheRuinAndAResidentStopsTheClock()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        DefeatDef defeat = Chief.Defeat;
        long day = sim.Calendar.TicksPerDay;

        // The founding's days count nothing; then the clock starts with a letter, and a resident stops it.
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, (defeat.GraceDays * day) - 1);
        Assert.Equal(-1, world.Chief.RuinSinceTick);
        Assert.True(world.Chief.IsDefault);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, (defeat.GraceDays * day) + 1);
        Assert.Equal(defeat.GraceDays * day, world.Chief.RuinSinceTick);
        Assert.Equal(defeat.RuinDays, PartyRules.RuinDaysLeft(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Deserted && e.Amount == defeat.RuinDays);

        Build(sim, "campfire");
        EntityId resident = Core.Tests.Residents.ResidentTestWorld.Spawn(sim, "farmer");
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, sim.Tick + (day / Calendar.HoursPerDay) + 1);
        Assert.Equal(-1, world.Chief.RuinSinceTick);
        Assert.Equal(-1, PartyRules.RuinDaysLeft(sim));

        // Gone again: the clock starts over and the ruin ends the party after its days.
        sim.Buffer.Destroy(resident);
        sim.Step();
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, sim.Tick + (day / Calendar.HoursPerDay) + 1);
        long since = world.Chief.RuinSinceTick;
        Assert.True(since > 0);
        Core.Tests.Residents.ResidentTestWorld.StepTo(sim, since + (defeat.RuinDays * day) + 1);
        Assert.Equal((PartyRules.Defeat, since + (defeat.RuinDays * day)), (world.Chief.Outcome, world.Chief.OutcomeTick));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Defeat && e.Reason == PartyRules.RuinReason);

        // A lost party proclaims no decree.
        Assert.Equal(EdictRefusal.Over, EdictRules.Check(sim, "martial_law"));
        Assert.Equal(EdictRefusal.Over, EdictRules.CheckFeast(sim));
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheCenterFallenWithNobodyLeftSetsTheSettlementBackInTheSoftModeAndEndsTheHardOne()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        EntityId second = Build(sim, "storage");
        EntityId[] houses = [Build(sim, "house"), Build(sim, "house"), Build(sim, "house")];
        JobTestWorld.Fill(sim, storage, "wood", 41);
        JobTestWorld.Fill(sim, second, "stone", 10);
        world.Treasury = 101;
        EntityId farmer = Core.Tests.Residents.ResidentTestWorld.Spawn(sim, "farmer");
        int buildings = world.Buildings.Count;

        // With a resident left, the fall is only the raid's loot.
        PartyRules.OnCenterFell(sim);
        Assert.Equal((0, 101), (world.Chief.Setbacks, world.Treasury));

        sim.Buffer.Destroy(farmer);
        sim.Step();
        PartyRules.OnCenterFell(sim);
        Assert.Equal(1, world.Chief.Setbacks);
        Assert.Equal(50, world.Treasury); // half, rounded up, is lost
        Assert.Equal(20, JobTestWorld.StoredEverywhere(sim, "wood")); // 41 → 20
        Assert.Equal(5, JobTestWorld.StoredEverywhere(sim, "stone"));
        int candidates = buildings - 2; // not the center; not the last storage once the other fell
        Assert.True(world.Buildings.Count < buildings);
        Assert.Equal(buildings - (candidates / 2), world.Buildings.Count);
        Assert.NotEqual(EntityId.None, Construction.FindCenter(sim));
        Assert.Contains(world.Buildings.Entities.ToArray(), b => Storages.IsAvailableStorage(sim, b));
        ChiefEvent setback = world.ChiefEvents.Last(e => e.Kind == ChiefEventKind.Setback);
        Assert.Equal(("51", "26", candidates / 2), (setback.Name, setback.Reason, setback.Amount));
        Assert.Equal(PartyRules.None, world.Chief.Outcome);
        _ = houses;

        // The hard mode ends the party instead.
        Simulation hard = NewGame();
        hard.Enqueue(new ChooseModeCommand("hard"));
        hard.Step();
        Build(hard, "campfire");
        PartyRules.OnCenterFell(hard);
        Assert.Equal(PartyRules.Defeat, hard.World!.Chief.Outcome);
        Assert.Equal(PartyRules.FallenReason, hard.World.ChiefEvents.Last(e => e.Kind == ChiefEventKind.Defeat).Reason);
        Assert.Equal(0, hard.World.Chief.Setbacks);
    }

    [Fact]
    [Trait("Req", "FR-HERO-09")]
    public void TheChiefFallingEndsOnlyTheHardMode()
    {
        Simulation soft = NewGame();
        HeroRules.GoDown(soft, soft.World!, soft.World!.HeroEntity);
        Assert.Equal(PartyRules.None, soft.World.Chief.Outcome);

        Simulation hard = NewGame();
        hard.Enqueue(new ChooseModeCommand("hard"));
        hard.Step();
        HeroRules.GoDown(hard, hard.World!, hard.World!.HeroEntity);
        Assert.Equal(PartyRules.Defeat, hard.World.Chief.Outcome);
        Assert.Equal(PartyRules.HeroReason, hard.World.ChiefEvents.Last(e => e.Kind == ChiefEventKind.Defeat).Reason);

        // The console's ways: refused once the party is over.
        Assert.False(PartyRules.LoseNow(hard, "console"));
        Assert.False(PartyRules.SetBackNow(hard));
        Assert.False(PartyRules.Step(hard));
        hard.Enqueue(new DevPartyCommand("win"));
        hard.Enqueue(new DevPartyCommand("fly"));
        hard.Step();
        Assert.Equal(2, hard.World.ChiefEvents.Count(e => e.Kind == ChiefEventKind.Refused && e.Name == DevPartyCommand.KindName));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void ThePartySavesLoadsAndGoesOnLikeTheRunAndAnInconsistentOneIsRejected()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        world.Treasury = 200;
        sim.Enqueue(new ChooseModeCommand("hard"));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        sim.Enqueue(new HoldFeastCommand());
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Enqueue(new DevPartyCommand("step"));
        sim.Step();
        world.Chief.Setbacks = 1;
        world.Chief.RuinSinceTick = sim.Tick;
        Assert.Equal(["martial_law"], world.Chief.Edicts);
        Assert.True(EdictRules.FeastInForce(sim));
        Assert.Equal(1, world.Chief.Milestone);

        byte[] bytes = SaveGame.ToBytes(sim);
        string json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true))).Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("\"ruinTick\":", json, StringComparison.Ordinal);
        Assert.Contains("\"setbacks\":1", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"goal\":\"", json, StringComparison.Ordinal); // step 2 wave 2.5: one arc, no goal id to store (a mover's goal is a number)
        Simulation restored = SaveGame.Read(bytes, SimTestData.Real).Simulation!;
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        ChiefState back = restored.World!.Chief;
        Assert.Equal((world.Chief.Mode, world.Chief.Milestone, world.Chief.Outcome, world.Chief.RuinSinceTick, world.Chief.Setbacks),
            (back.Mode, back.Milestone, back.Outcome, back.RuinSinceTick, back.Setbacks));
        Assert.Equal(world.Chief.Edicts, back.Edicts);
        Assert.Equal(world.Chief.FeastUntilTick, back.FeastUntilTick);
        Assert.Equal(ChiefRules.Effect(sim, TalentEffects.ArrivalPeople), ChiefRules.Effect(restored, TalentEffects.ArrivalPeople));

        // Both go on through the end of the feast: the same ticks, the same effects, the same bytes.
        long end = world.Chief.FeastUntilTick + 10;
        while (sim.Tick < end)
        {
            sim.Step();
            restored.Step();
            Assert.Equal(ChiefRules.Effect(sim, TalentEffects.BuildPermille), ChiefRules.Effect(restored, TalentEffects.BuildPermille));
        }

        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(restored));

        // A save that never used the ruin clock or the setbacks writes neither (the format of a v24 file stays as it was).
        (Simulation plain, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        string plainJson = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(plain, new SaveWriteOptions(Indented: true)));
        Assert.DoesNotContain("ruinTick", plainJson, StringComparison.Ordinal);
        Assert.DoesNotContain("setbacks", plainJson, StringComparison.Ordinal);

        int arc = PartyRules.Arc(sim).Count;
        Assert.False(Load(sim, c => c with { Mode = "iron" }));
        Assert.False(Load(sim, c => c with { Milestone = arc + 1 })); // beyond the arc
        Assert.False(Load(sim, c => c with { Milestone = -1 }));
        Assert.True(Load(sim, c => c with { Milestone = arc, Outcome = PartyRules.Victory, OutcomeTick = sim.Tick })); // played through
        Assert.False(Load(sim, c => c with { Outcome = "lost" }));
        Assert.False(Load(sim, c => c with { Outcome = PartyRules.Victory })); // without its tick
        Assert.False(Load(sim, c => c with { OutcomeTick = 5 })); // a tick without an outcome
        Assert.False(Load(sim, c => c with { RuinSinceTick = sim.Tick + 10 }));
        Assert.False(Load(sim, c => c with { Setbacks = -1 }));
        // Step 2 wave 2.4b: the decrees that are on are known and in data order; the feast in force ends after the save and within its hours.
        long hours = Chief.EraFeast.Hours * EdictRules.TicksPerHour(sim);
        Assert.False(Load(sim, c => c with { Edicts = ["nap"] }));
        Assert.False(Load(sim, c => c with { Edicts = ["feast"] }));
        Assert.False(Load(sim, c => c with { Edicts = ["martial_law", "martial_law"] }));
        Assert.False(Load(sim, c => c with { Edicts = ["martial_law", "call_wanderers"] })); // out of data order
        Assert.False(Load(sim, c => c with { FeastUntilTick = sim.Tick }));
        Assert.False(Load(sim, c => c with { FeastUntilTick = sim.Tick + hours + 1 }));
        Assert.True(Load(sim, c => c with { Edicts = ["call_wanderers", "martial_law"], FeastUntilTick = sim.Tick + hours }));
        Assert.True(Load(sim, c => c));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheNewCommandsWaitInASaveAndRunLikeTheUninterruptedGame()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        sim.World!.Treasury = 100;
        ISimCommand[] commands = [new ChooseModeCommand("hard"), new SetEdictCommand("martial_law", true), new DevPartyCommand("step")];
        foreach (ISimCommand command in commands)
        {
            sim.Enqueue(command);
            Assert.Throws<ArgumentNullException>(() => command.Execute(null!));
            Assert.Throws<ArgumentNullException>(() => WriteState(command, null!));
            var writer = new Core.Determinism.StateWriter();
            WriteState(command, writer);
            Assert.True(writer.Length > 0);
            Assert.Equal(command, CommandDto.FromCommand(command).ToCommand());
        }

        Simulation restored = SaveGame.Read(SaveGame.ToBytes(sim), SimTestData.Real).Simulation!;
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes())); // the pending commands hash alike
        sim.Step();
        restored.Step();
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(("hard", 1), (restored.World!.Chief.Mode, restored.World.Chief.Milestone));
        Assert.Contains(restored.World.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "found_town" && e.Reason == "founding");
        Assert.Single(restored.World.Chief.Edicts);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void TheConsoleShowsTheArcAndQueuesItsCommands()
    {
        Simulation sim = NewGame();
        var console = new Core.DevConsole.DevConsole(new Core.DevConsole.DevConsoleContext(new Core.DevConsole.SimulationHolder(sim), new TickScheduler(10),
            new Core.Logging.SimLog(), sim.Content, Path.GetTempPath()));
        Core.DevConsole.ConsoleResult status = console.Execute("party");
        Assert.True(status.Success);
        Assert.Contains(status.Lines, l => l.Contains("arc: 0/6 milestones in 3 acts; mode soft", StringComparison.Ordinal));
        Assert.Contains(status.Lines, l => l.Contains("[ ] founding: found_town", StringComparison.Ordinal));
        Assert.Contains(status.Lines, l => l.Contains("[ ] war: take_stronghold", StringComparison.Ordinal));
        Assert.True(console.Execute("party mode hard").Success);
        Assert.Contains("on queued", console.Execute("party edict martial_law").Lines[0], StringComparison.Ordinal);
        Assert.True(console.Execute("party feast").Success);
        Assert.True(console.Execute("party step").Success);
        Core.DevConsole.ConsoleResult goal = console.Execute("party goal conquer_orcs"); // step 2 wave 2.5: no goal to choose
        Assert.False(goal.Success);
        Assert.StartsWith("Usage: party [mode id", goal.Lines[0], StringComparison.Ordinal);
        Assert.False(console.Execute("party mode iron").Success);
        Assert.False(console.Execute("party edict nap").Success);
        Assert.False(console.Execute("party edict feast").Success); // the era's feast is no toggle
        Assert.False(console.Execute("party fly").Success);
        Assert.False(console.Execute("party a b c").Success);
        sim.Step();
        Assert.Equal(("hard", 1), (sim.World!.Chief.Mode, sim.World.Chief.Milestone));
        Assert.Contains(console.Execute("party").Lines, l => l.Contains("[x] founding: found_town", StringComparison.Ordinal));
        Assert.Contains(console.Execute("party").Lines, l => l.Contains("decrees: none (0 gold a day); feast of the era: closed", StringComparison.Ordinal)); // no center: refused

        // A peaceful party's arc is the founding only, and the console says why.
        var peaceful = new Core.DevConsole.DevConsole(new Core.DevConsole.DevConsoleContext(new Core.DevConsole.SimulationHolder(PeacefulGame()), new TickScheduler(10),
            new Core.Logging.SimLog(), sim.Content, Path.GetTempPath()));
        Assert.Contains(peaceful.Execute("party").Lines, l => l.Contains("arc: 0/1 milestones in 1 acts (no raids: the acts of the raids are skipped)", StringComparison.Ordinal));
    }

    // The commands' own state writers (the queue hashes them while they wait).
    private static void WriteState(ISimCommand command, Core.Determinism.StateWriter writer)
    {
        switch (command)
        {
            case SetEdictCommand c:
                c.WriteState(writer);
                break;
            case ChooseModeCommand c:
                c.WriteState(writer);
                break;
            case DevPartyCommand c:
                c.WriteState(writer);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command));
        }
    }

    private static SettlementRecord Camp(int id, byte faction, SettlementState state) =>
        new(id, faction, 1, 1, 0, 0, 0, state, FactionTable.Never, AssaultMode.None, FactionTable.Never);

    // A raid's stand of camp `owner` (step 3b, wave 3б.8), left at tick `leave`.
    private static SettlementRecord Stand(int id, int owner, byte faction, SettlementState state, long leave) =>
        Camp(id, faction, state) with { Kind = SettlementKind.Stand, Owner = owner, LeaveTick = leave };

    // Restores the state of `sim` with its chief edited; false when the simulation rejects it.
    private static bool Load(Simulation sim, Func<ChiefSnapshot, ChiefSnapshot> edit)
    {
        SimulationState state = sim.CaptureState();
        SimulationState edited = state with { World = state.World! with { Chief = edit(state.World.Chief!) } };
        try
        {
            Simulation.Restore(sim.Content, edited);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
