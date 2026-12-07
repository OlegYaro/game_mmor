using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Mines on veins (M3b, P-21, ADR 0009): a mine stands with at least one tile on a vein; a miner works its slot cycle
/// after cycle, each cycle taking ore from the vein tiles under the mine into its own load, and delivers it like a
/// farmer. The vein's stock goes down in the tiles (saved with them); an empty vein gives no work.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class MineJobTests
{
    /// <summary>
    /// A 64² map with one vein, of ore, 11 tiles from the start (centre 43,28, radius 4).
    /// </summary>
    public const ulong VeinSeed = 214;

    private static readonly Lazy<WorldMap> _map = new(() => WorldGenerator.Generate(new WorldGenRequest(VeinSeed, 64, SimTestData.Real.WorldGen)));

    /// <summary>The ore vein of <see cref="VeinSeed"/>.</summary>
    public static Vein TheVein => Assert.Single(_map.Value.Veins);

    /// <summary>
    /// A new game of <see cref="VeinSeed"/> (whole map explored, nobody arrives on their own) with a campfire and a storage
    /// near the hero; the mine is not built yet.
    /// </summary>
    public static (Simulation Sim, EntityId Storage) NewVeinSettlement()
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(Quiet), new NewGameOptions(VeinSeed, 64, Difficulty.Normal), null, _map.Value);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        return (sim, Build(sim, "storage"));
    }

    /// <summary>The valid mine placement nearest to the vein's centre.</summary>
    public static (int X, int Y) MineSpot(Simulation sim)
    {
        GiveCost(sim, "mine", 1);
        return FindSpot(sim, "mine", minDistance: 0, near: (TheVein.X, TheVein.Y));
    }

    /// <summary>A settlement with a built mine on the vein.</summary>
    public static (Simulation Sim, EntityId Storage, EntityId Mine) NewMine()
    {
        (Simulation sim, EntityId storage) = NewVeinSettlement();
        (int x, int y) = MineSpot(sim);
        EntityId mine = Place(sim, "mine", x, y, give: false);
        StepUntilActive(sim, mine);
        return (sim, storage, mine);
    }

    /// <summary>A resident of <paramref name="profession"/> that does nothing but mine.</summary>
    public static EntityId SpawnMiner(Simulation sim, string profession = "miner")
    {
        EntityId resident = Spawn(sim, profession);
        foreach (JobKind kind in JobKinds.WorkTypes)
        {
            SetPriority(sim, resident, kind, kind == JobKind.Mine ? 1 : 0);
        }

        sim.Step();
        return resident;
    }

    private static (ResourceKind Kind, int Stock) VeinUnder(Simulation sim, EntityId mine) =>
        Mines.VeinUnder(sim.Content, sim.World!, sim.World!.Buildings.Get(mine));

    // Vein tiles under a building's footprint, row-major.
    private static List<(int X, int Y)> VeinTiles(Simulation sim, EntityId building)
    {
        Building b = sim.World!.Buildings.Get(building);
        (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
        return FootprintTiles(b.X, b.Y, w, h).Where(t => WorldNames.IsVein(sim.World.Map.GetResource(t.X, t.Y))).ToList();
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-BUILD-01")]
    public void AMineStandsOnlyWithATileOnAVeinAndOtherBuildingsNeverOnOne()
    {
        (Simulation sim, _) = NewVeinSettlement();
        Vein vein = TheVein;
        Assert.Equal(ResourceKind.OreVein, vein.Kind);
        (int x, int y) = MineSpot(sim);
        Assert.True(Mines.HasVein(sim.World!, x, y, 2, 2));
        Assert.Equal(PlacementResult.Valid, Construction.CheckPlacement(sim, "mine", x, y, 0));

        // On flat open land without a vein (where a house of the same size could stand): refused with its own reason.
        GiveCost(sim, "house", 1);
        (int fx, int fy) = FindSpot(sim, "house");
        Assert.False(Mines.HasVein(sim.World!, fx, fy, 2, 2));
        Assert.Equal(PlacementResult.Refuse(BuildResult.NoVein), Construction.CheckPlacement(sim, "mine", fx, fy, 0));
        Assert.Equal("no_vein", Construction.NameOf(BuildResult.NoVein));

        // Any other building of the same size at the mine's spot: the vein is a resource in the way.
        PlacementResult house = Construction.CheckPlacement(sim, "house", x, y, 0);
        Assert.Equal(BuildResult.ResourceInTheWay, house.Reason);
        Assert.True(WorldNames.IsVein(sim.World!.Tiles.GetEffectiveResource(house.TileX, house.TileY)));

        // Step 3a (A1-16): an order clears trees and rocks, never a vein: it is refused there too.
        Assert.Equal(house, Construction.CheckOrder(sim, "house", x, y, 0));

        // The order is refused the same way and takes nothing.
        GiveCost(sim, "mine", 1);
        int wood = BackpackCount(sim, "wood");
        BuildingEvent refused = Order(sim, new PlaceBuildingCommand("mine", fx, fy));
        Assert.Equal(BuildResult.NoVein, refused.Result);
        Assert.Equal(wood, BackpackCount(sim, "wood"));

        // A vein tile that is mined out no longer counts.
        foreach ((int tx, int ty) in FootprintTiles(x, y, 2, 2))
        {
            sim.World!.Tiles.TakeResource(tx, ty, ushort.MaxValue);
        }

        Assert.False(Mines.HasVein(sim.World!, x, y, 2, 2));
        Assert.Equal(PlacementResult.Refuse(BuildResult.NoVein), Construction.CheckPlacement(sim, "mine", x, y, 0));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AMineYieldsTheItemOfItsVeinAndCountsOnlyTheStockUnderIt()
    {
        (Simulation sim, _, EntityId mine) = NewMine();
        Assert.True(Mines.IsMine(sim.Content.Get<BuildingDef>(sim.World!.Buildings.Get(mine).Def)));
        Assert.False(Mines.IsMine(sim.Content.Get<BuildingDef>(sim.World.Buildings.Get(Construction.FindCenter(sim)).Def)));
        Assert.Equal(Item(sim, "ore"), Mines.ItemOf(sim.Content, ResourceKind.OreVein));
        Assert.False(sim.Content.TryGetId("coal", out _)); // coal left the game on 24.10.2026 (P-74)
        Assert.Throws<ArgumentOutOfRangeException>(() => Mines.ItemOf(sim.Content, ResourceKind.Stone));
        Assert.True(Mines.IsMineItem(sim.Content, Item(sim, "ore")));
        Assert.False(Mines.IsMineItem(sim.Content, Item(sim, "stone")));

        List<(int X, int Y)> tiles = VeinTiles(sim, mine);
        Assert.NotEmpty(tiles);
        int stock = tiles.Sum(t => sim.World.Tiles.GetEffectiveAmount(t.X, t.Y));
        Assert.Equal((ResourceKind.OreVein, stock), VeinUnder(sim, mine));
        Assert.True(stock < TheVein.Stock); // only the tiles under the footprint
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-NPC-06")]
    public void AMinerMinesCycleAfterCycleAndDeliversTheOreTheVeinLosesExactlyThat()
    {
        (Simulation sim, EntityId storage, EntityId mine) = NewMine();
        WorkDef work = Construction.LevelOf(sim.Content, sim.World!.Buildings.Get(mine)).Work!;
        Assert.Equal(new WorkDef("mine", 2, 600, null, 2), work);
        int before = VeinUnder(sim, mine).Stock;
        EntityId miner = SpawnMiner(sim);

        StepUntil(sim, () => JobOf(sim, miner) is { Kind: JobKind.Mine, Phase: JobPhase.Working });
        ResidentJob working = JobOf(sim, miner);
        Assert.Equal((mine, -1, 0), (working.Building, working.TargetTile, working.CarryCount));
        Assert.Contains(new Reservation(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, mine), miner, default, 1), sim.World.Reservations.Reservations);

        StepUntil(sim, () => JobOf(sim, miner).CarryCount == work.Yield);
        Assert.Equal((JobKind.Mine, Item(sim, "ore")), (JobOf(sim, miner).Kind, JobOf(sim, miner).CarryItem)); // cycle after cycle
        Assert.Equal(before - work.Yield!.Value, VeinUnder(sim, mine).Stock);

        // A full load (carry capacity 20 = ten cycles) goes to the storage, and the miner comes back.
        StepUntil(sim, () => JobOf(sim, miner).Kind == JobKind.Deliver, 40_000);
        Assert.Equal(sim.Content.Economy.CarryCapacity, JobOf(sim, miner).CarryCount);
        Assert.DoesNotContain(sim.World.Reservations.HeldBy(miner), r => r.Target.Layer == ReservationLayer.WorkSlot);
        StepUntil(sim, () => Stored(sim, storage, "ore") == sim.Content.Economy.CarryCapacity);
        StepUntil(sim, () => JobOf(sim, miner).Kind == JobKind.Mine);
        Assert.Equal(sim.World.Ledger.Get(LedgerFlow.Gathered, Item(sim, "ore")), before - VeinUnder(sim, mine).Stock);
        Assert.Equal(before - VeinUnder(sim, mine).Stock, Stored(sim, storage, "ore") + Carried(sim, "ore"));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void AnEmptyVeinEndsTheWorkKeepsTheLoadAndGivesNoMore()
    {
        (Simulation sim, EntityId storage, EntityId mine) = NewMine();
        List<(int X, int Y)> tiles = VeinTiles(sim, mine);

        // Leave 3 ore under the mine: one cycle of 2, then a last one of 1.
        int surplus = VeinUnder(sim, mine).Stock - 3;
        Assert.True(surplus > 0);
        foreach ((int x, int y) in tiles)
        {
            surplus -= sim.World!.Tiles.TakeResource(x, y, surplus);
        }

        Assert.Equal(3, VeinUnder(sim, mine).Stock);
        EntityId first = SpawnMiner(sim);
        EntityId second = SpawnMiner(sim);

        StepUntil(sim, () => VeinUnder(sim, mine).Kind == ResourceKind.None, 40_000);
        Assert.Equal(0, VeinUnder(sim, mine).Stock);
        Assert.Equal(ResourceKind.None, sim.World!.Tiles.GetEffectiveResource(tiles[0].X, tiles[0].Y)); // mined out: no node any more

        // Both miners leave the mine; the 3 ore end up in the storage, and nobody takes the mine again.
        StepUntil(sim, () => Stored(sim, storage, "ore") == 3, 40_000);
        sim.Step(2000);
        Assert.All(new[] { first, second }, m => Assert.NotEqual(JobKind.Mine, JobOf(sim, m).Kind));
        Assert.Equal(0, Carried(sim, "ore"));
        Assert.Equal(0, sim.World.Reservations.HolderCount(ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, mine)));
        Assert.Equal(3L, sim.World.Ledger.Get(LedgerFlow.Gathered, Item(sim, "ore")));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    public void NoRoomForTheOreNoMiningAndADemolishedMineEndsTheWorkKeepingTheLoad()
    {
        (Simulation sim, EntityId storage, EntityId mine) = NewMine();
        sim.Enqueue(new SetStockLimitCommand("food", 0)); // no berries as hands work (wave 1b): the load in hand is ore
        sim.Step();
        FillUp(sim, storage, "stone");
        EntityId miner = SpawnMiner(sim);
        sim.Step(300);
        Assert.NotEqual(JobKind.Mine, JobOf(sim, miner).Kind); // the only storage is full (step 2 wave 2.3г: its capacity in units)
        Assert.Equal(IdleCause.StoragesFull, JobBoard.IdleReasonOf(sim, miner).Cause);

        ref Core.Heroes.Inventory stock = ref sim.World!.Inventories.Get(storage);
        stock = stock.Remove(Item(sim, "stone"), 100, out _);
        StepUntil(sim, () => JobOf(sim, miner).CarryCount > 0, 40_000);
        int carried = JobOf(sim, miner).CarryCount;
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(mine)).Result);

        Assert.NotEqual(JobKind.Mine, JobOf(sim, miner).Kind);
        StepUntil(sim, () => Stored(sim, storage, "ore") == carried);
        Assert.Empty(sim.World!.Reservations.HeldBy(miner));
    }

    [Fact]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "FR-BUILD-12")]
    public void AMineMovesOnlyToAnotherVeinSpot()
    {
        (Simulation sim, _, EntityId mine) = NewMine();
        Building placed = sim.World!.Buildings.Get(mine);
        GiveCost(sim, "house", 1);
        (int fx, int fy) = FindSpot(sim, "house", near: (placed.X, placed.Y), minDistance: 3);

        Assert.Equal(BuildResult.NoVein, Order(sim, new MoveBuildingCommand(mine, fx, fy)).Result);
        (int mx, int my) = FindSpot(sim, "mine", minDistance: 1, near: (placed.X, placed.Y), moving: mine);
        Assert.True(Mines.HasVein(sim.World, mx, my, 2, 2));
        Assert.Equal(BuildResult.Ok, Order(sim, new MoveBuildingCommand(mine, mx, my)).Result);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-ECO-02")]
    public void SaveAndLoadWhileMiningContinuesLikeTheUninterruptedRunAndKeepsTheVeinStock()
    {
        (Simulation sim, _, EntityId mine) = NewMine();
        SpawnMiner(sim);
        SpawnMiner(sim);
        StepUntil(sim, () => sim.World!.Jobs.Values.ToArray().Count(j => j is { Kind: JobKind.Mine, Phase: JobPhase.Working, CarryCount: > 0 }) == 2, 40_000);
        int stock = VeinUnder(sim, mine).Stock;

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), Quiet);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(stock, VeinUnder(copy, mine).Stock);
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        for (int i = 0; i < 6000; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.True(VeinUnder(sim, mine).Stock < stock);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void ASavedMineJobMustNameAMineAndCarryOre()
    {
        (Simulation sim, EntityId storage, EntityId mine) = NewMine();
        EntityId miner = SpawnMiner(sim);
        StepUntil(sim, () => JobOf(sim, miner) is { Kind: JobKind.Mine, Phase: JobPhase.Working, CarryCount: > 0 }, 40_000);
        byte[] good = SaveGame.ToBytes(sim);
        Assert.True(SaveGame.Read(good, Quiet).Succeeded);

        ref ResidentJob job = ref sim.World!.Jobs.Get(miner);
        ResidentJob saved = job;
        job = saved with { CarryItem = Item(sim, "wood") };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), Quiet).Succeeded);
        job = saved with { Building = storage };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), Quiet).Succeeded);
        job = saved with { TargetTile = 5 };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), Quiet).Succeeded);
        job = saved;

        // An empty vein under a working miner is valid (a miner of a lower id took the last ore in the tick of the save):
        // the job ends in the next tick and the load goes to the storage.
        foreach ((int x, int y) in VeinTiles(sim, mine))
        {
            sim.World.Tiles.TakeResource(x, y, ushort.MaxValue);
        }

        SaveLoadResult empty = SaveGame.Read(SaveGame.ToBytes(sim), Quiet);
        Assert.True(empty.Succeeded, empty.Error?.Message);
        Simulation copy = empty.Simulation!;
        int carried = JobOf(copy, miner).CarryCount;
        copy.Step();
        Assert.NotEqual(JobKind.Mine, JobOf(copy, miner).Kind);
        StepUntil(copy, () => Stored(copy, storage, "ore") == carried);
    }
}
