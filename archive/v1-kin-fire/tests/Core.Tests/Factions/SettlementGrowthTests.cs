using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Sim;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>
/// Faction settlements grow by the day and by the might of events (wave 2: the orcs' camp on days 32 and 55 at the latest),
/// regrow their garrison and fill their treasury by the hour (M4 C1, c3, c5, A10; ADR 0022).
/// </summary>
public sealed class SettlementGrowthTests
{
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void LevelsFollowTheDays()
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.Equal([0, 0, 1, 1, 2, 2], new long[] { 0, 31, 32, 54, 55, 1000 }.Select(d => FactionRules.LevelOfDay(orc, d))); // wave 2: stretched (03_plan §D п. 5)
        Assert.Equal([0, 0, 1, 1, 2, 2], new long[] { 0, 9, 10, 21, 22, 1000 }.Select(d => FactionRules.LevelOfDay(FactionIds.RaceOf(Data, Human), d)));
        Assert.Equal(["orc_camp", "orc_warcamp", "orc_stronghold"], orc.SettlementLevels.Select(l => l.Id));
        Assert.Equal(["human_village", "human_town", "human_castle"], FactionIds.RaceOf(Data, Human).SettlementLevels.Select(l => l.Id));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void HourlyCreditsAddUpToTheDailyAmount()
    {
        Assert.Equal([3, 4, 4, 4], Enumerable.Range(1, 4).Select(h => FactionRules.HourlyCredit(90_000, h)));
        Assert.Equal(90, Enumerable.Range(1, 24).Sum(h => FactionRules.HourlyCredit(90_000, h)));
        Assert.Equal(90, Enumerable.Range(25, 24).Sum(h => FactionRules.HourlyCredit(90_000, h)));
        Assert.Equal(20, Enumerable.Range(1, 24).Sum(h => FactionRules.HourlyCredit(20_000, h)));
        Assert.Equal(0, FactionRules.HourlyCredit(0, 7));
        Assert.Throws<ArgumentOutOfRangeException>(() => FactionRules.HourlyCredit(10, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FactionRules.HourlyCredit(-1, 1));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void TownsGrowOnTheTenthAndTwentySecondDayAndCampsByTheirPointsOnTheTwentiethAndFortieth()
    {
        Simulation sim = NewSmallGame(content: Sim.SimTestData.WarReady); // step 4, wave 4.4: the points without the readiness's gates
        GameWorld world = sim.World!;
        Assert.Equal(6, world.Factions.Settlements.Count);

        StepTo(sim, (10L * TicksPerDay) - 1);
        Assert.All(world.Factions.Settlements, s => Assert.Equal(0, s.Level));
        Assert.Empty(world.FactionEvents);

        StepTo(sim, 10L * TicksPerDay);
        Assert.Equal([1, 1, 1, 0, 0, 0], world.Factions.Settlements.Select(s => s.Level));
        FactionEvent[] grew = [.. world.FactionEvents];
        Assert.Equal(3, grew.Length);
        Assert.All(grew, e => Assert.Equal((FactionEventKind.SettlementGrew, 10L * TicksPerDay, 1, 2), (e.Kind, e.Tick, e.Shift, e.Total)));
        Assert.Equal(["human_town", "human_town", "human_town"], grew.Select(e => e.Reason));
        Assert.Equal([2, 3, 4], grew.Select(e => e.Settlement));

        // Wave 4a (Г6): the camps grow by 10 growth points a day (500 ‰ of 20) to the war camp's 200 on day 20, then by 20 a day to the
        // stronghold's 600 on day 40; the days 32 and 55 stay the ceiling.
        StepTo(sim, (20L * TicksPerDay) - 1);
        Assert.Equal([1, 1, 1, 0, 0, 0], world.Factions.Settlements.Select(s => s.Level));
        StepTo(sim, 20L * TicksPerDay);
        Assert.Equal([1, 1, 1, 1, 1, 1], world.Factions.Settlements.Select(s => s.Level));
        Assert.Equal(["orc_warcamp", "orc_warcamp", "orc_warcamp"], world.FactionEvents.Where(e => e.Kind == FactionEventKind.SettlementGrew).TakeLast(3).Select(e => e.Reason));
        StepTo(sim, 22L * TicksPerDay);
        Assert.Equal([2, 2, 2, 1, 1, 1], world.Factions.Settlements.Select(s => s.Level));
        StepTo(sim, (40L * TicksPerDay) - 1);
        Assert.Equal([2, 2, 2, 1, 1, 1], world.Factions.Settlements.Select(s => s.Level));
        StepTo(sim, 40L * TicksPerDay);
        Assert.All(world.Factions.Settlements, s => Assert.Equal(2, s.Level));
        Assert.Equal(12, world.FactionEvents.Count(e => e.Kind == FactionEventKind.SettlementGrew));
    }

    // Step 4, wave 4.4 (A3-01): without a player's town the readiness for war is 0 — the camps' points wait for it, and only the calendar lifts them
    // on day 32, one level above the readiness's: no stronghold on day 55 or later.
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void WithoutAReadyPlayerTheCampsGrowOnlyByTheCalendarAndOnlyToTheWarCamp()
    {
        Simulation sim = NewSmallGame();
        GameWorld world = sim.World!;
        Assert.Equal(0, Core.Raids.WarReadiness.Of(sim));
        StepTo(sim, 31L * TicksPerDay);
        Assert.Equal([2, 2, 2, 0, 0, 0], world.Factions.Settlements.Select(s => s.Level)); // 310 growth points, no readiness
        StepTo(sim, 32L * TicksPerDay);
        Assert.Equal([2, 2, 2, 1, 1, 1], world.Factions.Settlements.Select(s => s.Level));
        StepTo(sim, 60L * TicksPerDay);
        Assert.Equal([2, 2, 2, 1, 1, 1], world.Factions.Settlements.Select(s => s.Level));
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.WarReadinessStep);
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void TheTreasuryFillsByTheHourUpToTenDaysOfIncome()
    {
        Simulation sim = NewSmallGame();
        FactionTable table = sim.World!.Factions;
        SettlementRecord village = table.Settlements.First(s => s.Faction == Human);
        SettlementRecord camp = table.Settlements.First(s => s.Faction == Orc);

        StepTo(sim, TicksPerHour - 1);
        Assert.Equal((0, 0), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
        StepTo(sim, TicksPerHour);
        Assert.Equal((1, 0), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));  // 25/24 and 20/24 a hour
        StepTo(sim, TicksPerDay - 1);
        Assert.Equal((23, 19), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
        StepTo(sim, TicksPerDay);
        Assert.Equal((25, 20), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));

        // Ten days of income is the cap: 250 and 200 by the tenth day, when the town's next level raises its cap (the camp's
        // level comes on day 32, wave 2).
        StepTo(sim, (10L * TicksPerDay) - 1);
        Assert.Equal((248, 199),(Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
        Assert.Equal((250L, 200L), (StrategicSettlements.TreasuryCap(Data, Get(sim, village.Id)), StrategicSettlements.TreasuryCap(Data, Get(sim, camp.Id))));
        StepTo(sim, 15L * TicksPerDay);
        Assert.Equal((500, 200), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
        StepTo(sim, 16L * TicksPerDay);
        Assert.Equal((500, 200), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void TheGarrisonRegrowsByTheHourUpToItsLevel()
    {
        Simulation sim = NewSmallGame();
        FactionTable table = sim.World!.Factions;
        StepTo(sim, TicksPerDay);
        SetAll(table, s => s with { Garrison = 100 });

        // Wave 2 (К17): no boost of an emptied garrison any more (the knob was cut on 03.12.2026), so beating a camp's raid weakens
        // it for days: at 100 of 300 the village regrows 30 a day, the camp at 100 of 240 24; the 25th hour of the game credits the
        // running total's step: 31 − 30 and 25 − 24.
        StepTo(sim, TicksPerDay + TicksPerHour);
        Assert.Equal([101, 101, 101, 101, 101, 101], table.Settlements.Select(s => s.Garrison));
        StepTo(sim, 2L * TicksPerDay);
        Assert.Equal([130, 130, 130, 124, 124, 124], table.Settlements.Select(s => s.Garrison));
        Assert.All(table.Settlements, s => Assert.True(s.Garrison < StrategicSettlements.LevelOf(Data, s).Garrison));

        // Nearly full: a point an hour, as without the boost.
        SetAll(table, s => s with { Garrison = StrategicSettlements.LevelOf(Data, s).Garrison - 1 });
        StepTo(sim, (2L * TicksPerDay) + (3 * TicksPerHour));
        Assert.Equal([300, 300, 300, 240, 240, 240], table.Settlements.Select(s => s.Garrison));
    }

    // Wave 2 (V1-C, 03_plan §D п. 5): the level is the highest of the one it has, the calendar's (the floor) and the might's.
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void TheLevelFollowsTheCalendarOrTheMightAndNeverFalls()
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.Equal([0, 0, 1, 1, 2, 2], new long[] { 0, 59, 60, 149, 150, 10_000 }.Select(m => CampGrowth.LevelOfMight(orc, m)));
        var camp = new SettlementRecord(5, Orc, 0, 0, 0, 240, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        Assert.Equal(0, FactionRules.LevelOf(orc, camp, 31));
        Assert.Equal(1, FactionRules.LevelOf(orc, camp, 32)); // the calendar's floor
        Assert.Equal(1, FactionRules.LevelOf(orc, camp with { Might = 60 }, 0)); // the events, before the day
        Assert.Equal(2, FactionRules.LevelOf(orc, camp with { Might = 150 }, 20));
        Assert.Equal(2, FactionRules.LevelOf(orc, camp with { Level = 2 }, 0)); // never falls
    }

    // К17, MOT-020, CON-036: the player's strength no longer grows the camp (the mirror of 27.10.2026 is gone); events do.
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void AStrongPlayerNoLongerGrowsTheCampButItsSuccessfulRaidsDo()
    {
        (Simulation sim, _) = War.RaidTestWorld.NewTown(villagers: 3, guards: 25, garrison: 240);
        GameWorld world = sim.World!;
        int melee = SkillNames.All.ToList().IndexOf("melee");
        foreach (EntityId entity in world.Residents.Entities.ToArray())
        {
            ref Resident r = ref world.Residents.Get(entity);
            r = r with { Skills = r.Skills.With(melee, 20) };
        }

        StepTo(sim, TicksPerHour);
        Assert.Equal((0, 240), (world.Factions.Settlements[0].Level, world.Factions.Settlements[0].Garrison));
        Assert.DoesNotContain(world.FactionEvents, e => e.Kind == FactionEventKind.SettlementGrew);

        // Its raids came home with loot and killed residents: the 60 might count as growth points, at most 20 a day (wave 4a, крит. М10).
        int camp = world.Factions.Settlements[0].Id;
        Assert.True(CampGrowth.Add(sim, world, camp, 60, CampGrowthReason.Raid));
        Assert.False(CampGrowth.Add(sim, world, camp, 0, CampGrowthReason.Raid));
        StepTo(sim, 2 * TicksPerHour);
        Assert.Equal((0, 60), (world.Factions.Settlements[0].Level, world.Factions.Settlements[0].Might));
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord record));
        Assert.Equal(20, record.Growth);

        // Successful raids every day (10 + 20 points a day) gather the war camp's 200 points within a week; step 4, wave 4.4 (A3-01): the war camp
        // still waits for the player's readiness for war (a small town of the first era is below 350), then comes in the next hour.
        for (int day = 1; day <= 18; day++)
        {
            StepTo(sim, (day * (long)TicksPerDay) + TicksPerHour);
            CampGrowth.Add(sim, world, camp, 60, CampGrowthReason.Raid);
        }

        StepTo(sim, (18L * TicksPerDay) + (2 * TicksPerHour));
        Assert.True(world.Factions.CampGrowth.TryGet(camp, out CampGrowthRecord gathered));
        Assert.True(gathered.Growth >= 200, $"{gathered.Growth}");
        Assert.True(Core.Raids.WarReadiness.Of(sim) < 350, $"{Core.Raids.WarReadiness.Of(sim)}");
        Assert.Equal(0, world.Factions.Settlements[0].Level);

        Assert.True(sim.Content.TryGetId("town", out DefId town));
        world.ReachedEra = town;
        Assert.True(Core.Raids.WarReadiness.Of(sim) >= 350, $"{Core.Raids.WarReadiness.Of(sim)}");
        StepTo(sim, (18L * TicksPerDay) + (3 * TicksPerHour));
        Assert.Equal(1, world.Factions.Settlements[0].Level);
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.SettlementGrew && e.Reason == "orc_warcamp");
    }

    // Wave 6 hooks (К16): captives and tribute make the camp grow too; the player sees it. One might per 20 gold.
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void CaptivesAndTributeAddMightAndADestroyedCampGainsNone()
    {
        Simulation sim = NewSmallGame();
        GameWorld world = sim.World!;
        int camp = world.Factions.Settlements.First(s => s.Faction == Orc).Id;
        Assert.True(CampGrowth.AddCaptives(sim, world, camp, 2));
        Assert.True(CampGrowth.AddTribute(sim, world, camp, 419));
        Assert.Equal(2 * Data.Raids.CampGrowth.PerCapture + 20, Get(sim, camp).Might);
        Assert.False(CampGrowth.AddTribute(sim, world, camp, 19)); // less than one might
        Assert.False(CampGrowth.Add(sim, world, 999, 10, CampGrowthReason.Raid));
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        world.Factions.SettlementsList[index] = world.Factions.SettlementsList[index] with { State = SettlementState.Destroyed };
        Assert.False(CampGrowth.AddCaptives(sim, world, camp, 1));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-FAC-04")]
    public void DestroyedAndActiveSettlementsDoNotRegrowAndAPlunderEnds()
    {
        Simulation sim = NewSmallGame();
        FactionTable table = sim.World!.Factions;
        StepTo(sim, TicksPerDay);
        long until = TicksPerDay + (2 * TicksPerHour);
        table.SettlementsList[0] = table.SettlementsList[0] with { State = SettlementState.Destroyed, Garrison = 0, Treasury = 0 };
        table.SettlementsList[1] = table.SettlementsList[1] with { State = SettlementState.Active, Garrison = 10 };
        table.SettlementsList[2] = table.SettlementsList[2] with { State = SettlementState.Plundered, StateUntilTick = until, Treasury = 0, Garrison = 50 };

        StepTo(sim, until - 1);
        Assert.Equal((SettlementState.Destroyed, 0, 0), (table.Settlements[0].State, table.Settlements[0].Garrison, table.Settlements[0].Treasury));
        Assert.Equal((SettlementState.Active, 10), (table.Settlements[1].State, table.Settlements[1].Garrison));
        Assert.True(table.Settlements[1].Treasury > 25);
        Assert.Equal((SettlementState.Plundered, 51, 1), (table.Settlements[2].State, table.Settlements[2].Garrison, table.Settlements[2].Treasury)); // no depleted boost (wave 2)
        StepTo(sim, until);
        Assert.Equal((SettlementState.Strategic, FactionTable.Never), (table.Settlements[2].State, table.Settlements[2].StateUntilTick));

        StepTo(sim, 30L * TicksPerDay);
        Assert.Equal((0, 0, 0), (table.Settlements[0].Level, table.Settlements[0].Garrison, table.Settlements[0].Treasury));
        Assert.Equal((2, 10), (table.Settlements[1].Level, table.Settlements[1].Garrison));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "NFR-04")]
    public void ThirtyDaysWithoutThePlayerGiveTheExpectedSettlements()
    {
        Simulation first = NewSmallGame();
        Simulation second = NewSmallGame();
        StepTo(first, 30L * TicksPerDay);
        StepTo(second, 30L * TicksPerDay);

        Assert.All(first.World!.Factions.Settlements, s =>
        {
            SettlementLevelDef level = StrategicSettlements.LevelOf(Data, s);
            // Wave 4a (Г6): the camp gathers its points by day 20; step 4, wave 4.4 (A3-01): without the player's readiness for war it stays a
            // camp until the calendar's day 32 (its garrison 240, its treasury ten days of 20).
            Assert.Equal(s.Faction == Orc ? ("orc_camp", 10, 240, 200) : ("human_castle", 45, 1100, 1000), (level.Id, level.Population, s.Garrison, s.Treasury));
            Assert.Equal(SettlementState.Strategic, s.State);
        });
        Assert.Equal(first.ComputeHashes().Combined, second.ComputeHashes().Combined);
        Assert.Equal(first.World.Factions.CaptureState(), second.World!.Factions.CaptureState());
    }

    private static SettlementRecord Get(Simulation sim, int id) =>
        StrategicSettlements.TryGet(sim.World!, id, out SettlementRecord s) ? s : throw new KeyNotFoundException(id.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static void SetAll(FactionTable table, Func<SettlementRecord, SettlementRecord> change)
    {
        for (int i = 0; i < table.SettlementsList.Count; i++)
        {
            table.SettlementsList[i] = change(table.SettlementsList[i]);
        }
    }
}
