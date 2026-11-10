using System.Text;
using System.Text.Json.Nodes;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// The squads as entities in the save (iteration 2, Б7, format v25, ADR 0034, 06_plan §1.7 and R4): the migration v24 → v25 keeps the
/// player's hotkey groups as judged squads of the player and the other fighters form theirs again (by barracks and unit, a party's by
/// its party record); the fixture of wave 0 loads into v25 and goes on tick for tick.
/// </summary>
public sealed class SaveSquadsTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void AV24SaveKeepsItsHotkeyGroupsAsJudgedSquadsAndTheOthersFormAgain()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 4, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 4).Select(i => Posted(sim, x + i, y))];
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([guards[0], guards[1]])));
        sim.Enqueue(new SetSquadCommand(2, new UnitSelection([guards[2]])));
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.Equal(3, Squads.All(sim).Count); // the fourth guard formed a squad of its own

        // The same game as v24: the hotkey groups only, and the hero in group 1 (a v24 group could hold it).
        byte[] v24 = AsV24(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body =>
        {
            JsonObject first = body["combat"]!["squads"]!.AsArray()[0]!.AsObject();
            first["unitIndices"]!.AsArray().Add(world.HeroEntity.Index);
            first["unitGenerations"]!.AsArray().Add(world.HeroEntity.Generation);
        });
        SaveLoadResult loaded = SaveGame.Read(v24, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(24, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;

        IReadOnlyList<SquadRecord> squads = Squads.All(migrated);
        Assert.Equal([(1, 1, "0 1"), (2, 2, "2")], squads.Select(s => (s.Id, s.Number, string.Join(' ', s.Members.Select(m => guards.IndexOf(m))))));
        Assert.All(squads, s => Assert.Equal((FactionIds.Player, SquadRecord.NoParty, SquadType.Melee, 600, MoraleState.Steady, migrated.Tick),
            (s.Faction, s.Party, s.Role, s.Morale, s.State, s.StateTick)));
        Assert.Equal(3, migrated.World!.Combat.NextSquadId);

        // The guard of no group forms its squad at the next think; two loads of the file go on alike and save alike.
        migrated.Step(migrated.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(migrated.World!, guards[3], out SquadRecord formed));
        Assert.Equal((3, 0), (formed.Id, formed.Number));
        Simulation first = SaveGame.Read(v24, sim.Content).Simulation!;
        Simulation second = SaveGame.Read(v24, sim.Content).Simulation!;
        first.Step(200);
        second.Step(200);
        Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(first), SaveGame.ToBytes(second));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheMigrationWantsTheSquadsOfV24AndRefusesTheOnesOfV25()
    {
        var migration = new SaveMigrationV24ToV25();
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), new JsonObject()));

        var body = new JsonObject
        {
            ["combat"] = new JsonObject
            {
                ["alarm"] = new JsonObject(),
                ["squads"] = new JsonArray(new JsonObject { ["number"] = 4, ["unitIndices"] = new JsonArray(7, 9), ["unitGenerations"] = new JsonArray(1, 2) }),
                ["burning"] = new JsonArray(),
            },
        };
        migration.Migrate(new JsonObject(), body);
        JsonObject combat = body["combat"]!.AsObject();
        Assert.Equal(["alarm", "squads", "nextSquadId", "burning"], combat.Select(p => p.Key));
        Assert.Equal(2, (int)combat["nextSquadId"]!);
        JsonObject squad = combat["squads"]![0]!.AsObject();
        Assert.Equal((1, "player", 4, 2, -1, "none"), ((int)squad["id"]!, (string)squad["faction"]!, (int)squad["number"]!, (int)squad["startCount"]!,
            (int)squad["stateTick"]!, (string)squad["order"]!["kind"]!));
        Assert.Throws<InvalidOperationException>(() => migration.Migrate(new JsonObject(), body));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-09")]
    public void TheFixtureOfWaveZeroFormsItsSquadsByBarracksAndByTheCampaign()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(TestPaths.Root, "tests", "Core.Tests", "Save", "Fixtures", "town_army_march_v24.sav"));
        Simulation sim = SaveGame.Read(bytes, SimTestData.Real).Simulation!;
        GameWorld world = sim.World!;
        Assert.Empty(Squads.All(sim)); // the file had no hotkey groups
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);

        Assert.True(CampaignRules.TryGet(world, out PartyRecord party));
        List<EntityId> marching = War.CampaignTestWorld.Fighters(sim);
        Assert.NotEmpty(marching);
        foreach (EntityId fighter in marching.Where(f => !world.Heroes.Has(f) && Squads.IsEligible(sim, world, f, world.Combatants.Get(f))))
        {
            Assert.True(Squads.TryGet(world, fighter, out SquadRecord squad), $"{fighter} of the campaign is in a squad");
            Assert.Equal((party.Id, FactionIds.Player), (squad.Party, squad.Faction));
        }

        Assert.All(Squads.All(sim), s => Assert.True(s.Members.Count <= sim.Content.Combat.SquadRules.SquadMax));
        Assert.All(Squads.All(sim), s => Assert.Single(s.Members.Select(m => world.Combatants.Get(m).Unit).Distinct()));
    }

    private static EntityId Posted(Simulation sim, int x, int y)
    {
        (int px, int py) = PassableNear(sim, x, y);
        EntityId guard = Soldier(sim, "guard", px, py);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, Tile(sim, px, py), EntityId.None, CombatStance.Defend, sim.Tick)));
        return guard;
    }

    // Today's indented save as a v24 file: the squads back to the hotkey groups (SaveTestData.UndoV24), then `edit`.
    private static byte[] AsV24(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 24;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV24(body);
        edit(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
