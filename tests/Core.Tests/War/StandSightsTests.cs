using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Game.Ui;
using Game.World;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Concept rework step 3b, wave 3б.10 (A2-17 part 3): a stand on the screen. The map marks keep a stand apart from a camp, the signs of
/// the ground follow «found», a left stand shows as ashes and the card warns when the party has nothing that burns a hall.
/// </summary>
public sealed class StandSightsTests
{
    private static string Narrow(string json)
    {
        string edited = json.Replace("\"standMinTiles\": 110, \"standMaxTiles\": 170, \"standClearance\": 48",
            "\"standMinTiles\": 30, \"standMaxTiles\": 90, \"standClearance\": 8", StringComparison.Ordinal);
        Assert.NotEqual(json, edited);
        return edited;
    }

    private static readonly Lazy<ContentCatalog> _near = new(() => BuildingTestWorld.WithoutAutoWants(SimTestData.WithFiles(
        ("balance/economy.json", Residents.ResidentTestWorld.NoArrivals), ("balance/raids.json", Narrow))));

    private static (Simulation Sim, SettlementRecord Stand) Pitched()
    {
        Simulation sim = Simulation.CreateNewGame(_near.Value, new NewGameOptions(0x5A5E_0019, 128, Difficulty.Normal));
        BuildingTestWorld.Build(sim, "campfire");
        JobTestWorld.Fill(sim, BuildingTestWorld.Build(sim, "storage"), "berries", 200);
        JobTestWorld.SpawnIdle(sim, "farmer");
        AddCamp(sim, Orc);
        EndGrace(sim);
        Assert.True(RaidParty.TryLaunch(sim, sim.World!, Orc, PartyKind.Raid, 0, 0, out _, out string? why, ladder: true), why);
        return (sim, sim.World!.Factions.Settlements.Last(s => s.IsStand));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AStandIsNoCampOnTheMapAndASeenOneIsMarked()
    {
        (Simulation sim, SettlementRecord stand) = Pitched();
        Assert.Empty(MinimapMarks.StandsSeen(sim));

        sim.Enqueue(new RevealAllCommand());
        sim.Step(2);
        Assert.Contains(MinimapMarks.StandsSeen(sim), m => m.Settlement == stand.Id);
        Assert.DoesNotContain(MinimapMarks.CampsSeen(sim), c => c == stand.Id);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheStandsSignsFollowFoundAndTheAshesFollowTheLeaving()
    {
        (Simulation sim, SettlementRecord stand) = Pitched();
        Assert.Empty(StandSights.Of(sim));
        Assert.DoesNotContain(CampSigns.Of(sim), s => s.Settlement == stand.Id);

        sim.Enqueue(new RevealAllCommand());
        sim.Step(2);
        Assert.Contains(StandSights.Of(sim), s => s.Kind == StandSightKind.Loot);
        Assert.Contains(CampSigns.Of(sim), s => s.Settlement == stand.Id);

        var settlements = (IList<SettlementRecord>)sim.World!.Factions.Settlements;
        settlements[settlements.IndexOf(stand)] = stand with { State = SettlementState.Destroyed, LeaveTick = FactionTable.Never };
        List<StandSight> sights = [.. StandSights.Of(sim)];
        Assert.Contains(sights, s => s.Kind == StandSightKind.Ashes);
        Assert.DoesNotContain(sights, s => s.Kind == StandSightKind.Loot);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheLetterOfAFoundStandComesOnceAndNotOnALoad()
    {
        (Simulation sim, SettlementRecord stand) = Pitched();
        var watcher = new Game.Cinema.MomentWatcher();
        var moments = new List<Game.Cinema.Moment>();
        watcher.Collect(sim, moments);
        Assert.DoesNotContain(moments, m => m.Kind == Game.Cinema.MomentKind.StandFound);

        sim.Enqueue(new RevealAllCommand());
        sim.Step(2);
        moments.Clear();
        watcher.Collect(sim, moments);
        Game.Cinema.Moment letter = Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.StandFound);
        Assert.Equal((stand.X, stand.Y), (letter.X, letter.Y));
        Assert.Equal(3, letter.Numbers.Count);

        moments.Clear();
        watcher.Collect(sim, moments);
        Assert.DoesNotContain(moments, m => m.Kind == Game.Cinema.MomentKind.StandFound);

        // A load: a fresh watcher on a simulation whose stand is already found stays quiet.
        var loaded = new Game.Cinema.MomentWatcher();
        moments.Clear();
        loaded.Collect(sim, moments);
        Assert.DoesNotContain(moments, m => m.Kind == Game.Cinema.MomentKind.StandFound);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheLetterOfABurntStandNamesTheDaysOfPeace()
    {
        (Simulation sim, SettlementRecord stand) = Pitched();
        var watcher = new Game.Cinema.MomentWatcher();
        var moments = new List<Game.Cinema.Moment>();
        watcher.Collect(sim, moments);
        moments.Clear();

        GameWorld world = sim.World!;
        StandRules.OnTaken(sim, world, world.Factions.Settlements.ToList().IndexOf(stand), PlunderRules.Destroyed);
        watcher.Collect(sim, moments);
        Game.Cinema.Moment taken = Assert.Single(moments, m => m.Kind == Game.Cinema.MomentKind.StandTaken);
        Assert.Equal(PlunderRules.Destroyed, taken.Reason);
        Assert.Equal(sim.Content.Raids.Stands!.StandPeaceDays, taken.Amount);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheCardWarnsWhenOnlyArchersGoToBurn()
    {
        // Step 4 wave 4.1 (AX54 (а), AX56 (б), AX64): Core counts who can burn — the melee fighters and the militia; the chief is a banner.
        (Simulation sim, _) = Pitched();
        GameWorld world = sim.World!;
        Assert.False(CampaignText.NoBurners(sim, [], 0));
        EntityId archer = CombatTestWorld.Soldier(sim, "archer", 20, 20);
        EntityId guard = CombatTestWorld.Soldier(sim, "guard", 21, 20);
        Assert.True(Core.Combat.CombatRules.IsAlive(sim, world.HeroEntity));
        Assert.Equal((0, 1, 3, 1), (CampaignRules.BurnersOf(sim, [archer], 0), CampaignRules.BurnersOf(sim, [archer, guard], 0),
            CampaignRules.BurnersOf(sim, [archer, guard], 2), CampaignRules.BurnersOf(sim, [archer, guard, world.HeroEntity], 0)));
        Assert.True(CampaignText.NoBurners(sim, [archer], 0)); // «сжечь нечем», the chief standing by
        Assert.False(CampaignText.NoBurners(sim, [archer], 1)); // the militia burns
        Assert.False(CampaignText.NoBurners(sim, [archer, guard], 0));

        sim.Enqueue(new DevKillCommand(guard));
        sim.Step();
        Assert.Equal(0, CampaignRules.BurnersOf(sim, [archer, guard], 0)); // the fallen do not burn
        Assert.Equal(0, CampaignRules.BurnersOf(new Simulation(1, SimTestData.Real), [archer], 3));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ANameOnTheBigMapKeepsOffAStandsMarkGoingBelowOrNowhere()
    {
        // Step 4 wave 4.1 (P-324): «Поселение людей» no longer lies over a stand's tent and shield.
        var free = MinimapMarks.NamePlace(100, 100, 6, 80, 16, []);
        Assert.Equal((60f, 91f), (free!.Value.TextX, free.Value.TextY)); // above, as before the wave
        Assert.Equal((58f, 77f, 84f, 20f), free.Value.Box);

        (float, float, float, float) standMark = (90, 70, 20, 25); // a stand's tent with its shield just over the place
        var below = MinimapMarks.NamePlace(100, 100, 6, 80, 16, [standMark]);
        Assert.Equal(122f, below!.Value.TextY);
        Assert.Null(MinimapMarks.NamePlace(100, 100, 6, 80, 16, [standMark, (90, 104, 20, 20)]));
        Assert.NotNull(MinimapMarks.NamePlace(100, 100, 6, 80, 16, [(142, 77, 10, 10)])); // touching edges do not overlap
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheStandStringsAndLettersExistInBothLanguages()
    {
        string[] keys =
        [
            MinimapMarks.StandKey, MinimapMarks.StandAshesKey, "ui.target.stand_of", "ui.target.stand_what", "ui.target.no_burners",
            "letter.stand_found.title", "letter.stand_found.body", "letter.stand_taken.body", "letter.track.found_stand",
        ];
        string csv = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../locale/strings.csv"));
        foreach (string key in keys)
        {
            Assert.Contains("\n" + key + ",", csv, StringComparison.Ordinal);
        }
    }
}
