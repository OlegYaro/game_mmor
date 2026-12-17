using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Save;
using Core.Sim;
using Core.Tests.Content;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// "Upgrade the wall line" (<see cref="UpgradeWallLineCommand"/>, <see cref="WallLines"/>, FR-BUILD-09): one order upgrades
/// the joined walls of the chosen segment's level, nearest first, each one checked and paid like a single upgrade; towers,
/// gates and walls of another level carry the line on but stay; a gap, stairs and another settlement's walls end it; the
/// materials decide how far it goes.
/// </summary>
public sealed class WallLineTests
{
    private const string Stone = "stone_block";
    private const int StonePerSegment = 3; // data/buildings/buildings.json, wall level 2

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void ALineOfSixWallsIsUpgradedWithOneOrderNearestFirst()
    {
        Simulation sim = Town();
        (int x, int y) = FlatArea(sim, 8, 3);
        List<EntityId> walls = Walls(sim, x + 1, x + 6, y + 1);
        Give(sim, Stone, 6 * StonePerSegment);

        WallLinePlan plan = WallLines.Plan(sim, walls[2]);
        Assert.Equal(BuildResult.Ok, plan.Result);
        Assert.Equal([walls[2], walls[3], walls[1], walls[4], walls[0], walls[5]], plan.Segments);
        Assert.Equal((6, 6, 0), (plan.Affordable, plan.Upgradable, plan.Missing));
        Assert.Equal([new ItemAmountDef(Stone, 6 * StonePerSegment)], plan.TotalCost);

        BuildingEvent done = Order(sim, new UpgradeWallLineCommand(walls[2]));
        Assert.Equal((UpgradeWallLineCommand.KindName, BuildResult.Ok, walls[2], "wall"), (done.Command, done.Result, done.Building, done.BuildingId));
        Assert.Equal((6, 0), (done.Upgraded, done.Missing));
        Assert.Equal(0, Count(sim, Stone));
        Assert.All(walls, w => Assert.Equal((2, BuildingState.Upgrading), (BuildingOf(sim, w).Level, BuildingOf(sim, w).State)));

        StepUntilActive(sim, walls[5]);
        Assert.All(walls, w => Assert.Equal((2, BuildingState.Active), (BuildingOf(sim, w).Level, BuildingOf(sim, w).State)));

        // Stone walls are at the last level: nothing more to upgrade.
        Assert.Equal(BuildResult.MaxLevel, WallLines.Plan(sim, walls[0]).Result);
        Assert.Empty(WallLines.Plan(sim, walls[0]).Segments);
        BuildingEvent again = Order(sim, new UpgradeWallLineCommand(walls[0]));
        Assert.Equal((BuildResult.MaxLevel, 0, 0), (again.Result, again.Upgraded, again.Missing));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void BranchesAreFollowedAndTowersGatesAndStoneWallsCarryTheLineOnWithoutAnUpgrade()
    {
        Simulation sim = Town();
        (int x, int y) = FlatArea(sim, 14, 7);
        int row = y + 1;
        List<EntityId> wood = Walls(sim, x + 1, x + 3, row);           // x+1..x+3
        EntityId tower = Fort(sim, "tower", x + 4, row);               // x+4..x+5, row..row+1
        wood.AddRange(Walls(sim, x + 6, x + 6, row));                  // x+6
        EntityId stone = Fort(sim, "wall", x + 7, row, level: 2);      // x+7, already stone
        wood.AddRange(Walls(sim, x + 8, x + 8, row));                  // x+8
        EntityId gate = Fort(sim, "gate", x + 9, row);                 // x+9..x+10 along x
        wood.AddRange(Walls(sim, x + 11, x + 12, row));                // x+11..x+12
        for (int by = row + 1; by <= row + 4; by++)
        {
            wood.Add(Fort(sim, "wall", x + 2, by));                    // a branch down from x+2
        }

        EntityId besideGate = Fort(sim, "wall", x + 9, row + 1);       // beside the gate's long side: not joined
        Give(sim, Stone, 30 * StonePerSegment);

        WallLinePlan plan = WallLines.Plan(sim, wood[0]);
        Assert.Equal(wood.Count, plan.Count);
        Assert.Equal(wood.ToHashSet(), plan.Segments.ToHashSet());
        Assert.DoesNotContain(besideGate, plan.Segments);

        BuildingEvent done = Order(sim, new UpgradeWallLineCommand(wood[0]));
        Assert.Equal((BuildResult.Ok, wood.Count, 0), (done.Result, done.Upgraded, done.Missing));
        Assert.All(wood, w => Assert.Equal(BuildingState.Upgrading, BuildingOf(sim, w).State));
        foreach (EntityId kept in new[] { tower, gate, besideGate })
        {
            Assert.Equal((1, BuildingState.Active), (BuildingOf(sim, kept).Level, BuildingOf(sim, kept).State));
        }

        Assert.Equal((2, BuildingState.Active), (BuildingOf(sim, stone).Level, BuildingOf(sim, stone).State));
        Assert.Equal((30 - wood.Count) * StonePerSegment, Count(sim, Stone));

        // A tower is upgraded on its own.
        Assert.Equal(BuildResult.NotAWall, Order(sim, new UpgradeWallLineCommand(tower)).Result);
        Assert.Equal(BuildResult.NotAWall, WallLines.Plan(sim, gate).Result);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void AGapOrStairsEndTheLine()
    {
        Simulation sim = Town();
        (int x, int y) = FlatArea(sim, 12, 3);
        List<EntityId> first = Walls(sim, x + 1, x + 3, y + 1);
        List<EntityId> afterGap = Walls(sim, x + 5, x + 6, y + 1);   // x+4 is empty
        Fort(sim, "wall_stairs", x + 7, y + 1);
        List<EntityId> afterStairs = Walls(sim, x + 8, x + 9, y + 1);
        Give(sim, Stone, 20 * StonePerSegment);

        Assert.Equal(first, WallLines.Plan(sim, first[0]).Segments);
        Assert.Equal(afterGap, WallLines.Plan(sim, afterGap[0]).Segments);
        Assert.Equal(afterStairs, WallLines.Plan(sim, afterStairs[0]).Segments);

        Assert.Equal(3, Order(sim, new UpgradeWallLineCommand(first[1])).Upgraded);
        Assert.All(afterGap.Concat(afterStairs), w => Assert.Equal((1, BuildingState.Active), (BuildingOf(sim, w).Level, BuildingOf(sim, w).State)));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void AnotherSettlementsWallsAreNotTouched()
    {
        Simulation sim = Town();
        int camp = RaidTestWorld.AddCamp(sim, RaidTestWorld.Orc);
        (int x, int y) = FlatArea(sim, 8, 3);
        List<EntityId> walls = Walls(sim, x + 1, x + 6, y + 1);
        foreach (EntityId foreign in walls.Skip(3))
        {
            Hand(sim, foreign, camp);
        }

        Give(sim, Stone, 20 * StonePerSegment);
        Assert.Equal(walls.Take(3), WallLines.Plan(sim, walls[0]).Segments);
        Assert.Equal(BuildResult.ForeignTerritory, WallLines.Plan(sim, walls[4]).Result);
        Assert.Equal(BuildResult.ForeignTerritory, Order(sim, new UpgradeWallLineCommand(walls[4])).Result);

        BuildingEvent done = Order(sim, new UpgradeWallLineCommand(walls[0]));
        Assert.Equal((BuildResult.Ok, 3, 0), (done.Result, done.Upgraded, done.Missing));
        Assert.All(walls.Skip(3), w => Assert.Equal((1, BuildingState.Active), (BuildingOf(sim, w).Level, BuildingOf(sim, w).State)));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void ShortOfMaterialsTheNearestSegmentsAreUpgradedAndTheRestStaysWhole()
    {
        Simulation sim = Town();
        (int x, int y) = FlatArea(sim, 8, 3);
        List<EntityId> walls = Walls(sim, x + 1, x + 6, y + 1);
        Give(sim, Stone, (3 * StonePerSegment) + 1);

        WallLinePlan plan = WallLines.Plan(sim, walls[0]);
        Assert.Equal((BuildResult.Ok, 6, 3, 3), (plan.Result, plan.Count, plan.Upgradable, plan.Missing));

        BuildingEvent done = Order(sim, new UpgradeWallLineCommand(walls[0]));
        Assert.Equal((BuildResult.Ok, 3, 3), (done.Result, done.Upgraded, done.Missing));
        Assert.Equal(1, Count(sim, Stone));
        Assert.All(walls.Take(3), w => Assert.Equal((2, BuildingState.Upgrading), (BuildingOf(sim, w).Level, BuildingOf(sim, w).State)));
        Assert.All(walls.Skip(3), w => Assert.Equal((1, BuildingState.Active, 0), (BuildingOf(sim, w).Level, BuildingOf(sim, w).State, BuildingOf(sim, w).TicksLeft)));

        // Not even the chosen segment can be paid: refused, nothing changes.
        Building before = BuildingOf(sim, walls[4]);
        BuildingEvent refused = Order(sim, new UpgradeWallLineCommand(walls[4]));
        Assert.Equal((BuildResult.NotEnoughMaterials, 0, 3), (refused.Result, refused.Upgraded, refused.Missing));
        Assert.Equal(before, BuildingOf(sim, walls[4]));
        Assert.Equal(1, Count(sim, Stone));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void TheLevelsRequirementAndOtherBuildingsAreRefused()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        (int x, int y) = FlatArea(sim, 8, 3);
        List<EntityId> walls = Walls(sim, x + 1, x + 4, y + 1);
        Give(sim, Stone, 20 * StonePerSegment);

        WallLinePlan plan = WallLines.Plan(sim, walls[0]);
        Assert.Equal((BuildResult.RequirementNotMet, 4, 0, 0), (plan.Result, plan.Count, plan.Upgradable, plan.Missing));
        Assert.Equal(BuildResult.RequirementNotMet, Order(sim, new UpgradeWallLineCommand(walls[0])).Result);
        Assert.All(walls, w => Assert.Equal(1, BuildingOf(sim, w).Level));

        Assert.Equal(BuildResult.NotABuilding, WallLines.Plan(sim, sim.World!.HeroEntity).Result);
        Assert.Equal(BuildResult.NotABuilding, Order(sim, new UpgradeWallLineCommand(sim.World.HeroEntity)).Result);
        EntityId storage = sim.World.Buildings.Entities.ToArray().First(e => Construction.IsStorage(Construction.DefOf(sim.Content, BuildingOf(sim, e))));
        Assert.Equal(BuildResult.NotAWall, Order(sim, new UpgradeWallLineCommand(storage)).Result);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    public void BusyWallsAreSkippedAndTheLimitFromTheDataHolds()
    {
        ContentCatalog content = WithLimit(4);
        Simulation sim = Core.Tests.Jobs.JobTestWorld.NewSettlement(content).Sim;
        SendHeroAway(sim);
        sim.World!.ReachedEra = EraId(sim, "town");
        (int x, int y) = FlatArea(sim, 10, 3);
        List<EntityId> walls = Walls(sim, x + 1, x + 8, y + 1);
        Give(sim, Stone, 20 * StonePerSegment);
        Assert.Equal(BuildResult.Ok, Order(sim, new UpgradeBuildingCommand(walls[1])).Result); // walls[1] is now busy

        WallLinePlan plan = WallLines.Plan(sim, walls[0]);
        Assert.Equal([walls[0], walls[2], walls[3], walls[4]], plan.Segments); // the busy one is passed, at most 4
        Assert.Equal(4, Order(sim, new UpgradeWallLineCommand(walls[0])).Upgraded);
        Assert.All(walls.Skip(5), w => Assert.Equal(1, BuildingOf(sim, w).Level));
        Assert.Equal(BuildResult.Busy, WallLines.Plan(sim, walls[0]).Result);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-09")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheOrderIsDeterministicAndSurvivesASaveWhileQueued()
    {
        Simulation first = LineGame(out EntityId start);
        Simulation second = LineGame(out EntityId sameStart);
        Assert.Equal(start, sameStart);

        // The order waits in the queue of a save: it is written as its kind and loaded back.
        first.Enqueue(new UpgradeWallLineCommand(start));
        second.Enqueue(new UpgradeWallLineCommand(start));
        byte[] bytes = SaveGame.ToBytes(second, new SaveWriteOptions(Indented: true));
        Assert.Contains(UpgradeWallLineCommand.KindName, System.Text.Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        SaveLoadResult loaded = SaveGame.Read(bytes, first.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;

        for (int i = 0; i < 80; i++)
        {
            first.Step();
            second.Step();
            copy.Step();
        }

        Assert.Equal(4, first.World!.BuildingEvents[^1].Upgraded);
        Assert.Null(second.ComputeHashes().FindFirstMismatch(first.ComputeHashes()));
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(first.ComputeHashes()));
        Assert.Equal(CommandDto.FromCommand(new UpgradeWallLineCommand(start)).ToCommand(), new UpgradeWallLineCommand(start));
    }

    // A settlement in the town era (stone walls allowed) with the hero far away.
    private static Simulation Town()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        sim.World!.ReachedEra = EraId(sim, "town");
        return sim;
    }

    // Two segments short of materials, so the order's partial path is in the hashes too.
    private static Simulation LineGame(out EntityId start)
    {
        Simulation sim = Town();
        (int x, int y) = FlatArea(sim, 8, 3);
        List<EntityId> walls = Walls(sim, x + 1, x + 6, y + 1);
        Give(sim, Stone, 4 * StonePerSegment);
        start = walls[3];
        return sim;
    }

    private static List<EntityId> Walls(Simulation sim, int x0, int x1, int y)
    {
        var walls = new List<EntityId>();
        for (int x = x0; x <= x1; x++)
        {
            walls.Add(Fort(sim, "wall", x, y));
        }

        return walls;
    }

    private static DefId EraId(Simulation sim, string era)
    {
        Assert.True(sim.Content.TryGetId(era, out DefId id));
        return id;
    }

    private static void Hand(Simulation sim, EntityId building, int settlement)
    {
        ref Building b = ref sim.World!.Buildings.Get(building);
        b = b with { Settlement = settlement };
    }

    // The real data with another wall line limit.
    private static ContentCatalog WithLimit(int limit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Path == "balance/construction.json"
                ? file.Text.Replace("\"wallLineMaxSegments\": 64", $"\"wallLineMaxSegments\": {limit}", StringComparison.Ordinal)
                : file.Text;
            source.Add(file.Path, text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);
        Assert.NotEqual(64, result.Catalog!.Construction.WallLineMaxSegments);
        return result.Catalog;
    }
}
