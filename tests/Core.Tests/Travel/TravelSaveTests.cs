using System.Text;
using System.Text.Json.Nodes;
using Core.DevConsole;
using Core.Entities;
using Core.Logging;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Travel;
using static Core.Tests.Travel.TravelTestWorld;
using ConsoleType = Core.DevConsole.DevConsole;

namespace Core.Tests.Travel;

/// <summary>
/// The travel in saves and replays (M5 slice C5, format v21): a save taken on the way and loaded arrives at the same tick in
/// the same state; a replay with a travel and its cancelling gives the same hashes; the migration v20 -> v21; the console.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TravelSaveTests
{
    private readonly SimLog _log = new();

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveOnTheWayArrivesAsTheGameWouldHave()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        TravelRecord travel = Start(sim, (x, y), guard);
        sim.Step(7);

        byte[] saved = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(saved, sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(travel, copy.World!.Factions.Travel);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        int ticks = (int)(travel.ArriveTick - sim.Tick + 5);
        sim.Step(ticks);
        copy.Step(ticks);
        Assert.Null(copy.World.Factions.Travel);
        Assert.Equal(TravelEventKind.Arrived, LastEvent(copy).Kind);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(copy));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-SAVE-04")]
    public void AReplayWithATravelAndItsCancellingGivesTheSameHashes()
    {
        Simulation sim = Simulation.CreateNewGame(Sim.SimTestData.Real, new NewGameOptions(0x7A7E, 64));
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new RevealAllCommand());
        sim.Step();
        (int x, int y) = Target(sim);
        recorder.Enqueue(new TravelCommand(x, y, default));
        sim.Step(15);
        Assert.NotNull(sim.World!.Factions.Travel);
        recorder.Enqueue(new TravelCancelCommand());
        sim.Step(5);
        recorder.Enqueue(new TravelCommand(x, y, default));
        sim.Step(400);
        Assert.Null(sim.World.Factions.Travel);
        ReplayFile replay = recorder.ToReplay();

        ReplayFile parsed = ReplayFile.Parse(replay.ToJson());
        ReplayPlayer player = ReplayPlayer.Start(parsed, sim.Content);
        player.RunToEnd();

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(player.Simulation.ComputeHashes()));
        Assert.Equal(sim.World.TravelEvents.Select(e => (e.Kind, e.Tick, e.Tile)), player.Simulation.World!.TravelEvents.Select(e => (e.Kind, e.Tick, e.Tile)));
        Assert.Contains(sim.World.TravelEvents, e => e.Kind == TravelEventKind.Cancelled);
        Assert.Contains(sim.World.TravelEvents, e => e.Kind == TravelEventKind.Arrived);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void TheV20MigrationAddsNoTravelAndRefusesATableThatHasOne()
    {
        (Simulation sim, _, _) = NewTown();
        byte[] indented = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 20;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        JsonObject withTravels = body.DeepClone().AsObject();
        Save.SaveTestData.UndoV20(body);

        SaveLoadResult migrated = SaveGame.Read([.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())], sim.Content);
        SaveLoadResult refused = SaveGame.Read([.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(withTravels.ToJsonString())], sim.Content);

        Assert.True(migrated.Succeeded, migrated.Error?.Message);
        Assert.Equal(20, migrated.SourceFormatVersion);
        Assert.Null(migrated.Simulation!.World!.Factions.Travel);
        // The squads of v25 (the combat hash) form anew after the load of a save before them.
        Assert.Equal(sim.ComputeHashes().Entries.Where(e => e.Name != "combat"), migrated.Simulation.ComputeHashes().Entries.Where(e => e.Name != "combat"));
        Assert.False(refused.Succeeded);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void ALoadedTravelWhoseMembersAreNotTravellingIsRejected()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        Start(sim, (x, y), guard);
        byte[] indented = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(indented, (byte)'\n');
        string head = Encoding.UTF8.GetString(indented, 0, newline + 1);
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        body["factions"]!["travels"]![0]!["arriveTick"] = sim.Tick;

        SaveLoadResult result = SaveGame.Read(Encoding.UTF8.GetBytes(head + body.ToJsonString()), sim.Content);

        Assert.False(result.Succeeded);
    }

    [Fact]
    [Trait("Req", "NFR-07")]
    [Trait("Req", "FR-WORLD-16")]
    public void TheConsoleShowsQueuesAndCancelsATravel()
    {
        (Simulation sim, EntityId farmer, _) = NewTown();
        (int x, int y) = Target(sim);
        var console = new ConsoleType(new DevConsoleContext(new SimulationHolder(sim), new TickScheduler(10), _log, sim.Content, Path.GetTempPath()));

        Assert.Equal("travel: nobody travels", console.Execute("travel").Text);
        TravelPlan plan = TravelRules.Plan(sim, x, y, [farmer]);
        int size = sim.World!.Size;
        Assert.Equal($"travel to {x},{y} with 1 companions queued for tick {sim.Tick + 1} ({plan.Ticks} ticks to {plan.TargetTile % size},{plan.TargetTile / size} over {plan.Route.Count} route points)",
            console.Execute($"travel {x} {y} #{farmer.Index}v{farmer.Generation}").Text);
        Assert.Equal(new TravelCommand(x, y, new UnitSelection([farmer])), sim.PendingCommands[^1].Command);
        Assert.False(console.Execute($"travel {x} {y} nobody").Success);
        Assert.False(console.Execute("travel 5").Success);
        Assert.Contains("would be refused now: outside_map", console.Execute("travel -5 3").Text, StringComparison.Ordinal);
        sim.Step();
        sim.Step();

        Assert.StartsWith($"travel to {plan.TargetTile % size},{plan.TargetTile / size} with 1 companions: tick", console.Execute("travel").Text, StringComparison.Ordinal);
        Assert.Equal($"travel_cancel queued for tick {sim.Tick + 1}", console.Execute("travel cancel").Text);
        sim.Step();
        Assert.Null(sim.World.Factions.Travel);
        Assert.EndsWith("(would be refused now: not_travelling)", console.Execute("travel cancel").Text, StringComparison.Ordinal);
    }
}
