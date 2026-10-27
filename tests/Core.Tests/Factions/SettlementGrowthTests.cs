using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Residents;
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
    public void TheGarrisonRegrowsByTheHourUpToItsLevelFasterWhileItIsEmpty()
    {
        Simulation sim = NewSmallGame();
        FactionTable table = sim.World!.Factions;
        StepTo(sim, TicksPerDay);
        SetAll(table, s => s with { Garrison = 100 });

        // 27.10.2026: at 100 of 300 the village regrows 49.98 a day (30 × (1 + 666‰)), the camp at 100 of 240 37.99 (24 × (1 + 583‰));
        // the 25th hour of the game credits the running total's step: 52 − 49 and 39 − 37.
        StepTo(sim, TicksPerDay + TicksPerHour);
        Assert.Equal([103, 103, 103, 102, 102, 102], table.Settlements.Select(s => s.Garrison));
        StepTo(sim, 2L * TicksPerDay);
        Assert.All(table.Settlements, s => Assert.InRange(s.Garrison, s.Faction == Human ? 140 : 132, s.Faction == Human ? 155 : 145)); // 130 and 124 without the boost
        Assert.All(table.Settlements, s => Assert.True(s.Garrison < StrategicSettlements.LevelOf(Data, s).Garrison));

        // Nearly full: a point an hour, as without the boost.
        SetAll(table, s => s with { Garrison = StrategicSettlements.LevelOf(Data, s).Garrison - 1 });
        StepTo(sim, (2L * TicksPerDay) + (3 * TicksPerHour));
        Assert.Equal([300, 300, 300, 240, 240, 240], table.Settlements.Select(s => s.Garrison));
    }

    [Theory]
    [Trait("Req", "FR-FAC-09")]
    [InlineData(300, 300, 100, 1000, 30_000)] // full: the level's rate
    [InlineData(300, 0, 100, 1000, 60_000)] // empty: twice the rate
    [InlineData(300, 100, 100, 1000, 49_980)] // 30 × (1000 + 666) / 1000
    [InlineData(300, 100, 100, 0, 30_000)] // no boost in the data
    [InlineData(240, 400, 100, 1000, 24_000)] // above the cap: nothing missing
    [InlineData(0, 0, 100, 1000, 0)]
    public void TheDailyRegrowthGrowsWithTheMissingShare(int cap, int garrison, int regen, int boost, long perDayPermille) =>
        Assert.Equal(perDayPermille, FactionRules.GarrisonRegenPerDayPermille(cap, garrison, regen, boost));

    // 27.10.2026: the player's strength calls for a level (its garrison fits the strength's share) and a cap between the level's garrison and the top one.
    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void TheLevelAndTheCapFollowThePlayerStrength()
    {
        RaceDef orc = FactionIds.RaceOf(Data, Orc);
        Assert.Equal([0, 0, 0, 1, 1, 2, 2], new long[] { 0, 239, 479, 480, 899, 900, 100_000 }.Select(t => FactionRules.LevelOfStrength(orc, t)));
        Assert.Equal((240, 300, 480, 480, 700, 900, 900), (FactionRules.GarrisonCap(orc, 0, 100), FactionRules.GarrisonCap(orc, 0, 300), FactionRules.GarrisonCap(orc, 1, 300),
            FactionRules.GarrisonCap(orc, 1, 480), FactionRules.GarrisonCap(orc, 1, 700), FactionRules.GarrisonCap(orc, 0, 5000), FactionRules.GarrisonCap(orc, 2, 0)));
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-WAR-05")]
    public void AStrongPlayerGrowsTheCampBeforeItsDayAndTheLevelNeverFalls()
    {
        (Simulation sim, _) = War.RaidTestWorld.NewTown(villagers: 3, guards: 25, garrison: 240);
        GameWorld world = sim.World!;
        int melee = SkillNames.All.ToList().IndexOf("melee");
        foreach (EntityId entity in world.Residents.Entities.ToArray())
        {
            ref Resident r = ref world.Residents.Get(entity);
            r = r with { Skills = r.Skills.With(melee, 20) };
        }

        int strength = Raids.PlayerStrength.Compute(sim);
        long target = (long)strength * Data.Raids.ScalingRules.SettlementPermille / 1000;
        Assert.True(target >= 900, $"strength {strength}: the top level needs 900 × 1000 / 800");
        StepTo(sim, TicksPerHour); // the hourly pass of day 0: the camp is a stronghold at once, its garrison regrows towards 900
        SettlementRecord camp = world.Factions.Settlements[0];
        Assert.Equal(2, camp.Level);
        Assert.True(camp.Garrison > 240, $"garrison {camp.Garrison}");
        Assert.Contains(world.FactionEvents, e => e.Kind == FactionEventKind.SettlementGrew && e.Reason == "orc_stronghold");

        // The soldiers are gone: the level stays (and so does its garrison of 900 as the cap), the garrison is not cut and fills up.
        foreach (EntityId entity in world.Residents.Entities.ToArray())
        {
            if (Data.Get<ProfessionDef>(world.Residents.Get(entity).Profession).Id == "guard")
            {
                sim.Enqueue(new DevKillCommand(entity));
            }
        }

        StepTo(sim, 3 * TicksPerHour);
        Assert.True(Raids.PlayerStrength.Compute(sim) < 100);
        int kept = world.Factions.Settlements[0].Garrison;
        Assert.Equal(2, world.Factions.Settlements[0].Level);
        Assert.True(kept >= camp.Garrison, $"{kept} < {camp.Garrison}");
        StepTo(sim, 12L * TicksPerDay); // 10% a day, more while empty: full well within 12 days
        Assert.Equal(900, world.Factions.Settlements[0].Garrison);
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
        Assert.Equal((SettlementState.Plundered, 53, 1), (table.Settlements[2].State, table.Settlements[2].Garrison, table.Settlements[2].Treasury)); // 51 before the depleted boost (27.10.2026)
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
