using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Outposts (P-58, FR-BUILD-10 brought forward as a proposal): a watch post outside the center's territory, anywhere on
/// explored land (no distance limit since 24.10.2026, P-75) and not on another outpost's land, whose own small disc is
/// territory (a mine at a far vein); it is kept while buildings depend on it, its workers park, gather and shelter there
/// and its garrison guards it. The tests shrink the camp and village territory to 6 tiles so that the vein of
/// <see cref="Jobs.MineJobTests.VeinSeed"/> (11 tiles from the start) lies outside it.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class OutpostTests
{
    private const int SmallRadius = 6;

    // Seed and side of the big map of the far outpost test (a 512² map, so that land 300 tiles from the start exists).
    private const ulong FarSeed = 0xA0B05;
    private const int FarSize = 512;

    private static readonly Lazy<ContentCatalog> _content = new(() => Load(text => text));

    private static readonly Lazy<WorldMap> _map = new(() =>
        WorldGenerator.Generate(new WorldGenRequest(Jobs.MineJobTests.VeinSeed, 64, SimTestData.Real.WorldGen)));

    internal static ContentCatalog Content => _content.Value;

    // The real data with a 6-tile camp and village territory, no arrivals; `buildings` edits buildings.json further.
    private static ContentCatalog Load(Func<string, string> buildings)
    {
        ContentLoadResult result = ContentCatalog.Load(Source(buildings));
        return result.Catalog ?? throw new InvalidOperationException(string.Join("\n", result.Errors));
    }

    private static InMemoryContentSource Source(Func<string, string> buildings)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Path switch
            {
                "eras/eras.json" => file.Text.Replace("\"territoryRadius\": 48", $"\"territoryRadius\": {SmallRadius}", StringComparison.Ordinal)
                    .Replace("\"territoryRadius\": 80", $"\"territoryRadius\": {SmallRadius}", StringComparison.Ordinal),
                "buildings/buildings.json" => buildings(file.Text),
                "balance/economy.json" => file.Text
                    .Replace("\"arrivalFreeSlotPoints\": 25", "\"arrivalFreeSlotPoints\": 0", StringComparison.Ordinal)
                    .Replace("\"arrivalFoodPoints\": 25", "\"arrivalFoodPoints\": 0", StringComparison.Ordinal)
                    .Replace("\"arrivalNoRaidPoints\": 20", "\"arrivalNoRaidPoints\": 0", StringComparison.Ordinal)
                    .Replace("\"arrivalEraPoints\": [ 0, 10, 20, 30 ]", "\"arrivalEraPoints\": [ 0, 0, 0, 0 ]", StringComparison.Ordinal),
                _ => file.Text,
            };
            source.Add(file.Path, text);
        }

        return source;
    }

    private static Vein TheVein => Assert.Single(_map.Value.Veins);

    // A settlement of the vein seed (all explored) with a campfire and a storage near the hero, in the village era.
    internal static (Simulation Sim, EntityId Storage) NewSettlement()
    {
        Simulation sim = Simulation.CreateNewGame(Content, new NewGameOptions(Jobs.MineJobTests.VeinSeed, 64, Difficulty.Normal), null, _map.Value);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        Assert.Equal(("village", SmallRadius), (Construction.CurrentEra(sim).Id, Construction.GetTerritory(sim)!.Value.Radius));
        return (sim, storage);
    }

    // The valid outpost place nearest to the vein's centre, at least 3 tiles from it (the vein's own tiles are in the way).
    internal static EntityId PlaceOutpost(Simulation sim)
    {
        GiveCost(sim, "outpost", 1);
        (int x, int y) = FindSpot(sim, "outpost", minDistance: 0, near: (TheVein.X, TheVein.Y));
        return Place(sim, "outpost", x, y, give: false);
    }

    private static EntityId PlaceMine(Simulation sim)
    {
        GiveCost(sim, "mine", 1);
        (int x, int y) = FindSpot(sim, "mine", minDistance: 0, near: (TheVein.X, TheVein.Y));
        return Place(sim, "mine", x, y, give: false);
    }

    // A settlement with a built outpost and a built mine on the vein.
    internal static (Simulation Sim, EntityId Storage, EntityId Outpost, EntityId Mine) NewOutpostMine()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId outpost = PlaceOutpost(sim);
        StepUntilActive(sim, outpost);
        EntityId mine = PlaceMine(sim);
        StepUntilActive(sim, mine);
        return (sim, storage, outpost, mine);
    }

    internal static int DistanceToFootprint(Simulation sim, EntityId building, EntityId resident)
    {
        Position at = sim.Positions.Get(resident);
        (int nx, int ny) = Storages.NearestTile(sim.Content, sim.World!.Buildings.Get(building), at.TileX, at.TileY);
        return AgentMovement.Distance(at.TileX, at.TileY, nx, ny);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-06")]
    [Trait("Req", "FR-BUILD-10")]
    public void AMineAtAFarVeinNeedsAnOutpostNextToIt()
    {
        (Simulation sim, _) = NewSettlement();
        GiveCost(sim, "mine", 1);

        // Without an outpost no place on the vein is inside the territory.
        Territory territory = Construction.GetTerritory(sim)!.Value;
        Assert.False(territory.Contains(TheVein.X, TheVein.Y));
        PlacementResult refused = PlacementResult.Valid;
        for (int y = TheVein.Y - TheVein.Radius - 1; y <= TheVein.Y + TheVein.Radius; y++)
        {
            for (int x = TheVein.X - TheVein.Radius - 1; x <= TheVein.X + TheVein.Radius; x++)
            {
                PlacementResult result = Construction.CheckPlacement(sim, "mine", x, y, 0);
                Assert.False(result.IsOk);
                if (Mines.HasVein(sim.World!, x, y, 2, 2) && result.Reason == BuildResult.OutsideTerritory)
                {
                    refused = result;
                }
            }
        }

        Assert.Equal(BuildResult.OutsideTerritory, refused.Reason);

        // An outpost next to the vein: its disc is territory from the moment it is placed, the mine stands.
        EntityId outpost = PlaceOutpost(sim);
        Assert.Equal(BuildingState.Constructing, BuildingOf(sim, outpost).State);
        OutpostZone zone = Assert.Single(Outposts.Zones(sim));
        Assert.Equal((outpost, 14, (Territory?)null), (zone.Entity, zone.Now.Radius, zone.Target));
        Assert.True(Construction.IsInTerritory(sim, zone.Now.CenterX, zone.Now.CenterY, 1, 1));
        Assert.Equal(outpost, Outposts.At(sim, zone.Now.CenterX, zone.Now.CenterY));
        EntityId mine = PlaceMine(sim);
        StepUntilActive(sim, mine);
        StepUntilActive(sim, outpost);

        // An outpost is a storage of 10 stacks (27.10.2026; 6 before) with a garrison of three guards or archers (two guards before).
        Building built = BuildingOf(sim, outpost);
        BuildingDef def = Construction.DefOf(sim.Content, built);
        Assert.True(Construction.IsStorage(def));
        Assert.Equal(10, sim.World!.Inventories.Get(outpost).Backpack.Count);
        Assert.True(WorkCrews.TryGetGarrison(sim.Content, built, out DefId guard, out int slots));
        Assert.Equal(("guard", 3), (sim.Content.Get<ProfessionDef>(guard).Id, slots));
        Assert.Equal(["guard", "archer"], Construction.LevelOf(sim.Content, built).Garrison!.Professions);
        Assert.Equal(["guard", "archer"], JobBoard.RolesOf(sim, outpost).Select(r => r.Profession));
        Assert.True(JobBoard.IsPostGarrison(sim, outpost));
        Assert.Equal(("defense", true), (def.Category, def.OutsideTerritory));
        Assert.True(SimTestData.Real.TryGet("outpost", out BuildingDef shipped));
        Assert.Equal(14, shipped.Levels[0].TerritoryRadius);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    public void AnOutpostStandsAnyDistanceFromTheCenter()
    {
        // 24.10.2026 (P-75): no reach. On a 512² map an outpost goes up about 300 tiles from the campfire.
        Simulation sim = Simulation.CreateNewGame(Content, new NewGameOptions(FarSeed, FarSize, Difficulty.Normal));
        Build(sim, "campfire");
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        GiveCost(sim, "outpost", 1);
        GiveCost(sim, "outpost", 1);

        // Unexplored land is still refused; explored land far away is not.
        (int fx, int fy) = FindTile(sim, (x, y) => Far(territory, x, y) && Construction.CheckPlacement(sim, "outpost", x, y, 0).Reason == BuildResult.NotExplored);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        (int x, int y) = FindTile(sim, (x, y) => Far(territory, x, y) && Construction.CheckPlacement(sim, "outpost", x, y, 0).IsOk);
        Assert.True(Far(territory, fx, fy));
        EntityId outpost = Place(sim, "outpost", x, y, give: false);
        Assert.Equal(outpost, Assert.Single(Outposts.Zones(sim)).Entity);
        Assert.True(Construction.IsInTerritory(sim, x, y, 2, 2));

        // The far outpost never holds the center back: the campfire moves freely.
        EntityId center = Construction.FindCenter(sim);
        (int cx, int cy) = FindSpot(sim, "campfire", minDistance: 3, near: (territory.CenterX, territory.CenterY), moving: center);
        Assert.Equal(BuildResult.Ok, Order(sim, new MoveBuildingCommand(center, cx, cy)).Result);

        static bool Far(Territory t, int x, int y)
        {
            long dx = x - t.CenterX;
            long dy = y - t.CenterY;
            return (dx * dx) + (dy * dy) >= 290L * 290L;
        }
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    public void AnOutpostStandsOnExploredLandAndNotOnAnotherOutpost()
    {
        (Simulation sim, _) = NewSettlement();
        GiveCost(sim, "outpost", 1);
        GiveCost(sim, "outpost", 1);
        Territory territory = Construction.GetTerritory(sim)!.Value;

        // No reach (24.10.2026, P-75): no place of the map is refused for its distance from the center.
        for (int y = 0; y < sim.World!.Size; y++)
        {
            for (int x = 0; x < sim.World.Size; x++)
            {
                Assert.NotEqual(BuildResult.TooFarFromCenter, Construction.CheckPlacement(sim, "outpost", x, y, 0).Reason);
            }
        }

        Assert.Equal("too_far_from_center", Construction.NameOf(BuildResult.TooFarFromCenter)); // retired, the name stays

        // Inside the territory is allowed, and so is a place outside it.
        Assert.True(Construction.CheckPlacement(sim, "outpost", FindSpot(sim, "outpost", near: (territory.CenterX, territory.CenterY)).X,
            FindSpot(sim, "outpost", near: (territory.CenterX, territory.CenterY)).Y, 0).IsOk);
        EntityId outpost = PlaceOutpost(sim);
        UnlockEraOf(sim, "outpost"); // wave 3: the village allows one outpost, the town a second

        // Not with the middle tile on its land; next to its rim (middle outside the disc) again allowed.
        OutpostZone zone = Assert.Single(Outposts.Zones(sim));
        (int ix, int iy) = FindTile(sim, (x, y) => zone.Now.Contains(x, y) && Construction.CheckPlacement(sim, "outpost", x, y, 0).Reason == BuildResult.InsideOutpost);
        Assert.Equal(new PlacementResult(BuildResult.InsideOutpost, ix, iy), Construction.CheckPlacement(sim, "outpost", ix, iy, 0));
        Assert.Equal("inside_outpost", Construction.NameOf(BuildResult.InsideOutpost));
        (int ox, int oy) = FindTile(sim, (x, y) => !zone.Now.Contains(x, y) && Construction.CheckPlacement(sim, "outpost", x, y, 0).IsOk);
        Assert.False(zone.Now.Contains(ox, oy));
        Assert.Equal(BuildResult.InsideOutpost, Order(sim, new PlaceBuildingCommand("outpost", ix, iy)).Result);
        Assert.NotEqual(EntityId.None, outpost);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-BUILD-12")]
    public void AnOutpostIsKeptWhileABuildingDependsOnIt()
    {
        (Simulation sim, EntityId storage) = NewSettlement();
        EntityId outpost = PlaceOutpost(sim);
        EntityId mine = PlaceMine(sim);

        // Under construction it cannot be cancelled: the mine stands on its land.
        Assert.Equal(BuildResult.BuildingsOutsideTerritory, Order(sim, new CancelBuildingCommand(outpost)).Result);
        StepUntilActive(sim, outpost);
        StepUntilActive(sim, mine);

        // Built, it is neither demolished nor moved away from the mine.
        Assert.Equal(BuildResult.BuildingsOutsideTerritory, Construction.CheckDemolish(sim, outpost));
        Assert.Equal(BuildResult.BuildingsOutsideTerritory, Order(sim, new DemolishBuildingCommand(outpost)).Result);
        (int awayX, int awayY) = FindTile(sim, (x, y) => Construction.CheckPlacement(sim, "outpost", x, y, 0, outpost).Reason == BuildResult.BuildingsOutsideTerritory);
        Building m = BuildingOf(sim, mine);
        Assert.Equal(new PlacementResult(BuildResult.BuildingsOutsideTerritory, m.X, m.Y), Construction.CheckPlacement(sim, "outpost", awayX, awayY, 0, outpost));
        Assert.Equal((m.X, m.Y), Outposts.FirstDependent(sim, outpost));

        // A small move that keeps the mine on its land is fine.
        Building o = BuildingOf(sim, outpost);
        (int nearX, int nearY) = FindSpot(sim, "outpost", minDistance: 1, near: (o.X, o.Y), moving: outpost);
        Assert.Equal(BuildResult.Ok, Order(sim, new MoveBuildingCommand(outpost, nearX, nearY)).Result);
        Assert.NotNull(Assert.Single(Outposts.Zones(sim)).Target);
        StepUntilActive(sim, outpost);

        // Without the mine it goes.
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(mine)).Result);
        Assert.Null(Outposts.FirstDependent(sim, outpost));
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(outpost)).Result);
        Assert.Empty(Outposts.Zones(sim));
        Assert.True(sim.World!.Buildings.Has(storage));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-06")]
    [Trait("Req", "FR-BUILD-10")]
    public void MovingTheCenterKeepsTheBuildingsOnAnOutpostAndNeverRefusesForTheOutpost()
    {
        (Simulation sim, _, EntityId outpost, EntityId mine) = NewOutpostMine();
        EntityId center = Construction.FindCenter(sim);
        Territory territory = Construction.GetTerritory(sim)!.Value;
        Building m = BuildingOf(sim, mine);

        // The mine is outside the territory at any new place of the campfire, but on the outpost's land: no refusal for it.
        (int cx, int cy) = FindSpot(sim, "campfire", minDistance: 1, near: (territory.CenterX, territory.CenterY), moving: center);
        Assert.False(new Territory(cx, cy, SmallRadius).ContainsArea(m.X, m.Y, 2, 2));
        Assert.Equal(BuildResult.Ok, Order(sim, new MoveBuildingCommand(center, cx, cy)).Result);
        Assert.True(Construction.IsInTerritory(sim, m.X, m.Y, 2, 2));
        StepUntilActive(sim, center);

        // The outpost itself never keeps the center from a place (no reach since 24.10.2026, P-75): a refusal names
        // another building that would leave every territory.
        Building o = BuildingOf(sim, outpost);
        for (int y = 0; y < sim.World!.Size; y++)
        {
            for (int x = 0; x < sim.World.Size; x++)
            {
                PlacementResult result = Construction.CheckPlacement(sim, "campfire", x, y, 0, center);
                Assert.False(result.Reason == BuildResult.BuildingsOutsideTerritory && (result.TileX, result.TileY) == (o.X, o.Y), $"campfire at {x},{y}");
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-ECO-02")]
    public void TheOutpostMinerDeliversToTheOutpostParksThereAndSheltersThere()
    {
        (Simulation sim, _, EntityId outpost, EntityId mine) = NewOutpostMine();
        GameWorld world = sim.World!;
        EntityId miner = Jobs.MineJobTests.SpawnMiner(sim);

        // It walks out, mines and hands the ore in at the outpost's stock, the storage nearest to the mine.
        Jobs.JobTestWorld.StepUntil(sim, () => Jobs.JobTestWorld.Stored(sim, outpost, "ore") > 0, 20_000);
        Assert.Equal(outpost, Outposts.HomeOf(sim, world, miner, out Territory disc));
        Assert.Equal(14, disc.Radius);

        // Idle, it parks next to the outpost, not at the center.
        sim.Enqueue(new SetWorkPriorityCommand(miner, JobKinds.NameOf(JobKind.Mine), 0));
        Jobs.JobTestWorld.StepUntil(sim, () => Jobs.JobTestWorld.JobOf(sim, miner).Kind == JobKind.None && !world.Movers.Get(miner).IsMoving
            && Jobs.JobTestWorld.JobOf(sim, miner).CarryCount == 0, 5000);
        sim.Step(50);
        Jobs.JobTestWorld.StepUntil(sim, () => !world.Movers.Get(miner).IsMoving, 2000);
        Assert.True(DistanceToFootprint(sim, outpost, miner) <= 2, $"parks {DistanceToFootprint(sim, outpost, miner)} tiles from the outpost");

        // The alarm shelters it in the outpost, the nearest shelter.
        sim.Enqueue(new SetWorkPriorityCommand(miner, JobKinds.NameOf(JobKind.Mine), 1));
        Jobs.JobTestWorld.StepUntil(sim, () => Jobs.JobTestWorld.JobOf(sim, miner).Kind == JobKind.Mine, 2000);
        sim.Enqueue(new SetAlarmCommand(true));
        Jobs.JobTestWorld.StepUntil(sim, () => world.Residents.Get(miner).State == ResidentState.Sheltered, 3000);
        Assert.True(DistanceToFootprint(sim, outpost, miner) <= 1);
        Assert.True(DistanceToFootprint(sim, Construction.FindCenter(sim), miner) > 1);
        Assert.True(world.Buildings.Has(mine));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-NPC-09")]
    public void AnOutpostGuardBelongsToItAndHoldsItsPostInTheAlarm()
    {
        (Simulation sim, _, EntityId outpost, _) = NewOutpostMine();
        GameWorld world = sim.World!;
        EntityId farmer = Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.Equal(EntityId.None, Outposts.HomeOf(sim, world, farmer, out _));

        // 27.10.2026: an outpost is a post, "+" takes no resident, only a soldier of a barracks (or a free one); the soldier
        // keeps its place in the barracks. Wave 4 (SIM-009): by choice a resident is hired into it through a barracks with room,
        // and there is none yet.
        Assert.Equal(BuildResult.NoSoldier, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        Assert.Equal(BuildResult.NoBarracksPlace, Order(sim, new RecruitSoldierCommand(outpost, farmer, "guard")).Result);
        EntityId barracks = Build(sim, "barracks");
        War.CombatTestWorld.Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, Order(sim, new RecruitSoldierCommand(barracks, farmer, "guard")).Result);
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(outpost, 1)).Result);
        Assert.Equal([farmer], WorkCrews.Of(world, outpost));
        Assert.Empty(WorkCrews.Of(world, barracks));
        Assert.Equal((barracks, 1), (world.Residents.Get(farmer).HomeBarracks, JobBoard.GarrisonCount(sim, barracks)));
        Assert.Equal("guard", sim.Content.Get<ProfessionDef>(world.Residents.Get(farmer).Profession).Id);
        Assert.Equal(outpost, Outposts.HomeOf(sim, world, farmer, out _));

        // Idle in peace, it walks out and parks next to its outpost.
        Jobs.JobTestWorld.StepUntil(sim, () => DistanceToFootprint(sim, outpost, farmer) <= 2 && !world.Movers.Get(farmer).IsMoving, 5000);

        // In the alarm it holds a post next to the outpost, not at the center.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(2);
        Assert.Equal(ResidentState.Defending, world.Residents.Get(farmer).State);
        Assert.True(world.CombatOrders.TryGet(farmer, out CombatOrder order));
        Assert.Equal((CombatOrderKind.Hold, CombatStance.Defend), (order.Kind, order.Stance));
        (int px, int py) = (order.Tile % world.Size, order.Tile / world.Size);
        (int nx, int ny) = Storages.NearestTile(sim.Content, world.Buildings.Get(outpost), px, py);
        Assert.Equal(1, AgentMovement.Distance(px, py, nx, ny));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    [Trait("Req", "FR-SAVE-04")]
    public void AnOutpostSettlementSavesAndLoadsWithItsTerritory()
    {
        (Simulation sim, _, EntityId outpost, _) = NewOutpostMine();
        Jobs.JobTestWorld.Fill(sim, outpost, "ore", 3);
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(Outposts.Zones(sim), Outposts.Zones(copy));
        Assert.Equal(3, Jobs.JobTestWorld.Stored(copy, outpost, "ore"));
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-10")]
    public void TheCatalogChecksTheOutpostData()
    {
        static IReadOnlyList<ContentError> Errors(Func<string, string> edit) => ContentCatalog.Load(Source(edit)).Errors;

        Assert.Empty(Errors(text => text));
        Assert.Contains(Errors(text => text.Replace("\"id\": \"outpost\",\n      \"category\": \"defense\",\n      \"footprint\": {\n        \"width\": 2,\n        \"height\": 2\n      },\n      \"outsideTerritory\": true,",
                "\"id\": \"outpost\",\n      \"category\": \"defense\",\n      \"footprint\": {\n        \"width\": 2,\n        \"height\": 2\n      },\n      \"outsideTerritory\": false,", StringComparison.Ordinal)),
            e => e.Message.Contains("must set outsideTerritory", StringComparison.Ordinal));
        Assert.NotEmpty(Errors(text => text.Replace("\"id\": \"outpost\",", "\"id\": \"outpost\", \"maxCenterDistance\": 120,", StringComparison.Ordinal))); // retired field
        Assert.Contains(Errors(text => text.Replace("\"territoryRadius\": 14", "\"territoryRadius\": 14 }, { \"cost\": [], \"buildTicks\": 1, \"moveTicks\": 1, \"requirements\": [], \"storage\": 6, \"territoryRadius\": 10", StringComparison.Ordinal)),
            e => e.Message.Contains("never shrink", StringComparison.Ordinal));
        Assert.Contains(Errors(text => text
                .Replace("\"era\": \"camp\"\n", "\"era\": \"camp\", \"territoryRadius\": 4\n", StringComparison.Ordinal)),
            e => e.Message.Contains("must not be a settlement center", StringComparison.Ordinal));
    }
}
