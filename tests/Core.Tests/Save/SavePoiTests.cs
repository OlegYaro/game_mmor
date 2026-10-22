using System.Text;
using System.Text.Json.Nodes;
using Core.Determinism;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>Format v9 (K1): the opened points of interest and the loot stream in saves, and the v8 -> v9 migration.</summary>
public sealed class SavePoiTests
{
    private static JsonObject Rng(string stream, ulong s0) => new() { ["stream"] = stream, ["s0"] = s0, ["s1"] = 1, ["s2"] = 2, ["s3"] = 3 };

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData(0x5A5E_0008UL)]
    [InlineData(ulong.MaxValue)]
    [InlineData(0UL)]
    public void MigrationAddsNoOpenedPointsAndTheFreshLootStream(ulong seed)
    {
        var header = new JsonObject { ["formatVersion"] = 8, ["seed"] = seed };
        var body = new JsonObject { ["rng"] = new JsonArray(Rng("world_gen", 9), Rng("factions", 8)) };

        new SaveMigrationV8ToV9().Migrate(header, body);

        Assert.Equal("[]", body["pois"]!["opened"]!.ToJsonString());
        JsonArray rng = body["rng"]!.AsArray();
        Assert.Equal(3, rng.Count);
        JsonNode loot = rng[2]!;
        Assert.Equal("loot", (string?)loot["stream"]);
        Xoshiro256State fresh = new RngStreams(seed)[RngStreamId.Loot].GetState();
        Assert.Equal(fresh, new Xoshiro256State((ulong)loot["s0"]!, (ulong)loot["s1"]!, (ulong)loot["s2"]!, (ulong)loot["s3"]!));
        Assert.Equal(9UL, (ulong)rng[0]!["s0"]!); // the other streams stay as they were
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV8()
    {
        var migration = new SaveMigrationV8ToV9();
        var header = new JsonObject { ["seed"] = 1 };

        Assert.Throws<InvalidOperationException>(() => migration.Migrate(header, new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["rng"] = new JsonArray() }));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(header, new JsonObject { ["rng"] = new JsonArray(), ["pois"] = new JsonObject() }));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(header, new JsonObject { ["rng"] = new JsonArray(Rng("loot", 1)) }));
        Assert.Equal(8, migration.FromVersion);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWithoutAWorldHoldsNoOpenedPoints()
    {
        var sim = new Simulation(42, SimTestData.Real);
        sim.Step();
        byte[] bytes = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        string text = Encoding.UTF8.GetString(bytes);
        Assert.True(SaveGame.Read(bytes, SimTestData.Real).Succeeded);

        byte[] bad = Encoding.UTF8.GetBytes(text.Replace("\"opened\": []", "\"opened\": [ 5 ]", StringComparison.Ordinal));
        Assert.NotEqual(text, Encoding.UTF8.GetString(bad));
        Assert.False(SaveGame.Read(bad, SimTestData.Real).Succeeded);
    }
}
