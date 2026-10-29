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
/// Save format v18 (M5 slice C2, FR-SAVE-02/04): the caravans and the trade bonus are saved in the factions' table; a v17 save
/// gets a table without caravans (<see cref="SaveMigrationV17ToV18"/>).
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
        WithSpecialists(sim, "healer", "armorer");
        Run(sim, new TradeBuyCommand("bread", 12));
        Run(sim, new TradeSellCommand("stone", 30));
        Run(sim, new HireSpecialistCommand("armorer"));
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
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationGivesTheTableNoCaravansAndTheFirstOnTheTradeDay()
    {
        var body = new JsonObject
        {
            ["factions"] = new JsonObject { ["graceUntilTick"] = 90000, ["nextPartyId"] = 3 },
        };

        new SaveMigrationV17ToV18().Migrate(new JsonObject(), body);

        Assert.Equal(
            """{"graceUntilTick":90000,"nextPartyId":3,"caravans":[],"nextCaravanId":1,"nextCaravanTick":-1,"tradeBonusDay":-1,"tradeBonusCount":0}""",
            body["factions"]!.ToJsonString());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV17()
    {
        var migration = new SaveMigrationV17ToV18();

        Assert.Equal(17, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV17ToV18);
        Assert.True(SaveFormat.CurrentVersion >= 18); // v19 (M5 slice C3) added the towns' markets on top
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(),
            new JsonObject { ["factions"] = new JsonObject { ["caravans"] = new JsonArray() } }));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(),
            new JsonObject { ["factions"] = new JsonObject { ["tradeBonusCount"] = 0 } }));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-07")]
    public void TodaysGameSavedAsV17LoadsWithTheSameStateAndItsFirstCaravanComes()
    {
        (Simulation sim, _, _) = NewTradeTown();
        sim.Step(20);

        byte[] v17 = AsV17(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        SaveLoadResult loaded = SaveGame.Read(v17, sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(17, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;
        Assert.Equal(sim.World!.Factions.CaptureState(), migrated.World!.Factions.CaptureState());
        Assert.Null(migrated.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        long first = (long)TradeData.FirstCaravanDay * sim.Calendar.TicksPerDay;
        ResidentTestWorld.StepTo(migrated, first);
        Assert.Single(migrated.World.Factions.Caravans);
    }

    // Today's save turned into format v17: the header's version and the v18 members of the table taken out.
    private static byte[] AsV17(byte[] indented)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 17;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV17(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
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
