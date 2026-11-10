using System.Text;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Tests.Save;
using Core.Trade;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// Save format v19 (M5 slice C3, FR-SAVE-02/04): what a town's market has left today is saved in the factions' table; a v18
/// save gets no market record, so every town has its full stock (<see cref="SaveMigrationV18ToV19"/>).
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TownSaveTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationGivesTheTableNoMarkets()
    {
        var body = new JsonObject
        {
            ["factions"] = new JsonObject { ["graceUntilTick"] = 90000, ["tradeBonusCount"] = 1 },
        };

        new SaveMigrationV18ToV19().Migrate(new JsonObject(), body);

        Assert.Equal("""{"graceUntilTick":90000,"tradeBonusCount":1,"markets":[]}""", body["factions"]!.ToJsonString());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV18()
    {
        var migration = new SaveMigrationV18ToV19();

        Assert.Equal(18, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV18ToV19);
        Assert.True(SaveFormat.CurrentVersion >= 19);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(),
            new JsonObject { ["factions"] = new JsonObject { ["markets"] = new JsonArray() } }));
    }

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
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-07")]
    public void TodaysTownSavedAsV18LoadsWithTheSameStateAndAFullMarket()
    {
        (Simulation sim, _, SettlementRecord town) = NewTown();
        sim.Step(20);

        byte[] v18 = AsV18(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        SaveLoadResult loaded = SaveGame.Read(v18, sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(18, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;
        Assert.Equal(sim.World!.Factions.CaptureState(), migrated.World!.Factions.CaptureState());
        // The squads of v25 (the combat hash) form anew after the load of a save before them.
        Assert.Equal(sim.ComputeHashes().Entries.Where(e => e.Name != "combat"), migrated.ComputeHashes().Entries.Where(e => e.Name != "combat"));
        Assert.Empty(migrated.World.Factions.Markets);
        HeroAtMarket(migrated, town);
        Assert.Equal(sim.Content.Trade.LevelAt(town.Level).Purse, TradeView.Build(migrated)!.Purse);
    }

    // A town on the map where the hero bought 5 bread at the market (one market record).
    private static (Simulation Sim, EntityId Storage, SettlementRecord Town) TradedTown()
    {
        (Simulation sim, EntityId storage, SettlementRecord town) = NewTown();
        HeroAtMarket(sim, town);
        TradeTestWorld.Run(sim, new TradeBuyCommand("bread", 5));
        return (sim, storage, town);
    }

    // Today's save turned into format v18: the header's version and the v19 member of the table taken out.
    private static byte[] AsV18(byte[] indented)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 18;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV18(body);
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
