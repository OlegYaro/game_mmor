using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Step 3a, A1-26 «Посад»: a house placed outside the walls that close the center in costs less
/// (<c>construction.json</c> <c>posadHousingDiscountPermille</c>). The building keeps the discount it was placed with, so the payment,
/// the blueprint queue, the cancel and the demolition all count what was really paid: no order of walls, moves and cancels gives back more
/// than went in.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class PosadDiscountTests
{
    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void AHouseOutsideTheWallsCostsLessAndACancelGivesBackWhatItTook()
    {
        (Simulation sim, RingPlan plan) = WalledTown();
        int permille = sim.Content.Construction.PosadHousingDiscountPermille;
        Assert.InRange(permille, 1, Construction.MaxDiscount);
        BuildingDef house = Def(sim, "house");
        (int x, int y) = OutsideSpot(sim, plan);
        (int ix, int iy) = InsideSpot(sim, plan);

        // Only a house, only outside the walls.
        Assert.Equal(permille, Construction.PosadDiscountAt(sim, house, x, y, 0));
        Assert.Equal(0, Construction.PosadDiscountAt(sim, house, ix, iy, 0));
        Assert.Equal(0, Construction.PosadDiscountAt(sim, Def(sim, "storage"), x, y, 0));
        IReadOnlyList<ItemAmountDef> full = house.Levels[0].Cost;
        IReadOnlyList<ItemAmountDef> reduced = Construction.FirstCost(house, permille);
        Assert.Equal(full.Select(c => c.Count - (c.Count * permille / 1000)), reduced.Select(c => c.Count));
        Assert.All(reduced, c => Assert.True(c.Count >= 1));

        // The order takes the reduced price and the site remembers it.
        int before = Count(sim, "wood");
        PlacementResult check = Construction.CheckOrder(sim, "house", x, y, 0);
        Assert.Equal((true, permille), (check.IsReady, check.Discount));
        EntityId site = Place(sim, "house", x, y, give: false);
        int paid = reduced.Single(c => c.Item == "wood").Count;
        Assert.Equal(before - paid, Count(sim, "wood"));
        Assert.Equal(permille, BuildingOf(sim, site).Discount);
        Assert.Equal(reduced, Construction.FirstCost(sim.Content, BuildingOf(sim, site)));

        // The cancel gives back what was paid, not the data's price.
        Assert.Equal(BuildResult.Ok, Order(sim, new CancelBuildingCommand(site)).Result);
        Assert.Equal(before, Count(sim, "wood"));

        // Inside the walls the price is whole.
        EntityId inside = Place(sim, "house", ix, iy, give: false);
        Assert.Equal(before - full.Single(c => c.Item == "wood").Count, Count(sim, "wood"));
        Assert.Equal(0, BuildingOf(sim, inside).Discount);
    }

    // The exploit «поставить в посаде, потом обвести стеной»: whatever the walls do afterwards, the house gives back a share of what it took.
    [Fact]
    [Trait("Req", "FR-BUILD-12")]
    public void ChangingTheWallsAfterwardsNeverPrintsMaterials()
    {
        (Simulation sim, RingPlan plan) = WalledTown();
        (int x, int y) = OutsideSpot(sim, plan);
        int start = Count(sim, "wood");
        EntityId house = Place(sim, "house", x, y, give: false);
        int paid = start - Count(sim, "wood");
        StepUntilActive(sim, house);

        // The ring goes (the house is no posad any more), and the house with it: the refund is the demolition share of what was paid.
        EntityId wall = sim.World!.Tiles.GetOccupant(plan.Left, plan.Top + 1);
        int wallRefund = Construction.Refund(Def(sim, "wall"), 1, 1, sim.Content.Construction.DemolishRefundPermille).Where(c => c.Item == "wood").Sum(c => c.Count);
        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(wall)).Result);
        Assert.Null(Enclosure.Walled(sim));
        int beforeDemolition = Count(sim, "wood");
        Assert.Equal(start - paid + wallRefund, beforeDemolition);

        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(house)).Result);

        int back = Count(sim, "wood") - beforeDemolition;
        Assert.Equal(paid * sim.Content.Construction.DemolishRefundPermille / 1000, back);
        Assert.True(back <= paid, $"the house took {paid} wood and gave back {back}");

        // The same house at the full price gives back more: the discount is what makes the difference, not the place.
        int fullBack = Construction.Refund(Def(sim, "house"), 1, 1, sim.Content.Construction.DemolishRefundPermille).Single(c => c.Item == "wood").Count;
        Assert.True(back < fullBack);
    }

    // The exploit «поставить в посаде, потом перенести за стену»: the move pays the rest, and a move inside the posad pays nothing.
    [Fact]
    [Trait("Req", "FR-BUILD-13")]
    public void CarryingAPosadHouseBehindTheWallsPaysTheRestOfItsPrice()
    {
        (Simulation sim, RingPlan plan) = WalledTown();
        (int x, int y) = OutsideSpot(sim, plan);
        int start = Count(sim, "wood");
        EntityId house = Place(sim, "house", x, y, give: false);
        int paid = start - Count(sim, "wood");
        int full = Def(sim, "house").Levels[0].Cost.Single(c => c.Item == "wood").Count;
        StepUntilActive(sim, house);
        (int ix, int iy) = InsideSpot(sim, plan, house);
        (int ox, int oy) = OutsideSpot(sim, plan, house);

        // Within the posad: free, the discount stays.
        Assert.Empty(Construction.MoveSurcharge(sim, BuildingOf(sim, house), ox, oy, 0));
        Assert.Equal([new ItemAmountDef("wood", full - paid)], Construction.MoveSurcharge(sim, BuildingOf(sim, house), ix, iy, 0));

        // Behind the walls without the rest in the stores: refused; with it: paid, and the house is a full-price one.
        Spend(sim, "wood", Count(sim, "wood"));
        Assert.Equal(BuildResult.NotEnoughMaterials, Construction.CheckPlacement(sim, "house", ix, iy, 0, house).Reason);
        Assert.True(Construction.CheckPlacement(sim, "house", ox, oy, 0, house).IsOk);
        Give(sim, "wood", full - paid);
        Assert.Equal(BuildResult.Ok, Order(sim, new MoveBuildingCommand(house, ix, iy, 0)).Result);
        Assert.Equal(0, Count(sim, "wood"));
        Assert.Equal(0, BuildingOf(sim, house).Discount);
        StepUntilActive(sim, house);

        Assert.Equal(BuildResult.Ok, Order(sim, new DemolishBuildingCommand(house)).Result);
        Assert.Equal(full * sim.Content.Construction.DemolishRefundPermille / 1000, Count(sim, "wood"));
        Assert.True(Count(sim, "wood") <= full);
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-SAVE-04")]
    public void ABlueprintInThePosadWaitsForTheReducedPriceAndIsSavedWithIt()
    {
        (Simulation sim, RingPlan plan) = WalledTown();
        int permille = sim.Content.Construction.PosadHousingDiscountPermille;
        (int x, int y) = OutsideSpot(sim, plan);
        Spend(sim, "wood", Count(sim, "wood"));

        PlacementResult check = Construction.CheckOrder(sim, "house", x, y, 0);
        Assert.Equal((true, true, permille), (check.IsOk, check.Waits, check.Discount));
        EntityId site = Place(sim, "house", x, y, give: false);
        IReadOnlyList<ItemAmountDef> reduced = Construction.FirstCost(Def(sim, "house"), permille);
        Assert.Equal(reduced, Blueprints.StatusOf(sim, site)!.Value.Missing);

        // Part of the price comes: the site holds it, and a save keeps the discount with the site.
        Give(sim, "wood", 5);
        sim.Step();
        Assert.Equal(reduced.Single().Count - 5, Blueprints.StatusOf(sim, site)!.Value.Missing.Single().Count);
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), Quiet);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Equal(permille, loaded.Simulation!.World!.Buildings.Get(site).Discount);
        Assert.Null(loaded.Simulation.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        // The rest comes: the site starts having taken the reduced price, no more.
        Give(sim, "wood", reduced.Single().Count);
        sim.Step();
        Assert.Null(Blueprints.Of(sim.World!, site));
        Assert.Equal(5, Count(sim, "wood"));

        // The discount is state.
        Core.Determinism.SubsystemHashes before = sim.ComputeHashes();
        sim.World!.Buildings.Get(site) = BuildingOf(sim, site) with { Discount = 0 };
        Assert.NotNull(sim.ComputeHashes().FindFirstMismatch(before));
    }

    // A settlement whose center stands inside a built ring of walls, in the era of the house, with wood for two houses in the backpack.
    private static (Simulation Sim, RingPlan Plan) WalledTown()
    {
        (Simulation sim, _) = ClearingTests.RevealedSettlement();
        RingPlan plan = RingTests.ClearRing(sim);
        Order(sim, new PlaceRingCommand(plan.Left, plan.Top, plan.Right, plan.Bottom));
        PosadTests.BuildRing(sim, plan);
        Assert.NotNull(Enclosure.Walled(sim));
        UnlockEraOf(sim, "house");
        GiveCost(sim, "house", 1);
        GiveCost(sim, "house", 1);
        return (sim, plan);
    }

    // A free place for a house (or for moving `moving`) outside the ring, not touching it.
    private static (int X, int Y) OutsideSpot(Simulation sim, RingPlan plan, EntityId moving = default) =>
        FindTile(sim, (tx, ty) => (tx > plan.Right + 2 || tx + 1 < plan.Left - 2 || ty > plan.Bottom + 2 || ty + 1 < plan.Top - 2)
            && Math.Abs(tx - plan.Right) < 14 && Math.Abs(ty - plan.Bottom) < 14 && Fits(sim, tx, ty, moving));

    // A free place for a house (or for moving `moving`) inside the ring.
    private static (int X, int Y) InsideSpot(Simulation sim, RingPlan plan, EntityId moving = default)
    {
        WalledArea walled = Enclosure.Walled(sim)!;
        return FindTile(sim, (tx, ty) => tx > plan.Left && tx + 1 < plan.Right && ty > plan.Top && ty + 1 < plan.Bottom && walled.Contains(tx, ty)
            && Fits(sim, tx, ty, moving));
    }

    // The place takes the house whatever the stores hold (the materials are the test's business).
    private static bool Fits(Simulation sim, int x, int y, EntityId moving) =>
        (moving == default ? Construction.CheckOrder(sim, "house", x, y, 0) : Construction.CheckPlacement(sim, "house", x, y, 0, moving)).Reason
            is BuildResult.Ok or BuildResult.NotEnoughMaterials
        && Construction.CheckOrder(sim, "house", x, y, 0).Clearing == 0;

    private static BuildingDef Def(Simulation sim, string id)
    {
        Assert.True(sim.Content.TryGet(id, out BuildingDef def));
        return def;
    }

    // Takes `count` of the item out of the player's stores (the backpack, then the storages), as a payment would.
    private static void Spend(Simulation sim, string item, int count)
    {
        if (count > 0)
        {
            BuildingRules.Spend(sim, [new ItemAmountDef(item, count)]);
        }
    }
}
