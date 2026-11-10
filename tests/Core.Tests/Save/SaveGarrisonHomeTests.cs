using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;

namespace Core.Tests.Save;

/// <summary>Format v16 (the barracks keeps a place, the outpost's haul; 27.10.2026): the v15 -> v16 migration.</summary>
public sealed class SaveGarrisonHomeTests
{
    private static JsonObject Resident(int index, string profession) => new()
    {
        ["index"] = index,
        ["generation"] = 1,
        ["profession"] = profession,
        ["priorities"] = new JsonArray(),
    };

    private static JsonObject Building(int index, string type, int level) => new()
    {
        ["index"] = index,
        ["generation"] = 1,
        ["building"] = type,
        ["level"] = level,
    };

    private static JsonObject Crew(int building, params int[] workers) => new()
    {
        ["index"] = building,
        ["generation"] = 1,
        ["workerIndices"] = new JsonArray([.. workers.Select(w => (JsonNode)w)]),
        ["workerGenerations"] = new JsonArray([.. workers.Select(_ => (JsonNode)1)]),
    };

    // Two barracks (6 and 12 places), a tower and an outpost; the first barracks is full with its own crew.
    private static JsonObject V15Body() => new()
    {
        ["components"] = new JsonObject
        {
            ["building"] = new JsonArray(Building(1, "barracks", 1), Building(2, "tower", 1), Building(3, "outpost", 1), Building(4, "barracks", 2), Building(5, "storage", 1)),
            ["resident"] = new JsonArray(
                Resident(10, "guard"), Resident(11, "guard"), Resident(12, "guard"), Resident(13, "guard"), Resident(14, "guard"), Resident(15, "archer"),
                Resident(16, "archer"), Resident(17, "guard"), Resident(18, "guard"), Resident(19, "farmer"), Resident(20, "guard")),
            ["workCrew"] = new JsonArray(Crew(1, 10, 11, 12, 13, 14, 15), Crew(2, 16), Crew(3, 17, 18), Crew(5, 19)),
        },
    };

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-NPC-09")]
    public void MigrationGivesBarracksCrewsTheirBarracksPostedSoldiersTheFirstBarracksWithRoomAndNobodyAHaul()
    {
        JsonObject body = V15Body();

        new SaveMigrationV15ToV16().Migrate(new JsonObject(), body);

        JsonArray residents = body["components"]!["resident"]!.AsArray();
        Dictionary<int, (int Index, int Generation)> homes = residents.ToDictionary(r => (int)r!["index"]!, r => ((int)r!["homeBarracksIndex"]!, (int)r["homeBarracksGeneration"]!));
        Assert.All(Enumerable.Range(10, 6), i => Assert.Equal((1, 1), homes[i])); // the first barracks' crew
        Assert.Equal((4, 1), homes[16]); // the tower's archer: the first barracks is full, the second has room
        Assert.Equal((4, 1), homes[17]); // the outpost's guards too
        Assert.Equal((4, 1), homes[18]);
        Assert.Equal((0, 0), homes[19]); // a farmer in a storage's crew (impossible, but no soldier)
        Assert.Equal((0, 0), homes[20]); // a free guard in no crew
        Assert.All(residents, r => Assert.Equal((0, 0), ((int)r!["haulForIndex"]!, (int)r["haulForGeneration"]!)));
        Assert.Equal(["index", "generation", "profession", "priorities", "homeBarracksIndex", "homeBarracksGeneration", "haulForIndex", "haulForGeneration"],
            residents[0]!.AsObject().Select(p => p.Key));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationLeavesPostedSoldiersWithoutAHomeWhenNoBarracksHasRoom()
    {
        JsonObject body = V15Body();
        body["components"]!["building"]!.AsArray().RemoveAt(3); // the second barracks is gone

        new SaveMigrationV15ToV16().Migrate(new JsonObject(), body);

        JsonArray residents = body["components"]!["resident"]!.AsArray();
        Assert.All(residents.Where(r => (int)r!["index"]! is 16 or 17 or 18), r => Assert.Equal((0, 0), ((int)r!["homeBarracksIndex"]!, (int)r["homeBarracksGeneration"]!)));
        Assert.All(residents.Where(r => (int)r!["index"]! is >= 10 and <= 15), r => Assert.Equal((1, 1), ((int)r!["homeBarracksIndex"]!, (int)r["homeBarracksGeneration"]!)));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void MigrationRefusesABodyThatIsNotV15()
    {
        var migration = new SaveMigrationV15ToV16();

        Assert.Equal(15, migration.FromVersion);
        Assert.Contains(SaveMigrations.All, m => m is SaveMigrationV15ToV16);
        Assert.True(SaveFormat.CurrentVersion >= 16);
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject { ["components"] = new JsonObject { ["resident"] = new JsonArray() } }));
        foreach (Action<JsonObject> v16 in new Action<JsonObject>[]
        {
            b => b["components"]!["resident"]![0]!["homeBarracksIndex"] = 0,
            b => b["components"]!["resident"]![3]!["haulForIndex"] = 0,
        })
        {
            JsonObject body = V15Body();
            v16(body);
            Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body));
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void AV15SaveOfTodaysGameLoadsWithTheHomesTheMigrationGivesAndTheBarracksHoldsThePlaces()
    {
        // A barracks with a swordsman and an archer, the archer up a tower (a v15 game had no homes: its archer belonged to no barracks).
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        Residents.ResidentTestWorld.StoreFood(sim, storage, 400);
        (int x, int y) = War.SiegeTestWorld.FlatArea(sim, 8, 4);
        EntityId barracks = War.SiegeTestWorld.Fort(sim, "barracks", x + 1, y + 1);
        EntityId tower = War.SiegeTestWorld.Fort(sim, "tower", x + 5, y + 1);
        War.CombatTestWorld.Arm(sim, 1);
        War.CombatTestWorld.ArmBows(sim, 1);
        EntityId guard = JobTestWorld.SpawnIdle(sim, "farmer");
        EntityId archer = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, guard, "guard")).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, archer, "archer")).Result);
        Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);

        // The farmers' want stays at 2 after the recruiting (wave 1b); a v15 game had no wants and the migration gives every
        // trade the residents it has, so the player lowers it to compare the same state.
        sim.Enqueue(new SetWantCommand("farmer", 0));
        sim.Step(20);

        byte[] v15 = AsV15(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
        SaveLoadResult loaded = SaveGame.Read(v15, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(15, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;
        GameWorld world = migrated.World!;
        Assert.Equal((barracks, barracks), (world.Residents.Get(guard).HomeBarracks, world.Residents.Get(archer).HomeBarracks));
        Assert.Equal([guard], WorkCrews.Of(world, barracks));
        Assert.Equal([archer], WorkCrews.Of(world, tower));
        Assert.Equal(2, JobBoard.GarrisonCount(migrated, barracks));
        // The live game gave the same homes; the squads of v25 (the combat hash) form anew after the load of a save before them.
        Assert.Equal(sim.ComputeHashes().Entries.Where(e => e.Name != "combat"), migrated.ComputeHashes().Entries.Where(e => e.Name != "combat"));
        byte[] again = SaveGame.ToBytes(migrated);
        Assert.Equal(again, SaveGame.ToBytes(SaveGame.Read(again, sim.Content).Simulation!));

        // A v15 body of a game where a barracks' crew member has no home is impossible in v16, so the migration always
        // gives one; a body claiming v15 with the v16 members is refused.
        SaveLoadResult refused = SaveGame.Read(AsV15(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), strip: false), sim.Content);
        Assert.False(refused.Succeeded);
    }

    // Today's save turned into format v15: the header's version and the v16 members out (`strip` false keeps them: a lie).
    // Today's residents have no haulFor members (gone in v17): the v15 -> v16 migration adds them, v16 -> v17 takes them out.
    private static byte[] AsV15(byte[] indented, bool strip = true)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 15;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        Save.SaveTestData.UndoV17(body); // the caravans of v18 (29.10.2026)
        if (strip)
        {
            foreach (JsonObject resident in body["components"]!["resident"]!.AsArray().Select(r => r!.AsObject()))
            {
                resident.Remove("homeBarracksIndex");
                resident.Remove("homeBarracksGeneration");
                resident.Remove("haulForIndex");
                resident.Remove("haulForGeneration");
            }
        }

        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
