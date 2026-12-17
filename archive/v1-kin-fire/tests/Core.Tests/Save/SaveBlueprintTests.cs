using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Entities;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Step 3a wave 3a.1: the queue of the sites waiting to start (<see cref="Blueprints"/>) and the clearing orders (<see cref="Clearing"/>) are
/// state: they are saved, loaded, checked and hashed, and a game with them replays the same.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class SaveBlueprintTests
{
    // A settlement in the middle of the work: a house on the forest being cleared, a house waiting for the rest of its wood, a clearing
    // order, a lumberjack and a stonemason at work; as an indented save.
    private static readonly Lazy<(Simulation Sim, byte[] Bytes)> _waiting = new(() =>
    {
        Simulation sim = Waiting();
        return (sim, SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
    });

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-BUILD-02")]
    public void TheQueueAndTheOrdersSurviveASaveAndTheGameGoesOnTheSame()
    {
        Simulation sim = Waiting();
        Assert.Equal(2, sim.World!.BlueprintQueue.Count);
        Assert.NotEmpty(sim.World.ClearOrders);
        byte[] first = SaveGame.ToBytes(sim);

        SaveLoadResult loaded = SaveGame.Read(first, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation restored = loaded.Simulation!;
        Assert.Equal(first, SaveGame.ToBytes(restored));
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(sim.World.BlueprintQueue.Select(b => (b.Building, string.Join(',', b.Paid))),
            restored.World!.BlueprintQueue.Select(b => (b.Building, string.Join(',', b.Paid))));
        Assert.Equal(sim.World.ClearOrders, restored.World.ClearOrders);

        for (int i = 0; i < 1500; i++)
        {
            sim.Step();
            restored.Step();
            Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(restored));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheQueueIsPartOfTheStateHash()
    {
        Simulation sim = Waiting();
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();
        Blueprint first = sim.World!.BlueprintQueue[0];
        sim.World.BlueprintList[0] = first with { Paid = first.Paid.Select(p => p + 1).ToArray() };

        Assert.Equal(Simulation.EconomyHashName, sim.ComputeHashes().FindFirstMismatch(before));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData("a blueprint of an active building")]
    [InlineData("a blueprint of no building")]
    [InlineData("a blueprint twice")]
    [InlineData("more paid than the cost")]
    [InlineData("a paid entry missing")]
    [InlineData("clearing orders out of order")]
    [InlineData("a clearing order off the map")]
    public void ADamagedQueueIsRejected(string damage)
    {
        SaveLoadResult loaded = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(loaded.Succeeded, damage);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheUndamagedQueueSaveLoadsAndAFileWithoutTheQueueLoadsWithNone()
    {
        Assert.True(SaveGame.Read(_waiting.Value.Bytes, Quiet).Succeeded);
        byte[] without = Edit(_waiting.Value.Bytes, body =>
        {
            JsonObject settlement = body["settlement"]!.AsObject();
            settlement.Remove("blueprints");
            settlement.Remove("clearOrders");
        });

        SaveLoadResult loaded = SaveGame.Read(without, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Empty(loaded.Simulation!.World!.BlueprintQueue);
        Assert.Empty(loaded.Simulation.World.ClearOrders);
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-BUILD-01")]
    public void AGameOfOrdersOnTheForestAndWithoutMaterialsReplaysTheSame()
    {
        Simulation sim = Simulation.CreateNewGame(Quiet, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal), null, SharedMap);
        var recorder = new ReplayRecorder(sim);
        recorder.Enqueue(new RevealAllCommand());
        recorder.Enqueue(new GiveItemCommand("wood", 35));
        sim.Step();
        (int cx, int cy) = ReadySpot(sim, "campfire", 2);
        recorder.Enqueue(new PlaceBuildingCommand("campfire", cx, cy));
        sim.Step();
        (int sx, int sy) = ReadySpot(sim, "storage", 3);
        recorder.Enqueue(new PlaceBuildingCommand("storage", sx, sy));
        sim.Step(150);
        (int hx, int hy, _) = ClearingTests.ForestSpot(sim, "house", waits: true);
        recorder.Enqueue(new PlaceBuildingCommand("house", hx, hy)); // on the forest and without its wood: a blueprint that waits for both
        recorder.Enqueue(new SpawnResidentCommand("lumberjack"));
        recorder.Enqueue(new SpawnResidentCommand("stonemason"));
        sim.Step();
        EntityId house = sim.World!.BuildingEvents.Last(e => e.Command == PlaceBuildingCommand.KindName).Building;
        Assert.True(Blueprints.StatusOf(sim, house) is { WaitsForMaterials: true, Clearing: > 0 });
        (int tx, int ty) = FindTile(sim, (x, y) => Clearing.Markable(sim, x, y, 4, 4).Count >= 2);
        recorder.Enqueue(new ClearAreaCommand(tx, ty, 4, 4));
        sim.Step(3000);
        Assert.NotEqual(0, StoredEverywhere(sim, "wood") + Carried(sim, "wood"));

        ReplayFile replay = ReplayFile.Parse(recorder.ToReplay().ToJson());
        ReplayPlayer player = ReplayPlayer.Start(replay, Quiet);
        player.RunToEnd();

        Assert.Equal(sim.Tick, player.Simulation.Tick);
        Assert.Null(player.Simulation.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
    }

    // The nearest spot to the hero where the strict check takes `id` now (nothing in the state is touched: the replay sees only commands).
    private static (int X, int Y) ReadySpot(Simulation sim, string id, int minDistance)
    {
        (int hx, int hy) = Heroes.HeroTestWorld.HeroTile(sim);
        for (int ring = minDistance; ring < sim.World!.Size; ring++)
        {
            for (int y = hy - ring; y <= hy + ring; y++)
            {
                for (int x = hx - ring; x <= hx + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - hx), Math.Abs(y - hy)) == ring && Construction.CheckPlacement(sim, id, x, y, 0).IsReady)
                    {
                        return (x, y);
                    }
                }
            }
        }

        throw new InvalidOperationException($"No place for {id}.");
    }

    // The settlement of the round trip (see _waiting).
    private static Simulation Waiting()
    {
        (Simulation sim, EntityId storage) = ClearingTests.RevealedSettlement();
        GiveCost(sim, "house", 1);
        (int x, int y, _) = ClearingTests.ForestSpot(sim, "house");
        Place(sim, "house", x, y, give: false);
        (int wx, int wy) = BlueprintTests.SpotWithoutMaterials(sim, "house");
        Place(sim, "house", wx, wy, give: false);
        Fill(sim, storage, "wood", 6);
        GameWorld world = sim.World!;
        (int tx, int ty) = FindTile(sim, (cx, cy) => Clearing.Markable(sim, cx, cy, 4, 4).Count >= 2
            && Clearing.Markable(sim, cx, cy, 4, 4).All(t => world.Tiles.GetEffectiveResource(t % world.Size, t / world.Size) is ResourceKind.Tree or ResourceKind.Stone));
        Order(sim, new ClearAreaCommand(tx, ty, 4, 4));
        Spawn(sim, "lumberjack");
        Spawn(sim, "stonemason");
        sim.Step(400);
        return sim;
    }

    private static byte[] Damage(string damage) => Edit(_waiting.Value.Bytes, body =>
    {
        JsonObject settlement = body["settlement"]!.AsObject();
        JsonArray blueprints = settlement["blueprints"]!.AsArray();
        JsonArray orders = settlement["clearOrders"]!.AsArray();
        JsonObject first = blueprints[0]!.AsObject();
        JsonObject campfire = body["components"]!["building"]!.AsArray().First(b => (string?)b!["building"] == "campfire")!.AsObject();
        switch (damage)
        {
            case "a blueprint of an active building":
                first["index"] = campfire["index"]!.DeepClone();
                first["generation"] = campfire["generation"]!.DeepClone();
                break;
            case "a blueprint of no building": first["index"] = 9999; break;
            case "a blueprint twice": blueprints.Add(first.DeepClone()); break;
            case "more paid than the cost": first["paid"]![0] = 21; break;
            case "a paid entry missing": first["paid"]!.AsArray().Clear(); break;
            case "clearing orders out of order":
                orders.Insert(0, orders[^1]!.DeepClone());
                break;
            case "a clearing order off the map": orders.Add(64 * 64); break;
            default: throw new ArgumentOutOfRangeException(nameof(damage));
        }
    });

    private static JsonObject Body(byte[] indented)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        return JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = Body(indented);
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
