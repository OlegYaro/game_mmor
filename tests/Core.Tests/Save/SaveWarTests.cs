using System.Text;
using System.Text.Json.Nodes;
using Core.Determinism;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>Format v10 (M4, slice C0, ADR 0014 е): the v9 -> v10 migration and the war members of saves without a world.</summary>
public sealed class SaveWarTests
{
    private static JsonObject Rng(string stream, ulong s0) => new() { ["stream"] = stream, ["s0"] = s0, ["s1"] = 1, ["s2"] = 2, ["s3"] = 3 };

    private static JsonObject V9Body() => new()
    {
        ["rng"] = new JsonArray(Rng("world_gen", 9), Rng("loot", 8)),
        ["components"] = new JsonObject { ["position"] = new JsonArray(), ["workCrew"] = new JsonArray() },
    };

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData(0x5A5E_000AUL)]
    [InlineData(ulong.MaxValue)]
    [InlineData(0UL)]
    public void MigrationAddsEmptyWarStateAndTheFreshRaidStream(ulong seed)
    {
        var header = new JsonObject { ["formatVersion"] = 9, ["seed"] = seed };
        JsonObject body = V9Body();

        new SaveMigrationV9ToV10().Migrate(header, body);

        Assert.Equal(
            ["position", "workCrew", "combatant", "combatOrder", "partyMember", "durability", "ladder"],
            body["components"]!.AsObject().Select(p => p.Key));
        Assert.All(body["components"]!.AsObject().Select(p => p.Value!.AsArray()), store => Assert.Empty(store));
        Assert.Equal("""{"graceUntilTick":-1,"states":[],"relations":[],"settlements":[],"parties":[],"nextPartyId":1}""", body["factions"]!.ToJsonString());
        Assert.Equal("""{"alarm":{"on":false,"reason":"none","sinceTick":-1,"quietSinceTick":-1},"projectiles":[],"nextProjectileId":1}""", body["combat"]!.ToJsonString());
        JsonArray rng = body["rng"]!.AsArray();
        Assert.Equal(3, rng.Count);
        JsonNode raid = rng[2]!;
        Assert.Equal("raid", (string?)raid["stream"]);
        Xoshiro256State fresh = new RngStreams(seed)[RngStreamId.Raid].GetState();
        Assert.Equal(fresh, new Xoshiro256State((ulong)raid["s0"]!, (ulong)raid["s1"]!, (ulong)raid["s2"]!, (ulong)raid["s3"]!));
        Assert.Equal(8UL, (ulong)rng[1]!["s0"]!); // the other streams stay as they were
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV9()
    {
        var migration = new SaveMigrationV9ToV10();
        var header = new JsonObject { ["seed"] = 1 };

        Assert.Equal(9, migration.FromVersion);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(header, new JsonObject { ["rng"] = new JsonArray() }));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), V9Body()));
        foreach (Action<JsonObject> v10 in new Action<JsonObject>[]
        {
            b => b["factions"] = new JsonObject(),
            b => b["combat"] = new JsonObject(),
            b => b["components"]!["ladder"] = new JsonArray(),
            b => b["rng"]!.AsArray().Add(Rng("raid", 1)),
        })
        {
            JsonObject body = V9Body();
            v10(body);
            Assert.Throws<InvalidOperationException>(() => migration.Migrate(header, body));
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWithoutAWorldHoldsNoWarState()
    {
        var sim = new Simulation(42, SimTestData.Real);
        sim.Step();
        byte[] bytes = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        string text = Encoding.UTF8.GetString(bytes);
        Assert.True(SaveGame.Read(bytes, SimTestData.Real).Succeeded);
        Assert.Contains("\"stream\": \"raid\"", text, StringComparison.Ordinal);

        foreach ((string from, string to) in new[]
        {
            ("\"graceUntilTick\": -1", "\"graceUntilTick\": 5"),
            ("\"nextPartyId\": 1", "\"nextPartyId\": 2"),
            ("\"nextProjectileId\": 1", "\"nextProjectileId\": 3"),
            ("\"reason\": \"none\"", "\"reason\": \"manual\""),
        })
        {
            byte[] bad = Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
            Assert.NotEqual(text, Encoding.UTF8.GetString(bad));
            Assert.False(SaveGame.Read(bad, SimTestData.Real).Succeeded, from);
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void UnknownWarNamesAreRejected()
    {
        Simulation sim = SaveTestData.BuildV10Sample();
        string text = Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        Assert.True(SaveGame.Read(Encoding.UTF8.GetBytes(text), SimTestData.Real).Succeeded);

        foreach ((string from, string to) in new[]
        {
            ("\"unit\": \"unit_guard\"", "\"unit\": \"guard\""),
            ("\"faction\": \"player\"", "\"faction\": \"elves\""),
            ("\"flags\": []", "\"flags\": [ \"flying\" ]"),
            ("\"kind\": \"command_move\"", "\"kind\": \"command_fly\""),
        })
        {
            byte[] bad = Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
            Assert.NotEqual(text, Encoding.UTF8.GetString(bad));
            Assert.False(SaveGame.Read(bad, SimTestData.Real).Succeeded, from);
        }
    }
}
