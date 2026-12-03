using System.Text;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;

namespace Core.Tests.Save;

/// <summary>The opened points of interest (K1) in saves.</summary>
public sealed class SavePoiTests
{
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
