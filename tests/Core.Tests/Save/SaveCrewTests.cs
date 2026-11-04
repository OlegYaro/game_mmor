using System.Text;
using System.Text.Json.Nodes;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Saves with assigned workers and unlimited orders (format v7, FR-SAVE-02/04, FR-NPC-06, FR-ECO-02): crews are saved in
/// assignment order; a game saved in the middle of the crews' work continues exactly like the uninterrupted one; damaged
/// crews and orders are rejected; v6 saves load without crews and keep their orders.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveCrewTests
{
    private static readonly Lazy<byte[]> _assigned = new(() => SaveGame.ToBytes(BuildAssigned(), new SaveWriteOptions(Indented: true)));

    /// <summary>
    /// A sawmill with an unlimited order and one assigned craftsman (a workshop has one worker, 25.10.2026; "+" took a laborer,
    /// wave 1b), a field with two assigned farmers and a lumberjack nobody assigned; run until the craftsman runs a cycle and a farmer works the field.
    /// </summary>
    internal static Simulation BuildAssigned()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId field = Build(sim, "field");
        Fill(sim, storage, "wood", 30);
        EntityId[] residents = [Spawn(sim, "builder"), Spawn(sim, "farmer"), Spawn(sim, "farmer"), Spawn(sim, "lumberjack")];
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
        sim.Step();
        Assert.Equal(3, sim.World!.Crews.Values.ToArray().Sum(c => c.Workers.Count));
        StepUntil(sim, () => residents.Any(r => JobOf(sim, r) is { Kind: JobKind.Craft, Phase: JobPhase.Working })
            && residents.Any(r => JobOf(sim, r) is { Kind: JobKind.Farm, Phase: JobPhase.Working }), limit: 100_000);
        return sim;
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "NFR-04")]
    public void SavesInTheMiddleOfTheCrewsWorkIdenticallyAndContinueLikeTheUninterruptedGame()
    {
        Simulation sim = BuildAssigned();
        EntityId sawmill = sim.World!.Workshops.Entities[0];
        EntityId field = sim.World.Crews.Entities.ToArray().Single(e => e != sawmill);
        for (int round = 0; round < 10; round++)
        {
            if (round == 5)
            {
                sim.Enqueue(new AssignWorkerCommand(field, -1)); // pending in the next save
            }

            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(copy));
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
            Assert.Equal(sim.World.Crews.GetEntries(), copy.World!.Crews.GetEntries());

            for (int tick = 0; tick < 151; tick++)
            {
                sim.Step();
                copy.Step();
                Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
            }
        }

        Assert.Single(WorkCrews.Of(sim.World, field));
        Assert.Single(WorkCrews.Of(sim.World, sawmill));
        Assert.True(sim.World.Ledger.Get(LedgerFlow.Produced, Item(sim, "lumber")) > 0);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-06")]
    public void TheBodyHoldsTheCrewsInAssignmentOrderAndTheUnlimitedOrder()
    {
        JsonObject body = Body(_assigned.Value);
        JsonObject components = body["components"]!.AsObject();

        JsonArray crews = components["workCrew"]!.AsArray();
        Assert.Equal(2, crews.Count);
        Assert.Equal(["index", "generation", "workerIndices", "workerGenerations"], crews[0]!.AsObject().Select(p => p.Key));
        Assert.Equal([2, 1], crews.Select(c => c!["workerIndices"]!.AsArray().Count).OrderDescending());
        JsonObject workshop = components["workshop"]!.AsArray().Single()!.AsObject();
        Assert.Equal((-1, -1), ((int)workshop["ordered"]!, (int)workshop["remaining"]!));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-06")]
    [InlineData("crew of the storage", "rew")]
    [InlineData("crew of a resident", "rew")]
    [InlineData("crew without members", "rew")]
    [InlineData("more members than slots", "rew")]
    [InlineData("member twice", "rew")]
    [InlineData("member of two crews", "rew")]
    [InlineData("member that is a building", "rew")]
    [InlineData("member of an old generation", "rew")]
    [InlineData("member whose profession cannot do the work", "rew")]
    [InlineData("member with priority 0 for the work", "rew")]
    [InlineData("worker arrays of different lengths", "rew")]
    [InlineData("unlimited order with cycles left", "Workshop of")]
    [InlineData("cycles left of an unlimited order without one", "Workshop of")]
    public void InconsistentCrewsAndOrdersAreRejected(string damage, string reason)
    {
        SaveLoadResult result = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(result.Succeeded, damage);
        Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
        Assert.Contains(reason, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheUndamagedCrewSaveLoads()
    {
        Assert.True(SaveGame.Read(_assigned.Value, Quiet).Succeeded);
    }

    /// <summary>Save format v6 → v7 on a hand-written v6 fragment: an empty crew store is added, nothing else changes.</summary>
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-06")]
    public void MigrationV6ToV7AddsAnEmptyCrewStoreAndKeepsTheOrders()
    {
        const string V6 = """
            {
              "components": {
                "workshop": [ { "index": 3, "generation": 1, "recipe": "recipe_lumber", "ordered": 4, "remaining": 2, "buffer": [] } ],
                "workBonus": []
              }
            }
            """;
        JsonObject body = JsonNode.Parse(V6)!.AsObject();
        var migration = new SaveMigrationV6ToV7();

        migration.Migrate(new JsonObject(), body);

        Assert.Equal(6, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV6ToV7);
        Assert.Equal("[]", body["components"]!["workCrew"]!.ToJsonString());
        JsonObject expected = JsonNode.Parse(V6)!.AsObject();
        expected["components"]!.AsObject()["workCrew"] = new JsonArray();
        Assert.Equal(expected.ToJsonString(), body.ToJsonString());

        // A body that is not v6 is refused.
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // has the crews already
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
    }

    /// <summary>A v6 save (an order, nobody assigned) loads through the migration, keeps its order, and workers can be assigned.</summary>
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-06")]
    public void AV6SaveLoadsWithoutCrewsKeepsItsOrderAndTakesAssignments()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 10);
        EntityId lumberjack = SpawnIdle(sim, "lumberjack");
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 2));
        sim.Step();
        byte[] v7 = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(v7, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(v7, 0, newline))!.AsObject();
        header["formatVersion"] = 6;
        JsonObject body = Body(v7);
        Assert.Empty(body["components"]!["workCrew"]!.AsArray());
        body["components"]!.AsObject().Remove("workCrew");
        body["components"]!["workBonus"] = new JsonArray(); // what v7 -> v8 removes comes back
        SaveTestData.UndoV9(body);
        byte[] v6 = [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];

        SaveLoadResult loaded = SaveGame.Read(v6, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(6, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal((2, 2), (copy.World!.Workshops.Get(sawmill).Ordered, copy.World.Workshops.Get(sawmill).Remaining));
        Assert.Equal(0, copy.World.Crews.Count);

        copy.Enqueue(new AssignResidentCommand(sawmill, lumberjack)); // "+" takes no lumberjack since wave 1b: the player picks it
        StepUntil(copy, () => Stored(copy, storage, "lumber") == 2, limit: 40_000);
        Assert.Equal([lumberjack], WorkCrews.Of(copy.World, sawmill));
    }

    private static byte[] Damage(string damage) => Edit(_assigned.Value, body =>
    {
        JsonObject components = body["components"]!.AsObject();
        JsonArray crews = components["workCrew"]!.AsArray();
        JsonArray buildings = components["building"]!.AsArray();
        JsonObject sawmill = buildings.Single(b => (string?)b!["building"] == "sawmill")!.AsObject();
        JsonObject storage = buildings.Single(b => (string?)b!["building"] == "storage")!.AsObject();
        JsonObject sawmillCrew = crews.Single(c => (int)c!["index"]! == (int)sawmill["index"]!)!.AsObject();
        JsonObject fieldCrew = crews.Single(c => c != sawmillCrew)!.AsObject();
        JsonArray indices = sawmillCrew["workerIndices"]!.AsArray();
        JsonArray generations = sawmillCrew["workerGenerations"]!.AsArray();
        JsonArray residents = components["resident"]!.AsArray();
        HashSet<int> assigned = crews.SelectMany(c => c!["workerIndices"]!.AsArray()).Select(i => (int)i!).ToHashSet();
        JsonObject free = residents.First(r => !assigned.Contains((int)r!["index"]!))!.AsObject();
        JsonObject workshop = components["workshop"]!.AsArray().Single()!.AsObject();
        switch (damage)
        {
            case "crew of the storage":
                sawmillCrew["index"] = storage["index"]!.DeepClone();
                sawmillCrew["generation"] = storage["generation"]!.DeepClone();
                break;
            case "crew of a resident":
                fieldCrew["index"] = free["index"]!.DeepClone();
                fieldCrew["generation"] = free["generation"]!.DeepClone();
                break;
            case "crew without members":
                indices.Clear();
                generations.Clear();
                break;
            case "more members than slots":
                indices.Add(free["index"]!.DeepClone());
                generations.Add(free["generation"]!.DeepClone());
                break;
            case "member twice":
                fieldCrew["workerIndices"]![1] = fieldCrew["workerIndices"]![0]!.DeepClone();
                fieldCrew["workerGenerations"]![1] = fieldCrew["workerGenerations"]![0]!.DeepClone();
                break;
            case "member of two crews":
                fieldCrew["workerIndices"]![0] = indices[0]!.DeepClone();
                fieldCrew["workerGenerations"]![0] = generations[0]!.DeepClone();
                break;
            case "member that is a building":
                indices[0] = storage["index"]!.DeepClone();
                generations[0] = storage["generation"]!.DeepClone();
                break;
            case "member of an old generation": generations[0] = (int)generations[0]! + 1; break;
            case "member whose profession cannot do the work":
                fieldCrew["workerIndices"]![0] = free["index"]!.DeepClone(); // a lumberjack on the field
                fieldCrew["workerGenerations"]![0] = free["generation"]!.DeepClone();
                break;
            case "member with priority 0 for the work":
                JsonArray priorities = residents.Single(r => (int)r!["index"]! == (int)indices[0]!)!["priorities"]!.AsArray();
                priorities.Remove(priorities.Single(p => (string?)p!["job"] == "craft"));
                break;
            case "worker arrays of different lengths": fieldCrew["workerGenerations"]!.AsArray().RemoveAt(1); break;
            case "unlimited order with cycles left": workshop["remaining"] = 3; break;
            case "cycles left of an unlimited order without one": workshop["ordered"] = 5; break;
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
