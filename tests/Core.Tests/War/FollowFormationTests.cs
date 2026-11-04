using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Save;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The hero's squad on the march (27.10.2026, FR-WAR-02): fighters told to follow walk at least at the hero's sprint
/// (<see cref="CombatBalanceDef.FollowSpeedPermille"/>) and each keeps its own cell around the hero
/// (<see cref="CommandOrders.FollowCell"/>), picked anew once the hero is <see cref="CombatBalanceDef.FollowRepathTiles"/> away.
/// </summary>
public sealed class FollowFormationTests
{
    private const int SquadSize = 8;

    // A settlement with a squad of guards and archers by the hero, all told to follow it; the hero's goal 20 tiles away.
    private static (Simulation Sim, EntityId[] Squad, (int X, int Y) Goal) Squad()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        sim.Enqueue(new RevealAllCommand()); // the hero walks only onto explored tiles
        (int hx, int hy) = TileOf(sim, hero);
        var squad = new EntityId[SquadSize];
        for (int i = 0; i < SquadSize; i++)
        {
            (int x, int y) = PassableAt(sim, hx, hy, 1 + (i % 2));
            squad[i] = Soldier(sim, i % 3 == 2 ? "archer" : "guard", x, y);
        }

        sim.Enqueue(new CommandFollowCommand(new UnitSelection(squad)));
        sim.Step();
        Assert.All(squad, s => Assert.Equal(CombatOrderKind.Follow, world.CombatOrders.Get(s).Kind));
        return (sim, squad, PassableAt(sim, hx, hy, 20));
    }

    private static int Distance((int X, int Y) a, (int X, int Y) b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private static bool Settled(Simulation sim, EntityId[] squad) =>
        !sim.World!.Movers.Get(sim.World.HeroEntity).IsMoving && squad.All(s => !sim.World.Movers.Get(s).IsMoving);

    // Steps until the hero and the squad stand still, then a while longer for the late cell checks.
    private static void Settle(Simulation sim, EntityId[] squad)
    {
        StepUntil(sim, () => Settled(sim, squad), 600);
        sim.Step(2 * sim.Content.Combat.ApproachRepathTicks);
        StepUntil(sim, () => Settled(sim, squad), 200);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AFollowerWalksAtLeastAtTheHerosSprint()
    {
        (Simulation sim, EntityId[] squad, (int X, int Y) goal) = Squad();
        GameWorld world = sim.World!;
        HeroBalanceDef hero = sim.Content.Hero;
        sim.Enqueue(new MoveHeroCommand(goal.X, goal.Y, Sprint: true));
        sim.Step();
        EntityId walker = squad.First(s => world.Movers.Get(s).IsMoving);

        Assert.True(AgentMovement.TryGetPace(sim, world, walker, out int stepTicks, out int rate));
        int sprint = Math.Max(Mover.ProgressPerTick, hero.SprintPermille);

        // rate / stepTicks against the hero's sprint, crosswise in integers: never slower, and as fast as the data says.
        Assert.True((long)rate * hero.StepTicks >= (long)sprint * stepTicks);
        Assert.True((long)rate * hero.StepTicks * 1000 >= (long)sprint * stepTicks * sim.Content.Combat.FollowSpeedPermille);

        // Without the order the same resident walks at its own (slower) pace again.
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([walker])));
        sim.Step();
        Assert.True(AgentMovement.TryPlan(sim, world, walker, (goal.Y * world.Size) + goal.X, 0, sprint: false, out Mover planned));
        world.Movers.Get(walker) = planned;
        Assert.True(AgentMovement.TryGetPace(sim, world, walker, out int ownStep, out int ownRate));
        Assert.Equal((sim.Content.Economy.ResidentStepTicks, Mover.ProgressPerTick), (ownStep, ownRate));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void TheSquadKeepsUpWithASprintingHero()
    {
        (Simulation sim, EntityId[] squad, (int X, int Y) goal) = Squad();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        Settle(sim, squad);

        CombatBalanceDef balance = sim.Content.Combat;

        // Wave 2b: the march is a column behind the hero; its last rank is as far as the formation is deep, and when the hero
        // sets off sideways the column turns after it (the old ring had the same leeway of FollowTiles around the hero).
        (int X, int Y)[] facings = [(0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1)];
        int depth = facings.Max(f => Formations.Slots(Formations.Parse(balance.FormationRules.Follow), squad.Length, f.X, f.Y, balance.FormationRules, firstRank: 1)
            .Max(o => Math.Max(Math.Abs(o.Dx), Math.Abs(o.Dy))));
        int keep = depth + balance.FollowTiles + balance.FollowRepathTiles;
        sim.Enqueue(new MoveHeroCommand(goal.X, goal.Y, Sprint: true));
        sim.Step();
        int worst = 0;
        int ticks = 0;
        while (world.Movers.Get(hero).IsMoving)
        {
            sim.Step();
            Assert.True(++ticks < 400, "the hero never arrived");
            (int X, int Y) at = TileOf(sim, hero);
            worst = Math.Max(worst, squad.Max(s => Distance(TileOf(sim, s), at)));
        }

        Assert.True(ticks > 10, "the hero's walk is too short to tell anything");
        Assert.True(worst <= keep, $"a follower fell {worst} tiles behind (at most {keep}) over {ticks} ticks");
        Assert.Equal(goal, TileOf(sim, hero));

        // At the goal the squad closes up behind the hero.
        Settle(sim, squad);
        Assert.All(squad, s => Assert.InRange(Distance(TileOf(sim, s), goal), 1, Math.Max(balance.FollowTiles, depth)));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void EveryFollowerStandsOnItsOwnTile()
    {
        (Simulation sim, EntityId[] squad, (int X, int Y) goal) = Squad();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        int size = world.Size;
        Settle(sim, squad);
        AssertOwnTiles();

        sim.Enqueue(new MoveHeroCommand(goal.X, goal.Y));
        sim.Step();
        Settle(sim, squad);
        AssertOwnTiles();

        // The cells are those of the march (wave 2b, a column by default): every follower behind the hero, facing from the
        // squad's middle towards it, the swordsmen in front of the archers.
        int heroTile = (goal.Y * size) + goal.X;
        int[] cells = squad.Select(s => CommandOrders.FollowCell(sim, world, s, heroTile)).ToArray();
        Assert.Equal(cells, squad.Select(s => (TileOf(sim, s).Y * size) + TileOf(sim, s).X));
        Assert.All(squad, s => Assert.Equal(heroTile, world.CombatOrders.Get(s).Tile));
        (int cx, int cy) = (squad.Sum(s => TileOf(sim, s).X) / squad.Length, squad.Sum(s => TileOf(sim, s).Y) / squad.Length);
        (int fx, int fy) = Formations.Facing(cx, cy, goal.X, goal.Y);
        int Back(EntityId s) => -(((TileOf(sim, s).X - goal.X) * fx) + ((TileOf(sim, s).Y - goal.Y) * fy));
        Assert.All(squad, s => Assert.True(Back(s) >= 1, $"{s} stands beside or ahead of the hero"));
        bool Archer(EntityId s) => world.Residents.Get(s).Profession == Id(sim, "archer");
        Assert.True(squad.Where(Archer).Average(Back) > squad.Where(s => !Archer(s)).Average(Back), "the archers do not march behind the swordsmen");

        void AssertOwnTiles()
        {
            (int X, int Y)[] tiles = squad.Select(s => TileOf(sim, s)).ToArray();
            Assert.Equal(tiles.Length, tiles.Distinct().Count());
            Assert.DoesNotContain(TileOf(sim, hero), tiles);
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AFollowerThatLostItsPlaceHandsItOn()
    {
        (Simulation sim, EntityId[] squad, _) = Squad();
        GameWorld world = sim.World!;
        Settle(sim, squad);
        Position hero = sim.Positions.Get(world.HeroEntity);
        int heroTile = (hero.TileY * world.Size) + hero.TileX;
        EntityId first = squad.MinBy(s => s.Index);
        EntityId second = squad.Where(s => s != first).MinBy(s => s.Index);
        int firstCell = CommandOrders.FollowCell(sim, world, first, heroTile);

        // Released, the first follower no longer counts: the next one takes its cell.
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([first])));
        sim.Step();
        Assert.Equal(firstCell, CommandOrders.FollowCell(sim, world, second, heroTile));
        Assert.Equal(-1, CommandOrders.FollowCell(sim, world, second, -1));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "NFR-04")]
    public void TheMarchIsDeterministicAndASaveOnTheWayContinuesLikeTheRun()
    {
        (Simulation sim, EntityId[] squad, (int X, int Y) goal) = Squad();
        (Simulation twin, _, _) = Squad();
        foreach (Simulation s in new[] { sim, twin })
        {
            s.Enqueue(new MoveHeroCommand(goal.X, goal.Y, Sprint: true));
            s.Step(15);
            Assert.Contains(squad, f => s.World!.Movers.Get(f).IsMoving);
        }

        Assert.Equal(sim.ComputeHashes().Entries, twin.ComputeHashes().Entries);
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        for (int i = 0; i < 200; i++)
        {
            twin.Step();
            copy.Step();
            Assert.Equal(twin.ComputeHashes().Entries, copy.ComputeHashes().Entries);
        }
    }
}
