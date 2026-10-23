using System.Text.Json.Nodes;
using Core.Save;

namespace Core.Tests.Save;

/// <summary>Format v11 (soldiers, villagers fight, healing; 24.10.2026): the v10 -> v11 migration.</summary>
public sealed class SaveDefenceTests
{
    private static JsonObject Resident(string profession, params (string Job, int Priority)[] priorities) => new()
    {
        ["index"] = 3,
        ["profession"] = profession,
        ["priorities"] = new JsonArray([.. priorities.Select(p => (JsonNode)new JsonObject { ["job"] = p.Job, ["priority"] = p.Priority })]),
    };

    private static JsonObject V10Body() => new()
    {
        ["components"] = new JsonObject
        {
            ["resident"] = new JsonArray(
                Resident("guard", ("chop", 4), ("farm", 4)),
                Resident("archer", ("mine", 4)),
                Resident("farmer", ("forage", 1), ("farm", 1), ("chop", 4)),
                Resident("builder")),
            ["ladder"] = new JsonArray(),
        },
        ["combat"] = new JsonObject { ["alarm"] = new JsonObject { ["on"] = true, ["reason"] = "manual" } },
    };

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-09")]
    public void MigrationAddsTheEmptyDefenceStateAndSoldiersTrainOnly()
    {
        JsonObject body = V10Body();

        new SaveMigrationV10ToV11().Migrate(new JsonObject(), body);

        Assert.Equal(["resident", "ladder", "garrisonOrder"], body["components"]!.AsObject().Select(p => p.Key));
        Assert.Empty(body["components"]!["garrisonOrder"]!.AsArray());
        Assert.False((bool)body["combat"]!["alarm"]!["callToArms"]!);
        Assert.True((bool)body["combat"]!["alarm"]!["on"]!); // the alarm stays as it was
        JsonArray residents = body["components"]!["resident"]!.AsArray();
        Assert.All(residents, r => Assert.Equal((string.Empty, 0), ((string)r!["formerProfession"]!, (int)r["trainCycles"]!)));
        Assert.Equal("""[{"job":"train","priority":1}]""", residents[0]!["priorities"]!.ToJsonString());
        Assert.Equal("""[{"job":"train","priority":1}]""", residents[1]!["priorities"]!.ToJsonString());
        Assert.Equal("""[{"job":"forage","priority":1},{"job":"farm","priority":1},{"job":"chop","priority":4}]""", residents[2]!["priorities"]!.ToJsonString());
        Assert.Equal("[]", residents[3]!["priorities"]!.ToJsonString()); // told to do nothing: still nothing
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV10()
    {
        var migration = new SaveMigrationV10ToV11();

        Assert.Equal(10, migration.FromVersion);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["components"] = new JsonObject { ["resident"] = new JsonArray() } }));
        foreach (Action<JsonObject> v11 in new Action<JsonObject>[]
        {
            b => b["components"]!["garrisonOrder"] = new JsonArray(),
            b => b["combat"]!["alarm"]!["callToArms"] = false,
            b => b["components"]!["resident"]![0]!["trainCycles"] = 0,
            b => b["components"]!["resident"]![1]!["formerProfession"] = string.Empty,
        })
        {
            JsonObject body = V10Body();
            v11(body);
            Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body));
        }
    }
}
