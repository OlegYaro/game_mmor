using System.Text;
using System.Text.Json.Nodes;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Saves with work and food (format v5 and v6, FR-SAVE-02/04, FR-NPC-06, FR-NPC-07, FR-ECO-01, FR-ECO-10): jobs (a farmer's load
/// mid-cycle included), reservations, bans, storage filters and the food state are saved; a game saved in the middle of the work continues
/// exactly like the uninterrupted one; damaged entries are rejected.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveJobTests
{
    private static readonly Lazy<byte[]> _working = new(() => SaveGame.ToBytes(BuildWorking(), new SaveWriteOptions(Indented: true)));

    /// <summary>
    /// A settlement at work: storage (no money taken in), field, house; a lumberjack, two farmers and a blacksmith; a
    /// lumberjack banned from a far tree; two days without food so far (one resident has left); run until the lumberjack
    /// carries wood to the storage while a farmer works the field with vegetables of earlier cycles in its load.
    /// </summary>
    internal static Simulation BuildWorking()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        Build(sim, "field");
        Build(sim, "house");
        sim.Enqueue(new SetStorageFilterCommand(storage, ItemCategories.AllMask & ~ItemCategories.BitOf(ItemCategories.Currency)));
        EntityId lumberjack = Spawn(sim, "lumberjack");
        EntityId[] farmers = [Spawn(sim, "farmer"), Spawn(sim, "farmer")];
        SpawnIdle(sim, "blacksmith"); // every priority 0: an idle resident in the save
        // Long enough to outlast the run below.
        sim.World!.Reservations.Ban(lumberjack, ReservationTarget.OfTile(TileIndex(sim, 0, 0)), sim.Tick + 200_000);
        StepUntil(sim, () => JobOf(sim, lumberjack).Phase == JobPhase.ToStorage
            && farmers.Any(f => JobOf(sim, f) is { Kind: JobKind.Farm, Phase: JobPhase.Working, CarryCount: > 0 }), limit: 100_000);
        sim.World.DaysWithoutFood = 2;
        sim.World.LastLeaveDay = 0;
        return sim;
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-07")]
    [Trait("Req", "NFR-04")]
    public void SavesInTheMiddleOfTheWorkLoadIdenticallyAndContinueLikeTheUninterruptedGame()
    {
        Simulation sim = BuildWorking();
        for (int round = 0; round < 8; round++)
        {
            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(copy));
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
            Assert.Empty(copy.World!.EconomyEvents); // presentation only

            for (int tick = 0; tick < 137; tick++)
            {
                sim.Step();
                copy.Step();
                Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
            }
        }

        Assert.Contains(sim.World!.Jobs.Values.ToArray(), j => j.Kind == JobKind.Farm);
    }

    /// <summary>
    /// Review R1 of M3a, for deliveries: a farmer carries its harvest to storage B (room reserved there); B is demolished.
    /// The delivery ends in that tick (its reservation with it) and the farmer heads for the other storage at once, so a
    /// save made right after loads and continues like the uninterrupted game.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-07")]
    public void AFarmerWhoseStorageIsDemolishedOnTheWayDeliversToTheOtherStorageAndTheGameSaves()
    {
        (Simulation sim, EntityId first) = NewSettlement();
        EntityId second = Build(sim, "storage");
        Build(sim, "field");
        EntityId farmer = Spawn(sim, "farmer");
        SetPriorities(sim, farmer, (JobKind.Farm, 1));
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Deliver, Phase: JobPhase.ToStorage }, limit: 100_000);
        EntityId reserved = JobOf(sim, farmer).Storage;
        EntityId other = reserved == first ? second : first;
        int load = JobOf(sim, farmer).CarryCount;

        sim.Enqueue(new DemolishBuildingCommand(reserved));
        sim.Step();

        Assert.False(sim.World!.Buildings.Has(reserved));
        Assert.DoesNotContain(sim.World.Reservations.Reservations, r => r.Target == ReservationTarget.OfBuilding(ReservationLayer.Storage, reserved));
        Assert.Equal((JobKind.Deliver, JobPhase.ToStorage, EntityId.None, other, load),
            (JobOf(sim, farmer).Kind, JobOf(sim, farmer).Phase, JobOf(sim, farmer).Building, JobOf(sim, farmer).Storage, JobOf(sim, farmer).CarryCount));

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        for (int tick = 0; tick < 300; tick++)
        {
            sim.Step();
            copy.Step();
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.Equal(load, Stored(sim, other, "vegetable"));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-07")]
    public void TheBodyHoldsJobsReservationsBansFiltersAndTheFoodState()
    {
        Simulation sim = BuildWorking();
        JsonObject body = Body(_working.Value);
        JsonObject components = body["components"]!.AsObject();

        Assert.Equal(sim.World!.Residents.Count, components["job"]!.AsArray().Count);
        Assert.Equal(
            ["index", "generation", "kind", "phase", "buildingIndex", "buildingGeneration", "targetTile", "storageIndex", "storageGeneration", "goalTile",
                "workLeft", "carryItem", "carryCount", "nextThinkTick", "idleLooks", "felledTrees", "replantTile"],
            components["job"]![0]!.AsObject().Select(p => p.Key));
        JsonObject lumberjack = components["job"]!.AsArray().Single(j => (string?)j!["kind"] == "chop")!.AsObject();
        Assert.Equal(("to_storage", "wood", sim.Content.Economy.CarryCapacity), ((string?)lumberjack["phase"], (string?)lumberjack["carryItem"], (int)lumberjack["carryCount"]!));
        Assert.Contains(components["job"]!.AsArray(), j => (string?)j!["kind"] == "farm" && (string?)j["phase"] == "working" && (string?)j["carryItem"] == "vegetable"
            && (int)j["carryCount"]! > 0);
        Assert.Equal("", (string?)components["job"]!.AsArray().Single(j => (string?)j!["kind"] == "none")!["carryItem"]);
        Assert.False(components.ContainsKey("workOutput")); // gone with format v5
        Assert.DoesNotContain(components["resident"]!.AsArray().SelectMany(r => r!["priorities"]!.AsArray()), p => (string?)p!["job"] == "deliver");
        Assert.Equal(["resource", "food", "material"], components["storageFilter"]![0]!["categories"]!.AsArray().Select(c => (string)c!));

        JsonArray reservations = body["jobs"]!["reservations"]!.AsArray();
        Assert.Equal(sim.World.Reservations.Reservations.Count, reservations.Count);
        Assert.Contains(reservations, r => (string?)r!["layer"] == "tile");
        Assert.Contains(reservations, r => (string?)r!["layer"] == "work_slot");
        Assert.Contains(reservations, r => (string?)r!["layer"] == "storage" && (string?)r["item"] == "wood");
        Assert.Equal(["layer", "index", "generation", "holderIndex", "holderGeneration", "item", "amount"], reservations[0]!.AsObject().Select(p => p.Key));
        JsonObject ban = body["jobs"]!["bans"]!.AsArray().Single()!.AsObject();
        Assert.Equal(("tile", 0), ((string?)ban["layer"], (int)ban["index"]!));
        Assert.Equal((2, 0L), ((int)body["settlement"]!["daysWithoutFood"]!, (long)body["settlement"]!["lastLeaveDay"]!));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("job of a building")]
    [InlineData("resident without a job")]
    [InlineData("reservation of another target")]
    [InlineData("job without its reservations")]
    [InlineData("ban of a building")]
    [InlineData("ban that has ended")]
    [InlineData("filter on a house")]
    [InlineData("filter that allows everything")]
    [InlineData("farm load of another item")]
    [InlineData("deliver with a building")]
    [InlineData("deliver walking to a target")]
    [InlineData("deliver priority")]
    [InlineData("haul job")]
    [InlineData("output reservation")]
    [InlineData("negative days without food")]
    [InlineData("leave day without a shortage")]
    [InlineData("leave day in the future")]
    [InlineData("load above the largest carry capacity")]
    [InlineData("idle but working")]
    [InlineData("idle looks with a job")]
    [InlineData("idle looks out of range")]
    [InlineData("felled trees out of range")]
    [InlineData("replant tile off the map")]
    [InlineData("storage that is not one")]
    [InlineData("unknown job kind")]
    [InlineData("unknown phase")]
    [InlineData("unknown layer")]
    [InlineData("unknown category")]
    [InlineData("repeated category")]
    [InlineData("unknown carried item")]
    [InlineData("priorities out of order")]
    [InlineData("priority above 4")]
    public void InconsistentWorkIsRejected(string damage)
    {
        SaveLoadResult result = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(result.Succeeded, damage);
        Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheUndamagedSampleLoads()
    {
        Assert.True(SaveGame.Read(_working.Value, Quiet).Succeeded);
    }

    /// <summary>
    /// Save format v4 → v5 on a hand-written v4 fragment: the field output store and every output reservation and ban go;
    /// a haul to a field is cleared with all its reservations, a haul with a load becomes a deliver job; haul priorities
    /// go; a carrier becomes a lumberjack with chop and plant at 1.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-05")]
    public void MigrationV4ToV5DropsOutputsHaulsAndCarriers()
    {
        JsonObject body = JsonNode.Parse("""
            {
              "tick": 500,
              "components": {
                "resident": [
                  { "index": 5, "generation": 1, "profession": "carrier", "priorities": [ { "job": "haul", "priority": 1 }, { "job": "chop", "priority": 4 },
                    { "job": "plant", "priority": 4 }, { "job": "quarry", "priority": 4 }, { "job": "forage", "priority": 2 }, { "job": "farm", "priority": 4 } ] },
                  { "index": 6, "generation": 1, "profession": "farmer", "priorities": [ { "job": "haul", "priority": 4 }, { "job": "farm", "priority": 1 } ] },
                  { "index": 7, "generation": 1, "profession": "lumberjack", "priorities": [ { "job": "chop", "priority": 1 } ] }
                ],
                "job": [
                  { "index": 5, "generation": 1, "kind": "haul", "phase": "to_target", "buildingIndex": 4, "buildingGeneration": 1, "targetTile": -1,
                    "storageIndex": 3, "storageGeneration": 1, "goalTile": 100, "workLeft": 0, "carryItem": "", "carryCount": 0, "nextThinkTick": 420, "idleLooks": 0 },
                  { "index": 6, "generation": 1, "kind": "haul", "phase": "to_storage", "buildingIndex": 4, "buildingGeneration": 1, "targetTile": -1,
                    "storageIndex": 3, "storageGeneration": 1, "goalTile": 90, "workLeft": 0, "carryItem": "vegetable", "carryCount": 6, "nextThinkTick": 410, "idleLooks": 0 },
                  { "index": 7, "generation": 1, "kind": "chop", "phase": "working", "buildingIndex": 0, "buildingGeneration": 0, "targetTile": 77,
                    "storageIndex": 0, "storageGeneration": 0, "goalTile": 77, "workLeft": 300, "carryItem": "wood", "carryCount": 2, "nextThinkTick": 400, "idleLooks": 0 }
                ],
                "workOutput": [ { "index": 4, "generation": 1, "count": 6 } ],
                "storageFilter": []
              },
              "jobs": {
                "reservations": [
                  { "layer": "tile", "index": 77, "generation": 0, "holderIndex": 7, "holderGeneration": 1, "item": "", "amount": 1 },
                  { "layer": "output", "index": 4, "generation": 1, "holderIndex": 5, "holderGeneration": 1, "item": "vegetable", "amount": 6 },
                  { "layer": "output", "index": 4, "generation": 1, "holderIndex": 6, "holderGeneration": 1, "item": "vegetable", "amount": 6 },
                  { "layer": "storage", "index": 3, "generation": 1, "holderIndex": 5, "holderGeneration": 1, "item": "vegetable", "amount": 6 },
                  { "layer": "storage", "index": 3, "generation": 1, "holderIndex": 6, "holderGeneration": 1, "item": "vegetable", "amount": 6 }
                ],
                "bans": [
                  { "holderIndex": 5, "holderGeneration": 1, "layer": "output", "index": 9, "generation": 1, "untilTick": 900 },
                  { "holderIndex": 7, "holderGeneration": 1, "layer": "tile", "index": 12, "generation": 0, "untilTick": 900 }
                ]
              }
            }
            """)!.AsObject();
        var migration = new SaveMigrationV4ToV5();

        migration.Migrate(new JsonObject(), body);

        Assert.Equal(4, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV4ToV5);
        JsonObject components = body["components"]!.AsObject();
        Assert.False(components.ContainsKey("workOutput"));

        // A haul to the field is cleared (thinking at once, nothing reserved); a haul with a load delivers it.
        JsonArray jobs = components["job"]!.AsArray();
        Assert.Equal(
            """{"index":5,"generation":1,"kind":"none","phase":"none","buildingIndex":0,"buildingGeneration":0,"targetTile":-1,"storageIndex":0,"storageGeneration":0,"goalTile":-1,"workLeft":0,"carryItem":"","carryCount":0,"nextThinkTick":500,"idleLooks":0}""",
            jobs[0]!.ToJsonString());
        Assert.Equal(
            """{"index":6,"generation":1,"kind":"deliver","phase":"to_storage","buildingIndex":0,"buildingGeneration":0,"targetTile":-1,"storageIndex":3,"storageGeneration":1,"goalTile":90,"workLeft":0,"carryItem":"vegetable","carryCount":6,"nextThinkTick":410,"idleLooks":0}""",
            jobs[1]!.ToJsonString());
        Assert.Equal("chop", (string?)jobs[2]!["kind"]);
        Assert.Equal(
            [("tile", 77, 7), ("storage", 3, 6)],
            body["jobs"]!["reservations"]!.AsArray().Select(r => ((string)r!["layer"]!, (int)r["index"]!, (int)r["holderIndex"]!)));
        Assert.Equal([("tile", 12)], body["jobs"]!["bans"]!.AsArray().Select(b => ((string)b!["layer"]!, (int)b["index"]!)));

        // Priorities without haul, in job type order; the carrier is a lumberjack now.
        JsonArray residents = components["resident"]!.AsArray();
        Assert.Equal(["lumberjack", "farmer", "lumberjack"], residents.Select(r => (string?)r!["profession"]));
        Assert.Equal([("chop", 1), ("plant", 1), ("quarry", 4), ("forage", 2), ("farm", 4)], Priorities(residents[0]!));
        Assert.Equal([("farm", 1)], Priorities(residents[1]!));
        Assert.Equal([("chop", 1)], Priorities(residents[2]!));

        // A body that is not v4 is refused.
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // no workOutput any more
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["tick"] = 1 }));

        static (string, int)[] Priorities(JsonNode resident) =>
            [.. resident["priorities"]!.AsArray().Select(p => ((string)p!["job"]!, (int)p["priority"]!))];
    }

    /// <summary>
    /// A save of the working settlement turned into format v4 (a carrier, haul priorities, the lumberjack's own load as a
    /// haul, a field output, no workshops or work bonuses and no craft or mine priority) loads through the v4 → v5 → v6 → v7 → v8 migrations and plays on.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void AV4SaveWithAHaulAndACarrierLoadsThroughTheMigration()
    {
        byte[] v5 = _working.Value;
        int newline = Array.IndexOf(v5, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(v5, 0, newline))!.AsObject();
        header["formatVersion"] = 4;
        JsonObject body = Body(v5);
        JsonObject components = body["components"]!.AsObject();
        Assert.Empty(components["workshop"]!.AsArray()); // what v5 -> v6 adds goes
        Assert.Empty(components["workCrew"]!.AsArray()); // what v6 -> v7 adds goes
        components.Remove("workshop");
        components.Remove("workCrew");
        SaveTestData.UndoV9(body);
        foreach (JsonNode? resident in components["resident"]!.AsArray())
        {
            JsonArray own = resident!["priorities"]!.AsArray();
            foreach (JsonNode? craft in own.Where(p => (string?)p!["job"] is "craft" or "mine").ToArray())
            {
                own.Remove(craft);
            }
        }

        JsonObject field = components["building"]!.AsArray().Single(b => (string?)b!["building"] == "field")!.AsObject();
        components["workOutput"] = new JsonArray(new JsonObject { ["index"] = field["index"]!.DeepClone(), ["generation"] = field["generation"]!.DeepClone(), ["count"] = 5 });
        JsonObject chop = components["job"]!.AsArray().Single(j => (string?)j!["kind"] == "chop")!.AsObject();
        chop["kind"] = "haul";
        chop["targetTile"] = -1;
        JsonArray reservations = body["jobs"]!["reservations"]!.AsArray();
        reservations.Remove(reservations.Single(r => (string?)r!["layer"] == "tile"));
        JsonObject smith = components["resident"]!.AsArray().Single(r => (string?)r!["profession"] == "blacksmith")!.AsObject();
        smith["profession"] = "carrier";
        smith["priorities"] = new JsonArray(new JsonObject { ["job"] = "haul", ["priority"] = 1 });
        foreach (JsonNode? resident in components["resident"]!.AsArray().Where(r => r != smith))
        {
            resident!["priorities"]!.AsArray().Insert(0, new JsonObject { ["job"] = "haul", ["priority"] = 4 });
        }

        byte[] v4 = [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
        SaveLoadResult loaded = SaveGame.Read(v4, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(4, loaded.SourceFormatVersion);
        Simulation sim = loaded.Simulation!;
        EntityId lumberjack = new((int)chop["index"]!, (int)chop["generation"]!);
        Assert.Equal((JobKind.Deliver, JobPhase.ToStorage, -1), (JobOf(sim, lumberjack).Kind, JobOf(sim, lumberjack).Phase, JobOf(sim, lumberjack).TargetTile));
        EntityId former = new((int)smith["index"]!, (int)smith["generation"]!);
        Core.Residents.Resident carrier = sim.World!.Residents.Get(former);
        Assert.Equal("lumberjack", sim.Content.Get(carrier.Profession).Id);
        Assert.Equal((1, 1, 0), (carrier.Priorities.Get(JobKind.Chop), carrier.Priorities.Get(JobKind.Plant), carrier.Priorities.Get(JobKind.Farm)));
        EntityId storage = JobOf(sim, lumberjack).Storage;
        int stored = Stored(sim, storage, "wood");
        StepUntil(sim, () => JobOf(sim, lumberjack).Kind != JobKind.Deliver);
        Assert.False(JobOf(sim, lumberjack).IsCarrying);
        Assert.Equal(stored + sim.Content.Economy.CarryCapacity, Stored(sim, storage, "wood"));
        StepUntil(sim, () => JobOf(sim, former).Kind == JobKind.Chop);
    }

    private static byte[] Damage(string damage) => Edit(_working.Value, body =>
    {
        JsonObject components = body["components"]!.AsObject();
        JsonArray jobs = components["job"]!.AsArray();
        JsonObject chop = jobs.Single(j => (string?)j!["kind"] == "chop")!.AsObject();
        JsonObject idle = jobs.First(j => (string?)j!["kind"] == "none")!.AsObject();
        JsonArray buildings = components["building"]!.AsArray();
        JsonObject house = buildings.Single(b => (string?)b!["building"] == "house")!.AsObject();
        JsonObject storage = buildings.Single(b => (string?)b!["building"] == "storage")!.AsObject();
        JsonArray reservations = body["jobs"]!["reservations"]!.AsArray();
        JsonObject ban = body["jobs"]!["bans"]![0]!.AsObject();
        JsonObject settlement = body["settlement"]!.AsObject();
        JsonObject lumberjack = components["resident"]!.AsArray().Single(r => (int)r!["index"]! == (int)chop["index"]!)!.AsObject();
        JsonObject farm = jobs.First(j => (string?)j!["kind"] == "farm" && (int)j["carryCount"]! > 0)!.AsObject();
        switch (damage)
        {
            case "job of a building":
                JsonObject copy = idle.DeepClone().AsObject();
                copy["index"] = storage["index"]!.DeepClone();
                copy["generation"] = storage["generation"]!.DeepClone();
                jobs.Add(copy);
                SortByIndex(jobs);
                break;
            case "resident without a job": jobs.Remove(idle); break;
            case "reservation of another target": reservations.Single(r => (string?)r!["layer"] == "tile")!["index"] = 5; break;
            case "job without its reservations": reservations.Clear(); break;
            case "ban of a building": ban["holderIndex"] = storage["index"]!.DeepClone(); break;
            case "ban that has ended": ban["untilTick"] = body["tick"]!.DeepClone(); break;
            case "filter on a house": components["storageFilter"]![0]!["index"] = house["index"]!.DeepClone(); break;
            case "filter that allows everything": components["storageFilter"]![0]!["categories"] = new JsonArray("resource", "food", "material", "currency"); break;
            case "farm load of another item": farm["carryItem"] = "wood"; break;
            case "deliver with a building":
                chop["kind"] = "deliver";
                chop["buildingIndex"] = storage["index"]!.DeepClone();
                chop["buildingGeneration"] = storage["generation"]!.DeepClone();
                break;
            case "deliver walking to a target":
                farm["kind"] = "deliver";
                farm["phase"] = "to_target";
                break;
            case "deliver priority": lumberjack["priorities"]!.AsArray().Insert(0, new JsonObject { ["job"] = "deliver", ["priority"] = 1 }); break;
            case "haul job": chop["kind"] = "haul"; break;
            case "output reservation": reservations.First(r => (string?)r!["layer"] == "work_slot")!["layer"] = "output"; break;
            case "negative days without food": settlement["daysWithoutFood"] = -1; break;
            case "leave day without a shortage": settlement["daysWithoutFood"] = 0; break;
            case "leave day in the future": settlement["lastLeaveDay"] = 9; break;
            case "load above the largest carry capacity": chop["carryCount"] = 1001; break; // a load above today's 10 loads (older saves)
            case "idle but working": idle["phase"] = "working"; break;
            case "idle looks with a job": chop["idleLooks"] = 2; break;
            case "idle looks out of range": idle["idleLooks"] = ResidentJob.MaxIdleLooks + 1; break;
            case "felled trees out of range": chop["felledTrees"] = Core.Content.RegrowthBalanceDef.MaxSavedFelledTrees + 1; break;
            case "replant tile off the map": chop["replantTile"] = -2; break;
            case "storage that is not one": chop["storageIndex"] = house["index"]!.DeepClone(); break;
            case "unknown job kind": chop["kind"] = "dance"; break;
            case "unknown phase": chop["phase"] = "napping"; break;
            case "unknown layer": reservations[0]!["layer"] = "attic"; break;
            case "unknown category": components["storageFilter"]![0]!["categories"] = new JsonArray("gems"); break;
            case "repeated category": components["storageFilter"]![0]!["categories"] = new JsonArray("food", "food"); break;
            case "unknown carried item": chop["carryItem"] = "unobtainium"; break;
            case "priorities out of order":
                JsonArray priorities = lumberjack["priorities"]!.AsArray();
                JsonNode last = priorities[^1]!;
                priorities.RemoveAt(priorities.Count - 1);
                priorities.Insert(0, last);
                break;
            case "priority above 4": lumberjack["priorities"]![0]!["priority"] = 5; break;
            default: throw new ArgumentOutOfRangeException(nameof(damage));
        }
    });

    private static void SortByIndex(JsonArray array)
    {
        JsonNode[] sorted = [.. array.OrderBy(n => (int)n!["index"]!).Select(n => n!.DeepClone())];
        array.Clear();
        foreach (JsonNode node in sorted)
        {
            array.Add(node);
        }
    }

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
