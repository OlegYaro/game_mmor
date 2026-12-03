using Core.Buildings;
using Core.Entities;
using Core.Replay;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Replay;

/// <summary>
/// M3a residents scenario (FR-NPC-01, FR-NPC-02, NFR-04): the <c>scenario_m3a_residents</c> replay matches its golden
/// hashes, runs the same twice, newcomers arrive only at the arrival hour and at most one a morning, each gets a home
/// and the next profession of the pattern, and a save + load while a newcomer walks in continues exactly like the
/// uninterrupted run.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ResidentScenarioTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-NPC-02")]
    [Trait("Req", "NFR-04")]
    public void ResidentScenarioMatchesGoldenAndNewcomersSettleIn()
    {
        ReplayGolden golden = GoldenFiles.Residents;
        Assert.Equal(ResidentScenario.Options, golden.Replay.NewGame);
        Assert.InRange(golden.Replay.EndTick, 1, ResidentScenario.TickBudget);
        output.WriteLine($"scenario_m3a_residents ends at tick {golden.Replay.EndTick} with {golden.Replay.Commands.Count} commands");
        Assert.Equal(11, golden.Replay.Commands.Count); // three wants (wave 1b), two gives, four placements, a walk and the hand-in; nobody orders the residents
        Assert.Equal(2, golden.Replay.Commands.Count(c => c.Command is GiveItemCommand));

        ReplayPlayer player = ReplayPlayer.Start(golden.Replay, SimTestData.Real);
        var arrivals = new List<ResidentEvent>();
        while (!player.IsFinished)
        {
            player.Step();
            arrivals.AddRange(player.Simulation.World!.ResidentEvents.Where(e => e.Kind == ResidentEventKind.Arrived && e.Tick == player.Simulation.Tick));
        }

        AssertNoDivergence(golden.Expected, player.Hashes);
        Simulation sim = player.Simulation;
        GameWorld world = sim.World!;
        Assert.Equal(ResidentScenario.Newcomers, arrivals.Count);
        // Step 2, wave 2.3a: only at the morning's arrival hour, a young settlement's group at most.
        Assert.All(arrivals, a => Assert.Equal(sim.Calendar.FirstTickOf(sim.Calendar.At(a.Tick).Day, sim.Content.Economy.ArrivalHour), a.Tick));
        Assert.All(arrivals.GroupBy(a => sim.Calendar.At(a.Tick).Day), day => Assert.True(day.Count() <= sim.Content.Economy.ArrivalGroupSize));
        // The trades the player wants, the one whose stock is furthest below its limit first (wave 1b): no stone at all, then wood
        // (the hero's wood went into the buildings), the food last (the berries in the storage cover days of it).
        Assert.Equal(["farmer", "lumberjack", "stonemason"], arrivals.Select(a => a.Profession).Order(StringComparer.Ordinal));
        Assert.Equal("stonemason", arrivals[0].Profession);
        Assert.Equal(ResidentScenario.Newcomers, world.Residents.Count);
        Assert.All(world.Residents.Values.ToArray(), r =>
        {
            Assert.NotEqual(ResidentState.Arriving, r.State);
            Assert.NotEqual(EntityId.None, r.Home);
        });
        Assert.Equal(4, world.Buildings.Count);
        Assert.Equal(ResidentScenario.Newcomers, Construction.SettlementPopulation(sim));
        Assert.Equal(1, Housing.TotalFreePlaces(sim));
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfTheResidentScenarioGiveIdenticalHashesEveryTick()
    {
        ReplayFile replay = GoldenFiles.Residents.Replay;

        HashTrace first = GoldenFiles.RunDense(replay);
        HashTrace second = GoldenFiles.RunDense(replay);

        Assert.Equal(replay.EndTick, first.Count);
        AssertNoDivergence(first, second);
    }

    // Save a few ticks into every newcomer's walk and at fixed ticks, load, continue to the end: every tick's hashes
    // equal the uninterrupted run's.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-01")]
    public void SaveLoadWhileNewcomersWalkInContinuesLikeTheUninterruptedRun()
    {
        ReplayFile replay = GoldenFiles.Residents.Replay;
        ReplayPlayer reference = ReplayPlayer.Start(replay, SimTestData.Real);
        var saveTicks = new SortedSet<long> { 1, replay.EndTick - 1 };
        int newcomers = 0;
        while (!reference.IsFinished)
        {
            reference.Step();
            Simulation current = reference.Simulation;
            int walking = current.World!.ResidentEvents.Count(e => e.Kind == ResidentEventKind.Arrived && e.Tick == current.Tick - 7);
            if (walking > 0)
            {
                saveTicks.Add(current.Tick);
                newcomers += walking;
            }
        }

        // Step 2, wave 2.3a: a young settlement's group comes on one morning, so one save tick may follow several newcomers.
        Assert.Equal(ResidentScenario.Newcomers, newcomers);
        Assert.InRange(saveTicks.Count, 3, ResidentScenario.Newcomers + 2);
        foreach (long saveTick in saveTicks)
        {
            ReplayPlayer before = ReplayPlayer.Start(replay, SimTestData.Real);
            before.RunTo(saveTick);
            byte[] bytes = SaveGame.ToBytes(before.Simulation);
            SaveLoadResult loaded = SaveGame.Read(bytes, SimTestData.Real);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Assert.Equal(bytes, SaveGame.ToBytes(loaded.Simulation!));

            var after = new ReplayPlayer(replay, loaded.Simulation!);
            after.RunToEnd();
            var combined = new HashTrace();
            combined.AddRange(before.Hashes);
            combined.AddRange(after.Hashes);

            Assert.Equal(replay.EndTick, combined.Count);
            AssertNoDivergence(reference.Hashes, combined);
        }
    }

    private void AssertNoDivergence(HashTrace expected, HashTrace actual)
    {
        ReplayDivergence? divergence = ReplayComparer.FindFirstDivergence(expected, actual);
        if (divergence is not null)
        {
            output.WriteLine(divergence.Describe());
            Assert.Fail(divergence.Describe() +
                $" If the change is intended, regenerate goldens with {GoldenFiles.UpdateVariable}=1 tools/test.sh and review the diff.");
        }
    }
}
