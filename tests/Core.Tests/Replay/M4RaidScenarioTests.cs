using Core.Combat;
using Core.Factions;
using Core.Replay;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Replay;

/// <summary>
/// Acceptance of slice C3 as a replay (ADR 0014 ж, FR-WAR-05, FR-WAR-16, FR-NPC-10, NFR-04): the <c>scenario_m4_raid</c>
/// replay matches its golden hashes; the orcs are announced three hours ahead from the camp's side and the alarm shelters
/// the villagers; the raid ends beaten or with stacks carried off; a save in the middle of the fight continues exactly like
/// the uninterrupted run.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class M4RaidScenarioTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-WAR-16")]
    [Trait("Req", "FR-NPC-10")]
    [Trait("Req", "NFR-04")]
    public void TheOrcsAreAnnouncedComeAndAreBeatenOrCarryStacksOff()
    {
        ReplayGolden golden = GoldenFiles.M4Raid;
        Assert.Equal(M4RaidScenario.Options, golden.Replay.NewGame);
        Assert.InRange(golden.Replay.EndTick, 1, M4RaidScenario.TickBudget);
        Assert.Single(golden.Replay.Commands, c => c.Command is DevForceRaidCommand);

        ReplayPlayer player = ReplayPlayer.Start(golden.Replay, SimTestData.Real);
        var factionEvents = new List<FactionEvent>();
        var combatEvents = new List<CombatEvent>();
        int mostSheltered = 0;
        while (!player.IsFinished)
        {
            player.Step();
            GameWorld w = player.Simulation.World!;
            factionEvents.AddRange(w.FactionEvents.Where(e => e.Tick == player.Simulation.Tick));
            combatEvents.AddRange(w.CombatEvents.Where(e => e.Tick == player.Simulation.Tick));
            mostSheltered = Math.Max(mostSheltered, w.Residents.Values.ToArray().Count(r => r.State == ResidentState.Sheltered));
        }

        ReplayDivergence? divergence = ReplayComparer.FindFirstDivergence(golden.Expected, player.Hashes);
        Assert.True(divergence is null, divergence?.Describe()
            + $" If the change is intended, regenerate goldens with {GoldenFiles.UpdateVariable}=1 tools/test.sh and review the diff.");

        FactionEvent warning = Assert.Single(factionEvents, e => e.Kind == FactionEventKind.RaidWarning);
        FactionEvent arrival = Assert.Single(factionEvents, e => e.Kind == FactionEventKind.RaidArrived);
        FactionEvent end = Assert.Single(factionEvents, e => e.Kind is FactionEventKind.RaidDefeated or FactionEventKind.RaidRetreated);
        output.WriteLine($"warned at {warning.Tick} from the {warning.Direction}, {arrival.Total} orcs arrived at {arrival.Tick}, {end.Kind} at {end.Tick} "
            + $"({end.Total} stacks); {combatEvents.Count(e => e.Kind == CombatEventKind.EnemyKilled)} orcs and "
            + $"{combatEvents.Count(e => e.Kind == CombatEventKind.ResidentKilled)} residents killed; {mostSheltered} sheltered at most");
        Assert.Equal(SimTestData.Real.Raids.WarningTicks, arrival.Tick - warning.Tick);
        Assert.Equal(warning.Direction, arrival.Direction);
        Assert.Equal(3, mostSheltered);
        Assert.Contains(combatEvents, e => e.Kind == CombatEventKind.AlarmChanged && e.Name == "on" && e.Tick == warning.Tick);
        Assert.Contains(combatEvents, e => e.Kind == CombatEventKind.AlarmChanged && e.Name == "off");
        Assert.True(end.Kind == FactionEventKind.RaidDefeated || end.Total > 0, "A raid that turns back without being beaten carries stacks off.");
        Assert.False(player.Simulation.World!.Combat.Alarm.On);
    }

    // Save while the orcs fight in the town (fighters walking, striking, arrows in flight), load, continue to the end: every
    // tick's hashes equal the uninterrupted run's.
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void SaveLoadInTheMiddleOfTheFightContinuesLikeTheUninterruptedRun()
    {
        ReplayFile replay = GoldenFiles.M4Raid.Replay;
        ReplayPlayer reference = ReplayPlayer.Start(replay, SimTestData.Real);
        long arrived = -1;
        while (!reference.IsFinished)
        {
            reference.Step();
            GameWorld w = reference.Simulation.World!;
            if (arrived < 0 && w.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidArrived))
            {
                arrived = reference.Simulation.Tick;
            }
        }

        Assert.True(arrived > 0);
        foreach (long saveTick in new[] { arrived - 400, arrived + 150 })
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
            ReplayDivergence? divergence = ReplayComparer.FindFirstDivergence(reference.Hashes, combined);
            Assert.True(divergence is null, $"save at {saveTick}: {divergence?.Describe()}");
        }
    }
}
