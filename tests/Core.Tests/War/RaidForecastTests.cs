using Core.Buildings;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The strategic raid warning (wave 1a, critic K1, ONB-014, ONB-027): <see cref="RaidForecast.Of"/> tells days ahead when the
/// orcs come, from the rules that decide the raid, never later than they really come at a steady pace, and changes nothing.
/// </summary>
public sealed class RaidForecastTests
{
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void DuringTheGraceTheForecastSaysWhenTheAngerStartsAndTheEarliestArrivalAfterIt()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        GameWorld world = sim.World!;
        world.Factions.GraceUntilTick = sim.Tick + sim.Calendar.TicksPerDay;

        RaidForecast forecast = RaidForecast.Of(sim);

        Assert.Equal(RaidOutlook.Grace, forecast.Outlook);
        Assert.Equal(Orc, forecast.Faction);
        Assert.Equal(world.Factions.GraceUntilTick, forecast.GraceEndTick);
        Assert.Equal(0, forecast.ResidentsNeeded);
        Assert.True(forecast.ArrivalTick > world.Factions.GraceUntilTick + RaidTestWorld.Raids.GatherTicks + RaidTestWorld.Raids.WarningTicks - 1,
            $"arrival {forecast.ArrivalTick} must follow the grace's end {world.Factions.GraceUntilTick}, the gathering and the warning");
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WithTooFewResidentsNoArrivalIsPromisedAndTheMissingResidentsAreNamed()
    {
        (Simulation sim, _) = NewTown(villagers: 1);
        EndGrace(sim);

        RaidForecast forecast = RaidForecast.Of(sim);

        Assert.Equal(RaidOutlook.Grace, forecast.Outlook);
        Assert.Equal(-1, forecast.ArrivalTick);
        Assert.Equal(sim.Content.Factions.GraceResidents - 1, forecast.ResidentsNeeded);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheBrewingForecastIsNeverLaterThanTheRaidAndTheRaidIsNotFarBehindIt()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        GameWorld world = sim.World!;
        int index = IndexOf(world, Orc);
        FactionState state = world.Factions.StatesList[index];
        long gain = RaidDecision.AngerGain(sim.Content, RelationRules.Get(sim, FactionIds.Player, Orc), RaidDecision.GoodsWealth(sim),
            RaidTestWorld.Raids.DifficultyOf(sim.Difficulty).IntervalPermille);
        Assert.True(gain > 0);
        world.Factions.StatesList[index] = state with { Anger = 0, CycleThreshold = (int)(gain * 3) };
        ulong hash = sim.ComputeHashes().Combined;

        RaidForecast forecast = RaidForecast.Of(sim);

        Assert.Equal(hash, sim.ComputeHashes().Combined); // read-only
        Assert.Equal(RaidOutlook.Brewing, forecast.Outlook);
        Assert.Equal(-1, forecast.GraceEndTick);
        Assert.True(forecast.ArrivalTick > sim.Tick);
        StepUntil(sim, PartyState.Gathering, limit: 6 * Factions.FactionTestWorld.TicksPerHour);
        PartyRecord party = Party(sim);
        Assert.True(party.ArriveTick >= forecast.ArrivalTick, $"the raid comes at {party.ArriveTick}, before the forecast {forecast.ArrivalTick}");
        Assert.True(party.ArriveTick - forecast.ArrivalTick <= party.ArriveTick - party.DepartTick,
            "the forecast is behind the raid by more than the march itself");

        RaidForecast coming = RaidForecast.Of(sim);
        Assert.Equal(RaidOutlook.Coming, coming.Outlook);
        Assert.Equal(party.ArriveTick, coming.ArrivalTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AForcedRaidIsComingAndThenOnTheMap()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim);

        Assert.Equal(RaidOutlook.Coming, RaidForecast.Of(sim).Outlook);
        Assert.Equal(party.ArriveTick, RaidForecast.Of(sim).ArrivalTick);

        StepUntil(sim, PartyState.Engaged);
        RaidForecast onMap = RaidForecast.Of(sim);
        Assert.Equal(RaidOutlook.OnMap, onMap.Outlook);
        Assert.Equal(-1, onMap.ArrivalTick);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AboveTheHostileLineOrOnPeacefulTheOrcsAreCalm()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        EndGrace(sim);
        RelationRules.DevAdd(sim, FactionIds.NameOf(sim.Content, Orc), 200);
        Assert.Equal(RaidOutlook.Calm, RaidForecast.Of(sim).Outlook);

        (Simulation normal, _) = NewTown(villagers: 3);
        Simulation peaceful = Simulation.Restore(SimTestData.Real, normal.CaptureState() with { Difficulty = Difficulty.Peaceful });
        if (peaceful.World!.Factions.Settlements.Count == 0)
        {
            AddCamp(peaceful, Orc);
        }

        EndGrace(peaceful);
        Assert.Equal(RaidOutlook.Calm, RaidForecast.Of(peaceful).Outlook);
    }

    private static int IndexOf(GameWorld world, byte faction)
    {
        for (int i = 0; i < world.Factions.StatesList.Count; i++)
        {
            if (world.Factions.StatesList[i].Faction == faction)
            {
                return i;
            }
        }

        throw new InvalidOperationException("no state of the faction");
    }
}

/// <summary>
/// The sentinel's hint (wave 2b, plan §2.C «куда поставить стражников»): an announced «weak wall» raid shows where it would put its
/// ladders now — the same rating the raid uses on arrival — and nothing for the habit «direct», before the warning or on the map.
/// </summary>
public sealed class RaidWeakSpotTests
{
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-16")]
    public void AnAnnouncedWeakWallRaidShowsTheStretchItWouldStorm()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 9, 9);
        SiegeTestWorld.Ring(sim, x, y, 9);
        int entry = SiegeTestWorld.Tile(sim, x + 4, Math.Min(world.Size - 2, y + 20));
        DefId warrior = CombatTestWorld.Id(sim, "orc_warrior");
        PartyRecord Party(RaidHabit habit, PartyState state, long warn) => new(FactionTable.FirstPartyId, CombatTestWorld.Orc, PartyKind.Raid, 2,
            Building.PlayerSettlement, 300, [new PartyUnitCount(warrior, 6)], state, 0, 0, sim.Tick + 900, warn, entry, 6, -1, Habit: habit);

        Assert.Null(RaidForecast.WeakSpotOf(sim));
        world.Factions.PartiesList.Add(Party(RaidHabit.WeakWall, PartyState.Marching, sim.Tick + 50));
        Assert.Null(RaidForecast.WeakSpotOf(sim)); // not announced yet

        world.Factions.PartiesList[0] = Party(RaidHabit.WeakWall, PartyState.Marching, sim.Tick);
        RaidWeakSpot spot = Assert.IsType<RaidWeakSpot>(RaidForecast.WeakSpotOf(sim));
        Assert.Equal(world.SiegeHooks.WeakestWall(sim, Building.PlayerSettlement, entry), spot.WallTile);
        Assert.Equal((FactionTable.FirstPartyId, world.Factions.Parties[0].ArriveTick), (spot.PartyId, spot.ArriveTick));
        Assert.Equal(RaidParty.DirectionFromCenter(sim, world, spot.WallTile), spot.Direction);

        world.Factions.PartiesList[0] = Party(RaidHabit.Direct, PartyState.Marching, sim.Tick);
        Assert.Null(RaidForecast.WeakSpotOf(sim));
        world.Factions.PartiesList[0] = Party(RaidHabit.WeakWall, PartyState.Engaged, sim.Tick);
        Assert.Null(RaidForecast.WeakSpotOf(sim));
    }
}

/// <summary>Wave 2b: a test raid can be given a habit; an unknown one is refused.</summary>
public sealed class TestRaidHabitTests
{
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void ATestRaidComesWithTheHabitItWasGiven()
    {
        (Simulation sim, _) = NewTown(villagers: 2);
        sim.Enqueue(new DevTestRaidCommand(4, "n", false, "weak_wall"));
        sim.Step();
        Assert.Equal(RaidHabit.WeakWall, Party(sim).Habit);
        Assert.Contains(sim.World!.FactionEvents, e => e.Kind == FactionEventKind.RaidWarning && e.Reason == "weak_wall");

        (Simulation other, _) = NewTown(villagers: 2);
        other.Enqueue(new DevTestRaidCommand(4, "n", false, "ambush"));
        other.Step();
        Assert.Empty(other.World!.Factions.Parties);
        Assert.Contains(other.World.CombatEvents, e => e.Kind == Core.Combat.CombatEventKind.CommandRejected && e.Name == DevTestRaidCommand.KindName);
    }
}
