using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tiles;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Step 3a wave 3a.2: the roads the player built (<see cref="BuiltRoads"/>) are state — saved with the tiles, loaded, checked and hashed,
/// and a game that lays and takes away roads replays the same; a file without them loads with none.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class SaveRoadTests
{
    private static readonly Lazy<(Simulation Sim, byte[] Bytes)> _roads = new(() =>
    {
        Simulation sim = WithRoads();
        return (sim, SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
    });

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WORLD-15")]
    public void BuiltRoadsSurviveASaveAndTheGameGoesOnTheSame()
    {
        Simulation sim = WithRoads();
        int built = sim.World!.Tiles.BuiltRoadTiles;
        Assert.True(built > 0);
        byte[] first = SaveGame.ToBytes(sim);

        SaveLoadResult loaded = SaveGame.Read(first, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation restored = loaded.Simulation!;
        Assert.Equal(first, SaveGame.ToBytes(restored));
        Assert.Equal((built, sim.World.Tiles.PavedTiles), (restored.World!.Tiles.BuiltRoadTiles, restored.World.Tiles.PavedTiles));
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        for (int i = 0; i < 600; i++)
        {
            sim.Step();
            restored.Step();
        }

        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(restored));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData("an unknown class")]
    [InlineData("no class")]
    [InlineData("a class too few")]
    [InlineData("chunks out of order")]
    public void DamagedRoadsAreRejected(string damage)
    {
        SaveLoadResult loaded = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(loaded.Succeeded, damage);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AFileWithoutRoadsLoadsWithNone()
    {
        byte[] without = Edit(_roads.Value.Bytes, body => body["tiles"]!.AsObject().Remove("roads"));

        SaveLoadResult loaded = SaveGame.Read(without, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(0, loaded.Simulation!.World!.Tiles.BuiltRoadTiles);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-WORLD-15")]
    public void AGameThatLaysAndTakesAwayRoadsReplaysTheSame()
    {
        Simulation sim = Simulation.CreateNewGame(Quiet, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal), null, SharedMap);
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new RevealAllCommand());
        recorder.Enqueue(new GiveItemCommand("wood", 35));
        sim.Step();
        (int cx, int cy) = FindSpot(sim, "campfire");
        recorder.Enqueue(new PlaceBuildingCommand("campfire", cx, cy));
        sim.Step(100);
        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        recorder.Enqueue(new BuildRoadCommand(hx - 6, hy + 2, hx + 6, hy + 2, RoadClass.Trail));
        recorder.Enqueue(new BuildRoadCommand(hx - 2, hy - 4, hx + 1, hy - 1, RoadClass.Trail, Area: true));
        sim.Step(50);
        recorder.Enqueue(new BuildRoadCommand(hx - 6, hy + 2, hx - 3, hy + 2, RoadClass.Trail, Remove: true));
        recorder.Enqueue(new MoveHeroCommand(hx + 6, hy + 2));
        sim.Step(300);
        Assert.True(sim.World!.Tiles.BuiltRoadTiles > 0);

        ReplayFile replay = ReplayFile.Parse(recorder.ToReplay().ToJson());
        ReplayPlayer player = ReplayPlayer.Start(replay, Quiet);
        player.RunToEnd();

        Assert.Equal(sim.Tick, player.Simulation.Tick);
        Assert.Null(player.Simulation.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(sim.World.Tiles.BuiltRoadTiles, player.Simulation.World!.Tiles.BuiltRoadTiles);
    }

    // A settlement with a trail line, a paved square and a resident walking about.
    private static Simulation WithRoads()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        GameWorld world = sim.World!;
        (int x, int y) = FindTile(sim, (tx, ty) => BuiltRoads.Plan(sim, tx, ty, tx + 5, ty + 2, true, RoadClass.Trail, false) is { Refused: 0, Laid: 18 });
        Order(sim, new BuildRoadCommand(x, y, x + 5, y, RoadClass.Trail));
        Assert.True(sim.Content.TryGetId("town", out Core.Content.DefId town));
        world.ReachedEra = town;
        Give(sim, "stone_block", 6);
        Give(sim, "gold", 12);
        Order(sim, new BuildRoadCommand(x, y + 1, x + 5, y + 2, RoadClass.Paved, Area: true));
        Spawn(sim, "lumberjack");
        sim.Step(200);
        return sim;
    }

    private static byte[] Damage(string damage) => Edit(_roads.Value.Bytes, body =>
    {
        JsonArray roads = body["tiles"]!["roads"]!.AsArray();
        JsonArray classes = roads[0]!["classes"]!.AsArray();
        switch (damage)
        {
            case "an unknown class": classes[0] = "highway"; break;
            case "no class": classes[0] = "none"; break;
            case "a class too few": classes.RemoveAt(0); break;
            case "chunks out of order": roads.Add(roads[0]!.DeepClone()); break;
            default: throw new ArgumentOutOfRangeException(nameof(damage));
        }
    });

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
