using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Save format v16 → v17 (the outpost's convoy, 28.10.2026, FR-SAVE-02/04): the player no longer sends barracks soldiers to
/// haul an outpost's stock, so the residents lose <c>haulForIndex/Generation</c> and the command <c>send_haulers</c> is gone.
/// A v16 save (made from a v17 game, the members given back in the JSON) with a soldier sent to haul and a waiting
/// <c>send_haulers</c> loads without either; the other pending command stays.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class SaveHaulersRemovedTests
{
    private static JsonObject Pending(long tick, long sequence, JsonObject command) => new()
    {
        ["executeTick"] = tick,
        ["sequence"] = sequence,
        ["command"] = command,
    };

    private static JsonObject SendHaulers(int index) => new() { ["kind"] = "send_haulers", ["index"] = index, ["generation"] = 1, ["count"] = 2 };

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationDropsTheHaulOutpostsAndTheSendHaulersCommandsOnly()
    {
        var body = new JsonObject
        {
            ["components"] = new JsonObject
            {
                ["resident"] = new JsonArray(
                    new JsonObject { ["index"] = 6, ["generation"] = 1, ["homeBarracksIndex"] = 3, ["homeBarracksGeneration"] = 1, ["haulForIndex"] = 5, ["haulForGeneration"] = 1 },
                    new JsonObject { ["index"] = 7, ["generation"] = 1, ["homeBarracksIndex"] = 0, ["homeBarracksGeneration"] = 0, ["haulForIndex"] = 0, ["haulForGeneration"] = 0 }),
            },
            ["commands"] = new JsonObject
            {
                ["nextSequence"] = 13,
                ["pending"] = new JsonArray(
                    Pending(10, 10, SendHaulers(5)),
                    Pending(10, 11, new JsonObject { ["kind"] = "set_alarm", ["on"] = true }),
                    Pending(11, 12, SendHaulers(5))),
            },
        };

        new SaveMigrationV16ToV17().Migrate(new JsonObject(), body);

        JsonArray residents = body["components"]!["resident"]!.AsArray();
        Assert.All(residents, r => Assert.Equal(["index", "generation", "homeBarracksIndex", "homeBarracksGeneration"], r!.AsObject().Select(p => p.Key)));
        Assert.Equal((3, 1), ((int)residents[0]!["homeBarracksIndex"]!, (int)residents[0]!["homeBarracksGeneration"]!));
        JsonArray pending = body["commands"]!["pending"]!.AsArray();
        Assert.Equal([11L], pending.Select(p => (long)p!["sequence"]!));
        Assert.Equal("set_alarm", (string?)pending[0]!["command"]!["kind"]);
        Assert.Equal(13, (int)body["commands"]!["nextSequence"]!); // the queue's next number is kept
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyWithoutResidentsOrCommands()
    {
        var migration = new SaveMigrationV16ToV17();

        Assert.Equal(16, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV16ToV17);
        Assert.True(SaveFormat.CurrentVersion >= 17);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(),
            new JsonObject { ["components"] = new JsonObject { ["resident"] = new JsonArray() } }));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-BUILD-10")]
    public void AV16SaveWithASentHaulerLoadsWithoutTheAssignmentAndTheCommand()
    {
        // A barracks guard and an outpost; the v16 body says the guard was sent to haul for the outpost and one more
        // send_haulers waits, next to a "−" on the outpost that must stay.
        (Simulation sim, _, EntityId outpost, _) = OutpostTests.NewOutpostMine();
        EntityId barracks = Build(sim, "barracks");
        War.CombatTestWorld.Arm(sim, 1);
        EntityId guard = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.Ok, Order(sim, new RecruitSoldierCommand(barracks, guard, "guard")).Result);
        sim.Step(5);
        byte[] today = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));

        byte[] v16 = AsV16(today, body =>
        {
            JsonObject sent = body["components"]!["resident"]!.AsArray().Select(r => r!.AsObject())
                .Single(r => (int)r["index"]! == guard.Index && (int)r["generation"]! == guard.Generation);
            sent["haulForIndex"] = outpost.Index;
            sent["haulForGeneration"] = outpost.Generation;
            JsonObject commands = body["commands"]!.AsObject();
            long next = (long)commands["nextSequence"]!;
            long tick = (long)body["tick"]! + 1;
            commands["pending"]!.AsArray().Add(Pending(tick, next, SendHaulers(outpost.Index)));
            commands["pending"]!.AsArray().Add(Pending(tick, next + 1,
                new JsonObject { ["kind"] = "assign_worker", ["index"] = outpost.Index, ["generation"] = outpost.Generation, ["delta"] = -1 }));
            commands["nextSequence"] = next + 2;
        });
        SaveLoadResult loaded = SaveGame.Read(v16, sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(16, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;
        Assert.Equal([new AssignWorkerCommand(outpost, -1)], migrated.PendingCommands.Select(p => p.Command));
        Assert.Equal(sim.World!.Residents.Get(guard), migrated.World!.Residents.Get(guard));
        byte[] again = SaveGame.ToBytes(migrated, new SaveWriteOptions(Indented: true));
        Assert.DoesNotContain("haulFor", Encoding.UTF8.GetString(again), StringComparison.Ordinal);
        Assert.DoesNotContain("send_haulers", Encoding.UTF8.GetString(again), StringComparison.Ordinal);
        migrated.Step();
        Assert.Empty(WorkCrews.Of(migrated.World, outpost));
        Assert.True(SaveGame.Read(SaveGame.ToBytes(migrated), sim.Content).Succeeded);
    }

    // Today's save turned into format v16 (the header's version, the haulFor members given back, and the edits of the caller).
    private static byte[] AsV16(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 16;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV16(body);
        edit(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
