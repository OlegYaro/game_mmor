using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.War;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Sim;

/// <summary>
/// The fast time of the player (concept rework step 1, wave 3, UX-19, A1-35): ×8 only in peace, «Ждать до…» stops at its goal
/// (the morning, a newcomer, the end of a construction, the raid's warning), the dangers brake any fast run, the construction
/// brake is the player's choice, and the watch only reads: a run that is checked every tick ends in the same state as one that
/// is not.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class TimeWarpTests
{
    [Fact]
    [Trait("Req", "FR-TIME-02")]
    public void TheSchedulerRunsEightTimesAsManyTicksAtX8()
    {
        var scheduler = new TickScheduler(10, maxTicksPerFrame: 100);
        Assert.True(scheduler.IsSpeedAllowed(GameSpeed.X8));
        Assert.True(scheduler.TrySetSpeed(GameSpeed.X8));
        Assert.Equal(80, scheduler.AdvanceMilliseconds(1000));

        // The cap per frame still holds: a long frame drops the ticks over it instead of running them all.
        var capped = new TickScheduler(10);
        Assert.True(capped.TrySetSpeed(TimeWarp.FastSpeed));
        Assert.Equal(TickScheduler.DefaultMaxTicksPerFrame, capped.AdvanceMilliseconds(1000));
        Assert.Equal(80 - TickScheduler.DefaultMaxTicksPerFrame, capped.DroppedTicks);
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    public void MorningStopsAtTheFirstTickOfTheMorningHour()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        long morning = TimeWarpWatch.NextMorning(sim);
        Assert.True(morning > sim.Tick);
        Assert.Equal(sim.Calendar.Balance.MorningHour, sim.Calendar.At(morning).Hour);
        Assert.Equal(0, sim.Calendar.At(morning).Minute);
        Assert.Equal(WaitRefusal.None, TimeWarp.WhyNotWait(sim, WaitGoal.Morning));

        var watch = new TimeWarpWatch(sim, WaitGoal.Morning, brakeOnConstruction: false);
        Assert.Equal(morning, watch.MorningTick);
        sim.Step((int)(morning - 1 - sim.Tick));
        Assert.Equal(TimeStop.None, watch.Check(sim));
        sim.Step();
        Assert.Equal(TimeStop.Morning, watch.Check(sim));

        // Past the morning the next one is a day later; a plain ×8 run never stops for it.
        Assert.Equal(morning + sim.Calendar.TicksPerDay, TimeWarpWatch.NextMorning(sim));
        var plain = new TimeWarpWatch(sim, WaitGoal.None, brakeOnConstruction: false);
        sim.Step(sim.Calendar.TicksPerDay);
        Assert.Equal(TimeStop.None, plain.Check(sim));
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    [Trait("Req", "FR-NPC-01")]
    public void AWaitForAResidentStopsWhenTheNewcomerWalksIn()
    {
        Simulation sim = NewResidentGame(Certain);
        Settle(sim, houses: 2);
        StoreFood(sim, Build(sim, "storage"), 1000);
        long arrival = ArrivalTick(sim, 0);
        var watch = new TimeWarpWatch(sim, WaitGoal.Resident, brakeOnConstruction: false);
        StepTo(sim, arrival - 1);
        Assert.Equal(TimeStop.None, watch.Check(sim));
        sim.Step();
        Assert.Equal(TimeStop.ResidentArrived, watch.Check(sim));
        Assert.Equal(TimeStop.None, watch.Check(sim)); // only what happened since the last look
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    [Trait("Req", "FR-BUILD-02")]
    public void TheEndOfAConstructionStopsItsWaitAndBrakesOnlyByChoice()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        Assert.Equal(WaitRefusal.NothingBuilt, TimeWarp.WhyNotWait(sim, WaitGoal.Construction));
        GiveCost(sim, "storage", 1);
        (int x, int y) = FindSpot(sim, "storage");
        EntityId site = Place(sim, "storage", x, y, give: false);
        Assert.NotEqual(BuildingState.Active, BuildingOf(sim, site).State);
        Assert.Equal(WaitRefusal.None, TimeWarp.WhyNotWait(sim, WaitGoal.Construction));

        var wait = new TimeWarpWatch(sim, WaitGoal.Construction, brakeOnConstruction: false);
        var plain = new TimeWarpWatch(sim, WaitGoal.None, brakeOnConstruction: false);
        var braking = new TimeWarpWatch(sim, WaitGoal.None, brakeOnConstruction: true);
        int ticks = 0;
        while (BuildingOf(sim, site).State != BuildingState.Active)
        {
            Assert.Equal(TimeStop.None, wait.Check(sim));
            Assert.Equal(TimeStop.None, braking.Check(sim));
            sim.Step();
            Assert.True(++ticks < 20_000, "the storage was never finished");
        }

        Assert.Equal(TimeStop.ConstructionDone, wait.Check(sim));
        Assert.Equal(TimeStop.ConstructionDone, braking.Check(sim));
        Assert.Equal(TimeStop.None, plain.Check(sim));
        Assert.Equal(TimeStop.None, wait.Check(sim)); // the finished site is no longer watched
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    [Trait("Req", "FR-RAID-01")]
    public void TheRaidWarningStopsTheWaitAndTheRaidTakesTheFastTimeAway()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3);
        Assert.Equal(FastBlock.None, TimeWarp.WhyNotFast(sim));
        RaidTestWorld.EndGrace(sim);
        Assert.Equal(WaitRefusal.None, TimeWarp.WhyNotWait(sim, WaitGoal.Raid));
        var watch = new TimeWarpWatch(sim, WaitGoal.Raid, brakeOnConstruction: false);
        RaidTestWorld.ForceRaid(sim);

        // The messenger: the wait ends, ×8 is gone until the raid is over, and no wait can start.
        TimeStop stop = TimeStop.None;
        for (int i = 0; i < 30_000 && stop == TimeStop.None; i++)
        {
            sim.Step();
            stop = watch.Check(sim);
        }

        Assert.Equal(TimeStop.RaidWarning, stop);
        Assert.Contains(sim.World!.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning);
        Assert.Contains(TimeWarp.WhyNotFast(sim), new[] { FastBlock.RaidComing, FastBlock.Alarm }); // the warning may ring the alarm itself
        Assert.Equal(WaitRefusal.NotPeaceful, TimeWarp.WhyNotWait(sim, WaitGoal.Morning));

        // The raid on the map: a fast run started meanwhile stops at its arrival.
        var fast = new TimeWarpWatch(sim, WaitGoal.None, brakeOnConstruction: false);
        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        Assert.Equal(FastBlock.RaidOnMap, TimeWarp.WhyNotFast(sim));
        Assert.Equal(TimeStop.RaidArrived, fast.Check(sim));
        Assert.Equal(TimeStop.Danger, fast.Check(sim)); // no new event, but still no peace
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    public void TheAlarmBrakesAndAPeacefulGameExpectsNoRaid()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        var watch = new TimeWarpWatch(sim, WaitGoal.News, brakeOnConstruction: false);
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(TimeStop.Alarm, watch.Check(sim));
        Assert.Equal(FastBlock.Alarm, TimeWarp.WhyNotFast(sim));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.Equal(FastBlock.None, TimeWarp.WhyNotFast(sim));

        Simulation calm = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Peaceful));
        Assert.Equal(WaitRefusal.NoRaids, TimeWarp.WhyNotWait(calm, WaitGoal.Raid));
        Assert.Equal(WaitRefusal.NoGoal, TimeWarp.WhyNotWait(calm, WaitGoal.None));
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    public void TheWinterBrakesOnce()
    {
        Simulation sim = NewGame();
        Build(sim, "campfire");
        var watch = new TimeWarpWatch(sim, WaitGoal.None, brakeOnConstruction: false);
        long winter = -1;
        for (int day = 0; day < sim.Calendar.DaysPerYear && winter < 0; day++)
        {
            if (sim.Content.Time.Seasons![sim.Calendar.At((long)day * sim.Calendar.TicksPerDay).Season].Winter)
            {
                winter = (long)day * sim.Calendar.TicksPerDay;
            }
        }

        Assert.True(winter > 0);
        StepTo(sim, winter - 1);
        Assert.Equal(TimeStop.None, watch.Check(sim));
        sim.Step();
        Assert.Equal(TimeStop.Winter, watch.Check(sim));
        sim.Step();
        Assert.Equal(TimeStop.None, watch.Check(sim));
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    [Trait("Req", "NFR-04")]
    public void CheckingEveryTickChangesNothingInTheGame()
    {
        Simulation watched = NewResidentGame(Certain);
        Simulation plain = NewResidentGame(Certain);
        foreach (Simulation sim in new[] { watched, plain })
        {
            Settle(sim, houses: 2);
            StoreFood(sim, Build(sim, "storage"), 1000);
        }

        var watch = new TimeWarpWatch(watched, WaitGoal.Construction, brakeOnConstruction: true);
        for (int i = 0; i < 3000; i++)
        {
            watched.Step();
            plain.Step();
            watch.Check(watched);
            TimeWarp.WhyNotFast(watched);
            TimeWarp.WhyNotWait(watched, WaitGoal.Raid);
        }

        Assert.Equal(plain.ComputeHashes().Combined, watched.ComputeHashes().Combined);
    }

    [Fact]
    [Trait("Req", "FR-TIME-02")]
    public void NamesRoundTripAndEveryStopHasAKey()
    {
        foreach (WaitGoal goal in Enum.GetValues<WaitGoal>())
        {
            Assert.Equal(goal, TimeWarp.GoalOf(TimeWarp.NameOf(goal)));
        }

        Assert.Equal(WaitGoal.None, TimeWarp.GoalOf("dusk"));
        Assert.Equal(Enum.GetValues<TimeStop>().Length, Enum.GetValues<TimeStop>().Select(TimeWarp.KeyOf).Distinct().Count());
        Assert.Equal(Enum.GetValues<WaitRefusal>().Length, Enum.GetValues<WaitRefusal>().Select(TimeWarp.NameOf).Distinct().Count());
        Assert.Equal(Enum.GetValues<FastBlock>().Length, Enum.GetValues<FastBlock>().Select(TimeWarp.NameOf).Distinct().Count());
    }
}
