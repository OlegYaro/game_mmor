using System.Text;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Trade;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// The towns' markets in saves (M5 slice C3, FR-SAVE-04): what a town's market has left today is saved in the factions' table and a
/// broken record is refused.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TownSaveTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenMarketIsRejectedOnLoad()
    {
        (Simulation sim, _, SettlementRecord town) = TradedTown();
        foreach (Action<JsonObject> edit in new Action<JsonObject>[]
        {
            m => m["purse"] = -1,
            m => m["day"] = -1,
            m => m["settlement"] = 999,
        })
        {
            byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => edit(body["factions"]!["markets"]![0]!.AsObject()));
            SaveLoadResult result = SaveGame.Read(bytes, sim.Content);
            Assert.False(result.Succeeded);
            Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
        }

        byte[] unknown = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["factions"]!["markets"]![0]!["specialists"] = new JsonArray("farmer_x"));
        Assert.False(SaveGame.Read(unknown, sim.Content).Succeeded);
        Assert.Equal(town.Id, Assert.Single(sim.World!.Factions.Markets).Settlement);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    public void ATradedTownSavesItsMarketAndGoesOnAsTheGameWouldHave()
    {
        (Simulation sim, _, _) = TradedTown();

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Simulation copy = loaded.Simulation!;
        Assert.Equal(sim.World!.Factions.CaptureState(), copy.World!.Factions.CaptureState());
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        sim.Step(50);
        copy.Step(50);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    // A town on the map where the hero bought 5 bread at the market (one market record).
    private static (Simulation Sim, EntityId Storage, SettlementRecord Town) TradedTown()
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = NewTown();
        HeroAtMarket(sim, town);
        TradeTestWorld.Run(sim, new TradeBuyCommand("bread", 5));
        return (sim, storage, town);
    }

    // An indented save with its body edited.
    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
