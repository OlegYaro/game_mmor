using System.Text;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Residents;
using Core.Tests.Save;
using Core.Trade;
using static Core.Tests.Trade.TradeTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// The caravans in saves (M5 slice C2, FR-SAVE-04): the caravans and the trade bonus are saved in the factions' table.
/// </summary>
public sealed class TradeSaveTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    public void ACaravanStandingAtTheStorageIsSavedWithWhatItHasLeft()
    {
        (Simulation sim, EntityId storage, _) = NewTradeTown(gold: 600);
        JobTestWorld.Fill(sim, storage, "stone", 30);
        ArriveNow(sim);
        WithSpecialists(sim, "healer", "blacksmith");
        Run(sim, new TradeBuyCommand("bread", 12));
        Run(sim, new TradeSellCommand("stone", 30));
        Run(sim, new HireSpecialistCommand("blacksmith"));
        sim.Enqueue(new TradeBuyCommand("wood", 5));

        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;

        Assert.Equal(sim.World!.Factions.CaptureState(), loaded.World!.Factions.CaptureState());
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            loaded.Step();
        }

        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(Caravan(sim), Caravan(loaded));
        Assert.Equal(5, JobTestWorld.Stored(loaded, loaded.World.Buildings.Entities.ToArray().Single(e => e == storage), "wood"));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    public void AComingCaravanIsSavedAndArrivesAfterTheLoad()
    {
        (Simulation sim, _, _) = NewTradeTown();
        ResidentTestWorld.StepTo(sim, (long)TradeData.FirstCaravanDay * sim.Calendar.TicksPerDay);
        CaravanRecord coming = Assert.Single(sim.World!.Factions.Caravans);
        Assert.Equal(CaravanState.Coming, coming.State);

        Simulation loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        ResidentTestWorld.StepTo(sim, coming.ArriveTick);
        ResidentTestWorld.StepTo(loaded, coming.ArriveTick);

        Assert.Equal(Caravan(sim), Caravan(loaded));
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenCaravanIsRejectedOnLoad()
    {
        (Simulation sim, _, _) = NewTradeTown();
        ArriveNow(sim);
        foreach (Action<JsonObject> edit in new Action<JsonObject>[]
        {
            c => c["tile"] = -1,
            c => c["leaveTick"] = -1,
            c => c["purse"] = -5,
            c => c["id"] = 7,
            c => c["state"] = "coming",
        })
        {
            byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => edit(body["factions"]!["caravans"]![0]!.AsObject()));
            SaveLoadResult result = SaveGame.Read(bytes, sim.Content);
            Assert.False(result.Succeeded);
            Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
        }

        byte[] unknown = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => body["factions"]!["caravans"]![0]!["specialists"] = new JsonArray("farmer_x"));
        Assert.False(SaveGame.Read(unknown, sim.Content).Succeeded);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-07")]
    public void AGameBeforeItsFirstCaravanLoadsWithTheSameStateAndTheCaravanComes()
    {
        (Simulation sim, _, _) = NewTradeTown();
        sim.Step(20);

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Simulation copy = loaded.Simulation!;
        Assert.Equal(sim.World!.Factions.CaptureState(), copy.World!.Factions.CaptureState());
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        long first = (long)TradeData.FirstCaravanDay * sim.Calendar.TicksPerDay;
        ResidentTestWorld.StepTo(copy, first);
        Assert.Single(copy.World.Factions.Caravans);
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
