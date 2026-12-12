using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Sim;
using Core.Tests.Advice;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Game.Advice;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Step 4, wave 4.3 (A2-28, owner's decision Р15): the first raid the camps decide is a lesson — two warriors and an archer (no wolves, no engines)
/// on the step of the thieves (the storage at the edge), decided a day ahead and arriving at 10:00, carrying off one load at most and nobody; the
/// raids after it climb the ladder as before. The advisor ticks the three things to do from the rumour until the raid is over.
/// </summary>
public sealed class FirstRaidLessonTests
{
    private static ContentCatalog Data => SimTestData.Real;

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheDataMakesTheFirstRaidASmallForeseeableTheft()
    {
        FirstRaidDef first = Data.Raids.FirstRaid;
        Assert.True(FirstRaidLesson.HasLesson(Data));
        // AX66 (в): no clock hour of its own — it comes when the ordinary first raid would, told a day ahead.
        Assert.Equal((-1, 1, 24, "theft"), (first.ArrivalHour ?? -1, first.MaxStacks, first.RumourHours, first.Tier));
        Assert.Equal(10, SimTestData.FirstRaidAtTen.Raids.FirstRaid.ArrivalHour);
        Assert.Equal(RaidObjective.Edge, RaidTiers.ObjectiveOf(Data, RaidTiers.NumberOf(Data, first.Tier)));
        List<PartyUnitCount> force = FirstRaidLesson.Force(Data);
        Assert.Equal(3, RaidParty.CountOf(force));
        Assert.All(force, c => Assert.Null(Data.Get<UnitDef>(c.Unit).Engine));
        Assert.Equal([("orc_archer", 1), ("orc_warrior", 2)], force.Select(c => (Data.Get(c.Unit).Id, c.Count)).OrderBy(c => c.Item1));
        Assert.True(RaidParty.CountOf(force) <= Data.Battle.SmallRaidMaxFighters, "the lesson is a small raid: the city stays open");
        Assert.False(FirstRaidLesson.HasLesson(SimTestData.NoFirstRaidLesson));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheFirstRaidTheCampsDecideComesAtItsHourADayAfterTheDecision()
    {
        (Simulation sim, _) = NewTown(villagers: 3, content: SimTestData.FirstRaidAtTen);
        EndGrace(sim);
        GameWorld world = sim.World!;
        Assert.True(FirstRaidLesson.Plans(Data, world));
        RaidForecast forecast = RaidForecast.Of(sim);
        if (forecast.ArrivalTick >= 0)
        {
            Assert.Equal(10, sim.Calendar.At(forecast.ArrivalTick).Hour); // the forecast knows the lesson's hour
        }

        PartyRecord party = Launch(sim);

        Assert.Equal([("orc_archer", 1), ("orc_warrior", 2)], party.Composition.Select(c => (Data.Get(c.Unit).Id, c.Count)).OrderBy(c => c.Item1));
        Assert.Equal(RaidTiers.NumberOf(Data, "theft"), party.Tier);
        CalendarDate arrival = sim.Calendar.At(party.ArriveTick);
        Assert.Equal((10, 0), (arrival.Hour, arrival.Minute));
        Assert.True(party.ArriveTick - party.DecisionTick >= FirstRaidLesson.RumourTicks(sim), "the hunter's word comes a day ahead");
        Assert.True(party.ArriveTick - party.DecisionTick < FirstRaidLesson.RumourTicks(sim) + sim.Calendar.TicksPerDay + Data.Raids.MinArrivalGapTicks);
        Assert.True(party.DepartTick >= party.DecisionTick && party.WarnTick <= party.ArriveTick);
        Assert.True(FirstRaidLesson.IsLesson(Data, world, party));
        Assert.Same(party, FirstRaidLesson.Party(Data, world));
        Assert.False(FirstRaidLesson.Plans(Data, world)); // one at a time

        // The console's raid is no lesson (off the ladder), nor a raid after the first one ended.
        Assert.False(FirstRaidLesson.IsLesson(Data, world, party with { Tier = 0 }));
        world.Factions.LastRaid = new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, RaidOutcome.Retreated, 0);
        Assert.False(FirstRaidLesson.IsLesson(Data, world, party));
        Assert.Null(FirstRaidLesson.Party(Data, world));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AfterTheFirstRaidTheLadderTakesOver()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        GameWorld world = sim.World!;
        world.Factions.LastRaid = new LastRaidRecord(world.Factions.Settlements[0].Id, Orc, 0, sim.Tick, RaidOutcome.Repelled, 3);
        Assert.False(FirstRaidLesson.Plans(Data, world));

        PartyRecord party = Launch(sim);

        Assert.Equal(RaidTiers.TierFor(sim, world.Factions.Settlements[0].Level), party.Tier);
        Assert.Null(FirstRaidLesson.Party(Data, world));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheLessonCarriesOffOneLoadAtMostAndNobody()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3);
        EndGrace(sim);
        JobTestWorld.Fill(sim, storage, "lumber", 200); // finished goods the thieves want
        GameWorld world = sim.World!;
        PartyRecord party = Launch(sim);

        int most = 0;
        int seized = 0;
        for (int i = 0; i < 40_000 && world.Factions.Parties.Any(p => p.Id == party.Id && p.State != PartyState.Returning); i++)
        {
            Battle.BattleTestWorld.Step(sim);
            if (world.Factions.Parties.FirstOrDefault(p => p.Id == party.Id) is { } now)
            {
                int loads = now.StacksTaken;
                foreach (EntityId member in RaidTactics.MembersOf(world, now.Id))
                {
                    loads += world.Inventories.TryGet(member, out Inventory pack) ? pack.UsedStacks : 0;
                }

                most = Math.Max(most, loads);
                seized = Math.Max(seized, now.Seized);
            }
        }

        Assert.NotNull(world.Factions.LastRaid);
        Assert.InRange(most, 1, Data.Raids.FirstRaid.MaxStacks); // it took something, and no more than the one load
        Assert.Equal(0, seized);
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheAdvisorTicksTheLessonFromTheRumourUntilTheRaidIsOver()
    {
        FirstRaidLessonDef lesson = Assert.IsType<FirstRaidLessonDef>(AdvisorTests.Data.FirstRaid);
        Assert.Equal(["defenders", "bell", "storage_walled"], lesson.Ticks.Select(t => t.Id));
        (Simulation sim, _) = NewTown(villagers: 3, guards: 1);
        EndGrace(sim);
        Assert.Empty(Advisor.Lesson(sim, lesson)); // nothing decided yet

        Launch(sim);
        IReadOnlyList<LessonTickState> ticks = Advisor.Lesson(sim, lesson);
        Assert.Equal([false, false, false], ticks.Select(t => t.State.Met));

        // A second guard ticks the first; the bell the second (the alarm on); no ring, no palisade round the storage.
        JobTestWorld.SpawnIdle(sim, "guard");
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        ticks = Advisor.Lesson(sim, lesson);
        Assert.Equal([true, true, false], ticks.Select(t => t.State.Met));
        Assert.Empty(Advisor.Lesson(sim, null));

        // Without the lesson's data (or after the first raid) the ticks are gone.
        sim.World!.Factions.LastRaid = new LastRaidRecord(sim.World.Factions.Settlements[0].Id, Orc, 0, sim.Tick, RaidOutcome.Repelled, 3);
        Assert.Empty(Advisor.Lesson(sim, lesson));
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheMilitiaTicksTheDefendersToo()
    {
        (Simulation sim, _) = NewTown(villagers: 6);
        EndGrace(sim);
        AdviceCondition defenders = new(AdviceConditionKind.Defenders, 2);
        Assert.False(Advisor.Measure(sim, defenders).Met);
        sim.Enqueue(new CallMilitiaCommand(true));
        sim.Step();
        Assert.NotNull(sim.World!.Combat.Militia);
        Assert.True(Advisor.Measure(sim, defenders).Met);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheLessonIsDecidedADayAheadAndArrivesWhenTheOrdinaryFirstRaidWould()
    {
        // AX66 (в): the same town with the lesson and without; the camps' anger reaches its threshold in about 40 hours.
        long hour = Factions.FactionTestWorld.TicksPerDay / Calendar.HoursPerDay;
        (long Decision, long Arrival) FirstRaid(ContentCatalog content)
        {
            (Simulation sim, _) = NewTown(villagers: 3, guards: 2, content: content); // five residents: no first raid's floor
            EndGrace(sim);
            GameWorld world = sim.World!;
            int orc = world.Factions.StatesList.FindIndex(st => st.Faction == Orc);
            long gain = RaidDecision.AngerGain(sim.Content, RelationRules.Get(sim, FactionIds.Player, Orc), RaidDecision.GoodsWealth(sim),
                sim.Content.Raids.DifficultyOf(sim.Difficulty).IntervalPermille);
            world.Factions.StatesList[orc] = world.Factions.StatesList[orc] with { Anger = 0, CycleThreshold = (int)(gain * 40) };
            for (int i = 0; i < 6 * 24 && !world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement); i++)
            {
                sim.Step((int)hour);
            }

            PartyRecord party = Assert.Single(world.Factions.Parties, p => p.Target == Building.PlayerSettlement);
            Assert.Equal(content == Data, FirstRaidLesson.IsLesson(sim.Content, world, party));
            return (party.DecisionTick, party.ArriveTick);
        }

        (long lessonDecision, long lessonArrival) = FirstRaid(Data);
        (long plainDecision, long plainArrival) = FirstRaid(SimTestData.NoFirstRaidLesson);
        Assert.True(lessonArrival - lessonDecision >= SimTestData.Real.Raids.FirstRaid.RumourHours * hour, "the hunter's word comes a day ahead");
        Assert.True(lessonDecision < plainDecision, "the lesson is decided before the ordinary raid would be");
        Assert.InRange(lessonArrival, plainArrival - (2 * hour), plainArrival + (2 * hour)); // the raids' calendar stays where it was
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheLessonAimsAtItsClockHourNearestToTheOrdinaryArrival()
    {
        (Simulation sim, _) = NewTown(villagers: 3, content: SimTestData.FirstRaidAtTen);
        Calendar calendar = sim.Calendar;
        long hour = calendar.TicksPerDay / Calendar.HoursPerDay;
        Assert.Equal(calendar.FirstTickOf(20, 10), FirstRaidLesson.TargetArrival(sim, calendar.FirstTickOf(20, 15)));
        Assert.Equal(calendar.FirstTickOf(21, 10), FirstRaidLesson.TargetArrival(sim, calendar.FirstTickOf(20, 23)));
        Assert.Equal(calendar.FirstTickOf(20, 10), FirstRaidLesson.TargetArrival(sim, calendar.FirstTickOf(20, 1)));
        Assert.Equal(calendar.FirstTickOf(21, 10), FirstRaidLesson.TargetArrival(sim, calendar.FirstTickOf(20, 22))); // as near: the later one
        Assert.Equal(-1, FirstRaidLesson.TargetArrival(sim, -1));
        (Simulation plain, _) = NewTown(villagers: 3);
        Assert.Equal(12345, FirstRaidLesson.TargetArrival(plain, 12345)); // no hour: the ordinary arrival itself

        // Due in the last hour that still leaves a day before the target.
        Assert.False(FirstRaidLesson.DueNow(sim, sim.Tick + (3 * calendar.TicksPerDay))); // its 10:00 is more than a day and an hour away
        Assert.True(FirstRaidLesson.DueNow(sim, sim.Tick + hour)); // late already: decided at once
        Assert.False(FirstRaidLesson.DueNow(sim, -1));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "NFR-04")]
    public void TheCampDrawsItsDiceAndPaysItsGarrisonForTheLessonAsForAnOrdinaryRaid()
    {
        // The same town twice, with the lesson and without: the faction's random stream and the camp's garrison come out the same (the lesson
        // changes neither), only the band that goes out differs.
        (Simulation lessonSim, _) = NewTown(villagers: 3);
        (Simulation plainSim, _) = NewTown(villagers: 3, content: SimTestData.NoFirstRaidLesson);
        EndGrace(lessonSim);
        EndGrace(plainSim);
        int GarrisonOf(Simulation sim) => sim.World!.Factions.Settlements.Where(s => s.Faction == Orc).Sum(s => s.Garrison);
        Assert.Equal(GarrisonOf(plainSim), GarrisonOf(lessonSim));
        Assert.Equal(plainSim.Rng[RngStreamId.Factions].GetState(), lessonSim.Rng[RngStreamId.Factions].GetState());

        PartyRecord lesson = Launch(lessonSim);
        PartyRecord plain = Launch(plainSim);

        Assert.True(FirstRaidLesson.IsLesson(lessonSim.Content, lessonSim.World!, lesson));
        Assert.False(FirstRaidLesson.IsLesson(plainSim.Content, plainSim.World!, plain));
        Assert.Equal(plainSim.Rng[RngStreamId.Factions].GetState(), lessonSim.Rng[RngStreamId.Factions].GetState());
        Assert.Equal(GarrisonOf(plainSim) - Math.Max(0, lesson.Points - plain.Points), GarrisonOf(lessonSim));
    }

    // A raid the camps decide (on the ladder) from the first camp.
    private static PartyRecord Launch(Simulation sim)
    {
        Assert.True(RaidParty.TryLaunch(sim, sim.World!, Orc, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true), why);
        return party!;
    }
}

/// <summary>Step 4, wave 4.3 (A2-28): the lesson's tick «частокол у склада» — a storage inside the built ring, not in the posad.</summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class FirstRaidLessonWallTests
{
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheStorageInsideTheBuiltRingTicksThePalisade()
    {
        (Simulation sim, EntityId storage) = ClearingTests.RevealedSettlement();
        RingPlan plan = RingTests.ClearRing(sim);
        AdviceCondition walled = new(AdviceConditionKind.Walled, 1, "storage");
        Assert.False(Advisor.Measure(sim, walled).Met); // no ring

        BuildingTestWorld.Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        PosadTests.BuildRing(sim, plan);

        Building b = BuildingTestWorld.BuildingOf(sim, storage);
        bool inside = b.X > plan.Left && b.X < plan.Right && b.Y > plan.Top && b.Y < plan.Bottom;
        Assert.NotNull(Enclosure.Walled(sim));
        Assert.Equal(inside ? 1 : 0, Advisor.Measure(sim, walled).Current);
        Assert.Equal(inside, Advisor.Measure(sim, walled).Met);
    }
}
