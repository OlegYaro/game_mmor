using System.Text.Json;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Factions;
using Core.Tests.Sim;
using Core.Tests.War;
using Game.Cinema;
using Game.Sound;
using Game.World;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.World;

/// <summary>
/// Step 3b, wave 3б.18 «Кланы в лицо и тон этапа» (VIS-26, VIS-37), the view's rules: the palisade of a camp has three looks by its character, the
/// totem pole stands on a free tile, the horn of a raid has the voice of its camp, the watchman's letter names the sign on the shields, and the
/// black column of a burnt camp dies down.
/// </summary>
public sealed class CampLookTests
{
    // A square ring of walls of "radius" 4 round (10, 10): 32 tiles.
    private static List<(int X, int Y)> Ring()
    {
        List<(int X, int Y)> ring = [];
        for (int i = -4; i <= 4; i++)
        {
            ring.Add((10 + i, 6));
            ring.Add((10 + i, 14));
            if (Math.Abs(i) < 4)
            {
                ring.Add((6, 10 + i));
                ring.Add((14, 10 + i));
            }
        }

        return [.. ring.Distinct()];
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void ThePalisadeHasThreeLooksAndEachMarksItsOwnTiles()
    {
        List<(int X, int Y)> walls = Ring();
        Assert.Equal(32, walls.Count);
        IReadOnlyList<(int X, int Y)> furious = CampLook.StakeTiles(CampCharacter.Furious, walls, 10, 10, (_, _) => true);
        IReadOnlyList<(int X, int Y)> cunning = CampLook.StakeTiles(CampCharacter.Cunning, walls, 10, 10, (_, _) => true);
        IReadOnlyList<(int X, int Y)> cautious = CampLook.StakeTiles(CampCharacter.Cautious, walls, 10, 10, (_, _) => true);

        // Skulls on every third tile and brush on every second stand on the wall itself; the second row stands just outside, one per wall tile.
        Assert.Equal((walls.Count + CampLook.FuriousStride - 1) / CampLook.FuriousStride, furious.Count);
        Assert.Equal(walls.Count / CampLook.CunningStride, cunning.Count);
        Assert.All(furious.Concat(cunning), t => Assert.Contains(t, walls));
        Assert.DoesNotContain(cautious, walls.Contains);
        Assert.Equal(walls.Count, cautious.Count);
        Assert.Equal(cautious.Count, cautious.Distinct().Count());
        Assert.All(cautious, t => Assert.True(Math.Max(Math.Abs(t.X - 10), Math.Abs(t.Y - 10)) == 5, $"{t} is not just outside the ring"));

        // The second row skips what is not free, and every look has its own picture.
        Assert.True(CampLook.StakeTiles(CampCharacter.Cautious, walls, 10, 10, (x, _) => x != 15).Count < cautious.Count);
        Assert.Equal(3, CampLook.StakeArtIds.Distinct().Count());
        Assert.Equal(CampLook.StakeArtIds[(int)CampCharacter.Cunning], CampLook.StakeArtId(CampCharacter.Cunning));
        Assert.Empty(CampLook.StakeTiles(CampCharacter.Furious, [], 10, 10, (_, _) => true));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheTotemPoleStandsOnTheFirstFreeTileAndEveryTotemHasItsPicture()
    {
        Assert.Equal((8, 12), CampLook.TotemTile(10, 10, (_, _) => true));
        Assert.Equal((12, 8), CampLook.TotemTile(10, 10, (x, y) => (x, y) != (8, 12)));
        Assert.Equal((8, 12), CampLook.TotemTile(10, 10, (_, _) => false)); // nothing free: the first place still
        Assert.Equal(ClanCrest.TotemCount, Enum.GetValues<ClanTotem>().Length);
        Assert.Equal("camp_totem_" + (int)ClanTotem.Wolf, CampLook.TotemArtId(ClanTotem.Wolf));
        Assert.Equal((CampCharacter.Cunning, CampCharacter.Cautious, CampCharacter.Furious, CampCharacter.Furious),
            (CampLook.CharacterOfId("cunning"), CampLook.CharacterOfId("cautious"), CampLook.CharacterOfId("furious"), CampLook.CharacterOfId("nonsense")));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void EveryCharacterOccursAndAStandHasItsCampsLookAndSign()
    {
        Simulation sim = NewGame(out SettlementRecord camp);
        HashSet<CampCharacter> seen = [];
        for (int id = 2; id < 60; id++)
        {
            CampCharacter character = CampLook.CharacterOf(sim, id);
            Assert.Equal(character, CampLook.CharacterOf(sim, id)); // the same every time
            seen.Add(character);
        }

        Assert.Equal(3, seen.Count);
        Assert.Equal(CampLook.CharacterOf(sim, camp.Id), CampLook.CharacterOf(sim, camp.Id));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheHornHasTheVoiceOfItsCampsCharacter()
    {
        Simulation sim = NewGame(out SettlementRecord camp);
        Assert.Equal(string.Empty, AudioRouter.HornTimbreOf(sim, 0));
        Assert.Equal(string.Empty, AudioRouter.HornTimbreOf(sim, Core.Buildings.Building.PlayerSettlement));
        HashSet<string> voices = [];
        foreach (SettlementRecord s in sim.World!.Factions.Settlements.Where(s => ClanCrest.IsRaidingCamp(sim, s.Faction)))
        {
            string voice = AudioRouter.HornTimbreOf(sim, s.Id);
            voices.Add(voice);
            Assert.Equal(CampLook.CharacterOf(sim, s.Id) switch { CampCharacter.Cunning => "cunning", CampCharacter.Cautious => "cautious", _ => string.Empty }, voice);
        }

        Assert.NotEmpty(voices);
        Assert.Contains(AudioRouter.HornTimbreOf(sim, camp.Id), voices);

        // The data has a horn in each of the voices, and a voice the data lacks is the plain horn.
        SoundsFile sounds = SoundsFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, AudioJson.Folder, SoundsFile.FileName)));
        Assert.Equal("horn_raid_cunning", sounds.InVoice("horn_raid", "cunning"));
        Assert.Equal("horn_raid_cautious", sounds.InVoice("horn_raid", "cautious"));
        Assert.Equal("horn_raid", sounds.InVoice("horn_raid", string.Empty));
        Assert.Equal("horn_raid", sounds.InVoice("horn_raid", "nonsense"));
        Assert.Equal("bell_alarm", sounds.InVoice("bell_alarm", "cunning"));
        foreach (string file in sounds.Find("horn_raid_cunning")!.Files.Concat(sounds.Find("horn_raid_cautious")!.Files))
        {
            Assert.True(File.Exists(Path.Combine(TestPaths.Root, "src", "Game", "audio", file)), file);
        }
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheWatchmansLetterNamesTheSignOnTheShields()
    {
        Core.Content.ContentCatalog content = SimTestData.Real;
        Core.Content.RaceDef orcs = content.Races.Single(r => r.Id == "orc");
        string clan = orcs.ClanList[0];
        string chief = orcs.ChiefList[0];
        var signed = new Moment(MomentKind.RaidWarning, 0) { Faction = "orc", AtTick = 250, Amount = 4, Clan = clan, Chief = chief, Sign = ClanTotem.RedHand.ToString().ToLowerInvariant() };
        MomentCard card = MomentText.For(signed, "camp", 100, content);
        Assert.Equal($"cinema.clan.line_sign|clan.{clan.ToLowerInvariant()}.name|clan.chief.{chief.ToLowerInvariant()}|clan.sign.redhand", card.LetterBody!.Args[7].Value);

        // Without a sign the clause is the old one; every sign has its words in both languages.
        MomentCard plain = MomentText.For(signed with { Sign = string.Empty }, "camp", 100, content);
        Assert.StartsWith("cinema.clan.line|", plain.LetterBody!.Args[7].Value);
        string csv = File.ReadAllText(Path.Combine(TestPaths.Root, "locale", "strings.csv"));
        Assert.All(Enum.GetValues<ClanTotem>(), t => Assert.Contains("\nclan.sign." + t.ToString().ToLowerInvariant() + ",", csv));
        Assert.Contains("\ncinema.clan.line_sign,", csv);
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheBlackColumnOfABurntCampDiesDownAndAStandLeftNeverSmokes()
    {
        Simulation sim = NewGame(out SettlementRecord camp);
        GameWorld world = sim.World!;
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Assert.Empty(SmokeCrowRules.BurntColumnsOf(sim));

        int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { State = SettlementState.Destroyed };
        Assert.Empty(SmokeCrowRules.BurntColumnsOf(sim)); // destroyed, but no fire told

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.HutBurned, camp.Id, string.Empty, (camp.Y * world.Size) + camp.X, 0);
        BurntColumn fresh = Assert.Single(SmokeCrowRules.BurntColumnsOf(sim));
        Assert.Equal((camp.Id, camp.X, camp.Y, 1000), (fresh.Settlement, fresh.X, fresh.Y, fresh.Permille));

        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        sim.Step((int)(SmokeCrowRules.BurntHours * hour / 2));
        BurntColumn half = Assert.Single(SmokeCrowRules.BurntColumnsOf(sim));
        Assert.InRange(half.Permille, 400, 600);
        sim.Step((int)(SmokeCrowRules.BurntHours * hour));
        Assert.Empty(SmokeCrowRules.BurntColumnsOf(sim));
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void TheClanArtIsInTheAtlasAndTheSoundsInTheData()
    {
        using JsonDocument atlas = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "art", "atlas.json")));
        HashSet<string> ids = [.. atlas.RootElement.GetProperty("cells").EnumerateArray().Select(c => c.GetProperty("id").GetString()!)];
        Assert.All(CampLook.StakeArtIds, id => Assert.Contains(id, ids));
        Assert.All(Enum.GetValues<ClanTotem>(), t => Assert.Contains(CampLook.TotemArtId(t), ids));
        Assert.Equal(ClanCrest.TotemCount, ids.Count(i => i.StartsWith(CampLook.TotemArtPrefix, StringComparison.Ordinal)));
    }

    private static Simulation NewGame(out SettlementRecord camp)
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(SimTestData.Real),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        Build(sim, "campfire");
        camp = sim.World!.Factions.Settlements.First(r => r.Faction == CombatTestWorld.Orc);
        return sim;
    }
}
