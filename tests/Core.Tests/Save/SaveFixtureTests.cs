using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Replay;
using Core.Tests.Sim;
using Core.Tests.War;

namespace Core.Tests.Save;

/// <summary>
/// The fixture of wave 0 (docs/iteration2/06_plan.md §1.7, §2.2 stream 0-4): a game of the format v24, the last format before the
/// squads become entities (v25). It is the town era with an army (6 guards, 2 archers) on a campaign that has marched out of the
/// gate and is on its way to the first orc camp. Every later format must load it ("грузится и идёт тик в тик"): the fixture is
/// frozen (<c>Save/Fixtures/town_army_march_v24.sav</c>), created once with <c>UPDATE_GOLDEN=1</c>, never from today's code
/// and never recreated. The expectations below are values read once from the file.
/// </summary>
public sealed class SaveFixtureTests(ITestOutputHelper output)
{
    private const string Sample = "town_army_march_v24.sav";

    // Frozen together with the file (read once from it on 06.11.2026).
    private const long FrozenTick = 380;
    private const string FrozenMapHash = "d28f12e2c7dab2d6";
    private const int FrozenSoldiers = 8;

    private static string Directory => Path.Combine(TestPaths.Root, "tests", "Core.Tests", "Save", "Fixtures");

    private static string PathOfSample => Path.Combine(Directory, Sample);

    /// <summary>
    /// The script of the file: the real 512² test map; a campfire and a storage with 600 berries; the town era reached; six guards and
    /// two archers by the hero; the first orc camp explored and a «plunder» campaign called on it; the march goes on until the party
    /// is on the road, then 150 ticks more.
    /// </summary>
    private static Simulation Build()
    {
        (Simulation sim, EntityId _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 6, archers: 2, food: 600);
        Assert.True(sim.Content.TryGetId("town", out DefId town));
        sim.World!.ReachedEra = town;
        CampaignTestWorld.Start(sim, camp.Id, "plunder");
        CampaignTestWorld.StepUntil(sim, CampaignPhase.March);
        sim.Step(150);
        Assert.Equal(CampaignPhase.March, CampaignTestWorld.Phase(sim));
        return sim;
    }

    private static void CreateSampleIfMissing()
    {
        if (GoldenFiles.MayCreateSamples && !File.Exists(PathOfSample) && SaveFormat.CurrentVersion == 24)
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllBytes(PathOfSample, SaveGame.ToBytes(Build()));
        }
    }

    private static byte[] Bytes()
    {
        CreateSampleIfMissing();
        Assert.True(File.Exists(PathOfSample), $"Fixture {PathOfSample} is missing. Create it deliberately with {GoldenFiles.UpdateVariable}=1 on format v24 only.");
        return File.ReadAllBytes(PathOfSample);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-09")]
    public void TheTownArmyMarchFixtureLoads()
    {
        SaveLoadResult result = SaveGame.Read(Bytes(), SimTestData.Real);

        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(24, result.SourceFormatVersion);
        Simulation sim = result.Simulation!;
        GameWorld world = sim.World!;
        output.WriteLine($"tick {sim.Tick}, map {ContentHash.Format(world.MapHash)}, seed {result.Header!.Seed}");
        Assert.Equal(FrozenTick, sim.Tick);
        Assert.Equal(FrozenMapHash, ContentHash.Format(world.MapHash));
        Assert.Equal("town", sim.Content.Get(world.ReachedEra).Id);

        Assert.True(CampaignRules.TryGet(world, out PartyRecord party), "the campaign is on the way");
        Assert.Equal(CampaignPhase.March, party.Phase);
        int soldiers = world.Residents.Values.ToArray().Count(r => sim.Content.Get(r.Profession).Id is "guard" or "archer");
        Assert.Equal(FrozenSoldiers, soldiers);
        Assert.NotEmpty(CampaignTestWorld.Fighters(sim));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheTownArmyMarchFixtureGoesOnTickForTick()
    {
        byte[] bytes = Bytes();
        Simulation first = SaveGame.Read(bytes, SimTestData.Real).Simulation!;
        Simulation second = SaveGame.Read(bytes, SimTestData.Real).Simulation!;
        Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));

        // The march goes on to the field camp and further; two loads of the file agree every 25 ticks.
        for (int i = 1; i <= 800; i++)
        {
            first.Step();
            second.Step();
            if (i % 25 == 0)
            {
                Assert.Null(first.ComputeHashes().FindFirstMismatch(second.ComputeHashes()));
            }
        }

        Assert.Equal(SaveGame.ToBytes(first), SaveGame.ToBytes(second));
        Assert.True(CampaignRules.TryGet(first.World!, out PartyRecord party), "the campaign goes on");
        Assert.True(party.Phase is CampaignPhase.March or CampaignPhase.Camp or CampaignPhase.Assault, $"phase {party.Phase}");

        // A save in the middle of it loads and goes on again, tick for tick.
        byte[] again = SaveGame.ToBytes(first);
        Simulation reloaded = SaveGame.Read(again, SimTestData.Real).Simulation!;
        for (int i = 1; i <= 200; i++)
        {
            first.Step();
            reloaded.Step();
        }

        Assert.Null(first.ComputeHashes().FindFirstMismatch(reloaded.ComputeHashes()));
    }
}
