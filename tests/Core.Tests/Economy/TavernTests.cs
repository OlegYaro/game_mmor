using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// The tavern's rumour and veteran (wave 4b, Г4, ADR 0037; 05_progression §3.1–3.2, §9 п. 5, critic В2): a rumour for gold once a day explores
/// the nearest unknown ruins; a veteran for gold once in three days comes as a swordsman into a barracks with room and a sword out of the
/// storage, and he does not count towards the population threshold of the eras; the v25 tail block goes on tick for tick.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class TavernTests
{
    private static TavernDef Offers => SimTestData.Real.Get<BuildingDef>(War.RaidTestWorld.Id("tavern")).Levels[0].Tavern!;

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    public void TheTavernOffersTheRumourAndTheVeteranAtThePlannedPrices()
    {
        Assert.Equal((80, 1, 8), (Offers.RumourGold, Offers.RumourCooldownDays, Offers.RumourRevealTiles));
        Assert.Equal([0, 0, 180, 250], Offers.VeteranGoldByEra);
        Assert.Equal((3, "guard"), (Offers.VeteranCooldownDays, Offers.VeteranProfession));
        Assert.Equal((0, 0, 180, 250, 250), (Offers.VeteranGoldIn(1), Offers.VeteranGoldIn(2), Offers.VeteranGoldIn(3), Offers.VeteranGoldIn(4), Offers.VeteranGoldIn(9)));
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-NPC-01")]
    public void AVeteranComesArmedIntoABarracksWithRoomForTheErasGoldOnceInThreeDays()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "berries", 200); // nobody leaves hungry over the three days
        (int x, int y) = FlatArea(sim, 9, 4);
        EntityId tavern = Fort(sim, "tavern", x + 1, y + 1);
        Assert.Equal(TavernRules.NotATavern, TavernRules.WhyNotVeteran(sim, storage));
        Assert.Equal(TavernRules.EraTooLow, TavernRules.WhyNotVeteran(sim, tavern)); // a camp
        world.ReachedEra = Id(sim, "village");
        Assert.Equal(TavernRules.EraTooLow, TavernRules.WhyNotVeteran(sim, tavern));

        world.ReachedEra = Id(sim, "town");
        Assert.Equal(180, TavernRules.VeteranGold(sim, tavern));
        Assert.Equal(TavernRules.NoBarracks, TavernRules.WhyNotVeteran(sim, tavern));
        EntityId barracks = Fort(sim, "barracks", x + 5, y + 1);
        Assert.Equal(0, Count(sim, "sword"));
        Assert.Equal(TavernRules.NoWeapon, TavernRules.WhyNotVeteran(sim, tavern));
        JobTestWorld.Fill(sim, storage, "sword", 1);
        world.Treasury = 179;
        Assert.Equal(TavernRules.NoGold, TavernRules.WhyNotVeteran(sim, tavern));
        sim.Enqueue(new HireVeteranCommand(tavern));
        sim.Step();
        Assert.Empty(world.Tavern.Veterans);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.Refused && e.Name == HireVeteranCommand.KindName && e.Reason == TavernRules.NoGold);

        world.Treasury = 180;
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(TavernRules.Alarm, TavernRules.WhyNotVeteran(sim, tavern));
        sim.Enqueue(new SetAlarmCommand(false));
        sim.Step();
        Assert.Null(TavernRules.WhyNotVeteran(sim, tavern));

        int residents = world.Residents.Count;
        int eraPopulation = Construction.EraPopulation(sim);
        sim.Enqueue(new HireVeteranCommand(tavern));
        sim.Step();
        EntityId veteran = Assert.Single(world.Tavern.Veterans);
        Resident resident = world.Residents.Get(veteran);
        Assert.Equal(Id(sim, "guard"), resident.Profession);
        Assert.Equal(barracks, resident.HomeBarracks);
        Assert.Contains(veteran, WorkCrews.Of(world, barracks));
        Assert.Equal(0, Count(sim, "sword"));
        Assert.Equal(0, world.Treasury);
        Assert.Equal(residents + 1, world.Residents.Count);
        Assert.Equal(eraPopulation, Construction.EraPopulation(sim)); // gold buys no era
        Assert.Equal(sim.Tick, world.Tavern.LastVeteranTick);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.VeteranHired && e.Name == "guard" && e.Amount == 180);
        Assert.DoesNotContain(world.ChiefEvents, e => e.Kind == ChiefEventKind.FameGained && e.Reason == ChiefDeeds.Resident);

        // Once in three days; in the fortress for 250.
        world.Treasury = 1000;
        JobTestWorld.Fill(sim, storage, "sword", 1);
        Assert.Equal(TavernRules.Cooldown, TavernRules.WhyNotVeteran(sim, tavern));
        Residents.ResidentTestWorld.StepTo(sim, world.Tavern.LastVeteranTick + (3L * sim.Calendar.TicksPerDay) - 1);
        Assert.Equal(TavernRules.Cooldown, TavernRules.WhyNotVeteran(sim, tavern));
        sim.Step();
        world.ReachedEra = Id(sim, "fortress");
        Assert.Null(TavernRules.WhyNotVeteran(sim, tavern));
        world.Treasury = 1000; // the soldier's wages of the three days are paid
        sim.Enqueue(new HireVeteranCommand(tavern));
        sim.Step();
        Assert.Equal(2, world.Tavern.Veterans.Count);
        Assert.Equal(750, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.VeteranHired && e.Amount == 250);
    }

    // Critic, stream 7-F: a stable nearer to the tavern than the barracks takes no veteran guard; he goes to the barracks.
    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-WAR-12")]
    public void AVeteranGoesToABarracksNotToANearerStable()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        world.ReachedEra = Id(sim, "town");
        (int x, int y) = FlatArea(sim, 13, 4);
        EntityId tavern = Fort(sim, "tavern", x + 1, y + 1);
        EntityId stable = Fort(sim, "stable", x + 5, y + 1);
        EntityId barracks = Fort(sim, "barracks", x + 9, y + 1);
        JobTestWorld.Fill(sim, storage, "sword", 1);
        JobTestWorld.Fill(sim, storage, "berries", 100);
        world.Treasury = 180;

        Assert.Null(TavernRules.WhyNotVeteran(sim, tavern));
        sim.Enqueue(new HireVeteranCommand(tavern));
        sim.Step();
        EntityId veteran = Assert.Single(world.Tavern.Veterans);
        Assert.Equal(barracks, world.Residents.Get(veteran).HomeBarracks);
        Assert.Equal(0, JobBoard.GarrisonCount(sim, stable));
    }

    // Critic В2 (Г4, «ветеран вне порога жителей»): the town hall III needs 40 residents; 39 and a veteran are not enough, 40 without him are.
    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-TECH-03")]
    public void AVeteranDoesNotCountTowardsThePopulationThresholdOfTheEras()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        world.ReachedEra = Id(sim, "town");
        (int x, int y) = FlatArea(sim, 9, 4);
        EntityId tavern = Fort(sim, "tavern", x + 1, y + 1);
        Fort(sim, "barracks", x + 5, y + 1);
        JobTestWorld.Fill(sim, storage, "sword", 1);
        world.Treasury = 180;
        EraDef fortress = sim.Content.Get<EraDef>(Id(sim, "fortress"));
        BuildingLevelDef hallIII = sim.Content.Get<BuildingDef>(Id(sim, "town_hall")).Levels[2];
        while (world.Residents.Count < fortress.MinPopulation - 1)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        sim.Enqueue(new HireVeteranCommand(tavern));
        sim.Step();
        Assert.Single(world.Tavern.Veterans);
        Assert.Equal(fortress.MinPopulation, Construction.SettlementPopulation(sim));
        Assert.Equal(fortress.MinPopulation - 1, Construction.EraPopulation(sim));
        Assert.Equal(Construction.PopulationRequirement, Construction.FirstUnmetRequirement(sim, hallIII)?.Kind);
        Assert.Equal("town", Construction.EraFor(sim.Content, Construction.EraPopulation(sim)).Id);

        JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.NotEqual(Construction.PopulationRequirement, Construction.FirstUnmetRequirement(sim, hallIII)?.Kind);
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    public void AVeteranWhoFallsIsNoVeteranAnyMore()
    {
        (Simulation sim, EntityId tavern) = WithVeteran();
        GameWorld world = sim.World!;
        EntityId veteran = Assert.Single(world.Tavern.Veterans);
        sim.Enqueue(new DevKillCommand(veteran));
        sim.Step();
        Assert.Empty(world.Tavern.Veterans);
        Assert.False(world.Tavern.IsDefault); // the cooldown is remembered
        Assert.Equal(TavernRules.Cooldown, TavernRules.WhyNotVeteran(sim, tavern));
    }

    [Fact]
    [Trait("Req", "FR-PROG-01")]
    [Trait("Req", "FR-WORLD-07")]
    public void ARumourExploresTheNearestUnknownRuinsOnceADayForGold()
    {
        Simulation sim = Loot.LootTestWorld.NewGame();
        GameWorld world = sim.World!;
        Build(sim, "campfire");
        (int x, int y) = FlatArea(sim, 5, 4);
        EntityId tavern = Fort(sim, "tavern", x + 1, y + 1);
        int ruins = TavernRules.RumouredRuins(sim);
        Assert.True(ruins >= 0, "the test map has no unknown ruins");
        PointOfInterest point = world.Pois.Get(ruins);
        Assert.Equal(PoiKind.Ruins, point.Kind);
        Assert.False(world.Fog.IsExplored(point.X, point.Y));
        world.Treasury = Offers.RumourGold - 1;
        Assert.Equal(TavernRules.NoGold, TavernRules.WhyNotRumour(sim, tavern));

        world.Treasury = Offers.RumourGold + 5;
        sim.Enqueue(new BuyRumourCommand(tavern));
        sim.Step();
        Assert.True(world.Fog.IsExplored(point.X, point.Y));
        Assert.True(world.Fog.IsExplored(point.X + Offers.RumourRevealTiles - 1, point.Y) || point.X + Offers.RumourRevealTiles - 1 >= world.Size);
        Assert.False(world.Pois.IsOpened(ruins)); // the hero still has to go there
        Assert.Equal(5, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.RumourBought && e.Name == "ruins" && e.Reason == $"{point.X},{point.Y}"
            && e.Amount == Offers.RumourGold);
        Assert.NotEqual(ruins, TavernRules.RumouredRuins(sim));

        world.Treasury = 500;
        Assert.Equal(TavernRules.Cooldown, TavernRules.WhyNotRumour(sim, tavern));
        Residents.ResidentTestWorld.StepTo(sim, world.Tavern.LastRumourTick + sim.Calendar.TicksPerDay);
        Assert.Equal(TavernRules.RumouredRuins(sim) >= 0 ? null : TavernRules.NoRuins, TavernRules.WhyNotRumour(sim, tavern));
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Assert.Equal(-1, TavernRules.RumouredRuins(sim));
        Assert.Equal(TavernRules.NoRuins, TavernRules.WhyNotRumour(sim, tavern));
    }

    // The v25 tail block (ADR 0007, 06_plan §1.7): saved right after the hire, while the veteran walks to his barracks, the game goes on tick for
    // tick; a game that never used the tavern writes no block.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void TheTavernBlockIsSavedOnlyWhileUsedAndTheVeteransWalkGoesOnTickForTick()
    {
        (Simulation fresh, _) = JobTestWorld.NewSettlement();
        Assert.DoesNotContain("\"tavern\"", Json(fresh), StringComparison.Ordinal);

        (Simulation sim, _) = WithVeteran();
        Assert.Contains("\"tavern\"", Json(sim), StringComparison.Ordinal);
        Simulation copy = War.SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(sim.World!.Tavern.Veterans, copy.World!.Tavern.Veterans);
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            copy.Step();
            Assert.True(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()) is null, $"Tick {sim.Tick} differs after the load.");
        }

        Assert.Equal(Construction.EraPopulation(sim), Construction.EraPopulation(copy));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ABrokenTavernBlockIsRefused()
    {
        (Simulation sim, _) = WithVeteran();
        string json = Json(sim);
        Assert.Contains("\"rumourTick\": -1", json, StringComparison.Ordinal);
        SaveLoadResult loaded = SaveGame.Read(System.Text.Encoding.UTF8.GetBytes(json.Replace("\"rumourTick\": -1", "\"rumourTick\": 99999999",
            StringComparison.Ordinal)), sim.Content);
        Assert.False(loaded.Succeeded);
        Assert.Equal(SaveErrorKind.InvalidState, loaded.Error!.Kind);
    }

    // A town with a tavern, a barracks and a veteran just hired (he still walks to his barracks).
    private static (Simulation Sim, EntityId Tavern) WithVeteran()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        world.ReachedEra = Id(sim, "town");
        (int x, int y) = FlatArea(sim, 9, 4);
        EntityId tavern = Fort(sim, "tavern", x + 1, y + 1);
        Fort(sim, "barracks", x + 5, y + 1);
        JobTestWorld.Fill(sim, storage, "sword", 1);
        JobTestWorld.Fill(sim, storage, "berries", 100);
        world.Treasury = 180;
        sim.Enqueue(new HireVeteranCommand(tavern));
        sim.Step();
        Assert.Single(world.Tavern.Veterans);
        return (sim, tavern);
    }

    private static string Json(Simulation sim) => System.Text.Encoding.UTF8.GetString(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)));
}
