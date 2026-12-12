using Core.Combat;
using Core.Entities;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// A shooter and a wall between it and its target (step 3b, wave 3б.2, found in the quick gauge: the design bot's three archers stood
/// four tiles from the camp's last warrior behind the palisade for a whole day, the warrior healed, the plunder never began and the
/// campaign timed out while an orc raid took the empty town). Within its range but without a line of fire a shooter walks to the
/// nearest tile it can reach from which it can shoot (over the gate, up the stairs); a shooter that cannot get one leaves that target
/// for another, or for its order.
/// </summary>
public sealed class FiringPositionTests
{
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Req", "FR-WAR-06")]
    public void AnArcherWithAWallBetweenWalksToWhereItCanShoot()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 11, 17, level: false);
        Ring(sim, x + 1, y + 7, 9); // walls round, the gate on the south side, the stairs inside
        EntityId orc = Holding(sim, Spawn(sim, "orc_warrior", Orc, x + 5, y + 10));
        EntityId archer = Soldier(sim, "archer", x + 5, y + 3);
        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Objective, Tile(sim, x + 5, y + 3), EntityId.None, CombatStance.Aggressive, sim.Tick)));
        int range = WeaponTiers.StatsOf(sim, archer, CombatantOf(sim, archer), 0).Range;
        Assert.InRange(AgentMovement.Distance(x + 5, y + 3, x + 5, y + 10), 1, range);
        Assert.False(world.SiegeHooks.LineOfFire(Tile(sim, x + 5, y + 3), Tile(sim, x + 5, y + 10))); // the north wall stands between

        int full = CombatantOf(sim, orc).Hp;
        StepUntil(sim, () => CombatantOf(sim, orc).Hp < full, 1500);
        (int ax, int ay) = TileOf(sim, archer);
        Assert.NotEqual((x + 5, y + 3), (ax, ay));
        Assert.True(world.SiegeHooks.LineOfFire(Tile(sim, ax, ay), Tile(sim, x + 5, y + 10)), $"shot from {ax},{ay} without a line of fire");
    }

    [Fact]
    [Trait("Req", "FR-WAR-15")]
    public void AnArcherThatCannotGetALineOfFireLeavesTheTargetForItsOrder()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 11, 17, level: false);
        Ring(sim, x + 1, y + 7, 9);
        EntityId orc = Holding(sim, Spawn(sim, "orc_warrior", Orc, x + 5, y + 10));
        EntityId archer = Soldier(sim, "archer", x + 5, y + 3);

        // Shut out: the archer may not leave its tile's ring (its way is walled in), so no tile it can get to sees the orc.
        foreach ((int dx, int dy) in new[] { (-1, -1), (0, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (0, 1), (1, 1) })
        {
            Fort(sim, "wall", x + 5 + dx, y + 3 + dy);
        }

        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Objective, Tile(sim, x + 5, y + 3), EntityId.None, CombatStance.Aggressive, sim.Tick)));
        int full = CombatantOf(sim, orc).Hp;
        sim.Step(sim.Content.Combat.ThinkIntervalTicks * 4);
        Assert.Equal(full, CombatantOf(sim, orc).Hp);
        Assert.Equal(EntityId.None, CombatantOf(sim, archer).Target);
    }

    // A fighter that holds its tile and does not leave it.
    private static EntityId Holding(Simulation sim, EntityId fighter)
    {
        (int fx, int fy) = TileOf(sim, fighter);
        Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, Tile(sim, fx, fy), EntityId.None, CombatStance.Hold, sim.Tick)));
        return fighter;
    }
}
