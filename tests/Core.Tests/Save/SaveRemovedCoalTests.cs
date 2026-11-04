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
/// Save format v12 → v13 (24.10.2026, P-74, P-77, FR-SAVE-02/04): coal left the game and the settlement got its gathering
/// toggles. A v12 save with coal in a storage, the hero's backpack and the smelter's buffer, a resident carrying coal and a
/// reservation of coal (made from a v13 game, the coal added in the JSON) loads without any coal: the loads, stocks,
/// buffers and reservations of it are gone, the jobs that held them and the craft jobs at the smelter end, and nothing is
/// switched off.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveRemovedCoalTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void AV12SaveWithCoalLoadsWithoutIt()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId smelter = Build(sim, "smelter");
        Fill(sim, storage, "ore", 10);
        Fill(sim, storage, "wood", 10);
        EntityId smith = Spawn(sim, "craftsman");
        SetPriorities(sim, smith, (JobKind.Craft, 1));
        EntityId lumberjack = Spawn(sim, "lumberjack");
        SetPriorities(sim, lumberjack, (JobKind.Chop, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(smelter, 5));
        sim.Step();
        StepUntil(sim, () => JobOf(sim, smith) is { Kind: JobKind.Craft, Phase: JobPhase.Working }
            && JobOf(sim, lumberjack) is { Kind: JobKind.Chop, CarryCount: > 0 }, limit: 40_000);
        byte[] v13 = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));

        // Coal in the storage, the hero's backpack and the smelter's buffer; the lumberjack carries coal and holds a
        // storage reservation of it.
        byte[] v12 = AsV12(v13, body =>
        {
            JsonObject components = body["components"]!.AsObject();
            AddSlot(Find(components["inventory"]!.AsArray(), storage)["backpack"]!.AsArray(), "coal", 40);
            AddSlot(Find(components["inventory"]!.AsArray(), sim.World!.HeroEntity)["backpack"]!.AsArray(), "coal", 3);
            AddSlot(Find(components["workshop"]!.AsArray(), smelter)["buffer"]!.AsArray(), "coal", 2);
            Find(components["job"]!.AsArray(), lumberjack)["carryItem"] = "coal";
            body["jobs"]!["reservations"]!.AsArray().Add(new JsonObject
            {
                ["layer"] = "storage",
                ["index"] = storage.Index,
                ["generation"] = storage.Generation,
                ["holderIndex"] = lumberjack.Index,
                ["holderGeneration"] = lumberjack.Generation,
                ["item"] = "coal",
                ["amount"] = 5,
            });
        });

        SaveLoadResult loaded = SaveGame.Read(v12, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(12, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        GameWorld world = copy.World!;

        // No coal anywhere; the rest of the stocks stayed.
        Assert.Equal(sim.World!.Inventories.Get(storage), world.Inventories.Get(storage));
        Assert.Equal(sim.World.Inventories.Get(sim.World.HeroEntity), world.Inventories.Get(world.HeroEntity));
        Assert.Equal(sim.World.Workshops.Get(smelter), world.Workshops.Get(smelter));

        // The lumberjack lost its load and its job, the smith at the smelter its job; both look for work at once.
        ResidentJob chopper = world.Jobs.Get(lumberjack);
        Assert.Equal((JobKind.None, 0, sim.Tick), (chopper.Kind, chopper.CarryCount, chopper.NextThinkTick));
        Assert.Equal((JobKind.None, sim.Tick), (world.Jobs.Get(smith).Kind, world.Jobs.Get(smith).NextThinkTick));
        Assert.NotEqual(Core.Residents.ResidentState.Working, world.Residents.Get(smith).State);
        Assert.Empty(world.Reservations.HeldBy(lumberjack));
        Assert.Empty(world.Reservations.HeldBy(smith));
        Assert.DoesNotContain(world.Reservations.Reservations, r => r.Item != default && copy.Content.Get(r.Item).Id == "coal");

        // Nothing is switched off; it saves as v13 and keeps running.
        Assert.Equal(StockLimits.DefaultHolds(copy.Content), world.StockHolds);
        byte[] again = SaveGame.ToBytes(copy);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, Quiet).Simulation!));
        StepUntil(copy, () => JobOf(copy, smith).Kind == JobKind.Craft, limit: 2000);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AV12SaveWithoutCoalOnlyGetsNoToggles()
    {
        Simulation sim = SaveCrewTests.BuildAssigned();
        byte[] v12 = AsV12(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), _ => { });

        SaveLoadResult loaded = SaveGame.Read(v12, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Null(loaded.Simulation!.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(loaded.Simulation));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheMigrationRefusesABodyThatIsNotV12()
    {
        var migration = new SaveMigrationV12ToV13();
        Assert.Equal(12, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV12ToV13);
        Assert.True(SaveFormat.CurrentVersion >= 13);

        JsonObject body = Body(SaveGame.ToBytes(SaveCrewTests.BuildAssigned(), new SaveWriteOptions(Indented: true)));
        body["settlement"]!["disabledGather"] = new JsonArray(); // as a v13..v21 body has it
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // has disabledGather: v13 already
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["components"] = new JsonObject() }));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void BadStockLimitsWantsTreasuryOrYardsAreRejected()
    {
        // Wave 1b (format v22): the settlement's new members are checked against the data.
        Simulation sim = SaveCrewTests.BuildAssigned();
        string storage = "{\"index\":" + sim.World!.Buildings.Entities[1].Index + ",\"generation\":1,";
        foreach ((string member, string bad) in new[]
        {
            ("stockLimits", "[{\"limit\":\"planks\",\"hold\":5}]"), ("stockLimits", "[{\"limit\":\"wood\",\"hold\":-2}]"),
            ("stockLimits", "[{\"limit\":\"wood\",\"hold\":99999999}]"), ("wants", "[{\"profession\":\"guard\",\"count\":1}]"),
            ("wants", "[{\"profession\":\"farmer\",\"count\":-2}]"), ("wants", "[{\"profession\":\"miner\",\"count\":-1}]"), ("wants", "[{\"profession\":\"farmer\",\"count\":1001}]"),
            ("treasury", "-5"), ("yard", "[{\"index\":999,\"generation\":1,\"item\":\"wood\",\"count\":3}]"),
            ("yard", "[" + storage + "\"item\":\"gold\",\"count\":3}]"), ("yard", "[" + storage + "\"item\":\"wood\",\"count\":0}]"),
            ("yard", "[" + storage + "\"item\":\"wood\",\"count\":3}," + storage + "\"item\":\"stone\",\"count\":3}]"),
        })
        {
            byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["settlement"]![member] = JsonNode.Parse(bad));
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.False(loaded.Succeeded, $"{member}: {bad}");
        }

        byte[] good = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            body["settlement"]!["stockLimits"] = JsonNode.Parse("[{\"limit\":\"stone\",\"hold\":0}]"); // the others keep their defaults
            body["settlement"]!["yard"] = JsonNode.Parse("[" + storage + "\"item\":\"stone\",\"count\":3}," + storage + "\"item\":\"wood\",\"count\":3}]");
            body["settlement"]!["treasury"] = 40;
        });
        SaveLoadResult ok = SaveGame.Read(good, Quiet);
        Assert.True(ok.Succeeded, ok.Error?.Message);
        Assert.Equal(40, ok.Simulation!.World!.Treasury);
        Assert.Equal(2, ok.Simulation.World.Yard.Count);
    }

    private static JsonObject Find(JsonArray store, EntityId entity) =>
        store.Single(e => (int)e!["index"]! == entity.Index && (int)e["generation"]! == entity.Generation)!.AsObject();

    // Adds a stack in the first free slot after the used ones.
    private static void AddSlot(JsonArray slots, string item, int count) =>
        slots.Add(new JsonObject { ["slot"] = slots.Count == 0 ? 0 : slots.Max(s => (int)s!["slot"]!) + 1, ["item"] = item, ["count"] = count });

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

    // Today's save turned into format v12 (the header's version and the edits of the caller).
    private static byte[] AsV12(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 12;
        JsonObject body = Body(indented);
        SaveTestData.UndoV13(body);
        edit(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
