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
/// The v21 → v22 migration (wave 1b, frame K-1, ADR 0021, <see cref="SaveMigrationV21ToV22"/>): every gold stack moves into the
/// treasury, the gathering toggles become stock limits, each trade wants the residents it has, the old default priority 4 of
/// foreign work goes, and a waiting <c>set_gather_enabled</c> becomes <c>set_stock_limit</c>.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class SaveLaborMigrationTests
{
    // Today's game with a farmer, a lumberjack, two stonemasons and a laborer, saved and turned into a v21 file whose body the
    // caller edits.
    private static (Simulation Sim, byte[] V21) TodaysGameAsV21(Action<JsonObject> edit)
    {
        (Simulation sim, _) = NewSettlement();
        foreach (string profession in new[] { "farmer", "lumberjack", "stonemason", "stonemason", "builder" })
        {
            Spawn(sim, profession);
        }

        sim.Enqueue(new SetStockLimitCommand("food", 0)); // nobody forages: the jobs stay simple
        sim.Step(5);
        byte[] indented = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        header["formatVersion"] = 21;
        SaveTestData.UndoV21(body);
        edit(body);
        return (sim, [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())]);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-06")]
    public void GoldStacksBecomeTheTreasuryAndTheTogglesBecomeLimits()
    {
        (Simulation sim, byte[] v21) = TodaysGameAsV21(body =>
        {
            JsonObject settlement = body["settlement"]!.AsObject();
            settlement["disabledGather"] = new JsonArray("berries", "ore", "vegetable", "wood");
            JsonArray inventories = body["components"]!["inventory"]!.AsArray();
            foreach (JsonObject inventory in inventories.Select(i => i!.AsObject()).Take(2))
            {
                inventory["backpack"]!.AsArray().Add(new JsonObject { ["slot"] = 19, ["item"] = "gold", ["count"] = 300 });
            }
        });

        SaveLoadResult loaded = SaveGame.Read(v21, sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(21, loaded.SourceFormatVersion);
        GameWorld world = loaded.Simulation!.World!;
        LaborBalanceDef labor = sim.Content.Labor;
        Assert.Equal(600, world.Treasury);
        Assert.All(world.Inventories.Values.ToArray(), i => Assert.Equal(0, i.Count(Item(sim, "gold"))));
        Assert.Equal(0, world.StockHolds[labor.LimitIndexOf("wood")]);
        Assert.Equal(0, world.StockHolds[labor.LimitIndexOf("ore")]);
        Assert.Equal(0, world.StockHolds[labor.LimitIndexOf("food")]); // berries and vegetables were both off
        Assert.Equal(labor.StockLimits[labor.LimitIndexOf("stone")].Hold, world.StockHolds[labor.LimitIndexOf("stone")]);
        Assert.Equal([1, 1, 2, 0], world.Wants); // farmer, lumberjack, stonemason, miner: the residents each trade has
        Assert.Empty(world.Yard);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-06")]
    public void TheOldForeignPriorityGoesAndAWaitingToggleBecomesALimit()
    {
        (Simulation sim, byte[] v21) = TodaysGameAsV21(body =>
        {
            // A v21 lumberjack had 4 for every foreign work type; the player had raised quarry to 2.
            JsonObject lumberjack = body["components"]!["resident"]!.AsArray().Select(r => r!.AsObject()).Single(r => (string?)r["profession"] == "lumberjack");
            lumberjack["priorities"] = JsonNode.Parse("""[{"job":"chop","priority":1},{"job":"plant","priority":1},{"job":"quarry","priority":2},{"job":"forage","priority":4},{"job":"craft","priority":4},{"job":"mine","priority":4}]""");
            body["commands"]!["pending"]!.AsArray().Add(new JsonObject
            {
                ["executeTick"] = (long)body["tick"]! + 1,
                ["sequence"] = (long)body["commands"]!["nextSequence"]!,
                ["command"] = new JsonObject { ["kind"] = "set_gather_enabled", ["item"] = "berries", ["enabled"] = false },
            });
            body["commands"]!["nextSequence"] = (long)body["commands"]!["nextSequence"]! + 1;
        });

        SaveLoadResult loaded = SaveGame.Read(v21, sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation migrated = loaded.Simulation!;
        EntityId lumberjack = migrated.World!.Residents.Entities.ToArray().Single(r => migrated.Content.Get(migrated.World.Residents.Get(r).Profession).Id == "lumberjack");
        WorkPriorities priorities = migrated.World.Residents.Get(lumberjack).Priorities;
        Assert.Equal((1, 1, 2, 0, 0, 0), (priorities.Get(JobKind.Chop), priorities.Get(JobKind.Plant), priorities.Get(JobKind.Quarry),
            priorities.Get(JobKind.Forage), priorities.Get(JobKind.Craft), priorities.Get(JobKind.Mine)));
        Assert.Equal(new SetStockLimitCommand("food", 0), migrated.PendingCommands[^1].Command);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void AV21BodyThatIsNotOneIsRejected()
    {
        var migration = new SaveMigrationV21ToV22();
        Assert.Equal(21, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV21ToV22);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        JsonObject already = JsonNode.Parse("""{"settlement":{"treasury":0},"components":{"inventory":[],"resident":[]},"commands":{"pending":[]}}""")!.AsObject();
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), already));
    }
}
