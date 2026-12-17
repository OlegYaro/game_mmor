using Core.Entities;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.War;
using Game.Battle;
using Game.Gameplay;
using Game.Ui;

namespace Core.Tests.Ui;

/// <summary>
/// The ring of orders at the cursor (UI v2 wave 6, FINAL-SPEC §5.7): the slots stand evenly from the top clockwise and a pointer falls into
/// the slot of its angle only between the dead centre and the reach; the ring is moved in to fit the canvas. It offers its orders in ring
/// order — seven in the city, six in the battle (no release or follow there, go round instead) — with the key the table gives an order, if
/// any (step 2 wave 2.7), opened by Z in both contexts; and it says why an order cannot be given in a quiet town without walls, towers or
/// enemies.
/// </summary>
public sealed class RingTests
{
    private static KeysFile Keys => KeysFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, KeysFile.Folder, KeysFile.FileName)));

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheSlotsStandFromTheTopClockwiseAndAPointerFallsIntoTheSlotOfItsAngle()
    {
        Assert.Equal(RingMath.Top, RingMath.SlotAngle(0, 7), 4);
        (float x, float y) = RingMath.At(RingMath.SlotAngle(0, 4), 100);
        Assert.Equal((0f, -100f), (MathF.Round(x), MathF.Round(y)));
        (x, y) = RingMath.At(RingMath.SlotAngle(1, 4), 100);
        Assert.Equal((100f, 0f), (MathF.Round(x), MathF.Round(y)));

        // Straight up is the first, right the second of four; the centre and far away are none.
        Assert.Equal(0, RingMath.SlotAt(0, -120, 4, 50, 200));
        Assert.Equal(1, RingMath.SlotAt(120, 5, 4, 50, 200));
        Assert.Equal(2, RingMath.SlotAt(0, 120, 4, 50, 200));
        Assert.Equal(3, RingMath.SlotAt(-120, 0, 4, 50, 200));
        Assert.Equal(-1, RingMath.SlotAt(10, 10, 4, 50, 200));
        Assert.Equal(-1, RingMath.SlotAt(300, 0, 4, 50, 200));
        Assert.Equal(-1, RingMath.SlotAt(0, -120, 0, 50, 200));

        // Every slot's own centre falls into it.
        for (int i = 0; i < 7; i++)
        {
            (x, y) = RingMath.At(RingMath.SlotAngle(i, 7), 150);
            Assert.Equal(i, RingMath.SlotAt(x, y, 7, 66, 226));
        }
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheRingIsMovedInToFitTheCanvas()
    {
        Assert.Equal((300f, 780f), RingMath.FitCentre(10, 1000, 1920, 1080, 300));
        Assert.Equal((960f, 540f), RingMath.FitCentre(960, 540, 1920, 1080, 300));
        Assert.Equal((200f, 300f), RingMath.FitCentre(50, 50, 400, 1080, 300));
    }

    // Step 2 wave 2.7 (UX-03, CUT-34): the ring keeps its orders though the key table lost Y, R and G in the city and E and Y in the battle;
    // an order shows its key only where the table gives one, and no two orders share a key.
    [Fact]
    [Trait("Req", "FR-UI")]
    public void TheRingOffersItsOrdersWithTheKeysTheTableStillGivesThem()
    {
        KeysFile keys = Keys;
        Assert.Equal([RingOrders.Hold, RingOrders.Attack, RingOrders.Wall, RingOrders.Tower, RingOrders.Retreat, RingOrders.Release, RingOrders.Follow],
            RingOrders.For(KeyContext.City));
        Assert.Equal([RingOrders.Hold, RingOrders.Attack, RingOrders.Wall, RingOrders.Tower, RingOrders.Retreat, RingOrders.Flank, RingOrders.Await],
            RingOrders.For(KeyContext.Battle));
        Assert.Empty(RingOrders.For(KeyContext.Map));
        foreach (KeyContext context in new[] { KeyContext.City, KeyContext.Battle })
        {
            string[] shown = [.. RingOrders.For(context).Select(a => RingOrders.KeyOf(keys, context, a)).OfType<string>()];
            Assert.Equal(shown.Length, shown.Distinct().Count());
            Assert.Equal("order_ring", keys.ActionOf(context, "Z", selection: true));
            Assert.Null(keys.ActionOf(context, "Z", selection: false));
        }

        // H, Q, T and X in the city and the battle; the tower, release, follow and go round live on the ring only.
        Assert.Equal(["H", "Q", "T", null, "X", null, null], RingOrders.For(KeyContext.City).Select(a => RingOrders.KeyOf(keys, KeyContext.City, a)));
        Assert.Equal(["H", "Q", "T", null, "X", null, null], RingOrders.For(KeyContext.Battle).Select(a => RingOrders.KeyOf(keys, KeyContext.Battle, a)));
        Assert.Equal("hold", RingOrders.IconOf(RingOrders.Await)); // wave 4.7: «ждать знака» is drawn with the hold's picture
        Assert.Equal("wall", RingOrders.IconOf(RingOrders.Wall));
        Assert.Equal("march", RingOrders.IconOf(RingOrders.Flank));
        Assert.Equal("hold", RingOrders.IconOf(RingOrders.Hold));
        Assert.Equal("ui.ring.refused.no_tower", RingOrders.RefusalKey(RingOrders.NoTower));
        Assert.Equal("ui.squad.refused.no_wall", RingOrders.RefusalKey(BattleOrders.NoWall));
        Assert.Equal("ui.ring.order.take_wall", RingOrders.LabelKey(RingOrders.Wall));
    }

    [Fact]
    [Trait("Req", "FR-UI")]
    [Trait("Req", "FR-WAR-02")]
    public void InAQuietTownWithoutWallsOrEnemiesTheRingSaysWhyTheirOrdersCannotBeGiven()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 1, guards: 3);
        EntityId[] guards = [.. sim.World!.Residents.Entities.ToArray().Where(e => sim.Content.Get(sim.World.Residents.Get(e).Profession).Id == "guard")];
        Assert.Equal(3, guards.Length);
        Assert.Null(RingOrders.WhyNot(sim, guards, RingOrders.Hold, battle: false, theatre: null));
        Assert.Null(RingOrders.WhyNot(sim, guards, RingOrders.Release, battle: false, theatre: null));
        Assert.Equal(BattleOrders.NoWall, RingOrders.WhyNot(sim, guards, RingOrders.Wall, battle: false, theatre: null));
        Assert.Equal(RingOrders.NoTower, RingOrders.WhyNot(sim, guards, RingOrders.Tower, battle: false, theatre: null));
        Assert.Contains(RingOrders.WhyNot(sim, guards, RingOrders.Attack, battle: false, theatre: null), new[] { RingOrders.NoSquad, BattleOrders.NoEnemy });
        Assert.Equal(EntityId.None, RingOrders.NearestDefense(sim, RingOrders.Middle(sim, guards), RingOrders.TowerKind));
        Assert.Equal((-1, -1), RingOrders.Middle(sim, []));
        (int mx, int my) = RingOrders.Middle(sim, guards);
        Assert.InRange(mx, 0, sim.World.Size - 1);
        Assert.InRange(my, 0, sim.World.Size - 1);
    }
}
