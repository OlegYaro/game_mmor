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
/// The party (wave 5b, ADR 0027; plan §2.K, owner's decisions Q1 and Q2): the goal with its milestones in the data (deeds count
/// when they happen, the state every hour, a later milestone marks the earlier ones), the victory and the game going on after it,
/// the goal chosen until its first milestone and the mode on the first day, the fall of the center with nobody left (the soft
/// mode's setback, the hard mode's end), the hero's fall in the hard mode, the ruin of an empty settlement (the bot «idle»), and all
/// of it through a save.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class PartyTests
{
    private static ChiefBalanceDef Chief => SimTestData.Real.Chief;

    private static byte Orc(Simulation sim) => FactionIds.TryOfRace(sim.Content, "orc", out byte f) ? f : throw new InvalidOperationException("no orcs");

    private static byte Human(Simulation sim) => FactionIds.TryOfRace(sim.Content, "human", out byte f) ? f : throw new InvalidOperationException("no humans");

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheGoalsModesAndTheFallHaveTheAgreedShape()
    {
        Assert.Empty(Chief.CheckConsistency());
        Assert.Equal("conquer_orcs", Chief.DefaultGoal);
        Assert.Equal(["beat_raid", "plunder_camp", "destroy_camp", "beat_horde", "take_stronghold"], Chief.GoalOf(null)!.Milestones.Select(m => m.Id)); // wave 4b (Г7)
        Assert.Equal(["king_village", "king_town", "king_fortress"], Chief.GoalOf("become_king")!.Milestones.Select(m => m.Id));
        Assert.Equal(["soft", "hard"], Chief.Modes.Select(m => m.Id));
        Assert.True(Chief.ModeOf("soft")!.Setback);
        Assert.False(Chief.ModeOf("soft")!.HeroFallEnds);
        Assert.True(Chief.ModeOf("hard")!.HeroFallEnds);
        Assert.Equal((4, 4, 500, 500, 500), (Chief.Defeat.GraceDays, Chief.Defeat.RuinDays, Chief.Defeat.SetbackStockPermille, Chief.Defeat.SetbackGoldPermille,
            Chief.Defeat.SetbackBuildingsPermille));
        Assert.True(MilestoneKinds.IsDeed(MilestoneKinds.RaidRepelled));
        Assert.False(MilestoneKinds.IsDeed(MilestoneKinds.Era));

        // Shapes the rules cannot use are rejected.
        Assert.NotEmpty((Chief with { DefaultGoal = "nap" }).CheckConsistency());
        Assert.NotEmpty((Chief with { Modes = [new PartyModeDef("hard", false, true)] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Modes = [.. Chief.Modes, Chief.Modes[0]] }).CheckConsistency());
        Assert.NotEmpty((Chief with { Goals = [.. Chief.Goals, Chief.Goals[0]] }).CheckConsistency());
        PartyGoalDef bad = new("bad", [new MilestoneDef("a", MilestoneKinds.CampsDestroyed), new MilestoneDef("a", MilestoneKinds.Era)]);
        Assert.Equal(3, (Chief with { Goals = [.. Chief.Goals, bad] }).CheckConsistency().Count()); // no side, a repeated id, no era
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.Population, Era: "village").Problem());
        Assert.NotNull(new MilestoneDef("x", MilestoneKinds.ChiefLevel, Side: "evil").Problem());
        Assert.Null(new MilestoneDef("x", MilestoneKinds.CampsAllDestroyed, Side: "evil").Problem());
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheMilestonesComeFromTheDeedsAndTheStateAndTheLastOneWinsThePartyWhichGoesOn()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        Assert.True(world.Chief.IsDefault);
        Assert.Equal(("conquer_orcs", "soft", PartyRules.None, 0), (PartyRules.Goal(sim).Id, PartyRules.Mode(sim).Id, PartyRules.Outcome(sim), PartyRules.Milestone(sim)));
        Assert.Equal("beat_raid", PartyRules.NextMilestone(sim)?.Id);

        // A human town plundered is no milestone of the conquest; a repelled raid is the first.
        PartyRules.OnCampPlundered(sim, Human(sim));
        Assert.Equal(0, PartyRules.Milestone(sim));
        PartyRules.OnRaidRepelled(sim);
        Assert.Equal(1, PartyRules.Milestone(sim));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "beat_raid" && e.Reason == "conquer_orcs" && e.Amount == 1);

        // Two orc camps: one destroyed reaches «plunder» and «destroy one» at once; the hourly look does not win yet.
        byte orc = Orc(sim);
        foreach (SettlementRecord other in world.Factions.Settlements.Where(r => r.Faction == orc).ToArray())
        {
            world.Factions.SettlementsList.Remove(other);
        }

        world.Factions.SettlementsList.Add(Camp(901, orc, SettlementState.Destroyed));
        world.Factions.SettlementsList.Add(Camp(902, orc, SettlementState.Strategic));
        Assert.Equal((2, 1), (PartyRules.Camps(sim, "evil"), PartyRules.CampsDestroyed(sim, "evil")));
        PartyRules.OnCampDestroyed(sim, orc);
        Assert.Equal(3, PartyRules.Milestone(sim));
        Assert.Equal(new MilestoneProgress(0, 1, false), PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!)); // wave 4b: the Great Horde next
        PartyRules.Update(sim, world);
        Assert.Equal(PartyRules.None, PartyRules.Outcome(sim));

        // The last camp falls: nobody is left to call a Horde, so the stronghold milestone counts — the party is won, in that tick.
        int last = world.Factions.SettlementsList.FindIndex(r => r.Id == 902);
        world.Factions.SettlementsList[last] = world.Factions.SettlementsList[last] with { State = SettlementState.Destroyed };
        PartyRules.OnCampDestroyed(sim, orc);
        Assert.Equal((PartyRules.Victory, sim.Tick, 5), (world.Chief.Outcome, world.Chief.OutcomeTick, world.Chief.Milestone));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Victory && e.Name == "conquer_orcs");
        Assert.Null(PartyRules.NextMilestone(sim));
        Assert.True(PartyRules.Progress(sim, Chief.GoalOf(null)!.Milestones[0]).Met);

        // The game goes on: nothing more counts, nothing ends it, the goal no longer changes; the console's victory is refused.
        int events = world.ChiefEvents.Count;
        PartyRules.OnRaidRepelled(sim);
        PartyRules.Update(sim, world);
        Assert.False(PartyRules.Win(sim));
        Assert.False(PartyRules.CanChooseGoal(sim));
        Assert.Equal(events, world.ChiefEvents.Count);
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Step();
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Refused && e.Reason == "no_center"); // decrees still work after a victory
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheGoalIsChosenUntilItsFirstMilestoneAndTheStateItAlreadyMeetsCountsAtOnce()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        sim.Enqueue(new ChooseGoalCommand("become_king"));
        sim.Step();
        Assert.Equal(("become_king", 0), (world.Chief.Goal, world.Chief.Milestone));
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.GoalChosen && e.Name == "become_king");
        Assert.Equal(new MilestoneProgress(1, 2, false), PartyRules.Progress(sim, PartyRules.NextMilestone(sim)!)); // the camp (1) of the village (2)

        // The same goal again, an unknown one: refused; back to the default: stored empty (a game that never chose hashes as before).
        sim.Enqueue(new ChooseGoalCommand("become_king"));
        sim.Enqueue(new ChooseGoalCommand("nap"));
        sim.Enqueue(new ChooseGoalCommand(string.Empty));
        sim.Step();
        Assert.Equal(3, world.ChiefEvents.Count(e => e.Kind == ChiefEventKind.Refused && e.Name == ChooseGoalCommand.KindName));
        sim.Enqueue(new ChooseGoalCommand("conquer_orcs"));
        sim.Step();
        Assert.Equal(string.Empty, world.Chief.Goal);
        Assert.Equal("conquer_orcs", PartyRules.Goal(sim).Id);

        // Once a milestone is reached the goal stays.
        sim.Enqueue(new ChooseGoalCommand("become_king"));
        sim.Enqueue(new DevPartyCommand("step"));
        sim.Step();
        Assert.Equal(1, world.Chief.Milestone);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.MilestoneReached && e.Name == "king_village");
        sim.Enqueue(new ChooseGoalCommand("conquer_orcs"));
        sim.Step();
        Assert.Equal("become_king", world.Chief.Goal);
        Assert.Equal("the goal is set once its first milestone is reached", world.ChiefEvents[^1].Reason);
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
        sim.Enqueue(new ChooseGoalCommand("become_king"));
        world.ReachedEra = Core.Tests.War.RaidTestWorld.Id("village");
        sim.Enqueue(new HoldFeastCommand());
        sim.Enqueue(new SetEdictCommand("martial_law", true));
        sim.Step();
        world.Chief.Setbacks = 1;
        world.Chief.RuinSinceTick = sim.Tick;
        Assert.Equal(["martial_law"], world.Chief.Edicts);
        Assert.True(EdictRules.FeastInForce(sim));

        byte[] bytes = SaveGame.ToBytes(sim);
        string json = System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true))).Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("\"ruinTick\":", json, StringComparison.Ordinal);
        Assert.Contains("\"setbacks\":1", json, StringComparison.Ordinal);
        Simulation restored = SaveGame.Read(bytes, SimTestData.Real).Simulation!;
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        ChiefState back = restored.World!.Chief;
        Assert.Equal((world.Chief.Goal, world.Chief.Mode, world.Chief.Milestone, world.Chief.Outcome, world.Chief.RuinSinceTick, world.Chief.Setbacks),
            (back.Goal, back.Mode, back.Milestone, back.Outcome, back.RuinSinceTick, back.Setbacks));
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

        Assert.False(Load(sim, c => c with { Goal = "nap" }));
        Assert.False(Load(sim, c => c with { Mode = "iron" }));
        Assert.False(Load(sim, c => c with { Milestone = 9 }));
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
        ISimCommand[] commands = [new ChooseModeCommand("hard"), new ChooseGoalCommand("become_king"), new SetEdictCommand("martial_law", true), new DevPartyCommand("step")];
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
        Assert.Equal(("become_king", "hard", 1), (restored.World!.Chief.Goal, restored.World.Chief.Mode, restored.World.Chief.Milestone));
        Assert.Single(restored.World.Chief.Edicts);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    public void TheConsoleShowsThePartyAndQueuesItsCommands()
    {
        Simulation sim = NewGame();
        var console = new Core.DevConsole.DevConsole(new Core.DevConsole.DevConsoleContext(new Core.DevConsole.SimulationHolder(sim), new TickScheduler(10),
            new Core.Logging.SimLog(), sim.Content, Path.GetTempPath()));
        Core.DevConsole.ConsoleResult status = console.Execute("party");
        Assert.True(status.Success);
        Assert.Contains(status.Lines, l => l.Contains("goal conquer_orcs: 0/5", StringComparison.Ordinal)); // wave 4b: the Horde and the stronghold
        Assert.Contains(status.Lines, l => l.Contains("[ ] beat_raid", StringComparison.Ordinal));
        Assert.True(console.Execute("party goal become_king").Success);
        Assert.True(console.Execute("party mode hard").Success);
        Assert.Contains("on queued", console.Execute("party edict martial_law").Lines[0], StringComparison.Ordinal);
        Assert.True(console.Execute("party feast").Success);
        Assert.True(console.Execute("party step").Success);
        Assert.False(console.Execute("party goal nap").Success);
        Assert.False(console.Execute("party mode iron").Success);
        Assert.False(console.Execute("party edict nap").Success);
        Assert.False(console.Execute("party edict feast").Success); // the era's feast is no toggle
        Assert.False(console.Execute("party fly").Success);
        Assert.False(console.Execute("party a b c").Success);
        sim.Step();
        Assert.Equal(("become_king", "hard", 1), (sim.World!.Chief.Goal, sim.World.Chief.Mode, sim.World.Chief.Milestone));
        Assert.Contains(console.Execute("party").Lines, l => l.Contains("[x] king_village", StringComparison.Ordinal));
        Assert.Contains(console.Execute("party").Lines, l => l.Contains("decrees: none (0 gold a day); feast of the era: closed", StringComparison.Ordinal)); // no center: refused
    }

    // The commands' own state writers (the queue hashes them while they wait).
    private static void WriteState(ISimCommand command, Core.Determinism.StateWriter writer)
    {
        switch (command)
        {
            case SetEdictCommand c:
                c.WriteState(writer);
                break;
            case ChooseGoalCommand c:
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

    // Restores the state of `sim` with its chief edited; false when the simulation rejects it.
    private static bool Load(Simulation sim, Func<ChiefSnapshot, ChiefSnapshot> edit)
    {
        SimulationState state = sim.CaptureState();
        SimulationState edited = state with { World = state.World! with { Chief = edit(state.World.Chief!) } };
        try
        {
            Simulation.Restore(SimTestData.Real, edited);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
