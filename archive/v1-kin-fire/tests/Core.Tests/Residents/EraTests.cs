using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Residents;

/// <summary>
/// Population and era (FR-BUILD-13, FR-TECH-03, P-14, GDD §6 "gate = population + key building"): the population
/// counts every resident, newcomers on their way included; the era is the population's era capped by the era the
/// center opens (campfire: camp; town hall I, II, III: village, town, fortress); the era and the territory never fall
/// back, also across a save. The town hall replaces the campfire and needs the population of the era it opens.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class EraTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-NPC-01")]
    public void FourResidentsAndATownHallMakeAVillageWhoseTerritoryNeverShrinks()
    {
        Simulation sim = NewLargeGame();
        Settle(sim, houses: 1);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Assert.Equal(("camp", 48), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius));
        (int campX, int campY) = CenterTile(sim);

        // A spot inside the village territory but outside the camp one.
        GiveCost(sim, "house", 1);
        (int x, int y) = FindTile(sim, (tx, ty) => Construction.CheckPlacement(sim, "house", tx, ty, 0).Reason == BuildResult.OutsideTerritory
            && new Territory(Construction.GetTerritory(sim)!.Value.CenterX, Construction.GetTerritory(sim)!.Value.CenterY, 80).ContainsArea(tx, ty, 2, 2)
            && WouldFitInVillage(sim, tx, ty));

        // The town hall needs four residents.
        GiveCost(sim, "town_hall", 1);
        EntityId[] residents = [Spawn(sim), Spawn(sim), Spawn(sim)];
        Assert.Equal(new RequirementDef("population", "village"), Construction.FirstUnmetRequirement(sim, sim.Content.Get<BuildingDef>(Id(sim, "town_hall")).Levels[0]));
        residents = [.. residents, Spawn(sim)];
        (int hallX, int hallY) = FindSpot(sim, "town_hall", minDistance: 3, near: (campX, campY));

        // Four residents with a campfire stay a camp: the center caps the era.
        Assert.Equal(4, Construction.SettlementPopulation(sim));
        Assert.Equal(("camp", 48), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius));
        Assert.Equal("camp", sim.Content.Get(sim.World!.ReachedEra).Id);
        Assert.Equal(BuildResult.OutsideTerritory, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);

        // The town hall replaces the campfire at once (refund to the storages); the camp lasts while it is being built.
        EntityId hall = Place(sim, "town_hall", hallX, hallY, give: false);
        Assert.Equal(hall, Construction.FindCenter(sim));
        Assert.DoesNotContain(sim.World.Buildings.Values.ToArray(), b => Construction.DefOf(sim.Content, b).Id == "campfire");
        Assert.Contains(sim.World.Tiles.GetOccupant(campX, campY), new[] { EntityId.None, hall });
        Assert.Equal("camp", Construction.CurrentEra(sim).Id);
        StepUntilActive(sim, hall);

        Assert.Equal(("village", 80), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius));
        Assert.Equal("village", sim.Content.Get(sim.World.ReachedEra).Id);
        EntityId outer = Place(sim, "house", x, y, give: false);

        // Every resident is gone: the population is 0, the era and the territory stay, the outer house stays inside.
        foreach (EntityId resident in residents)
        {
            sim.Enqueue(new DestroyEntityCommand(resident));
        }

        sim.Step();
        Assert.Equal(0, Construction.SettlementPopulation(sim));
        Assert.Equal(("village", 80), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius));
        Building building = BuildingOf(sim, outer);
        Assert.True(Construction.GetTerritory(sim)!.Value.ContainsArea(building.X, building.Y, 2, 2));

        // The reached era survives a save; a fresh settlement starts in the first era.
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), SimTestData.Real);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal("village", Construction.CurrentEra(loaded.Simulation!).Id);
        Assert.Equal("camp", Construction.CurrentEra(NewResidentGame()).Id);
    }

    // The tiles of a 2×2 house at (x, y) are free land of one height (everything but the territory is fine).
    private static bool WouldFitInVillage(Simulation sim, int x, int y)
    {
        GameWorld world = sim.World!;
        int height = world.Map.Terrain.GetHeight(x, y);
        for (int ty = y; ty < y + 2; ty++)
        {
            for (int tx = x; tx < x + 2; tx++)
            {
                if (!world.Map.Terrain.Contains(tx, ty) || world.Map.Terrain.IsWater(tx, ty) || world.Map.Terrain.IsRiver(tx, ty)
                    || world.Map.Terrain.GetHeight(tx, ty) != height || world.Tiles.GetEffectiveResource(tx, ty) != Core.WorldGen.ResourceKind.None
                    || world.Tiles.IsOccupied(tx, ty))
                {
                    return false;
                }
            }
        }

        return true;
    }

    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    [Trait("Req", "FR-TECH-03")]
    public void TheReachedEraIsTheHigherOfTheSavedOneAndTheGatedOne()
    {
        Simulation sim = NewResidentGame();
        Settle(sim, houses: 0);
        sim.World!.ReachedEra = Id(sim, "town");
        Assert.Equal("town", Construction.CurrentEra(sim).Id);

        sim.World.ReachedEra = Id(sim, "camp");
        for (int i = 0; i < 4; i++)
        {
            sim.Enqueue(new SpawnResidentCommand());
        }

        sim.Step();
        Assert.Equal("village", Construction.EraFor(sim.Content, Construction.SettlementPopulation(sim)).Id); // the population's era
        Assert.Equal("camp", Construction.CenterEra(sim).Id); // capped by the campfire
        Assert.Equal("camp", Construction.CurrentEra(sim).Id);
        Assert.Equal("camp", sim.Content.Get(sim.World.ReachedEra).Id);
        Assert.Equal(0, Construction.SettlementPopulation(new Simulation(1, SimTestData.Real)));
        Assert.Equal("camp", Construction.CurrentEra(new Simulation(1, SimTestData.Real)).Id);
        Assert.Equal("camp", Construction.CenterEra(NewResidentGame()).Id); // no center at all
    }

    /// <summary>
    /// The chain "era N → open X → the upgrade needs Y" (FR-TECH-03, FR-BUILD-09): in the village the town hall II needs
    /// the town's 16 residents, then boards and blocks; while it is being upgraded the village lasts, when it is done the
    /// town opens the storage III and the territory of 128; the town hall III waits for the fortress' 40 residents.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-BUILD-09")]
    public void TheTownHallUpgradeNeedsTheTownsPopulationThenBoardsAndBlocksAndOpensTheTown()
    {
        Simulation sim = NewLargeGame();
        Settle(sim, houses: 0);
        EntityId storage = Build(sim, "storage");
        for (int i = 0; i < 4; i++)
        {
            Spawn(sim);
        }

        EntityId hall = Build(sim, "town_hall", minDistance: 4);
        Assert.Equal("village", Construction.CurrentEra(sim).Id);
        Assert.Equal(1, FoodSupply.CenterLevel(sim));

        // Village: the storage II and the stonecutter II open; the storage III and the town hall II do not yet.
        GiveCost(sim, "storage", 2);
        Assert.Equal(BuildResult.Ok, Order(sim, new UpgradeBuildingCommand(storage)).Result);
        StepUntilActive(sim, storage);
        Assert.Equal(BuildResult.RequirementNotMet, Construction.CheckUpgrade(sim, storage));
        Assert.Equal(new RequirementDef("era", "town"), Construction.FirstUnmetRequirement(sim, sim.Content.Get<BuildingDef>(Id(sim, "storage")).Levels[2]));
        Assert.Equal(BuildResult.RequirementNotMet, Construction.CheckUpgrade(sim, hall));
        Assert.Equal(new RequirementDef("population", "town"), Construction.FirstUnmetRequirement(sim, sim.Content.Get<BuildingDef>(Id(sim, "town_hall")).Levels[1]));

        // Sixteen residents: the population requirement holds, the boards and blocks are still missing.
        while (Construction.SettlementPopulation(sim) < 16)
        {
            Spawn(sim);
        }

        Assert.Equal("village", Construction.CurrentEra(sim).Id); // the town hall I still caps the era
        Assert.Equal(BuildResult.RequirementNotMet, Construction.CheckUpgrade(sim, storage));

        // Step 1 of the concept rework (Р4, A1-12): no fame gate — a chief below level 4 (the gate of wave 5a) upgrades the town
        // hall once the boards, blocks and gold are there.
        BuildingLevelDef second = sim.Content.Get<BuildingDef>(Id(sim, "town_hall")).Levels[1];

        // Step 3a, wave 3а.3 (A1-09, P-222): instead, the town's prosperity — houses for everyone, food in store, a well.
        Assert.Equal(Construction.ProsperityRequirement, Construction.FirstUnmetRequirement(sim, second)?.Kind);
        Core.Tests.Economy.ProsperityTests.LiftForTheTownHall(sim, storage, Core.Economy.Prosperity.RequiredBy(second));
        Assert.Null(Construction.FirstUnmetRequirement(sim, second));
        Assert.True(Core.Heroes.ChiefRules.Level(sim) < 4);
        Assert.Equal(BuildResult.NotEnoughMaterials, Construction.CheckUpgrade(sim, hall));
        Give(sim, "lumber", 60); // wave 3 (К14): 60 boards
        Give(sim, "stone_block", 20);
        Assert.Equal(BuildResult.NotEnoughMaterials, Construction.CheckUpgrade(sim, hall)); // wave 3 (К13): and 200 gold
        Give(sim, "gold", 200 - sim.World!.Treasury);
        Assert.Equal(BuildResult.Ok, Construction.CheckUpgrade(sim, hall));
        Assert.Equal(BuildResult.Ok, Order(sim, new UpgradeBuildingCommand(hall)).Result);
        Assert.Equal(("village", 80), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius)); // while upgrading
        StepUntilActive(sim, hall);

        Assert.Equal(("town", 128), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius));
        Assert.Equal("town", sim.Content.Get(sim.World!.ReachedEra).Id);
        Assert.Equal(2, FoodSupply.CenterLevel(sim));
        Assert.Equal(BuildResult.NotEnoughMaterials, Construction.CheckUpgrade(sim, storage));
        GiveCost(sim, "storage", 3);
        Assert.Equal(BuildResult.Ok, Construction.CheckUpgrade(sim, storage));
        Assert.Equal(new RequirementDef("population", "fortress"), Construction.FirstUnmetRequirement(sim, sim.Content.Get<BuildingDef>(Id(sim, "town_hall")).Levels[2]));
        Assert.Equal(BuildResult.RequirementNotMet, Construction.CheckUpgrade(sim, hall));
    }

    [Fact]
    [Trait("Req", "FR-TECH-03")]
    [Trait("Req", "FR-BUILD-01")]
    public void OnlyAFinishedCampfireIsReplacedAndTheOtherBuildingsStayInTheTerritory()
    {
        Simulation sim = NewLargeGame();
        GiveCost(sim, "campfire", 1);
        (int fx, int fy) = FindSpot(sim, "campfire");
        EntityId campfire = Place(sim, "campfire", fx, fy, give: false);
        for (int i = 0; i < 4; i++)
        {
            Spawn(sim);
        }

        // A campfire under construction is not replaced.
        GiveCost(sim, "town_hall", 1);
        Assert.Equal(EntityId.None, Construction.ReplacedCenter(sim, sim.Content.Get<BuildingDef>(Id(sim, "town_hall"))));
        Assert.Equal(BuildResult.CenterExists, Construction.CheckPlacement(sim, "town_hall", fx + 4, fy, 0).Reason);
        StepUntilActive(sim, campfire);
        Assert.Equal(campfire, Construction.ReplacedCenter(sim, sim.Content.Get<BuildingDef>(Id(sim, "town_hall"))));
        Assert.Equal(EntityId.None, Construction.ReplacedCenter(sim, sim.Content.Get<BuildingDef>(Id(sim, "campfire"))));

        // A house at the edge of the camp territory: a town hall on the far side would leave it outside.
        Building fire = BuildingOf(sim, campfire);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        GiveCost(sim, "house", 1);
        (int hx, int hy) = FindTile(sim, (tx, ty) => tx >= fire.X + 30 && Math.Abs(ty - fire.Y) < 5 && Construction.CheckPlacement(sim, "house", tx, ty, 0).IsOk);
        Place(sim, "house", hx, hy, give: false);
        (int farX, int farY) = FindTile(sim, (tx, ty) => tx <= fire.X - 25 && Math.Abs(ty - fire.Y) < 10
            && Construction.CheckPlacement(sim, "town_hall", tx, ty, 0).Reason == BuildResult.BuildingsOutsideTerritory);
        Assert.Equal(BuildResult.BuildingsOutsideTerritory, Order(sim, new PlaceBuildingCommand("town_hall", farX, farY)).Result);

        // The hero steps aside (it placed the campfire next to itself).
        (int awayX, int awayY) = Heroes.HeroTestWorld.StraightTarget(sim, 6);
        sim.Enqueue(new MoveHeroCommand(awayX, awayY));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => !Heroes.HeroTestWorld.MoverOf(sim).IsMoving);

        // Over the campfire (where no resident waits): its tile is free for the new footprint, the campfire's refund
        // (75 % of 5 wood) comes back.
        (int X, int Y)[] over = [.. Enumerable.Range(0, 9).Select(i => (fire.X - (i % 3), fire.Y - (i / 3)))
            .Where(p => Construction.CheckPlacement(sim, "town_hall", p.Item1, p.Item2, 0).IsOk)];
        Assert.True(over.Length > 0, string.Join("; ", Enumerable.Range(0, 9).Select(i => Construction.CheckPlacement(sim, "town_hall", fire.X - (i % 3), fire.Y - (i / 3), 0).ToString())));
        int wood = Count(sim, "wood");
        EntityId hall = Place(sim, "town_hall", over[0].X, over[0].Y, give: false);
        Assert.Equal(hall, sim.World!.Tiles.GetOccupant(fire.X, fire.Y));
        Assert.False(sim.World.Buildings.Has(campfire));
        Assert.Equal(wood - 40 + 3, Count(sim, "wood"));

        // A second town hall replaces nothing, and the one being built cannot be cancelled while buildings stand around it.
        GiveCost(sim, "town_hall", 1);
        Assert.Equal(BuildResult.CenterExists, Construction.CheckPlacement(sim, "town_hall", fire.X + 6, fire.Y + 6, 0).Reason);
        Assert.Equal(BuildResult.CenterInUse, Order(sim, new CancelBuildingCommand(hall)).Result);
    }

    private static DefId Id(Simulation sim, string id)
    {
        Assert.True(sim.Content.TryGetId(id, out DefId def));
        return def;
    }
}
