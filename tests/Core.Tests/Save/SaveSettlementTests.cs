using System.Text;
using System.Text.Json.Nodes;
using Core.Save;
using Core.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>The settlement's members in saves (wave 1b, frame K-1): the holds, the wants, the treasury and the yards are checked against the data.</summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveSettlementTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void BadStockLimitsWantsTreasuryOrYardsAreRejected()
    {
        Simulation sim = SaveCrewTests.BuildAssigned();
        string storage = "{\"index\":" + sim.World!.Buildings.Entities[1].Index + ",\"generation\":1,";
        foreach ((string member, string bad) in new[]
        {
            ("stockLimits", "[{\"limit\":\"planks\",\"hold\":5}]"), ("stockLimits", "[{\"limit\":\"wood\",\"hold\":-2}]"),
            ("stockLimits", "[{\"limit\":\"wood\",\"hold\":99999999}]"), ("wants", "[{\"profession\":\"guard\",\"count\":1}]"),
            ("wants", "[{\"profession\":\"farmer\",\"count\":-2}]"), ("wants", "[{\"profession\":\"miner\",\"count\":-1}]"), ("wants", "[{\"profession\":\"farmer\",\"count\":1001}]"),
            ("treasury", "-5"), ("yard", "[{\"index\":999,\"generation\":1,\"item\":\"wood\",\"count\":3}]"),
            ("yard", "[" + storage + "\"item\":\"gold\",\"count\":3}]"), ("yard", "[" + storage + "\"item\":\"wood\",\"count\":0}]"),
            ("yard", "[" + storage + "\"item\":\"wood\",\"count\":3}," + storage + "\"item\":\"stone\",\"count\":3}]"),
        })
        {
            byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["settlement"]![member] = JsonNode.Parse(bad));
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.False(loaded.Succeeded, $"{member}: {bad}");
        }

        byte[] good = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            body["settlement"]!["stockLimits"] = JsonNode.Parse("[{\"limit\":\"stone\",\"hold\":0}]"); // the others keep their defaults
            body["settlement"]!["yard"] = JsonNode.Parse("[" + storage + "\"item\":\"stone\",\"count\":3}," + storage + "\"item\":\"wood\",\"count\":3}]");
            body["settlement"]!["treasury"] = 40;
        });
        SaveLoadResult ok = SaveGame.Read(good, Quiet);
        Assert.True(ok.Succeeded, ok.Error?.Message);
        Assert.Equal(40, ok.Simulation!.World!.Treasury);
        Assert.Equal(2, ok.Simulation.World.Yard.Count);
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
