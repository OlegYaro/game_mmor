using System.Text;
using System.Text.Json.Nodes;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Format v23, frame K-2 «война и мир» (wave 2, ADR 0022, 07_critic_siege С9): the whole shape of the war records — the raid's
/// habit, losses and loot, the faction's adaptation and tribute, the camp's might and razing, the campaign's phase, camp,
/// supplies and wagon, the captives, a stone at a tile and the burning buildings — saves and loads whole, refuses what does
/// not hold together, and enters the state hash only when used, so a game that never uses it keeps its hash.
/// </summary>
public sealed class SaveWarFrameTests
{
    // A raid on the map with every field of the frame set (what the waves 5b, 6 and v1 will fill), and the state before.
    private static (Simulation Sim, ulong Factions, ulong Combat) RaidWithTheWholeFrame()
    {
        (Simulation sim, EntityId storage) = NewTown(villagers: 3);
        EndGrace(sim);
        PartyRecord party = ForceRaid(sim);
        StepUntil(sim, PartyState.Engaged);
        GameWorld world = sim.World!;
        party = Party(sim);
        Assert.True(party.HasV23DefaultsExceptTheRaid());
        (ulong factions, ulong combat) = Hashes(sim);

        EntityId wagon = Members(sim, party)[0];
        DefId berries = Id("berries");
        world.Factions.PartiesList[0] = party with
        {
            Phase = CampaignPhase.Camp,
            PhaseTick = sim.Tick,
            CampTile = Tile(sim, storage),
            Supplies = [new Core.Trade.CaravanGoods(berries, 20)],
            Wagon = wagon,
        };
        world.Factions.StatesList[0] = world.Factions.StatesList[0] with { TributePerDay = 30, TributeSinceTick = sim.Tick };
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { RazedUntilTick = sim.Tick + 1000 };
        world.Factions.CaptivesList.Add(new CaptiveRecord(1, Orc, FactionIds.Player, world.Factions.Settlements[0].Id, Id("unit_villager"), sim.Tick));
        world.Factions.NextCaptiveId = 2;
        world.Combat.BurningList.Add(new BurningRecord(storage, sim.Tick, sim.Tick + 600));
        world.Combat.ProjectilesList.Add(new Projectile(world.Combat.NextProjectileId, wagon, EntityId.None, Tile(sim, wagon), sim.Tick + 7, 1, 10, 20,
            TargetTile: Tile(sim, storage), Splash: 1));
        world.Combat.NextProjectileId++;
        return (sim, factions, combat);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheWholeWarFrameSavesLoadsAndSavesTheSameAgain()
    {
        (Simulation sim, _, _) = RaidWithTheWholeFrame();

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult result = SaveGame.Read(bytes, sim.Content);

        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation loaded = result.Simulation!;
        Assert.Equal(sim.World!.Factions.CaptureState(), loaded.World!.Factions.CaptureState());
        Assert.Equal(sim.World.Combat.CaptureState(), loaded.World.Combat.CaptureState());
        Assert.Equal(bytes, SaveGame.ToBytes(loaded));
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
    }

    // The fields of the frame enter the hash only when used: setting them changes the hashes of the factions and the combat;
    // putting the defaults back gives the hashes of before (the formats before v23 hashed nothing of them).
    [Fact]
    [Trait("Req", "NFR-04")]
    public void TheFrameEntersTheHashOnlyWhenUsed()
    {
        (Simulation sim, ulong factions, ulong combat) = RaidWithTheWholeFrame();
        GameWorld world = sim.World!;
        Assert.NotEqual((factions, combat), Hashes(sim));

        PartyRecord party = world.Factions.Parties[0];
        world.Factions.PartiesList[0] = party with { Phase = CampaignPhase.None, PhaseTick = FactionTable.Never, CampTile = -1, Supplies = [], Wagon = EntityId.None };
        world.Factions.StatesList[0] = world.Factions.StatesList[0] with { TributePerDay = 0, TributeSinceTick = FactionTable.Never };
        world.Factions.SettlementsList[0] = world.Factions.SettlementsList[0] with { RazedUntilTick = FactionTable.Never };
        world.Factions.CaptivesList.Clear();
        world.Factions.NextCaptiveId = FactionTable.FirstCaptiveId;
        world.Combat.BurningList.Clear();
        world.Combat.ProjectilesList.RemoveAt(world.Combat.ProjectilesList.Count - 1);
        world.Combat.NextProjectileId--;
        Assert.Equal((factions, combat), Hashes(sim));
    }

    // A game that never had a raid or a frame field: its factions' hash is the plain one of the tables before (no v23 part).
    [Fact]
    [Trait("Req", "NFR-04")]
    public void AGameWithoutWarHashesNoPartOfTheFrame()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        ulong before = Hash(sim.World!.Factions);
        sim.World.Factions.StatesList[0] = sim.World.Factions.StatesList[0] with { AdaptPermille = 1050 };
        Assert.NotEqual(before, Hash(sim.World.Factions));
        sim.World.Factions.StatesList[0] = sim.World.Factions.StatesList[0] with { AdaptPermille = FactionState.NoAdaptation };
        Assert.Equal(before, Hash(sim.World.Factions));
    }

    // What does not hold together is refused at load: a phase without its tick, a captive held by its own faction, a wagon that
    // is no fighter, a burning entity that is no building, a stone that splashes without a tile.
    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [InlineData("phase")]
    [InlineData("captive")]
    [InlineData("wagon")]
    [InlineData("burning")]
    [InlineData("splash")]
    [InlineData("habit")]
    public void AFrameThatDoesNotHoldTogetherIsRefused(string broken)
    {
        (Simulation sim, _, _) = RaidWithTheWholeFrame();
        byte[] indented = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        JsonObject factions = body["factions"]!.AsObject();
        JsonObject party = factions["parties"]![0]!.AsObject();
        switch (broken)
        {
            case "phase":
                party["phaseTick"] = -1;
                break;
            case "captive":
                factions["captives"]![0]!["holder"] = "player";
                break;
            case "wagon":
                party["wagonIndex"] = 0;
                party["wagonGeneration"] = 99;
                break;
            case "burning":
                body["combat"]!["burning"]![0]!["index"] = (int)body["components"]!["hero"]![0]!["index"]!;
                body["combat"]!["burning"]![0]!["generation"] = (int)body["components"]!["hero"]![0]!["generation"]!;
                break;
            case "splash":
                body["combat"]!["projectiles"]!.AsArray()[^1]!["targetTile"] = -1;
                break;
            default:
                party["habit"] = "barrage";
                break;
        }

        SaveLoadResult result = SaveGame.Read([.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())], sim.Content);
        Assert.False(result.Succeeded);
    }

    // The walls' durability (frame K-2, 06_siege_research §6.2) is switched by the data: off (today) a wall keeps no health;
    // on, a finished wall keeps its level's health, and a game saved while it was off gets it for every wall at load.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-06")]
    public void TheWallsKeepTheirHealthOnlyWhenTheDataSwitchesItOn()
    {
        // Wave 4a (Б14) switched the durability on in the data; a game of before (with it off) is the «off» side here.
        ContentCatalog on = SimTestData.Real;
        ContentCatalog offData = SimTestData.WithFile("balance/siege.json", json => json.Replace("\"wallDurability\": true", "\"wallDurability\": false", StringComparison.Ordinal));
        Assert.True(on.Siege.WallDurability);
        Assert.False(offData.Siege.WallDurability);

        Simulation off = War.SiegeTestWorld.NewSiege(offData);
        (int x, int y) = War.SiegeTestWorld.FlatArea(off, 3, 1);
        EntityId wall = War.SiegeTestWorld.Fort(off, "wall", x, y);
        Assert.False(off.World!.Durabilities.Has(wall));
        off.Step(); // the fog follows the hero sent away
        ulong hash = off.ComputeHashes().Combined;

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(off), on);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation sim = loaded.Simulation!;
        int hp = on.Get<BuildingDef>(sim.World!.Buildings.Get(wall).Def).Levels[0].Defense!.Hp;
        Assert.Equal(hp, sim.World.Durabilities.Get(wall).Hp);
        byte[] bytes = SaveGame.ToBytes(sim);
        Assert.Equal(bytes, SaveGame.ToBytes(SaveGame.Read(bytes, on).Simulation!));

        // The same game loaded with the data as it is: nothing changes.
        Simulation same = SaveGame.Read(SaveGame.ToBytes(off), off.Content).Simulation!;
        Assert.Equal(hash, same.ComputeHashes().Combined);
        Assert.False(same.World!.Durabilities.Has(wall));

        // With the durability on, a wall built in the game keeps its health at once.
        EntityId second = War.SiegeTestWorld.Fort(sim, "wall", x + 1, y);
        Assert.Equal(hp, sim.World.Durabilities.Get(second).Hp);
    }

    private static (ulong Factions, ulong Combat) Hashes(Simulation sim)
    {
        IReadOnlyList<Core.Determinism.SubsystemHash> hashes = sim.ComputeHashes().Entries;
        return (hashes.Single(h => h.Name == Simulation.FactionsHashName).Hash, hashes.Single(h => h.Name == Simulation.CombatHashName).Hash);
    }

    private static ulong Hash(Core.Determinism.IStateHashable state) => new Core.Determinism.StateHasher().Hash(state);

    private static int Tile(Simulation sim, EntityId entity)
    {
        Position p = sim.Positions.TryGet(entity, out Position at) ? at : Position.FromTile(0, 0);
        if (sim.World!.Buildings.TryGet(entity, out Core.Buildings.Building b))
        {
            return (b.Y * sim.World.Size) + b.X;
        }

        return (p.TileY * sim.World.Size) + p.TileX;
    }
}

/// <summary>Helpers of <see cref="SaveWarFrameTests"/>.</summary>
internal static class WarFrameExtensions
{
    /// <summary>True when every frame field of the party a raid does not use itself has its default.</summary>
    public static bool HasV23DefaultsExceptTheRaid(this PartyRecord party) =>
        party.Phase == CampaignPhase.None && party.PhaseTick == FactionTable.Never && party.CampTile == -1 && party.SupplyList.Count == 0
        && party.Wagon == EntityId.None;
}
