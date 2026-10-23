using Core.Content;
using Core.Factions;
using Core.Sim;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>Faction settlements grow by the day, regrow their garrison and fill their treasury by the hour (M4 C1, c3, c5, A10).</summary>
public sealed class SettlementGrowthTests
{
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void LevelsFollowTheDays()
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.Equal([0, 0, 1, 1, 2, 2], new long[] { 0, 9, 10, 21, 22, 1000 }.Select(d => FactionRules.LevelOfDay(orc, d)));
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
    public void SettlementsGrowOnTheTenthAndTwentySecondDay()
    {
        Simulation sim = NewSmallGame();
        GameWorld world = sim.World!;
        Assert.Equal(6, world.Factions.Settlements.Count);

        StepTo(sim, (10L * TicksPerDay) - 1);
        Assert.All(world.Factions.Settlements, s => Assert.Equal(0, s.Level));
        Assert.Empty(world.FactionEvents);

        StepTo(sim, 10L * TicksPerDay);
        Assert.All(world.Factions.Settlements, s => Assert.Equal(1, s.Level));
        Assert.Equal(6, world.FactionEvents.Count);
        Assert.All(world.FactionEvents, e => Assert.Equal((FactionEventKind.SettlementGrew, 10L * TicksPerDay, 1, 2), (e.Kind, e.Tick, e.Shift, e.Total)));
        Assert.Equal(["human_town", "human_town", "human_town", "orc_warcamp", "orc_warcamp", "orc_warcamp"], world.FactionEvents.Select(e => e.Reason));
        Assert.Equal([2, 3, 4, 5, 6, 7], world.FactionEvents.Select(e => e.Settlement));

        StepTo(sim, (22L * TicksPerDay) - 1);
        Assert.All(world.Factions.Settlements, s => Assert.Equal(1, s.Level));
        StepTo(sim, 22L * TicksPerDay);
        Assert.All(world.Factions.Settlements, s => Assert.Equal(2, s.Level));
        Assert.Equal(12, world.FactionEvents.Count);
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

        // Ten days of income is the cap: 250 and 200 by the tenth day, when the next level raises it.
        StepTo(sim, (10L * TicksPerDay) - 1);
        Assert.Equal((248, 199),(Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
        Assert.Equal((250L, 200L), (StrategicSettlements.TreasuryCap(Data, Get(sim, village.Id)), StrategicSettlements.TreasuryCap(Data, Get(sim, camp.Id))));
        StepTo(sim, 15L * TicksPerDay);
        Assert.Equal((500, 400), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
        StepTo(sim, 16L * TicksPerDay);
        Assert.Equal((500, 400), (Get(sim, village.Id).Treasury, Get(sim, camp.Id).Treasury));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void TheGarrisonRegrowsByTheHourUpToItsLevel()
    {
        Simulation sim = NewSmallGame();
        FactionTable table = sim.World!.Factions;
        StepTo(sim, TicksPerDay);
        SetAll(table, s => s with { Garrison = 100 });

        StepTo(sim, TicksPerDay + TicksPerHour);
        Assert.Equal([101, 101, 101, 101, 101, 101], table.Settlements.Select(s => s.Garrison));  // 30/24 and 24/24 a hour
        StepTo(sim, 2L * TicksPerDay);
        Assert.Equal([130, 130, 130, 124, 124, 124], table.Settlements.Select(s => s.Garrison));

        SetAll(table, s => s with { Garrison = StrategicSettlements.LevelOf(Data, s).Garrison - 1 });
        StepTo(sim, (2L * TicksPerDay) + (3 * TicksPerHour));
        Assert.Equal([300, 300, 300, 240, 240, 240], table.Settlements.Select(s => s.Garrison));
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
        Assert.Equal((SettlementState.Plundered, 51, 1), (table.Settlements[2].State, table.Settlements[2].Garrison, table.Settlements[2].Treasury));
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
            Assert.Equal(s.Faction == Orc ? ("orc_stronghold", 40, 900, 800) : ("human_castle", 45, 1100, 1000), (level.Id, level.Population, s.Garrison, s.Treasury));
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
