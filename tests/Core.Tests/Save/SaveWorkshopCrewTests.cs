using System.Text;
using System.Text.Json.Nodes;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Save format v14 → v15 (owner's decision of 25.10.2026, FR-SAVE-02/04, FR-ECO-02, FR-NPC-07): a workshop has one worker
/// and a craftsman crafts only. A v14 save (made from a v15 game, the v14 state written into the JSON) with two workers in
/// a sawmill's crew, a second craft job there, a craftsman with gathering priorities and a craftsman chopping loads with the
/// first worker alone, one craft job per workshop and craftsmen that craft only.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveWorkshopCrewTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-07")]
    public void AV14SaveKeepsOneWorkerPerWorkshopAndCraftsmenThatOnlyCraft()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId sawmill = Build(sim, "sawmill");
        EntityId stonecutter = Build(sim, "stonecutter");
        // Iteration 2 (В5): the new workshops keep a stock of their data; stopped, they wait for the orders below.
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 0));
        sim.Enqueue(new SetWorkshopOrderCommand(stonecutter, 0));
        sim.Step();
        Fill(sim, storage, "wood", 40);
        Fill(sim, storage, "stone", 40);
        EntityId[] pair = [Spawn(sim, "craftsman"), Spawn(sim, "craftsman")];
        EntityId idle = Spawn(sim, "craftsman");
        EntityId chopper = Spawn(sim, "lumberjack");
        ForbidAllWork(sim, idle);
        foreach (EntityId craftsman in pair.Append(idle))
        {
            SetSkills(sim, craftsman, 4); // "+" goes by skill before the distance (wave 1b): equal, the lower id
        }

        EntityId first = AssignOne(sim, new AssignWorkerCommand(sawmill, 1));
        EntityId second = pair.Single(r => r != first);
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
        sim.Enqueue(new SetWorkshopOrderCommand(stonecutter, Workshop.Unlimited));
        sim.Step();
        StepUntil(sim, () => JobOf(sim, first) is { Kind: JobKind.Craft, Phase: JobPhase.Working } && JobOf(sim, first).Building == sawmill
            && JobOf(sim, second) is { Kind: JobKind.Craft, Phase: JobPhase.Working } && JobOf(sim, second).Building == stonecutter
            && JobOf(sim, chopper) is { Kind: JobKind.Chop, Phase: JobPhase.Working }, limit: 40_000);
        long tick = sim.Tick;

        byte[] v14 = AsV14(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            JsonObject components = body["components"]!.AsObject();

            // The second craftsman is in the sawmill's crew too and runs a cycle there (v14 allowed two workers).
            JsonObject crew = Find(components["workCrew"]!.AsArray(), sawmill);
            crew["workerIndices"]!.AsArray().Add(second.Index);
            crew["workerGenerations"]!.AsArray().Add(second.Generation);
            JsonObject job = Find(components["job"]!.AsArray(), second);
            job["buildingIndex"] = sawmill.Index;
            job["buildingGeneration"] = sawmill.Generation;
            foreach (JsonObject reservation in body["jobs"]!["reservations"]!.AsArray().Select(r => r!.AsObject())
                .Where(r => (int)r["holderIndex"]! == second.Index && (string?)r["layer"] == "work_slot"))
            {
                reservation["index"] = sawmill.Index;
                reservation["generation"] = sawmill.Generation;
            }

            // The idle craftsman had the v14 defaults (any work at the lowest tier); the lumberjack was a craftsman.
            Find(components["resident"]!.AsArray(), idle)["priorities"] = Priorities(("chop", 4), ("plant", 4), ("quarry", 4), ("forage", 4), ("farm", 4), ("craft", 1), ("mine", 4));
            Find(components["resident"]!.AsArray(), chopper)["profession"] = "craftsman";
        });

        SaveLoadResult loaded = SaveGame.Read(v14, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(14, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        GameWorld world = copy.World!;

        // The sawmill keeps its first worker and its cycle; the second one's job there is gone with its reservations.
        Assert.Equal([first], WorkCrews.Of(world, sawmill));
        Assert.Equal(sim.World!.Jobs.Get(first), world.Jobs.Get(first));
        Assert.Equal((JobKind.None, tick), (world.Jobs.Get(second).Kind, world.Jobs.Get(second).NextThinkTick));
        Assert.Equal(sim.World.Jobs.Get(second).CarryCount, world.Jobs.Get(second).CarryCount); // a load stays with it
        Assert.Empty(world.Reservations.HeldBy(second));
        Assert.NotEqual(ResidentState.Working, world.Residents.Get(second).State);
        Assert.Equal(sim.World.Workshops.Get(sawmill), world.Workshops.Get(sawmill)); // nothing is lost: the inputs stay

        // Craftsmen keep the craft priority alone; the former lumberjack drops its chopping.
        Assert.Equal(default(WorkPriorities).With(JobKind.Craft, 1), world.Residents.Get(idle).Priorities);
        WorkPriorities chopperPriorities = world.Residents.Get(chopper).Priorities;
        Assert.All(JobKinds.WorkTypes, k => Assert.Equal(k == JobKind.Craft ? sim.World.Residents.Get(chopper).Priorities.Get(JobKind.Craft) : 0, chopperPriorities.Get(k)));
        Assert.Equal(JobKind.None, world.Jobs.Get(chopper).Kind);
        Assert.Empty(world.Reservations.HeldBy(chopper));

        // It saves as v15 and keeps running: nobody gathers, one worker at a time at the sawmill.
        byte[] again = SaveGame.ToBytes(copy);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, Quiet).Simulation!));
        ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, sawmill);
        for (int i = 0; i < 1500; i++)
        {
            copy.Step();
            Assert.InRange(world.Reservations.HolderCount(slot), 0, 1);
            foreach (EntityId craftsman in new[] { first, second, idle, chopper })
            {
                Assert.True(world.Jobs.Get(craftsman).Kind is JobKind.None or JobKind.Craft or JobKind.Deliver, $"{craftsman}: {world.Jobs.Get(craftsman).Kind}");
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AV14SaveThatFollowsTheRulesLoadsUnchanged()
    {
        Simulation sim = SaveCrewTests.BuildAssigned();
        byte[] v14 = AsV14(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), _ => { });

        SaveLoadResult loaded = SaveGame.Read(v14, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Null(loaded.Simulation!.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(loaded.Simulation));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheMigrationRefusesABodyThatIsNotV14()
    {
        var migration = new SaveMigrationV14ToV15();
        Assert.Equal(14, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV14ToV15);
        Assert.True(SaveFormat.CurrentVersion >= 16); // v16 (27.10.2026) added the barracks' places and the haul on top of v15, v17 (28.10.2026) took the haul out
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["components"] = new JsonObject() }));
    }

    // Assigns through the command and returns the resident it took.
    private static EntityId AssignOne(Simulation sim, AssignWorkerCommand command)
    {
        Assert.Equal(Core.Buildings.BuildResult.Ok, Order(sim, command).Result);
        return WorkCrews.Of(sim.World!, command.Building)[^1];
    }

    private static JsonArray Priorities(params (string Job, int Priority)[] entries) =>
        [.. entries.Select(e => (JsonNode)new JsonObject { ["job"] = e.Job, ["priority"] = e.Priority })];

    private static JsonObject Find(JsonArray store, EntityId entity) =>
        store.Single(e => (int)e!["index"]! == entity.Index && (int)e["generation"]! == entity.Generation)!.AsObject();

    // Today's save turned into format v14 (the header's version, the v16 members out and the edits of the caller; v15 had the shape of v14).
    private static byte[] AsV14(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 14;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV15(body);
        edit(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
