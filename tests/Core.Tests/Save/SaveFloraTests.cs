using System.Text;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tiles;
using Core.WorldGen;

namespace Core.Tests.Save;

/// <summary>
/// Format v12 (stumps and planting, P-70, 24.10.2026): the v11 -> v12 migration gives every job no debt and stamps the
/// stumps with the save's tick, so an old stump stands a day from the load; a v11 save of a running game loads and plays on.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveFloraTests
{
    private static JsonObject Job(int index) => new() { ["index"] = index, ["kind"] = "chop" };

    private static JsonObject V11Body() => new()
    {
        ["tick"] = 50_000L,
        ["components"] = new JsonObject { ["job"] = new JsonArray(Job(3), Job(4)) },
        ["tiles"] = new JsonObject
        {
            ["flora"] = new JsonArray(
                new JsonObject
                {
                    ["x"] = 0, ["y"] = 0, ["states"] = new JsonArray("stump", "sapling", "tree"), ["ticks"] = new JsonArray(100, 200, 300),
                    ["stocks"] = new JsonArray(0, 0, 40),
                },
                new JsonObject { ["x"] = 1, ["y"] = 0, ["states"] = new JsonArray("stump"), ["ticks"] = new JsonArray(49_000), ["stocks"] = new JsonArray(0) }),
        },
    };

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-WORLD-04")]
    public void MigrationClearsTheDebtsAndStampsTheStumpsWithTheSaveTick()
    {
        JsonObject body = V11Body();

        new SaveMigrationV11ToV12().Migrate(new JsonObject(), body);

        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV11ToV12);
        Assert.All(body["components"]!["job"]!.AsArray(), j => Assert.Equal((0, -1), ((int)j!["felledTrees"]!, (int)j["replantTile"]!)));
        JsonArray flora = body["tiles"]!["flora"]!.AsArray();
        Assert.Equal("[50000,200,300]", flora[0]!["ticks"]!.ToJsonString()); // the sapling and the tree keep theirs
        Assert.Equal("[50000]", flora[1]!["ticks"]!.ToJsonString());
        Assert.Equal("""["stump","sapling","tree"]""", flora[0]!["states"]!.ToJsonString());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV11()
    {
        var migration = new SaveMigrationV11ToV12();

        Assert.Equal(11, migration.FromVersion);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        foreach (Action<JsonObject> damage in new Action<JsonObject>[]
        {
            b => b.Remove("tick"),
            b => b["tiles"]!.AsObject().Remove("flora"),
            b => b["components"]!["job"]![0]!["felledTrees"] = 0,
            b => b["components"]!["job"]![1]!["replantTile"] = -1,
            b => b["tiles"]!["flora"]![1]!["ticks"] = new JsonArray(),
        })
        {
            JsonObject body = V11Body();
            damage(body);
            Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body));
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WORLD-04")]
    public void AV11SaveWithAnOldStumpLoadsAndTheStumpStandsADayFromTheLoad()
    {
        // A lumberjack at work; a tree felled straight in the tile layer at tick 100, saved most of a day later.
        (Simulation sim, _) = Jobs.JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId lumberjack = Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        (int x, int y) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree, minDistance: 6);
        long felled = sim.Tick;
        Assert.True(world.Tiles.TakeResource(x, y, int.MaxValue) > 0);
        Residents.ResidentTestWorld.StepTo(sim, felled + sim.Calendar.TicksPerDay - 10);
        Assert.Equal(FloraState.Stump, world.Tiles.GetFlora(x, y));

        // Written as v11: no debts, no young trees (UndoV12), the header says 11.
        byte[] v12 = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(v12, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(v12, 0, newline))!.AsObject();
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(v12, newline + 1, v12.Length - newline - 1))!.AsObject();
        header["formatVersion"] = 11;
        SaveTestData.UndoV12(body);
        byte[] v11 = [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];

        SaveLoadResult loaded = SaveGame.Read(v11, Jobs.JobTestWorld.Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(11, loaded.SourceFormatVersion);
        Simulation copy = loaded.Simulation!;
        GameWorld copyWorld = copy.World!;
        long load = copy.Tick;
        Assert.Equal((FloraState.Stump, load), (copyWorld.Tiles.GetFlora(x, y), copyWorld.Tiles.GetFloraTick(x, y)));
        Assert.Equal((0, -1), (copyWorld.Jobs.Get(lumberjack).FelledTrees, copyWorld.Jobs.Get(lumberjack).ReplantTile));

        // The original's stump goes 10 ticks later; the loaded game's a day after the load.
        sim.Step(10);
        Assert.Equal(FloraState.None, world.Tiles.GetFlora(x, y));
        Residents.ResidentTestWorld.StepTo(copy, load + copy.Calendar.TicksPerDay - 1);
        Assert.Equal(FloraState.Stump, copyWorld.Tiles.GetFlora(x, y));
        copy.Step();
        Assert.Equal(FloraState.None, copyWorld.Tiles.GetFlora(x, y));
        Assert.Equal(ResourceKind.None, copyWorld.Tiles.GetEffectiveResource(x, y));
    }
}
