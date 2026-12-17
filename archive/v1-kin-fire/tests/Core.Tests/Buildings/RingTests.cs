using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Save;
using Core.Sim;
using Core.Tiles;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a wave 3а.5, A1-27 «Обвести кольцо: стена одним жестом»: a dragged rectangle becomes a wall ring — towers at the corners, a gate
/// across a road the player built (or one on the side nearest the center), walls on the rest —, every piece a site of one ring in the queue of
/// blueprints (one blueprint against the limit), paid as the materials come; cancelling a waiting site gives back everything it holds.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class RingTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-BUILD-02")]
    public void ARingAroundTheCenterHasCornerTowersOneGateOnTheSouthAndWalls()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = ClearRing(sim, centered: true);
        int side = plan.Right - plan.Left + 1;

        Assert.Equal((4, 1, (4 * (side - 1)) - 4 - 2, 0), (plan.Towers, plan.Gates, plan.Walls, plan.Refused));
        RingPiece gate = plan.Pieces.Single(p => p.Kind == RingPieceKind.Gate);
        Assert.Equal(plan.Bottom, gate.Y); // the center stands in the middle: the south side
        Assert.Equal([new ItemAmountDef("wood", (plan.Walls * 4) + (4 * 30) + 20)], plan.Cost);
        Assert.False(plan.Affordable);
        foreach ((int x, int y) in new[] { (plan.Left, plan.Top), (plan.Right, plan.Top), (plan.Left, plan.Bottom), (plan.Right, plan.Bottom) })
        {
            Assert.Contains(plan.Pieces, p => p.Kind == RingPieceKind.Tower && x >= p.X && x <= p.X + 1 && y >= p.Y && y <= p.Y + 1);
        }

        BuildingEvent placed = Order(sim, new PlaceRingCommand(plan.Right, plan.Bottom, plan.Left, plan.Top)); // corners in any order

        Assert.Equal((BuildResult.Ok, plan.Placed, 0, PlaceRingCommand.KindName), (placed.Result, placed.Upgraded, placed.Missing, placed.Command));
        GameWorld world = sim.World!;
        Assert.Equal(plan.Placed, world.BlueprintQueue.Count);
        Assert.All(world.BlueprintQueue, b => Assert.Equal(1, b.Ring));
        Assert.Equal(1, Blueprints.WaitingForMaterials(sim));
        Assert.Equal(plan.Placed, Blueprints.SitesOfRing(world, 1).Count);
        Assert.Empty(Blueprints.SitesOfRing(world, 2));

        // Walls first, then the towers, then the gate (it continues the walls).
        EntityId gateSite = world.Tiles.GetOccupant(gate.X, gate.Y);
        Assert.Equal("gate", Construction.DefOf(sim.Content, BuildingOf(sim, gateSite)).Id);
        Assert.Equal(gateSite, world.BlueprintQueue[^1].Building);
        Assert.Equal(1, Blueprints.RingOf(world, gateSite));
        Assert.Equal("wall", Construction.DefOf(sim.Content, BuildingOf(sim, world.BlueprintQueue[0].Building)).Id);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-02")]
    public void TheQueuePaysTheRingAsTheWoodComesAndTheRingCountsAsOneBlueprint()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = ClearRing(sim);
        Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        GameWorld world = sim.World!;

        Give(sim, "wood", 10);
        sim.Step();

        // Two walls are paid in full and start their countdown at once; the third holds the rest, the ring waits.
        Assert.Equal(0, Count(sim, "wood"));
        Assert.Equal(plan.Placed - 2, world.BlueprintQueue.Count);
        Assert.Equal([2], world.BlueprintQueue[0].Paid);
        Assert.All(world.BlueprintQueue.Skip(1), b => Assert.Equal(0, b.Paid.Sum()));
        Assert.Equal(1, Blueprints.WaitingForMaterials(sim));

        // Seven blueprints placed alone fill the queue; the eighth and a second ring are refused.
        int limit = sim.Content.Construction.BlueprintLimit;
        for (int i = 1; i < limit; i++)
        {
            (int x, int y) = FindTile(sim, (tx, ty) => Construction.CheckOrder(sim, "wall", tx, ty, 0) is { IsOk: true, Waits: true, Clearing: 0 }
                && !IsBorder(plan, tx, ty));
            Assert.Equal(BuildResult.Ok, Order(sim, new PlaceBuildingCommand("wall", x, y)).Result);
        }

        Assert.Equal(limit, Blueprints.WaitingForMaterials(sim));
        (int fx, int fy) = FindTile(sim, (tx, ty) => Construction.CheckPlacement(sim, "wall", tx, ty, 0).Reason == BuildResult.NotEnoughMaterials);
        Assert.Equal(BuildResult.BlueprintLimit, Construction.CheckOrder(sim, "wall", fx, fy, 0).Reason);
        Assert.Equal(BuildResult.BlueprintLimit, Rings.Plan(sim, fx, fy, fx + 4, fy + 4).Reason);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ARoadAcrossTheRingGetsTheGateInsteadOfTheSouthOne()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = ClearRing(sim, centered: true);
        int mx = (plan.Left + plan.Right) / 2;
        Assert.Equal(BuildResult.Ok, Order(sim, new BuildRoadCommand(mx, plan.Top, mx, plan.Top, RoadClass.Trail)).Result);

        RingPlan crossed = Rings.Plan(sim, plan.Left, plan.Top, plan.Right, plan.Bottom);

        RingPiece gate = crossed.Pieces.Single(p => p.Kind == RingPieceKind.Gate);
        Assert.True(gate.Ok, Construction.NameOf(gate.Reason));
        Assert.Equal(plan.Top, gate.Y);
        Assert.True(mx == gate.X || mx == gate.X + 1, $"the gate at {gate.X} covers the road at {mx}");
        Assert.DoesNotContain(crossed.Pieces, p => p.Kind == RingPieceKind.Wall && p.X == mx && p.Y == plan.Top);
        Assert.Equal(plan.Walls, crossed.Walls); // the gate moved, the walls are as many
    }

    [Fact]
    [Trait("Req", "FR-BUILD-12")]
    public void CancellingTheRingsWaitingSitesGivesBackEverythingTheyHold()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = ClearRing(sim);
        Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        GameWorld world = sim.World!;
        IReadOnlyList<EntityId> sites = Blueprints.SitesOfRing(world, 1);
        Give(sim, "wood", 10);
        sim.Step();
        Assert.Equal(0, Count(sim, "wood"));

        // The sites still waiting give back what they hold (the third wall's 2 wood) ...
        foreach (EntityId site in Blueprints.SitesOfRing(world, 1))
        {
            Assert.Equal(BuildResult.Ok, Order(sim, new CancelBuildingCommand(site)).Result);
        }

        Assert.Equal(2, Count(sim, "wood"));

        // ... and the two walls that started theirs give back their cost by the data's cancel refund (all of it).
        Assert.Equal(1000, sim.Content.Construction.CancelRefundPermille);
        foreach (EntityId site in sites.Where(s => world.Buildings.Has(s)))
        {
            Assert.Equal(BuildResult.Ok, Order(sim, new CancelBuildingCommand(site)).Result);
        }

        Assert.Equal(10, Count(sim, "wood"));
        Assert.Empty(world.BlueprintQueue);
        foreach (RingPiece piece in plan.Pieces.Where(p => p.Kind == RingPieceKind.Wall))
        {
            Assert.False(world.Tiles.IsOccupied(piece.X, piece.Y));
        }
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheRingIsRefusedForItsSizeAndBeforeTheVillage()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        Building center = BuildingOf(sim, Construction.FindCenter(sim));
        (int x, int y) = (center.X - 3, center.Y - 3);
        Assert.Equal("ring_size", Construction.NameOf(BuildResult.RingSize));

        RingPlan early = Rings.Plan(sim, x, y, x + 6, y + 6);
        Assert.Equal(BuildResult.RequirementNotMet, early.Reason);
        Assert.Equal(BuildResult.RequirementNotMet, Order(sim, new PlaceRingCommand(x, y, x + 6, y + 6)).Result);
        Assert.Empty(sim.World!.BlueprintQueue);

        UnlockEraOf(sim, "wall");
        int max = sim.Content.Construction.RingMaxSide;
        Assert.Equal(BuildResult.RingSize, Rings.Plan(sim, x, y, x + 1, y + 6).Reason);
        Assert.Equal(BuildResult.RingSize, Rings.Plan(sim, x, y, x + max, y + 6).Reason);
        Assert.Equal((BuildResult.RingSize, 0), Order(sim, new PlaceRingCommand(x, y, x + 6, y + 1)) is var e ? (e.Result, e.Upgraded) : default);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheEraLimitOfTowersTurnsTheCornersOfASecondRingIntoWalls()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan first = ClearRing(sim);
        Order(sim, new PlaceRingCommand(first.Left, first.Top, first.Right, first.Bottom));
        Assert.True(sim.Content.TryGet("tower", out BuildingDef tower));
        Assert.Equal(4, Construction.EraLimitOf(sim, tower)); // the village

        RingPlan second = FindRing(sim, plan => !Overlaps(plan, first) && plan.Refused == 4
            && plan.Pieces.Where(p => p.Kind == RingPieceKind.Tower).All(p => p.Reason == BuildResult.EraLimit));

        Assert.Equal(0, second.Towers);
        Assert.All(second.Pieces.Where(p => p.Kind == RingPieceKind.Tower), p => Assert.Equal(BuildResult.EraLimit, p.Reason));
        int side = second.Right - second.Left + 1;
        Assert.Equal((4 * (side - 1)) - 2, second.Walls); // the corners are walls
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheSidesOfALongRingGetTowersInTheirMiddle()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        Assert.True(sim.Content.TryGetId("fortress", out DefId fortress));
        sim.World!.ReachedEra = fortress; // sixteen towers may stand
        Building center = BuildingOf(sim, Construction.FindCenter(sim));
        int every = sim.Content.Construction.RingTowerEvery;
        int half = every; // a side of 2 × every + 1 tiles: one tower in its middle
        (int left, int top, int right, int bottom) = (center.X - half, center.Y - half, center.X + half, center.Y + half);

        RingPlan plan = Rings.Plan(sim, left, top, right, bottom);

        Assert.True(every > 0);
        List<RingPiece> towers = [.. plan.Pieces.Where(p => p.Kind == RingPieceKind.Tower)];
        Assert.InRange(towers.Count, 7, 8); // 4 corners, one in the middle of each side the gate does not take
        // A side between the corners holds 2 × every − 1 tiles; its tower takes the middle pair, from the side's (every − 1)-th tile on.
        Assert.Contains(towers, t => t.Y == top - 1 && t.X == center.X);
        Assert.Contains(towers, t => t.X == right && t.Y == center.Y);
        Assert.Contains(towers, t => t.X == left - 1 && t.Y == center.Y);
        Assert.All(towers.Where(t => t.Ok), t => Assert.DoesNotContain(plan.Pieces, w => w.Kind == RingPieceKind.Wall && w.Ok
            && w.X >= t.X && w.X <= t.X + 1 && w.Y >= t.Y && w.Y <= t.Y + 1));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ARingSurvivesASaveAndTwoGamesOfTheSameOrdersStayTheSame()
    {
        Simulation Play()
        {
            (Simulation s, _) = ClearingTests.RevealedSettlement();
            RingPlan plan = ClearRing(s);
            Order(s, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
            Give(s, "wood", 30);
            s.Step(60);
            return s;
        }

        Simulation sim = Play();
        Simulation twin = Play();
        Assert.Null(twin.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Contains(sim.World!.BlueprintQueue, b => b.Ring == 1);
        byte[] bytes = SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
        Assert.Contains("\"ring\": 1", System.Text.Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);

        SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation restored = loaded.Simulation!;
        Assert.Equal(sim.World.BlueprintQueue.Select(b => (b.Building, b.Ring)), restored.World!.BlueprintQueue.Select(b => (b.Building, b.Ring)));
        for (int i = 0; i < 300; i++)
        {
            sim.Step();
            restored.Step();
        }

        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        // The ring's number is state: another number is another hash.
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();
        Blueprint queued = sim.World.BlueprintList[0];
        sim.World.BlueprintList[0] = queued with { Ring = queued.Ring + 1 };
        Assert.Equal(Simulation.EconomyHashName, sim.ComputeHashes().FindFirstMismatch(before));

        // The command goes through its save form unchanged.
        var command = new PlaceRingCommand(3, 4, 15, 12);
        Assert.Equal(command, CommandDto.FromCommand(command).ToCommand());
    }

    /// <summary>
    /// A ring around the settlement center (in the village era) of which every piece goes up, with the trees, rocks and saplings under its
    /// pieces taken away (as the residents would clear them); with <paramref name="centered"/> the center stands in its middle.
    /// </summary>
    internal static RingPlan ClearRing(Simulation sim, bool centered = false)
    {
        UnlockEraOf(sim, "wall");
        Building center = BuildingOf(sim, Construction.FindCenter(sim));
        int shift = centered ? 0 : 2;
        for (int r = 3; r <= 7; r++)
        {
            for (int dy = -shift; dy <= shift; dy++)
            {
                for (int dx = -shift; dx <= shift; dx++)
                {
                    (int left, int top) = (center.X - r + dx, center.Y - r + dy);
                    RingPlan plan = Rings.Plan(sim, left, top, left + (2 * r), top + (2 * r));
                    if (plan.Reason != BuildResult.Ok || plan.Refused > 0)
                    {
                        continue;
                    }

                    ClearUnder(sim, plan);
                    RingPlan cleared = Rings.Plan(sim, left, top, left + (2 * r), top + (2 * r));
                    Assert.Equal((0, 0), (cleared.Refused, cleared.Clearing));
                    return cleared;
                }
            }
        }

        throw new InvalidOperationException("No ring around the center goes up whole.");
    }

    /// <summary>The first ring of side 5 anywhere (row by row) whose plan <paramref name="match"/> takes.</summary>
    internal static RingPlan FindRing(Simulation sim, Func<RingPlan, bool> match)
    {
        int size = sim.World!.Size;
        for (int y = 1; y + 5 < size; y++)
        {
            for (int x = 1; x + 5 < size; x++)
            {
                RingPlan plan = Rings.Plan(sim, x, y, x + 4, y + 4);
                if (plan.Reason == BuildResult.Ok && match(plan))
                {
                    return plan;
                }
            }
        }

        throw new InvalidOperationException("No such ring.");
    }

    // Takes the trees, rocks and saplings under the pieces away (as the residents would).
    private static void ClearUnder(Simulation sim, RingPlan plan)
    {
        GameWorld world = sim.World!;
        foreach (RingPiece piece in plan.Pieces)
        {
            int side = piece.Kind == RingPieceKind.Wall ? 1 : 2;
            foreach ((int tx, int ty) in FootprintTiles(piece.X, piece.Y, side, side))
            {
                if ((uint)tx < (uint)world.Size && (uint)ty < (uint)world.Size)
                {
                    world.Tiles.TakeResource(tx, ty, int.MaxValue);
                    world.Tiles.ClearSapling(tx, ty);
                }
            }
        }
    }

    private static bool IsBorder(RingPlan plan, int x, int y) =>
        x >= plan.Left - 1 && x <= plan.Right + 1 && y >= plan.Top - 1 && y <= plan.Bottom + 1;

    private static bool Overlaps(RingPlan a, RingPlan b) =>
        a.Left - 2 <= b.Right + 2 && b.Left - 2 <= a.Right + 2 && a.Top - 2 <= b.Bottom + 2 && b.Top - 2 <= a.Bottom + 2;
}
