using System.Text;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>The war members of saves (M4, ADR 0014 е): a save without a world holds none, unknown names are refused.</summary>
public sealed class SaveWarTests
{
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
        Simulation sim = SaveTestData.BuildDefenceSlice();
        string text = Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        Assert.True(SaveGame.Read(Encoding.UTF8.GetBytes(text), SimTestData.Real).Succeeded);

        foreach ((string from, string to) in new[]
        {
            ("\"unit\": \"unit_guard\"", "\"unit\": \"guard\""),
            ("\"faction\": \"player\"", "\"faction\": \"elves\""),
            ("\"flags\": []", "\"flags\": [ \"flying\" ]"),
            ("\"kind\": \"unit_order\"", "\"kind\": \"unit_fly\""),
            ("\"order\": \"move\"", "\"order\": \"fly\""),
        })
        {
            byte[] bad = Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
            Assert.NotEqual(text, Encoding.UTF8.GetString(bad));
            Assert.False(SaveGame.Read(bad, SimTestData.Real).Succeeded, from);
        }
    }
}
