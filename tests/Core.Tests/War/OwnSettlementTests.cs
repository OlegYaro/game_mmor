using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Since slice C6 buildings of faction camps stand on the same map as the player's (ADR 0014 risk 4): the player's
/// residents never work in them, never live in them, never carry to or from them, and the player never builds on a camp's
/// site or orders its buildings about.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class OwnSettlementTests
{
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-NPC-06")]
    public void ResidentsTakeNoWorkInAFactionsBuilding()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        EntityId field = Build(sim, "field");
        Hand(sim, field, camp);

        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        sim.Step(300);
        Assert.NotEqual(field, JobTestWorld.JobOf(sim, farmer).Building);
        Assert.NotEqual(JobKind.Farm, JobTestWorld.JobOf(sim, farmer).Kind);

        // assign_worker refuses the camp's building; once it is the player's again the farmer works it.
        BuildingEvent assign = Order(sim, new AssignWorkerCommand(field, 1));
        Assert.Equal(BuildResult.ForeignTerritory, assign.Result);
        Hand(sim, field, Building.PlayerSettlement);

        // Meanwhile it picked berries (food short); a load of ten takes a third of a day since wave 3 (ECO-018), then it farms.
        JobTestWorld.StepUntil(sim, () => JobTestWorld.JobOf(sim, farmer).Kind == JobKind.Farm, 4000);
        Assert.Equal(field, JobTestWorld.JobOf(sim, farmer).Building);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-NPC-03")]
    public void ResidentsDoNotMoveIntoAFactionsHouse()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        EntityId house = Build(sim, "house");
        Hand(sim, house, camp);
        EntityId farmer = JobTestWorld.Spawn(sim, "farmer");
        sim.Step(300);

        Assert.Equal(EntityId.None, sim.World!.Residents.Get(farmer).Home);
        Assert.Equal(0, Housing.FreePlaces(sim, house));
        Assert.Equal(0, Housing.TotalFreePlaces(sim));
        Assert.Equal(EntityId.None, Housing.FindHome(sim, 0, 0));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-ECO-01")]
    public void NothingIsCarriedToOrFromAFactionsStorage()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        EntityId foreign = Build(sim, "storage");
        JobTestWorld.Fill(sim, foreign, "wood", 50);
        Hand(sim, foreign, camp);
        DefId wood = JobTestWorld.Item(sim, "wood");
        (int x, int y) = Storages.NearestTile(sim.Content, sim.World!.Buildings.Get(foreign), 0, 0);

        Assert.Equal(storage, Storages.FindNearest(sim, x, y, wood, EntityId.None, out _));
        Assert.Equal(EntityId.None, Storages.FindNearestHolding(sim, x, y, wood, EntityId.None, out _));
        Assert.Equal(0, Storages.AvailableFrom(sim, foreign, wood));
        Assert.False(Storages.Accepts(sim, foreign, wood));
        Assert.Equal(0, Construction.CountAvailable(sim, wood) - Buildings.BuildingTestWorld.BackpackCount(sim, "wood"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-BUILD-01")]
    public void ThePlayerNeitherBuildsOnACampsSiteNorOrdersItsBuildings()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        GiveCost(sim, "house", 1);
        (int x, int y) = FindSpot(sim, "house");
        Assert.True(Construction.CheckPlacement(sim, "house", x, y, 0).IsOk);

        // A camp's site there: foreign land.
        List<SettlementRecord> settlements = sim.World!.Factions.SettlementsList;
        int i = settlements.FindIndex(s => s.Id == camp);
        settlements[i] = settlements[i] with { X = x + 3, Y = y };
        Assert.True(Construction.IsForeignSite(sim, x, y));
        Assert.Equal(BuildResult.ForeignTerritory, Construction.CheckPlacement(sim, "house", x, y, 0).Reason);

        // A destroyed camp's site is free again.
        settlements[i] = settlements[i] with { State = SettlementState.Destroyed };
        Assert.False(Construction.IsForeignSite(sim, x, y));
        settlements[i] = settlements[i] with { State = SettlementState.Strategic, X = sim.World.Size - 3, Y = sim.World.Size - 3 };

        // The camp's buildings take no orders.
        EntityId hut = Build(sim, "house");
        Hand(sim, hut, camp);
        Assert.Equal(BuildResult.ForeignTerritory, Order(sim, new DemolishBuildingCommand(hut)).Result);
        Assert.Equal(BuildResult.ForeignTerritory, Order(sim, new UpgradeBuildingCommand(hut)).Result);
        Assert.True(sim.World.Buildings.Has(hut));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ChecksRefuseAForeignBuildingAndAcceptTheOwn()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        EntityId hut = Build(sim, "house");
        GiveCost(sim, "house", 1);

        // The own building passes the foreign-territory gate (whatever else the checks answer).
        Assert.NotEqual(BuildResult.ForeignTerritory, Construction.CheckUpgrade(sim, hut));
        Assert.NotEqual(BuildResult.ForeignTerritory, Construction.CheckDemolish(sim, hut));
        (int x, int y) = FindSpot(sim, "house");
        Assert.NotEqual(BuildResult.ForeignTerritory, Construction.CheckPlacement(sim, "house", x, y, 0, hut).Reason);

        Hand(sim, hut, camp);
        Assert.Equal(BuildResult.ForeignTerritory, Construction.CheckUpgrade(sim, hut));
        Assert.Equal(BuildResult.ForeignTerritory, Construction.CheckDemolish(sim, hut));
        Assert.Equal(BuildResult.ForeignTerritory, Construction.CheckPlacement(sim, "house", x, y, 0, hut).Reason);
        Assert.Equal(BuildResult.ForeignTerritory, Order(sim, new CancelBuildingCommand(hut)).Result);
        Assert.Equal(BuildResult.ForeignTerritory, Order(sim, new MoveBuildingCommand(hut, x, y, 0)).Result);
    }

    // Gives the building to settlement `settlement` (a camp's number, or the player's).
    private static void Hand(Simulation sim, EntityId building, int settlement)
    {
        ref Building b = ref sim.World!.Buildings.Get(building);
        b = b with { Settlement = settlement };
    }
}
