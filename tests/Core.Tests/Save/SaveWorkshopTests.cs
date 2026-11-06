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
/// Saves with workshops (format v6, FR-SAVE-02/04, FR-ECO-02): orders, input buffers, craft jobs in every phase and their
/// stock reservations are saved; a game saved in the middle of the work continues exactly like the uninterrupted one;
/// damaged entries are rejected; v5 saves get their workshops through the migration.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveWorkshopTests
{
    private static readonly Lazy<byte[]> _crafting = new(() => SaveGame.ToBytes(BuildCrafting(), new SaveWriteOptions(Indented: true)));

    /// <summary>
    /// A sawmill with an order of 6 boards, a stonecutter with an order of 6 blocks and two craftsmen (one worker per
    /// workshop, 25.10.2026); run until one craftsman runs a cycle while the other walks to the storage to fetch an input
    /// (its stock reserved).
    /// </summary>
    internal static Simulation BuildCrafting()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId stonecutter = Build(sim, "stonecutter");
        Fill(sim, storage, "wood", 20);
        Fill(sim, storage, "stone", 20);
        EntityId[] crafters = [Spawn(sim, "craftsman"), Spawn(sim, "craftsman")];
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 6));
        sim.Enqueue(new SetWorkshopOrderCommand(stonecutter, 6));
        StepUntil(sim, () => crafters.Any(c => JobOf(sim, c) is { Kind: JobKind.Craft, Phase: JobPhase.Working })
            && crafters.Any(c => JobOf(sim, c).Phase == JobPhase.ToSource), limit: 100_000);
        return sim;
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void SavesInTheMiddleOfTheCraftLoadIdenticallyAndContinueLikeTheUninterruptedGame()
    {
        Simulation sim = BuildCrafting();
        var phases = new HashSet<JobPhase>();
        for (int round = 0; round < 12; round++)
        {
            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(copy));
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

            for (int tick = 0; tick < 151; tick++)
            {
                sim.Step();
                copy.Step();
                Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
                phases.UnionWith(sim.World!.Jobs.Values.ToArray().Where(j => j.Kind == JobKind.Craft).Select(j => j.Phase));
            }
        }

        Assert.Equal([JobPhase.ToTarget, JobPhase.Working, JobPhase.ToSource], phases.Order());
        Assert.True(sim.World!.Ledger.Get(LedgerFlow.Produced, Item(sim, "lumber")) > 0);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void TheBodyHoldsTheWorkshopTheCraftJobsAndTheStockReservation()
    {
        JsonObject body = Body(_crafting.Value);
        JsonObject components = body["components"]!.AsObject();

        JsonArray workshops = components["workshop"]!.AsArray();
        Assert.Equal(2, workshops.Count);
        JsonObject workshop = workshops[0]!.AsObject();
        Assert.Equal(["index", "generation", "recipe", "ordered", "remaining", "buffer"], workshop.Select(p => p.Key));
        Assert.Equal(("recipe_lumber", 6), ((string?)workshop["recipe"], (int)workshop["ordered"]!));
        Assert.Equal(("recipe_stone_block", 6), ((string?)workshops[1]!["recipe"], (int)workshops[1]!["ordered"]!));
        Assert.Contains(workshops, w => w!["buffer"]!.AsArray().Any(slot => (string?)slot!["item"] is "wood" or "stone"));
        JsonArray jobs = components["job"]!.AsArray();
        Assert.Contains(jobs, j => (string?)j!["kind"] == "craft" && (string?)j["phase"] == "working");
        Assert.Contains(jobs, j => (string?)j!["kind"] == "craft" && (string?)j["phase"] == "to_source");
        JsonArray reservations = body["jobs"]!["reservations"]!.AsArray();
        Assert.Contains(reservations, r => (string?)r!["layer"] == "stock" && (string?)r["item"] == "wood" && (int)r["amount"]! > 0);
        Assert.Equal(2, reservations.Count(r => (string?)r!["layer"] == "work_slot"));
        Assert.Contains(components["resident"]!.AsArray().SelectMany(r => r!["priorities"]!.AsArray()), p => (string?)p!["job"] == "craft" && (int)p["priority"]! == 1);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [InlineData("workshop of the campfire")]
    [InlineData("workshop without its component")]
    [InlineData("workshop of a building under construction")]
    [InlineData("remaining above the order")]
    [InlineData("negative order")]
    [InlineData("recipe of another workshop with the buffer of its own")]
    [InlineData("unknown recipe")]
    [InlineData("foreign item in the buffer")]
    [InlineData("buffer slot out of range")]
    [InlineData("cycle without its inputs")]
    [InlineData("fetch with a load")]
    [InlineData("fetch from the campfire")]
    [InlineData("fetch without its stock reservation")]
    [InlineData("working with an input in the load")]
    [InlineData("carrying the product to the workshop")]
    [InlineData("craft at the storage")]
    [InlineData("craft delivering")]
    [InlineData("stock reservation of a resident without a fetch")]
    [InlineData("chop walking to a source")]
    public void InconsistentWorkshopsAreRejected(string damage)
    {
        SaveLoadResult result = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(result.Succeeded, damage);
        Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheUndamagedCraftSaveLoads()
    {
        Assert.True(SaveGame.Read(_crafting.Value, Quiet).Succeeded);
    }

    /// <summary>
    /// The data moved the bow from the sawmill to the forge (27.10.2026, ADR 0007): a save whose sawmill runs a bow cycle
    /// (an order of 2, three boards in the buffer, its craftsman working) loads; the sawmill makes boards again without an
    /// order, the boards go back to the storage, the craftsman's job and reservations end; it saves stably and works.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void ASawmillMakingBowsSwitchesToBoardsOnLoadAndReturnsItsBuffer()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 10);
        EntityId craftsman = Spawn(sim, "craftsman");
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 1));
        StepUntil(sim, () => JobOf(sim, craftsman) is { Kind: JobKind.Craft, Phase: JobPhase.Working, CarryCount: 0 });
        int storedLumber = Stored(sim, storage, "lumber");
        int storedWood = Stored(sim, storage, "wood");
        byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            JsonObject shop = body["components"]!["workshop"]!.AsArray().Single(w => (int)w!["index"]! == sawmill.Index)!.AsObject();
            shop["recipe"] = "recipe_bow";
            shop["ordered"] = 2;
            shop["remaining"] = 2;
            shop["buffer"] = JsonNode.Parse("""[{"slot":0,"item":"lumber","count":3}]""");
        });

        SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Workshop workshop = copy.World!.Workshops.Get(sawmill);
        Assert.Equal(("recipe_lumber", 0, 0), (copy.Content.Get(workshop.Recipe).Id, workshop.Ordered, workshop.Remaining));
        Assert.All(workshop.Buffer.Backpack, slot => Assert.True(slot.IsEmpty));
        Assert.Equal(storedLumber + 3, Stored(copy, storage, "lumber"));
        Assert.Equal(storedWood, Stored(copy, storage, "wood")); // the cycle's wood was replaced by the boards in the edit
        Assert.Equal(JobKind.None, JobOf(copy, craftsman).Kind);
        Assert.Empty(copy.World.Reservations.HeldBy(craftsman));
        byte[] again = SaveGame.ToBytes(copy);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, Quiet).Simulation!));

        copy.Enqueue(new SetWorkshopOrderCommand(sawmill, 1));
        StepUntil(copy, () => Stored(copy, storage, "lumber") == storedLumber + 4);
    }

    /// <summary>
    /// Save format v5 → v6 on a hand-written v5 fragment: a built sawmill and stonecutter (also one being moved) get a
    /// workshop without an order and with an empty buffer, one under construction and other buildings get none; no building
    /// gets a work bonus; residents that work get craft at priority 4 and mine at their profession's default (1 for a
    /// miner, else 4), a resident told to do nothing stays so.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-02")]
    public void MigrationV5ToV6AddsTheWorkshopsAndTheCraftAndMinePriorities()
    {
        JsonObject body = JsonNode.Parse("""
            {
              "components": {
                "building": [
                  { "index": 2, "generation": 1, "building": "storage", "state": "active" },
                  { "index": 3, "generation": 1, "building": "sawmill", "state": "active" },
                  { "index": 4, "generation": 2, "building": "stonecutter", "state": "moving" },
                  { "index": 5, "generation": 1, "building": "sawmill", "state": "constructing" }
                ],
                "resident": [
                  { "index": 6, "generation": 1, "profession": "farmer", "priorities": [ { "job": "chop", "priority": 4 }, { "job": "farm", "priority": 1 } ] },
                  { "index": 7, "generation": 1, "profession": "blacksmith", "priorities": [] },
                  { "index": 8, "generation": 1, "profession": "miner", "priorities": [ { "job": "chop", "priority": 4 } ] }
                ]
              }
            }
            """)!.AsObject();
        var migration = new SaveMigrationV5ToV6();

        migration.Migrate(new JsonObject(), body);

        Assert.Equal(5, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV5ToV6);
        Assert.Equal(
            """[{"index":3,"generation":1,"recipe":"recipe_lumber","ordered":0,"remaining":0,"buffer":[]},{"index":4,"generation":2,"recipe":"recipe_stone_block","ordered":0,"remaining":0,"buffer":[]}]""",
            body["components"]!["workshop"]!.ToJsonString());
        JsonArray residents = body["components"]!["resident"]!.AsArray();
        Assert.Equal("""[{"job":"chop","priority":4},{"job":"farm","priority":1},{"job":"craft","priority":4},{"job":"mine","priority":4}]""",
            residents[0]!["priorities"]!.ToJsonString());
        Assert.Equal("[]", residents[1]!["priorities"]!.ToJsonString());
        Assert.Equal("""[{"job":"chop","priority":4},{"job":"craft","priority":4},{"job":"mine","priority":1}]""", residents[2]!["priorities"]!.ToJsonString());
        Assert.Equal("[]", body["components"]!["workBonus"]!.ToJsonString());

        // A body that is not v5 is refused.
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // has the workshops already
        body["components"]!.AsObject().Remove("workshop");
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body)); // has the work bonuses already
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["components"] = new JsonObject() }));
        JsonObject noPriorities = JsonNode.Parse("""{ "components": { "building": [], "resident": [ { "index": 1 } ] } }""")!.AsObject();
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), noPriorities));
    }

    /// <summary>A v5 save of the craft settlement (built sawmill, nobody crafting) loads through the migration and the sawmill works when ordered.</summary>
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void AV5SaveWithABuiltSawmillGetsItsWorkshopAndWorks()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        Fill(sim, storage, "wood", 10);
        EntityId lumberjack = SpawnIdle(sim, "lumberjack");
        byte[] v6 = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(v6, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(v6, 0, newline))!.AsObject();
        header["formatVersion"] = 5;
        JsonObject body = Body(v6);
        SaveTestData.UndoV9(body);
        body["components"]!.AsObject().Remove("workshop");
        body["components"]!.AsObject().Remove("workshopKeep"); // a v24 tail field (В5) a v5 file never had
        body["components"]!.AsObject().Remove("workCrew");
        foreach (JsonNode? resident in body["components"]!["resident"]!.AsArray())
        {
            JsonArray own = resident!["priorities"]!.AsArray();
            foreach (JsonNode? added in own.Where(p => (string?)p!["job"] is "craft" or "mine").ToArray())
            {
                own.Remove(added);
            }
        }

        byte[] v5 = [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];

        SaveLoadResult loaded = SaveGame.Read(v5, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(5, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        // The migration's workshop is the new one without the keep a new workshop starts with since iteration 2 (В5).
        Assert.Equal(sim.World!.Workshops.Get(sawmill) with { Keep = 0 }, copy.World!.Workshops.Get(sawmill));
        Assert.Equal(0, copy.World.Residents.Get(lumberjack).Priorities.Get(JobKind.Craft)); // told to do nothing

        copy.Enqueue(new SetWorkshopOrderCommand(sawmill, 1));
        copy.Enqueue(new SetWorkPriorityCommand(lumberjack, "craft", 1));
        StepUntil(copy, () => Stored(copy, storage, "lumber") == 1);
    }

    private static byte[] Damage(string damage) => Edit(_crafting.Value, body =>
    {
        JsonObject components = body["components"]!.AsObject();
        JsonArray workshops = components["workshop"]!.AsArray();
        JsonArray jobs = components["job"]!.AsArray();
        JsonObject working = jobs.First(j => (string?)j!["kind"] == "craft" && (string?)j["phase"] == "working")!.AsObject();
        JsonObject fetching = jobs.First(j => (string?)j!["kind"] == "craft" && (string?)j["phase"] == "to_source")!.AsObject();
        // The workshop where the cycle runs (a sawmill or a stonecutter).
        JsonObject workshop = workshops.Single(w => (int)w!["index"]! == (int)working["buildingIndex"]!)!.AsObject();
        JsonArray buildings = components["building"]!.AsArray();
        JsonObject campfire = buildings.Single(b => (string?)b!["building"] == "campfire")!.AsObject();
        JsonObject sawmill = buildings.Single(b => (string?)b!["building"] == "sawmill")!.AsObject();
        JsonArray reservations = body["jobs"]!["reservations"]!.AsArray();
        JsonObject stock = reservations.Single(r => (string?)r!["layer"] == "stock")!.AsObject();
        switch (damage)
        {
            case "workshop of the campfire":
                workshop["index"] = campfire["index"]!.DeepClone();
                workshop["generation"] = campfire["generation"]!.DeepClone();
                break;
            case "workshop without its component": workshops.Clear(); break;
            case "workshop of a building under construction":
                sawmill["state"] = "constructing";
                sawmill["ticksLeft"] = 5;
                break;
            case "remaining above the order": workshop["remaining"] = (int)workshop["ordered"]! + 1; break;
            case "negative order": workshop["ordered"] = -1; break;
            case "recipe of another workshop with the buffer of its own": workshop["recipe"] = (string?)workshop["recipe"] == "recipe_lumber" ? "recipe_stone_block" : "recipe_lumber"; break;
            case "unknown recipe": workshop["recipe"] = "recipe_gold"; break;
            case "foreign item in the buffer": workshop["buffer"]![0]!["item"] = "bread"; break;
            case "buffer slot out of range": workshop["buffer"]![0]!["slot"] = 1; break;
            case "cycle without its inputs": workshop["buffer"] = new JsonArray(); break;
            case "fetch with a load":
                fetching["carryItem"] = "wood";
                fetching["carryCount"] = 2;
                break;
            case "fetch from the campfire":
                fetching["storageIndex"] = campfire["index"]!.DeepClone();
                stock["index"] = campfire["index"]!.DeepClone();
                break;
            case "fetch without its stock reservation": reservations.Remove(stock); break;
            case "working with an input in the load":
                working["carryItem"] = "wood";
                working["carryCount"] = 2;
                break;
            case "carrying the product to the workshop":
                fetching["phase"] = "to_target";
                fetching["storageIndex"] = 0;
                fetching["storageGeneration"] = 0;
                fetching["carryItem"] = "lumber";
                fetching["carryCount"] = 1;
                reservations.Remove(stock);
                break;
            case "craft at the storage":
                JsonObject storage = buildings.Single(b => (string?)b!["building"] == "storage")!.AsObject();
                working["buildingIndex"] = storage["index"]!.DeepClone();
                working["buildingGeneration"] = storage["generation"]!.DeepClone();
                break;
            case "craft delivering": working["phase"] = "to_storage"; break;
            case "stock reservation of a resident without a fetch": stock["holderIndex"] = working["index"]!.DeepClone(); break;
            case "chop walking to a source":
                fetching["kind"] = "chop";
                fetching["buildingIndex"] = 0;
                fetching["buildingGeneration"] = 0;
                fetching["targetTile"] = 5;
                break;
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
