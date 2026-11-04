using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Wave 3 (К10, plan §7): the player's archers use arrows (a board for about twenty shots) out of the main storages; without
/// boards they cannot shoot. Raiders carry their own. The share is a hash of the shooter and the tick: no random numbers.
/// </summary>
public sealed class AmmoTests
{
    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void TheArcherUnitShootsBoardsAboutTwentyShotsEach()
    {
        Simulation sim = Jobs.JobTestWorld.NewSettlement().Sim;
        UnitDef archer = sim.Content.Get<UnitDef>(Id(sim, "unit_archer"));
        Assert.Equal(("lumber", 20), (archer.AmmoItem, archer.ShotsPerAmmo));

        // Over many shots of several shooters the hash takes one board in about twenty.
        int spent = 0;
        int shots = 0;
        for (int index = 1; index <= 8; index++)
        {
            for (long tick = 1000; tick < 3000; tick += 15)
            {
                shots++;
                spent += Ammo.Spends(new EntityId(index, 1), tick, 20) ? 1 : 0;
            }
        }

        Assert.InRange(spent * 1000 / shots, 35, 65);
        Assert.True(Ammo.Spends(new EntityId(3, 1), 77, 1));
        Assert.Equal(Ammo.Spends(new EntityId(5, 2), 4321, 20), Ammo.Spends(new EntityId(5, 2), 4321, 20));
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WithoutBoardsTheArcherDoesNotShootAndThePlayerIsTold()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = MeetingTile(sim);
        EntityId archer = Soldier(sim, "archer", x, y);
        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Hold, (y * world.Size) + x, EntityId.None, CombatStance.Defend, sim.Tick)));
        (int ox, int oy) = PassableAt(sim, x, y, 6);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, (oy * world.Size) + ox, EntityId.None, CombatStance.Hold, sim.Tick)));

        long hour = sim.Calendar.FirstTickOf(sim.Now.Day, sim.Now.Hour + 1);
        while (sim.Tick <= hour + 5)
        {
            sim.Step();
        }

        Assert.DoesNotContain(world.Combat.Projectiles, p => p.Shooter == archer);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OutOfAmmo && e.Subject == archer && e.Name == "lumber");

        // Boards in the storage: it shoots, and the boards go down by about one in twenty shots.
        StockArrows(sim, 5);
        StepUntil(sim, () => world.Combat.Projectiles.Any(p => p.Shooter == archer), 40);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void AnArcherUsesUpTheBoardsAndARaiderNeedsNone()
    {
        Simulation sim = SiegeTestWorld.NewSiege();
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGetId("lumber", out DefId lumber));
        (int x, int y) = MeetingTile(sim);

        // A raider's bow needs nothing out of the player's storages (there is no board).
        Assert.Equal(0, Core.Economy.Seasons.InStorages(sim, world, lumber));
        (int ox, int oy) = PassableAt(sim, x, y, 6);
        EntityId dummy = SiegeTestWorld.Dummy(sim, x, y);
        EntityId raider = Spawn(sim, "orc_archer", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, raider, new CombatOrder(CombatOrderKind.Hold, (oy * world.Size) + ox, EntityId.None, CombatStance.Aggressive, sim.Tick)));
        StepUntil(sim, () => world.Combat.Projectiles.Any(p => p.Shooter == raider && p.Target == dummy), 60);

        // The player's archer shoots two boards away (a fresh orc to shoot at whenever one falls) and then stands.
        StockArrows(sim, 2);
        (int ax, int ay) = PassableAt(sim, x, y, 2);
        EntityId archer = Soldier(sim, "archer", ax, ay);
        Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Hold, (ay * world.Size) + ax, EntityId.None, CombatStance.Defend, sim.Tick)));
        EntityId foe = EntityId.None;
        for (int i = 0; i < 20000 && Core.Economy.Seasons.InStorages(sim, world, lumber) > 0; i++)
        {
            if (!CombatRules.IsAlive(sim, foe))
            {
                foe = Spawn(sim, "orc_warrior", Orc, ox, oy);
                Assert.True(CombatRules.SetOrder(sim, foe, new CombatOrder(CombatOrderKind.Hold, (oy * world.Size) + ox, EntityId.None, CombatStance.Hold, sim.Tick)));
            }

            sim.Step();
        }

        Assert.Equal(0, Core.Economy.Seasons.InStorages(sim, world, lumber));
        for (int i = 0; i < 60; i++)
        {
            sim.Step();
        }

        int next = world.Combat.NextProjectileId;
        for (int i = 0; i < 200; i++)
        {
            sim.Step();
            Assert.DoesNotContain(world.Combat.Projectiles, p => p.Shooter == archer && p.Id >= next);
        }
    }
}
