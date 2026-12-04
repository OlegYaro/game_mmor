using System.Text;
using System.Text.Json.Nodes;
using Core.Save;
using Core.Sim;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// The settlement's members in saves (wave 1b, frame K-1): the holds and the treasury are checked against the data; the members
/// that left the format (the wants with v101, the yards with v102) are refused.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveSettlementTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void BadStockLimitsTreasuryOrRetiredMembersAreRejected()
    {
        Simulation sim = SaveCrewTests.BuildAssigned();
        string storage = "{\"index\":" + sim.World!.Buildings.Entities[1].Index + ",\"generation\":1,";
        foreach ((string member, string bad) in new[]
        {
            ("stockLimits", "[{\"limit\":\"planks\",\"hold\":5}]"), ("stockLimits", "[{\"limit\":\"wood\",\"hold\":-2}]"),
            ("stockLimits", "[{\"limit\":\"wood\",\"hold\":99999999}]"), ("wants", "[{\"profession\":\"farmer\",\"count\":1}]"),
            ("treasury", "-5"), ("yard", "[" + storage + "\"item\":\"wood\",\"count\":3}]"), // step 2 wave 2.3г: no yards since v102
        })
        {
            byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["settlement"]![member] = JsonNode.Parse(bad));
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.False(loaded.Succeeded, $"{member}: {bad}");
        }

        byte[] good = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            body["settlement"]!["stockLimits"] = JsonNode.Parse("[{\"limit\":\"stone\",\"hold\":0}]"); // the others keep their defaults
            body["settlement"]!["treasury"] = 40;
        });
        SaveLoadResult ok = SaveGame.Read(good, Quiet);
        Assert.True(ok.Succeeded, ok.Error?.Message);
        Assert.Equal(40, ok.Simulation!.World!.Treasury);
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
