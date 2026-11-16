using System.Text;
using System.Text.Json.Nodes;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Tests.Save;
using Core.Trade;
using static Core.Tests.Trade.TownTestWorld;

namespace Core.Tests.Trade;

/// <summary>
/// Save format v20 (M5 slice C4, FR-SAVE-02/04): the specialists of the settlements that lost some are saved in the factions'
/// table with the ticks of the poachings and the next refill; a v19 save gets none, so every settlement has the full stock of
/// its level (<see cref="SaveMigrationV19ToV20"/>). A game saved between poachings and loaded goes on exactly as the one that
/// was not saved, also when its commands are played back from a replay.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class PoachSaveTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationGivesTheTableNoSpecialistRecords()
    {
        var body = new JsonObject
        {
            ["factions"] = new JsonObject { ["graceUntilTick"] = 90000, ["markets"] = new JsonArray() },
        };

        new SaveMigrationV19ToV20().Migrate(new JsonObject(), body);

        Assert.Equal("""{"graceUntilTick":90000,"markets":[],"specialists":[]}""", body["factions"]!.ToJsonString());
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV19()
    {
        var migration = new SaveMigrationV19ToV20();

        Assert.Equal(19, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV19ToV20);
        Assert.True(SaveFormat.CurrentVersion >= 20);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(),
            new JsonObject { ["factions"] = new JsonObject { ["specialists"] = new JsonArray() } }));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenSpecialistRecordIsRejectedOnLoad()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTests.PoachTown(level: 1);
        TradeTestWorld.Run(sim, new PoachCommand("healer"));
        foreach (Action<JsonObject> edit in new Action<JsonObject>[]
        {
            r => r["settlement"] = 999,
            r => r["refillTick"] = -2,
            r => r["poachTicks"] = new JsonArray(-5),
            r => r["poachTicks"] = new JsonArray(20, 10),
            r => r["counts"]![0]!["count"] = -1,
            r => r["counts"]![1]!["profession"] = "healer", // twice
        })
        {
            byte[] bytes = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => edit(body["factions"]!["specialists"]![0]!.AsObject()));
            SaveLoadResult result = SaveGame.Read(bytes, sim.Content);
            Assert.False(result.Succeeded);
            Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
        }

        byte[] unknown = Edit(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)),
            body => body["factions"]!["specialists"]![0]!["counts"]![0]!["profession"] = "farmer_x");
        Assert.False(SaveGame.Read(unknown, sim.Content).Succeeded);
        Assert.Equal(town.Id, Assert.Single(sim.World!.Factions.Specialists).Settlement);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-14")]
    public void TodaysTownSavedAsV19LoadsWithTheSameStateAndTheFullStock()
    {
        (Simulation sim, _, SettlementRecord town) = PoachTests.PoachTown(level: 2);
        sim.Step(20);

        SaveLoadResult loaded = SaveGame.Read(AsV19(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true))), sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(19, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;
        Assert.Equal(sim.World!.Factions.CaptureState(), migrated.World!.Factions.CaptureState());
        // The squads of v25 (the combat hash) form anew after the load of a save before them.
        Assert.Equal(sim.ComputeHashes().Entries.Where(e => e.Name != "combat"), migrated.ComputeHashes().Entries.Where(e => e.Name != "combat"));
        Assert.Empty(migrated.World.Factions.Specialists);
        Assert.True(sim.Content.TryGetId("blacksmith", out DefId blacksmith));
        Assert.Equal(4, SettlementSpecialists.CountOf(migrated, town, blacksmith)); // a castle's stock from the data
        Assert.Equal(TradeRefusal.None, PoachRules.Check(migrated, "blacksmith", out _, out _));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "NFR-04")]
    public void AGameSavedBetweenPoachingsGoesOnLikeTheOneThatWasNotSavedAlsoFromAReplay()
    {
        (Simulation sim, _, _) = PoachTests.PoachTown(level: 2, gold: 5000, houses: 2);
        byte[] start = SaveGame.ToBytes(sim);
        long t0 = sim.Tick;

        // The commands: a poaching, a hire at the market, a second poaching, and a third ten ticks later (over the limit).
        string offered = TradeView.Build(sim)!.Specialists[0].Profession;
        ReplayCommand[] commands =
        [
            new(t0 + 1, new PoachCommand("healer")),
            new(t0 + 3, new HireSpecialistCommand(offered)),
            new(t0 + 5, new PoachCommand("blacksmith")),
            new(t0 + 15, new PoachCommand("healer")),
        ];
        var replay = ReplayFile.Parse(new ReplayFile(sim.Seed, sim.Content.ContentHash, t0 + 60, commands, sim.World!.Size, sim.Difficulty).ToJson());
        Assert.Contains(replay.Commands, c => c.Command is PoachCommand { Profession: "blacksmith" });
        Assert.Equal(2, replay.Commands.Count(c => c.Command is PoachCommand { Profession: "healer" }));

        var straight = new ReplayPlayer(replay, SaveGame.Read(start, sim.Content).Simulation!);
        straight.RunToEnd();
        GameWorld world = straight.Simulation.World!;
        Assert.Equal(2, world.TradeEvents.Count(e => e.Kind == TradeEventKind.Poached)); // healer, blacksmith; the second healer over the limit
        Assert.Equal("poach_limit", world.TradeEvents.Single(e => e.Kind == TradeEventKind.Refused).Reason);
        Assert.Equal(2, Assert.Single(world.Factions.Specialists).PoachTicks.Count);

        // Saved after the first poaching (and with a command still to come), loaded and played on: the same end.
        foreach (long saveTick in new[] { t0 + 2, t0 + 10 })
        {
            var before = new ReplayPlayer(replay, SaveGame.Read(start, sim.Content).Simulation!);
            before.RunTo(saveTick);
            SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(before.Simulation), sim.Content);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Assert.Equal(before.Simulation.World!.Factions.CaptureState(), loaded.Simulation!.World!.Factions.CaptureState());
            var after = new ReplayPlayer(replay, loaded.Simulation);
            after.RunToEnd();
            Assert.Null(straight.Simulation.ComputeHashes().FindFirstMismatch(after.Simulation.ComputeHashes()));
            Assert.Equal(straight.Simulation.World!.Factions.CaptureState(), after.Simulation.World!.Factions.CaptureState());
        }
    }

    // Today's save turned into format v19: the header's version and the v20 member of the table taken out.
    private static byte[] AsV19(byte[] indented)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 19;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV19(body);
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
