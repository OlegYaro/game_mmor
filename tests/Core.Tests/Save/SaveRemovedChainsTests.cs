using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Save format v7 → v8 (P-42, FR-SAVE-02/04): the leather and cloth chains left the MVP. A v7 save with a pasture, a
/// tannery, hides, wool and leather (made from a v8 game whose field and sawmill are renamed in the JSON, with the removed
/// items added) loads: the removed buildings go with their tiles, crews, jobs and bans, the removed items with the loads,
/// stocks and buffers that held them.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveRemovedChainsTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void AV7SaveWithAPastureATanneryAndTheirItemsLoadsWithoutThem()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId field = Build(sim, "field");
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 30);
        EntityId farmer = Spawn(sim, "farmer");
        EntityId lumberjack = Spawn(sim, "lumberjack");
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Step();
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, Phase: JobPhase.Working, CarryCount: > 0 }, limit: 40_000);
        Assert.Equal([farmer], WorkCrews.Of(sim.World!, field));
        byte[] v8 = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));

        // The field becomes a pasture whose farmer carries wool and whose bonus waits, the sawmill a tannery with hides in
        // its buffer; hides lie in the storage, leather in the hero's backpack; the lumberjack is banned from the pasture.
        byte[] v7 = AsV7(v8, body =>
        {
            JsonObject components = body["components"]!.AsObject();
            JsonArray buildings = components["building"]!.AsArray();
            Find(buildings, field)["building"] = "pasture";
            Find(buildings, sawmill)["building"] = "tannery";
            JsonObject shop = Find(components["workshop"]!.AsArray(), sawmill);
            shop["recipe"] = "recipe_leather";
            shop["buffer"] = new JsonArray(Slot(0, "hide", 2));
            components["workBonus"] = new JsonArray(new JsonObject
            {
                ["index"] = field.Index,
                ["generation"] = field.Generation,
                ["cycles"] = 1,
                ["waiting"] = 2,
            });
            Find(components["job"]!.AsArray(), farmer)["carryItem"] = "wool";
            AddSlot(Find(components["inventory"]!.AsArray(), storage)["backpack"]!.AsArray(), "hide", 5);
            AddSlot(Find(components["inventory"]!.AsArray(), sim.World!.HeroEntity)["backpack"]!.AsArray(), "leather", 1);
            body["jobs"]!["bans"]!.AsArray().Add(new JsonObject
            {
                ["holderIndex"] = lumberjack.Index,
                ["holderGeneration"] = lumberjack.Generation,
                ["layer"] = "work_slot",
                ["index"] = field.Index,
                ["generation"] = field.Generation,
                ["untilTick"] = sim.Tick + 100,
            });
        });

        SaveLoadResult loaded = SaveGame.Read(v7, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(7, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        GameWorld world = copy.World!;

        // The pasture and the tannery are gone with their tiles and the crew; their slots are free with the next generation.
        foreach (EntityId gone in new[] { field, sawmill })
        {
            Assert.False(world.Buildings.Has(gone));
            Assert.False(copy.Entities.IsAlive(gone));
            Assert.Equal(gone.Generation + 1, copy.Entities.Registry.GetState().Generations[gone.Index]);
        }

        Assert.Equal(sim.World!.Buildings.Count - 2, world.Buildings.Count);
        Assert.Equal(world.Buildings.Values.ToArray().Sum(b => Width(copy, b) * Height(copy, b)), world.Tiles.OccupiedTiles);
        Assert.Equal(0, world.Crews.Count);
        Assert.Equal(0, world.Workshops.Count);

        // The farmer has no job and no wool, and looks for work at once; the ban and its reservations are gone.
        Assert.Equal(ResidentJob.Idle(sim.Tick), world.Jobs.Get(farmer));
        Assert.NotEqual(Core.Residents.ResidentState.Working, world.Residents.Get(farmer).State);
        Assert.Empty(world.Reservations.HeldBy(farmer));
        Assert.DoesNotContain(world.Reservations.Bans, b => b.Target.Index == field.Index);

        // The hides and the leather are gone; everything else stayed.
        Assert.Equal(sim.World.Inventories.Get(storage), world.Inventories.Get(storage));
        Assert.Equal(sim.World.Inventories.Get(sim.World.HeroEntity), world.Inventories.Get(world.HeroEntity));
        Assert.Equal(sim.World.Jobs.Get(lumberjack), world.Jobs.Get(lumberjack));
        Assert.Equal(sim.World.Residents.Get(lumberjack), world.Residents.Get(lumberjack));

        // It saves as v8 and keeps running.
        byte[] again = SaveGame.ToBytes(copy);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, Quiet).Simulation!));
        StepUntil(copy, () => JobOf(copy, farmer).Kind != JobKind.None, limit: 2000);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AV7SaveWithoutTheRemovedChainsOnlyLosesTheEmptyWorkBonusStore()
    {
        Simulation sim = SaveCrewTests.BuildAssigned();
        byte[] v7 = AsV7(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["components"]!["workBonus"] = new JsonArray());

        SaveLoadResult loaded = SaveGame.Read(v7, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Null(loaded.Simulation!.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(loaded.Simulation));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheMigrationRefusesABodyThatIsNotV7()
    {
        var migration = new SaveMigrationV7ToV8();
        Assert.Equal(7, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV7ToV8);

        JsonObject body = Body(SaveGame.ToBytes(SaveCrewTests.BuildAssigned(), new SaveWriteOptions(Indented: true)));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // no workBonus store: v8 already
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["components"] = new JsonObject() }));
        body["components"]!["workBonus"] = new JsonArray();
        body["tiles"]!["occupancy"]!.AsArray().Add(new JsonObject { ["x"] = 0, ["y"] = 0 });
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // a broken occupancy chunk
    }

    private static int Width(Simulation sim, Building b) => Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation).Width;

    private static int Height(Simulation sim, Building b) => Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation).Height;

    private static JsonObject Find(JsonArray store, EntityId entity) =>
        store.Single(e => (int)e!["index"]! == entity.Index && (int)e["generation"]! == entity.Generation)!.AsObject();

    private static JsonObject Slot(int slot, string item, int count) => new() { ["slot"] = slot, ["item"] = item, ["count"] = count };

    // Adds a stack in the first free slot after the used ones.
    private static void AddSlot(JsonArray slots, string item, int count) =>
        slots.Add(Slot(slots.Count == 0 ? 0 : slots.Max(s => (int)s!["slot"]!) + 1, item, count));

    private static JsonObject Body(byte[] indented)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        return JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
    }

    // Today's save turned into format v7 (the header's version and the edits of the caller).
    private static byte[] AsV7(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 7;
        JsonObject body = Body(indented);
        SaveTestData.UndoV9(body);
        edit(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
