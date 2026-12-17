using Core.Combat;
using Core.Entities;
using Core.Replay;
using Core.Save;
using Core.Siege;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Replay;

/// <summary>
/// Slice C4 acceptance (ADR 0014 С4, FR-WAR-06, FR-WAR-15, NFR-04): the <c>scenario_m4_siege</c> replay matches its golden
/// hashes; the palisade ring stands, the orcs strike the gate and the archers shoot from the tower and the wall; two runs
/// are identical; a save + load in the middle of the assault continues like the uninterrupted run. The golden is written
/// like the others (<c>UPDATE_GOLDEN=1</c>, <see cref="GoldenFiles"/>).
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class M4SiegeScenarioTests(ITestOutputHelper output)
{
    private const string Name = "scenario_m4_siege";

    private static readonly Lazy<ReplayGolden> _golden = new(() =>
    {
        if (GoldenFiles.Updating)
        {
            ReplayFile generated = M4SiegeScenario.Record();
            GoldenFiles.WriteText(Name + ".json", generated.ToJson());
            GoldenFiles.WriteText(Name + ".hashes.txt", GoldenFiles.RunDense(generated).Sample(100).ToText());
        }

        return new ReplayGolden(ReplayFile.Parse(GoldenFiles.ReadText(Name + ".json")), HashTrace.Parse(GoldenFiles.ReadText(Name + ".hashes.txt")));
    });

    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "NFR-04")]
    public void SiegeScenarioMatchesGoldenTheOrcsStrikeTheGateAndArrowsHitTheBattlements()
    {
        ReplayGolden golden = _golden.Value;
        Assert.Equal(M4SiegeScenario.Options, golden.Replay.NewGame);
        Assert.InRange(golden.Replay.EndTick, 1, M4SiegeScenario.TickBudget);
        Assert.Equal(6, golden.Replay.Commands.Count(c => c.Command is DevSpawnUnitCommand));
        Assert.Equal(30, golden.Replay.Commands.Count(c => c.Command is PlaceBuildingCommand { BuildingId: "wall" }));

        ReplayPlayer player = ReplayPlayer.Start(golden.Replay, SimTestData.Real);
        var events = new List<CombatEvent>();
        int maxRaised = 0;
        int gateLow = int.MaxValue;
        while (!player.IsFinished)
        {
            player.Step();
            Simulation current = player.Simulation;
            events.AddRange(current.World!.CombatEvents.Where(e => e.Tick == current.Tick));
            maxRaised = Math.Max(maxRaised, current.World.Walls.Layer.RaisedTiles);
            EntityId gate = M4SiegeScenario.Find(current, "gate");
            if (gate != EntityId.None && current.World.Durabilities.TryGet(gate, out Durability d))
            {
                gateLow = Math.Min(gateLow, d.Hp);
            }
        }

        AssertNoDivergence(golden.Expected, player.Hashes);
        Simulation sim = player.Simulation;
        output.WriteLine($"{Name}: ends at tick {golden.Replay.EndTick}; raised tiles {maxRaised}, lowest gate health {gateLow}; events: "
            + string.Join(", ", events.GroupBy(e => e.Kind).Select(g => $"{g.Key} {g.Count()}")));
        Assert.True(maxRaised >= 30, $"the palisade stands ({maxRaised} raised tiles)");
        Assert.True(gateLow < 500, "the orcs struck the gate");
        Assert.Contains(events, e => e.Kind == CombatEventKind.EnemyKilled);
        Assert.Equal(sim.World!.Walls.Layer.RaisedTiles, maxRaised);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfTheSiegeScenarioGiveIdenticalHashesEveryTick()
    {
        ReplayFile replay = _golden.Value.Replay;
        AssertNoDivergence(GoldenFiles.RunDense(replay), GoldenFiles.RunDense(replay));
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveLoadInTheMiddleOfTheAssaultContinuesLikeTheUninterruptedRun()
    {
        ReplayFile replay = _golden.Value.Replay;
        long spawn = replay.Commands.First(c => c.Command is DevSpawnUnitCommand).Tick;
        ReplayPlayer reference = ReplayPlayer.Start(replay, SimTestData.Real);
        reference.RunToEnd();
        foreach (long saveTick in new[] { spawn + 300, spawn + 900 })
        {
            if (saveTick >= replay.EndTick)
            {
                continue;
            }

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
