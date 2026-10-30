using Core.Combat;
using Core.Entities;
using Core.Heroes;
using Core.Save;
using Core.Sim;
using Core.Tests.War;
using Core.Travel;
using static Core.Tests.Travel.TravelTestWorld;

namespace Core.Tests.Travel;

/// <summary>
/// An arrow in flight and the travelling party (audit C-6, 30.10.2026): the members are off the map from the tick they set out,
/// so an arrow shot at one of them before falls without harm and leaves no projectile at a member; a companion that dies on the
/// way all the same (a debug kill) leaves the party; a save written by the old rules with a dead companion in the party loads
/// without it.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TravelArrowTests
{
    // A deadly arrow at `target`, landing `ticks` ticks from now.
    private static void Shoot(Simulation sim, EntityId target, int ticks)
    {
        GameWorld world = sim.World!;
        (int x, int y) = CombatTestWorld.TileOf(sim, target);
        int id = world.Combat.NextProjectileId;
        world.Combat.ProjectilesList.Add(new Projectile(id, EntityId.None, target, (y * world.Size) + x, sim.Tick + ticks, 1000, 1000, 1000));
        world.Combat.NextProjectileId = id + 1;
    }

    private static Simulation Reload(Simulation sim)
    {
        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        return loaded.Simulation!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Req", "FR-SAVE-04")]
    public void AnArrowShotBeforeTheTravelHurtsNoMemberAndEverySaveOnTheWayLoads(bool atHero)
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        GameWorld world = sim.World!;
        EntityId target = atHero ? world.HeroEntity : guard;
        (int x, int y) = Target(sim);
        int hp = world.Combatants.Get(target).Hp;
        Shoot(sim, target, 4);
        TravelRecord travel = Start(sim, (x, y), guard);

        // The arrow's tick passes on the way: no member is hurt, no arrow at a member is left.
        sim.Step(6);
        Assert.True(sim.Entities.IsAlive(guard));
        Assert.True(world.Combatants.Get(target).Hp >= hp);
        Assert.Equal(HeroActivity.Travelling, world.Heroes.Get(world.HeroEntity).Activity);
        Assert.DoesNotContain(world.Combat.Projectiles, p => travel.Members.Contains(p.Target));
        Assert.Equal(travel, world.Factions.Travel);

        // A save on the way loads and arrives in step with the game.
        Simulation copy = Reload(sim);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        int ticks = (int)(travel.ArriveTick - sim.Tick + 5);
        sim.Step(ticks);
        copy.Step(ticks);
        Assert.Null(world.Factions.Travel);
        Assert.Equal(TravelEventKind.Arrived, LastEvent(copy).Kind);
        Assert.True(copy.Entities.IsAlive(guard));
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-WAR-01")]
    public void AnArrowAtAMemberIsGoneTheTickTheMemberSetsOut()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        GameWorld world = sim.World!;
        (int x, int y) = Target(sim);
        Shoot(sim, guard, 50);
        Shoot(sim, world.HeroEntity, 50);
        Start(sim, (x, y), guard);
        Assert.Empty(world.Combat.Projectiles);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-SAVE-04")]
    public void ACompanionThatDiesOnTheWayLeavesTheParty()
    {
        (Simulation sim, EntityId farmer, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        TravelRecord travel = Start(sim, (x, y), guard, farmer);
        sim.Step(3);

        CombatRules.Damage(sim, guard, 100_000, EntityId.None);
        sim.Step();
        Assert.False(sim.Entities.IsAlive(guard));
        Assert.Equal([sim.World!.HeroEntity, farmer], sim.World.Factions.Travel!.Members);

        Simulation copy = Reload(sim);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        int ticks = (int)(travel.ArriveTick - sim.Tick + 5);
        copy.Step(ticks);
        Assert.Equal(TravelEventKind.Arrived, LastEvent(copy).Kind);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-SAVE-04")]
    public void ASaveWithADeadCompanionInThePartyAsTheOldRulesWroteItLoadsWithoutIt()
    {
        (Simulation sim, EntityId farmer, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        TravelRecord travel = Start(sim, (x, y), guard, farmer);
        sim.Step(3);
        CombatRules.Damage(sim, guard, 100_000, EntityId.None);
        sim.Step();

        // Before 30.10.2026 the dead companion stayed in the party and every save until the arrival was refused.
        sim.World!.Factions.Travel = travel;
        Simulation copy = Reload(sim);
        Assert.Equal([copy.World!.HeroEntity, farmer], copy.World.Factions.Travel!.Members);
        copy.Step((int)(travel.ArriveTick - copy.Tick + 5));
        Assert.Equal(TravelEventKind.Arrived, LastEvent(copy).Kind);
        Assert.Null(copy.World.Factions.Travel);
    }
}
