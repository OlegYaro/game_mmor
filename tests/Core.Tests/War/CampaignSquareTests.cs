using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tiles;
using Core.Tests.Buildings;

namespace Core.Tests.War;

/// <summary>
/// Step 3a, A1-19 «Площадь»: the army musters on the settlement's square — a block of built road at least
/// <c>roads.json</c> <c>squareMinSide</c> on a side (<see cref="BuiltRoads.Square"/>), the one nearest the center; without a square by the
/// well, without either at the banner out of the center (<see cref="CampaignRules.MusterPlace"/>).
/// </summary>
public sealed class CampaignSquareTests
{
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheArmyMustersOnTheSquare()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 2);
        GameWorld world = sim.World!;
        int side = sim.Content.Roads.SquareMinSide;
        Assert.Equal(3, side);
        Assert.Null(BuiltRoads.Square(sim));
        Assert.Null(CampaignRules.MusterPlace(sim));

        (int x, int y) = Pave(sim, side, side, RoadClass.Road, minDistance: 10);

        (int X, int Y) middle = (x + 1, y + 1);
        Assert.Equal(middle, BuiltRoads.Square(sim));
        Assert.Equal((middle.X, middle.Y, true), CampaignRules.MusterPlace(sim));
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        Assert.Equal(CampaignPhase.Muster, party.Phase);
        Assert.Equal((middle.Y * world.Size) + middle.X, party.EntryTile);

        // The hero walks onto the square and the muster sets out from there.
        CombatTestWorld.StepUntil(sim, () => CampaignTestWorld.Within(sim, world.HeroEntity, party.EntryTile, 1), 2000);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ASquareIsAWholeBlockOfRoadGoodEnoughAndTheNearestOneWins()
    {
        (Simulation sim, _, _, _) = CampaignTestWorld.NewGame(guards: 1);
        GameWorld world = sim.World!;
        (int cx, int cy) = Construction.CenterTile(sim)!.Value;

        // A trail is no paving, and a block too narrow is no square.
        (int tx, int ty) = Pave(sim, 3, 3, RoadClass.Trail);
        Assert.Null(BuiltRoads.Square(sim));
        Remove(sim, tx, ty, 3, 3);
        (int nx, int ny) = Pave(sim, 3, 2, RoadClass.Road);
        Assert.Null(BuiltRoads.Square(sim));
        Remove(sim, nx, ny, 3, 2);

        // Two squares: the one whose middle is nearer the center, whichever was laid first.
        (int ax, int ay) = Pave(sim, 3, 3, RoadClass.Road, minDistance: 9);
        Assert.Equal((ax + 1, ay + 1), BuiltRoads.Square(sim));
        (int bx, int by) = Pave(sim, 3, 3, RoadClass.Road);
        long far = Squared(ax + 1 - cx, ay + 1 - cy);
        long near = Squared(bx + 1 - cx, by + 1 - cy);
        Assert.True(near < far, $"the second square ({near}) must be nearer the center than the first ({far})");
        Assert.Equal((bx + 1, by + 1), BuiltRoads.Square(sim));

        // A wider square: still one of its blocks, the nearest to the center, the same on every call.
        Remove(sim, ax, ay, 3, 3);
        Remove(sim, bx, by, 3, 3);
        (int wx, int wy) = Pave(sim, 5, 4, RoadClass.Road);
        (int X, int Y) found = BuiltRoads.Square(sim)!.Value;
        Assert.InRange(found.X, wx + 1, wx + 3);
        Assert.InRange(found.Y, wy + 1, wy + 2);
        Assert.Equal(found, BuiltRoads.Square(sim));
        Assert.Equal(0, world.Tiles.PavedTiles); // roads of the village's class, not the town's paving
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void TheWellInTheMiddleIsPartOfTheSquareAndWithoutASquareTheArmyMustersByTheWell()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 2);
        GameWorld world = sim.World!;
        string muster = sim.Content.Campaign.MusterBuilding!;
        (int x, int y) = Pave(sim, 3, 3, RoadClass.Road, minDistance: 8);

        // The middle tile taken up: no square of roads alone, and no square for a well that is not there.
        Remove(sim, x + 1, y + 1, 1, 1);
        Assert.Null(BuiltRoads.Square(sim, muster));
        Assert.Null(CampaignRules.MusterPlace(sim));

        // The well goes into the hole: the square is whole again, and the banner stands on the paving next to the well.
        BuildingTestWorld.UnlockEraOf(sim, muster);
        EntityId well = BuildingTestWorld.Place(sim, muster, x + 1, y + 1);
        Assert.Null(BuiltRoads.Square(sim, muster)); // a site is no well yet
        BuildingTestWorld.StepUntilActive(sim, well);
        Assert.Null(BuiltRoads.Square(sim));
        Assert.Equal((x + 1, y + 1), BuiltRoads.Square(sim, muster));
        Assert.Equal((x + 1, y + 1, true), CampaignRules.MusterPlace(sim));
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        (int bx, int by) = (party.EntryTile % world.Size, party.EntryTile / world.Size);
        Assert.True(Math.Max(Math.Abs(bx - (x + 1)), Math.Abs(by - (y + 1))) == 1, $"the banner at {bx},{by}, the well at {x + 1},{y + 1}");
        Assert.NotEqual(RoadClass.None, world.Tiles.GetBuiltRoad(bx, by));

        // The paving gone: the well alone still musters the army, as before the squares.
        CampaignTestWorld.Order(sim, CampaignRules.WithdrawOrder);
        Remove(sim, x, y, 3, 3);
        Assert.Equal((x + 1, y + 1, false), CampaignRules.MusterPlace(sim));
    }

    private static long Squared(long dx, long dy) => (dx * dx) + (dy * dy);

    // Lays a block of `width` × `height` built road of `kind` on free land near the settlement's center (at least `minDistance` tiles
    // from it), in the village era with the stone given; returns its top-left tile.
    private static (int X, int Y) Pave(Simulation sim, int width, int height, RoadClass kind, int minDistance = 3)
    {
        Assert.True(sim.Content.TryGetId("village", out Core.Content.DefId village));
        if (Construction.CurrentEra(sim).Order < sim.Content.Get<Core.Content.EraDef>(village).Order)
        {
            sim.World!.ReachedEra = village;
        }

        BuildingTestWorld.Give(sim, "stone", width * height);
        (int cx, int cy) = Construction.CenterTile(sim)!.Value;
        for (int ring = minDistance; ring < 24; ring++)
        {
            for (int y = cy - ring; y <= cy + ring; y++)
            {
                for (int x = cx - ring; x <= cx + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) != ring)
                    {
                        continue;
                    }

                    RoadPlan plan = BuiltRoads.Plan(sim, x, y, x + width - 1, y + height - 1, true, kind, false);
                    if (plan.Laid == width * height && plan.Clearing == 0 && !Touches(sim, x, y, width, height))
                    {
                        BuildingEvent laid = BuildingTestWorld.Order(sim, new BuildRoadCommand(x, y, x + width - 1, y + height - 1, kind, Area: true));
                        Assert.Equal((BuildResult.Ok, width * height), (laid.Result, laid.Upgraded));
                        return (x, y);
                    }
                }
            }
        }

        throw new InvalidOperationException("No free land for a square near the center.");
    }

    // A built road lies on or right around the block (the new block must not join an older one).
    private static bool Touches(Simulation sim, int x, int y, int width, int height) =>
        BuiltRoads.FirstIn(sim.World!, x - 1, y - 1, width + 2, height + 2) is not null;

    private static void Remove(Simulation sim, int x, int y, int width, int height)
    {
        BuildingEvent removed = BuildingTestWorld.Order(sim, new BuildRoadCommand(x, y, x + width - 1, y + height - 1, RoadClass.Road, Area: true, Remove: true));
        Assert.Equal(BuildResult.Ok, removed.Result);
    }
}
