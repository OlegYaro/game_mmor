using Core.Buildings;
using Core.Economy;
using Core.Entities;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a wave 3а.5, A1-26 «Посад» (without fire): once the player's built walls close the center in, whatever of the settlement stands
/// outside them is the posad — a house there has room around it (decor for prosperity), the raiders rob its storages first, and its folk
/// hide behind the walls at the alarm.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class PosadTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheBuiltRingClosesTheCenterInAndWhatStandsOutsideIsThePosad()
    {
        (Simulation sim, EntityId storage) = ClearingTests.RevealedSettlement();
        RingPlan plan = RingTests.ClearRing(sim);
        Building center = BuildingOf(sim, Construction.FindCenter(sim));
        Assert.Null(Enclosure.Walled(sim));

        // The sites do not close anything in; the built ring does.
        Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        Assert.Null(Enclosure.Walled(sim));
        EntityId house = PosadHouse(sim, plan);
        BuildRing(sim, plan);

        WalledArea walled = Enclosure.Walled(sim)!;
        Assert.NotNull(walled);
        Assert.True(walled.Contains(center.X, center.Y));
        Assert.False(walled.Contains(plan.Left, plan.Top + 1)); // a wall's tile
        Assert.False(walled.Contains(plan.Left - 1, plan.Top + 2));
        Assert.InRange(walled.Tiles, 1, (plan.Right - plan.Left - 1) * (plan.Bottom - plan.Top - 1));
        Assert.True(Enclosure.InPosad(sim, walled, BuildingOf(sim, house)));
        Assert.Equal(IsInside(plan, BuildingOf(sim, storage)), !Enclosure.InPosad(sim, walled, BuildingOf(sim, storage)));
        Assert.False(Enclosure.InPosad(sim, walled, center));
        Assert.False(Enclosure.InPosad(sim, null, BuildingOf(sim, house)));

        // A wall taken down opens the ring: no posad any more.
        EntityId wall = sim.World!.Tiles.GetOccupant(plan.Left, plan.Top + 1);
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(wall)).Result);
        Assert.Null(Enclosure.Walled(sim));
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void AHouseInThePosadHasRoomAroundIt()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = RingTests.ClearRing(sim);
        Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        EntityId house = PosadHouse(sim, plan);
        StepUntilActive(sim, house);
        long before = Prosperity.Compute(sim).Of(ProsperityPart.Decor)!.Value.Value;

        BuildRing(sim, plan);

        long after = Prosperity.Compute(sim).Of(ProsperityPart.Decor)!.Value.Value;
        Assert.Equal(before + sim.Content.Prosperity.PosadDecor, after);
        Assert.True(sim.Content.Prosperity.PosadDecor > 0);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheRaidersWeighTheLoadsOfThePosadAboveTheTownsAndThePosadsFolkHideBehindTheWalls()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = RingTests.ClearRing(sim);
        Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        EntityId house = PosadHouse(sim, plan);
        StepUntilActive(sim, house);
        BuildRing(sim, plan);
        WalledArea? walled = Enclosure.Walled(sim);
        Building inside = BuildingOf(sim, Construction.FindCenter(sim));

        Assert.Equal(100L * sim.Content.Raids.PosadLootPermille / 1000, RaidTactics.LootValue(sim, walled, BuildingOf(sim, house), 100));
        Assert.Equal(100, RaidTactics.LootValue(sim, walled, inside, 100));
        Assert.Equal(100, RaidTactics.LootValue(sim, null, BuildingOf(sim, house), 100));
        Assert.True(sim.Content.Raids.PosadLootPermille > 1000);

        // The alarm: a villager of the posad walks to the center, not to its house outside the walls.
        EntityId villager = Spawn(sim, "builder");
        Assert.Equal(house, sim.World!.Residents.Get(villager).Home);
        sim.Enqueue(new SetAlarmCommand(true));
        StepUntil(sim, () => sim.World.Residents.Get(villager).State == ResidentState.Sheltered, 3000);
        Position p = sim.Positions.Get(villager);
        Building home = BuildingOf(sim, house);
        Assert.True(Storages.DistanceSquared(sim.Content, inside, p.TileX, p.TileY) < Storages.DistanceSquared(sim.Content, home, p.TileX, p.TileY),
            $"the villager hid at {p.TileX},{p.TileY}: the center is at {inside.X},{inside.Y}, its house at {home.X},{home.Y}");
    }

    // A house placed (paid) outside the ring, near its east side, inside the territory.
    internal static EntityId PosadHouse(Simulation sim, RingPlan plan)
    {
        UnlockEraOf(sim, "house");
        GiveCost(sim, "house", 1);
        (int x, int y) = FindTile(sim, (tx, ty) => (tx > plan.Right + 2 || tx + 1 < plan.Left - 2 || ty > plan.Bottom + 2 || ty + 1 < plan.Top - 2)
            && Math.Abs(tx - plan.Right) < 12 && Math.Abs(ty - plan.Bottom) < 12 && Construction.CheckOrder(sim, "house", tx, ty, 0).IsReady);
        return Place(sim, "house", x, y, give: false);
    }

    // Gives the ring's wood and runs until every site of it stands.
    internal static void BuildRing(Simulation sim, RingPlan plan)
    {
        GameWorld world = sim.World!;
        Give(sim, "wood", plan.Cost.Single(c => c.Item == "wood").Count);
        StepUntil(sim, () => world.BlueprintQueue.Count == 0 && plan.Pieces.All(p => world.Buildings.TryGet(world.Tiles.GetOccupant(p.X, p.Y), out Building b)
            && b.State == BuildingState.Active), 5000);
    }

    private static bool IsInside(RingPlan plan, Building b) => b.X > plan.Left && b.X < plan.Right && b.Y > plan.Top && b.Y < plan.Bottom;
}
