using Core.Combat;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Replay;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The player's orders in command mode (slice C5, FR-WAR-02, FR-WAR-14, <c>docs/research/command-mode.md</c>):
/// <see cref="CommandOrders"/> and the squad snapshot.
/// </summary>
public sealed class CommandOrderTests
{
    // Two idle guards and an idle farmer at the meeting tile; the goal of the moves 8 tiles away.
    private static (Simulation Sim, EntityId A, EntityId B, (int X, int Y) Goal) TwoGuards()
    {
        Simulation sim = NewSettlement();
        (int mx, int my) = MeetingTile(sim);
        EntityId a = Soldier(sim, "guard", mx, my);
        (int bx, int by) = PassableAt(sim, mx, my, 1);
        EntityId b = Soldier(sim, "guard", bx, by);
        return (sim, a, b, PassableAt(sim, mx, my, 8));
    }

    private static UnitSelection Units(params EntityId[] units) => new(units);

    private static CombatOrder OrderOf(Simulation sim, EntityId entity) => sim.World!.CombatOrders.Get(entity);

    private static int Tile(Simulation sim, (int X, int Y) at) => (at.Y * sim.World!.Size) + at.X;

    private static CombatEvent[] EventsSince(GameWorld world, long sequence) => world.CombatEvents.Where(e => e.Sequence > sequence).ToArray();

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-14")]
    public void OrdersGivenOnPauseRunOnTheNextTickInTheOrderTheyWereGiven()
    {
        foreach (bool holdFirst in new[] { false, true })
        {
            (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
            var scheduler = new TickScheduler(sim.Content.Time.TicksPerSecond);
            scheduler.IsPaused = true;
            long pausedAt = sim.Tick;

            // On pause the game only queues: every order gets the next tick and the next number.
            ISimCommand move = UnitOrderTestExtensions.MoveOf(sim, Units(a, b), goal.X, goal.Y);
            ISimCommand hold = UnitOrderCommand.Hold(Units(a));
            foreach (ISimCommand command in holdFirst ? new[] { hold, move } : new[] { move, hold })
            {
                sim.Enqueue(command);
            }

            sim.Enqueue(UnitOrderCommand.Release(Units(b)));
            Assert.Equal(0, scheduler.AdvanceMilliseconds(500));
            Assert.Equal(pausedAt, sim.Tick);
            Assert.All(sim.PendingCommands, p => Assert.Equal(pausedAt + 1, p.ExecuteTick));
            Assert.Equal(sim.PendingCommands.Select(p => p.Sequence).Order(), sim.PendingCommands.Select(p => p.Sequence));
            Assert.False(sim.World!.CombatOrders.Has(a));

            // Unpaused: the first tick carries all three out in that order.
            scheduler.IsPaused = false;
            Assert.True(scheduler.AdvanceMilliseconds(100) >= 1);
            sim.Step();

            Assert.Empty(sim.PendingCommands);
            CombatOrder order = OrderOf(sim, a);
            Assert.Equal(pausedAt + 1, order.IssuedTick);
            Assert.Equal(holdFirst ? CombatOrderKind.Move : CombatOrderKind.Hold, order.Kind);
            Assert.False(sim.World.CombatOrders.Has(b)); // released after its move
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AMoveSendsEveryFighterToItsOwnCellAndHoldsThere()
    {
        Simulation sim = NewSettlement();
        (int mx, int my) = MeetingTile(sim);
        var guards = new List<EntityId>();
        for (int i = 0; i < 10; i++)
        {
            (int x, int y) = PassableAt(sim, mx, my, 1 + (i / 8));
            guards.Add(Soldier(sim, i % 3 == 2 ? "archer" : "guard", x, y));
        }

        (int gx, int gy) = PassableAt(sim, mx, my, 9);
        sim.EnqueueMove(new UnitSelection(guards), gx, gy);
        sim.Step();

        GameWorld world = sim.World!;
        int[] cells = guards.Select(g => OrderOf(sim, g).Tile).ToArray();
        Assert.Equal(cells.Length, cells.Distinct().Count());
        Assert.Equal(Tile(sim, (gx, gy)), cells[0]); // the first fighter gets the goal itself
        Assert.All(cells, c => Assert.True(world.Pathfinder.Grid.IsPassable(c) && world.Pathfinder.IsReachable(Tile(sim, (mx, my)), c)));
        Assert.All(cells, c => Assert.InRange(AgentMovementDistance(sim, c, (gx, gy)), 0, 3));
        Assert.All(guards, g => Assert.True(world.Movers.Get(g).IsMoving || OrderOf(sim, g).Kind == CombatOrderKind.Hold));

        // A second group sent to the same goal does not take the cells of the first.
        (int x2, int y2) = PassableAt(sim, mx, my, 2);
        EntityId late = Soldier(sim, "guard", x2, y2);
        sim.EnqueueMove(Units(late), gx, gy);
        sim.Step();
        Assert.DoesNotContain(OrderOf(sim, late).Tile, cells);

        // Everyone arrives, each on its own tile, and holds there as a post of the player (25.10.2026: a melee fighter on
        // the ground defends it, it fights what comes within the leash and walks back).
        StepUntil(sim, () => guards.Append(late).All(g => !world.Movers.Get(g).IsMoving), 600);
        sim.Step();
        (int, int)[] standing = guards.Append(late).Select(g => TileOf(sim, g)).ToArray();
        Assert.Equal(standing.Length, standing.Distinct().Count());
        Assert.All(guards.Append(late), g => Assert.Equal((CombatOrderKind.Hold, sim.World!.Residents.Get(g).Profession == Id(sim, "archer") ? CombatStance.Hold : CombatStance.Defend, true),
            (OrderOf(sim, g).Kind, OrderOf(sim, g).Stance, OrderOf(sim, g).ByPlayer)));
    }

    private static int AgentMovementDistance(Simulation sim, int tile, (int X, int Y) to) =>
        Math.Max(Math.Abs((tile % sim.World!.Size) - to.X), Math.Abs((tile / sim.World.Size) - to.Y));

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void FormationCellsGrowOutwardsWithoutRepeats()
    {
        IReadOnlyList<(int Dx, int Dy)> offsets = CommandOrders.FormationOffsets;
        Assert.Equal((0, 0), offsets[0]);
        Assert.Equal(offsets.Count, offsets.Distinct().Count());
        Assert.True(offsets.Count >= 4 * 64);
        for (int i = 1; i < offsets.Count; i++)
        {
            Assert.True((offsets[i - 1].Dx * offsets[i - 1].Dx) + (offsets[i - 1].Dy * offsets[i - 1].Dy) <= (offsets[i].Dx * offsets[i].Dx) + (offsets[i].Dy * offsets[i].Dy));
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AMoveOnlyUsesCellsOnTheMap()
    {
        (Simulation sim, EntityId a, EntityId b, _) = TwoGuards();
        long seen = sim.World!.LastCombatEventSequence;
        int size = sim.World.Size;
        sim.Enqueue(UnitOrderCommand.Move(Units(a, b), -1));
        sim.Enqueue(UnitOrderCommand.Move(Units(a, b), size * size));
        sim.EnqueueMove(Units(a, b), 0, 0);
        sim.Step();

        CombatEvent[] rejected = [.. EventsSince(sim.World, seen).Where(e => e.Kind == CombatEventKind.CommandRejected)];
        Assert.Equal(2, rejected.Length);
        Assert.All(rejected, e => Assert.Equal((UnitOrderCommand.KindName, CommandOrders.OffMap), (e.Name, e.Reason)));
        Assert.All(new[] { a, b }, g => Assert.True(sim.World.CombatOrders.Has(g)));
        Assert.All(new[] { a, b }, g => Assert.InRange(AgentMovementDistance(sim, OrderOf(sim, g).Tile, (0, 0)), 0, CommandOrders.FormationRadius));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AnOrderOutsideTheFiveIsRefusedAndChangesNothing()
    {
        // Step 4 wave 4.1: one unit_order carries the five orders; a value past them (a hand-made replay) is refused as a whole.
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        long seen = sim.World!.LastCombatEventSequence;
        sim.Enqueue(new UnitOrderCommand(Units(a, b), (UnitOrder)99, (goal.Y * sim.World.Size) + goal.X, EntityId.None));
        sim.Step();

        CombatEvent rejected = Assert.Single(EventsSince(sim.World, seen), e => e.Kind == CombatEventKind.CommandRejected);
        Assert.Equal((UnitOrderCommand.KindName, CommandOrders.UnknownOrder), (rejected.Name, rejected.Reason));
        Assert.Equal(0, sim.World.CombatOrders.Count);
        Assert.Equal(UnitOrderNames.Orders.Count, Enum.GetValues<UnitOrder>().Length);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void MoreThanTheLimitOrNoFightersTurnTheWholeOrderDown()
    {
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        int limit = sim.Content.Combat.MaxCommandUnits;
        var tooMany = new List<EntityId> { a, b };
        for (int i = 0; tooMany.Count <= limit; i++)
        {
            tooMany.Add(new EntityId(1000 + i, 1));
        }

        long seen = sim.World!.LastCombatEventSequence;
        sim.EnqueueMove(new UnitSelection(tooMany), goal.X, goal.Y);
        sim.Enqueue(UnitOrderCommand.Hold(new UnitSelection(tooMany)));
        sim.Enqueue(UnitOrderCommand.Attack(new UnitSelection(tooMany), a));
        sim.Enqueue(UnitOrderCommand.Release(new UnitSelection(tooMany)));
        sim.Enqueue(UnitOrderCommand.Follow(new UnitSelection(tooMany)));
        sim.Enqueue(UnitOrderCommand.Hold(default));
        sim.Step();

        CombatEvent[] events = EventsSince(sim.World, seen);
        Assert.Equal(limit + 1, tooMany.Count);
        Assert.Equal(
            [
                (UnitOrderCommand.KindName, CommandOrders.TooManyUnits), (UnitOrderCommand.KindName, CommandOrders.TooManyUnits),
                (UnitOrderCommand.KindName, CommandOrders.TooManyUnits), (UnitOrderCommand.KindName, CommandOrders.TooManyUnits),
                (UnitOrderCommand.KindName, CommandOrders.TooManyUnits), (UnitOrderCommand.KindName, CommandOrders.NoUnits),
            ],
            events.Select(e => (e.Name, e.Reason)));
        Assert.All(events, e => Assert.Equal(CombatEventKind.CommandRejected, e.Kind));
        Assert.Equal(0, sim.World.CombatOrders.Count);

        // Exactly the limit is carried out: the guards take it, every stale id is skipped.
        tooMany.RemoveAt(tooMany.Count - 1);
        seen = sim.World.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Hold(new UnitSelection(tooMany)));
        sim.Step();
        Assert.True(sim.World.CombatOrders.Has(a) && sim.World.CombatOrders.Has(b));
        Assert.Equal(Math.Min(limit - 2, GameWorld.CombatEventCapacity), EventsSince(sim.World, seen).Count(e => e.Reason == CommandOrders.Stale));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void StaleDeadForeignAndCivilianIdsAreSkippedWithAnEvent()
    {
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        GameWorld world = sim.World!;
        (int mx, int my) = MeetingTile(sim);
        EntityId farmer = Soldier(sim, "farmer", mx, my);
        (int ox, int oy) = PassableAt(sim, mx, my, 12);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        EntityId gone = Soldier(sim, "guard", mx, my);
        sim.Enqueue(new DevKillCommand(gone));
        sim.Step();
        Assert.False(sim.Entities.IsAlive(gone));

        // b dies on the very tick the order runs (the kill comes first): it is skipped as dead, the rest carry on.
        long seen = world.LastCombatEventSequence;
        sim.Enqueue(new DevKillCommand(b));
        sim.EnqueueMove(Units(gone, b, orc, farmer, a, a, new EntityId(9999, 1)), goal.X, goal.Y);
        sim.Step();

        Assert.True(world.CombatOrders.Has(a));
        Assert.Equal(CombatOrderKind.Move, OrderOf(sim, a).Kind);
        Assert.False(world.CombatOrders.Has(orc) || world.CombatOrders.Has(farmer));
        CombatEvent[] skipped = EventsSince(world, seen).Where(e => e.Kind == CombatEventKind.OrderSkipped).ToArray();
        Assert.Equal(
            [
                (gone, CommandOrders.Stale), (b, CommandOrders.Dead), (orc, CommandOrders.Foreign), (farmer, CommandOrders.NotAFighter),
                (a, CommandOrders.Duplicate), (new EntityId(9999, 1), CommandOrders.Stale),
            ],
            skipped.Select(e => (e.Subject, e.Reason)));
        Assert.All(skipped, e => Assert.Equal(UnitOrderCommand.KindName, e.Name));
        Assert.Equal((ox, oy), (skipped[2].X, skipped[2].Y));
        Assert.Equal(-1, skipped[0].X);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-HERO-09")]
    public void TheHeroCanBeOrderedUnlessDownOrSheltered()
    {
        (Simulation sim, EntityId a, _, (int X, int Y) goal) = TwoGuards();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        Assert.True(CommandOrders.IsCommandable(sim, hero));

        sim.EnqueueMove(Units(hero, a), goal.X, goal.Y);
        sim.Step();
        Assert.Equal(CombatOrderKind.Move, OrderOf(sim, hero).Kind);
        Assert.True(world.Movers.Get(hero).IsMoving);

        ref Combatant c = ref world.Combatants.Get(hero);
        c = c with { Flags = CombatantConditions.Sheltered };
        Assert.False(CommandOrders.IsCommandable(sim, hero));
        long seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Hold(Units(hero)));
        sim.Step();
        Assert.Equal(CommandOrders.Sheltered, Assert.Single(EventsSince(world, seen)).Reason);
        Assert.Equal(CombatOrderKind.Move, OrderOf(sim, hero).Kind);

        world.Combatants.Get(hero) = world.Combatants.Get(hero) with { Flags = CombatantConditions.None };
        sim.Enqueue(new DevKillCommand(hero));
        sim.Step();
        Assert.False(CommandOrders.IsCommandable(sim, hero));
        seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Hold(Units(hero)));
        sim.Enqueue(UnitOrderCommand.Follow(Units(a)));
        sim.Step();
        CombatEvent[] events = EventsSince(world, seen);

        // Since 24.10.2026 a follow with the hero down is no rejection: the guard gathers at the settlement center instead.
        Assert.Equal([(CombatEventKind.OrderSkipped, CommandOrders.Dead), (CombatEventKind.OrderSkipped, CommandOrders.HeroDown)],
            events.Select(e => (e.Kind, e.Reason)));
        Assert.Equal(CombatOrderKind.Move, OrderOf(sim, a).Kind);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-14")]
    public void FollowLeadsToTheShelterWhenTheHeroIsSheltered()
    {
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;

        // The hero walks away first, then takes shelter at the settlement center (the bell is not needed for that).
        sim.Enqueue(new MoveHeroCommand(goal.X, goal.Y));
        StepUntil(sim, () => !world.Movers.Get(hero).IsMoving, 400);
        sim.Enqueue(new HeroShelterCommand(true));
        sim.Step();
        StepUntil(sim, () => world.Heroes.Get(hero).Activity == HeroActivity.Sheltered, 600);
        Assert.True(Core.Raids.AlarmRules.IsHeroSheltered(world, hero));
        Assert.False(CommandOrders.IsCommandable(sim, hero));

        // "Follow me" with the hero sheltered is carried out, with a note on the hero instead of a silent refusal.
        long seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Follow(Units(a, b)));
        sim.Step();
        CombatEvent note = Assert.Single(EventsSince(world, seen));
        Assert.Equal((CombatEventKind.OrderSkipped, hero, UnitOrderCommand.KindName, CommandOrders.HeroSheltered),
            (note.Kind, note.Subject, note.Name, note.Reason));
        Assert.All(new[] { a, b }, g => Assert.Equal(CombatOrderKind.Follow, OrderOf(sim, g).Kind));

        // The fighters gather by the sheltered hero, at the center.
        sim.Step(5);
        StepUntil(sim, () => !world.Movers.Get(a).IsMoving && !world.Movers.Get(b).IsMoving, 600);
        int follow = sim.Content.Combat.FollowTiles;
        Assert.All(new[] { a, b }, g => Assert.InRange(AgentMovementDistance(sim, Tile(sim, TileOf(sim, g)), TileOf(sim, hero)), 0, follow + 1));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-HERO-09")]
    public void FollowWithTheHeroDownGathersAtTheCenterAndOnlyFailsWithoutOne()
    {
        (Simulation sim, EntityId a, EntityId b, _) = TwoGuards();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        sim.Enqueue(new DevKillCommand(hero));
        sim.Step();
        Assert.False(CombatRules.IsAlive(sim, hero));

        long seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Follow(Units(a, hero, b)));
        sim.Step();
        CombatEvent[] events = EventsSince(world, seen);
        Assert.Equal([(hero, CommandOrders.HeroDown), (hero, CommandOrders.IsHero)], events.Select(e => (e.Subject, e.Reason)));
        Assert.All(events, e => Assert.Equal((CombatEventKind.OrderSkipped, UnitOrderCommand.KindName), (e.Kind, e.Name)));

        // Both walk to their own cells around the middle of the center.
        EntityId center = Core.Buildings.Construction.FindCenter(sim);
        Core.Buildings.Building building = world.Buildings.Get(center);
        int[] cells = [OrderOf(sim, a).Tile, OrderOf(sim, b).Tile];
        Assert.All(new[] { a, b }, g => Assert.Equal(CombatOrderKind.Move, OrderOf(sim, g).Kind));
        Assert.NotEqual(cells[0], cells[1]);
        Assert.All(cells, c => Assert.InRange(AgentMovementDistance(sim, c, (building.X, building.Y)), 0, CommandOrders.FormationRadius));

        // Without a center there is nowhere to gather: the order is turned down with a reason.
        world.Buildings.Remove(center);
        seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Follow(Units(a)));
        sim.Step();
        CombatEvent rejected = Assert.Single(EventsSince(world, seen));
        Assert.Equal((CombatEventKind.CommandRejected, CommandOrders.NoHero), (rejected.Kind, rejected.Reason));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AttackGoesForAnEnemyAndTurnsDownAnythingElse()
    {
        (Simulation sim, EntityId a, EntityId b, _) = TwoGuards();
        GameWorld world = sim.World!;
        (int mx, int my) = MeetingTile(sim);
        (int ox, int oy) = PassableAt(sim, mx, my, 10);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);

        long seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Attack(Units(a), b));
        sim.Enqueue(UnitOrderCommand.Attack(Units(a), new EntityId(9999, 1)));
        sim.Enqueue(UnitOrderCommand.Attack(Units(a, b), orc));
        sim.Step();

        Assert.Equal([CommandOrders.NotAnEnemy, CommandOrders.NotAnEnemy], EventsSince(world, seen).Select(e => e.Reason));
        Assert.All(new[] { a, b }, g => Assert.Equal((CombatOrderKind.Attack, orc), (OrderOf(sim, g).Kind, OrderOf(sim, g).Target)));
        Assert.Equal(orc, CombatantOf(sim, a).Target);

        // They walk to the (wounded) orc and kill it; then they hold where they stand.
        world.Combatants.Get(orc) = world.Combatants.Get(orc) with { Hp = 5 };
        StepUntil(sim, () => !sim.Entities.IsAlive(orc), 800);
        sim.Step();
        Assert.All(new[] { a, b }, g => Assert.Equal(CombatOrderKind.Hold, OrderOf(sim, g).Kind));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void HoldStopsAWalkerAndReleaseGivesTheFighterBack()
    {
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        GameWorld world = sim.World!;
        sim.EnqueueMove(Units(a, b), goal.X, goal.Y);
        sim.Step(3);
        Assert.True(world.Movers.Get(a).IsMoving);

        sim.Enqueue(UnitOrderCommand.Hold(Units(a)));
        sim.Step();
        CombatOrder hold = OrderOf(sim, a);
        Assert.Equal((CombatOrderKind.Hold, CombatStance.Hold, sim.Tick), (hold.Kind, hold.Stance, hold.IssuedTick));
        StepUntil(sim, () => !world.Movers.Get(a).IsMoving, 20);
        Assert.Equal(hold.Tile, Tile(sim, TileOf(sim, a)));
        sim.Step(10);
        Assert.Equal(hold.Tile, Tile(sim, TileOf(sim, a)));

        // Release: the order is gone and the walk under it stops; a fighter without an order is left alone.
        long seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Release(Units(a, b)));
        sim.Enqueue(UnitOrderCommand.Release(Units(a)));
        sim.Step();
        Assert.False(world.CombatOrders.Has(a) || world.CombatOrders.Has(b));
        Assert.Empty(EventsSince(world, seen));
        StepUntil(sim, () => !world.Movers.Get(b).IsMoving, 20);
        Assert.NotEqual(goal, TileOf(sim, b));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-09")]
    public void FollowersKeepCloseToTheHero()
    {
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        long seen = world.LastCombatEventSequence;
        sim.Enqueue(UnitOrderCommand.Follow(Units(a, b, hero)));
        sim.Enqueue(new MoveHeroCommand(goal.X, goal.Y));
        sim.Step();

        CombatEvent skipped = Assert.Single(EventsSince(world, seen));
        Assert.Equal((hero, CommandOrders.IsHero), (skipped.Subject, skipped.Reason));
        Assert.All(new[] { a, b }, g => Assert.Equal(CombatOrderKind.Follow, OrderOf(sim, g).Kind));
        StepUntil(sim, () => !world.Movers.Get(hero).IsMoving, 400);
        StepUntil(sim, () => !world.Movers.Get(a).IsMoving && !world.Movers.Get(b).IsMoving, 400);
        int follow = sim.Content.Combat.FollowTiles;
        Assert.All(new[] { a, b }, g => Assert.InRange(AgentMovementDistance(sim, Tile(sim, TileOf(sim, g)), TileOf(sim, hero)), 0, follow));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-UI-11")]
    public void TheSquadSnapshotListsTheFightersThePlayerCommandsWithoutAllocating()
    {
        (Simulation sim, EntityId a, EntityId b, (int X, int Y) goal) = TwoGuards();
        GameWorld world = sim.World!;
        (int mx, int my) = MeetingTile(sim);
        EntityId archer = Soldier(sim, "archer", mx, my);
        EntityId farmer = Soldier(sim, "farmer", mx, my);
        (int ox, int oy) = PassableAt(sim, mx, my, 14);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        world.Combatants.Get(b) = world.Combatants.Get(b) with { Hp = 20 };
        sim.EnqueueMove(Units(a), goal.X, goal.Y);
        sim.Step();

        var squad = new List<SquadMember>(16);
        Assert.Equal(4, CommandOrders.CollectSquad(sim, squad));
        Assert.Equal([world.HeroEntity, a, b, archer], squad.Select(m => m.Entity));
        Assert.Equal([SquadRole.Hero, SquadRole.Melee, SquadRole.Melee, SquadRole.Ranged], squad.Select(m => m.Role));
        SquadMember first = squad[1];
        Assert.True(first.HasOrder && first.IsMoving);
        Assert.Equal((CombatOrderKind.Move, first.Order.Tile), (first.Order.Kind, first.Goal));
        Assert.Equal(sim.Positions.Get(a), first.Position);
        Assert.Equal((20, UnitHp(sim, "unit_guard")), (squad[2].Hp, squad[2].MaxHp));
        Assert.False(squad[2].HasOrder);
        Assert.Equal(-1, squad[2].Goal);
        Assert.False(CommandOrders.TryGetSquadMember(sim, farmer, out _));
        Assert.False(CommandOrders.TryGetSquadMember(sim, orc, out _));
        Assert.True(CommandOrders.TryGetSquadMember(sim, archer, out SquadMember shooter));
        Assert.Equal(squad[3], shooter);

        // Every frame: no allocation once the list is big enough.
        CommandOrders.CollectSquad(sim, squad);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            CommandOrders.CollectSquad(sim, squad);
            CommandOrders.TryGetSquadMember(sim, a, out _);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.Equal(0, CommandOrders.CollectSquad(new Simulation(1, SimTestData.Real), squad));
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-SAVE-04")]
    public void AReplayOfTwentyOrdersGivesTheSameHashesAndSurvivesASave()
    {
        (ReplayFile replay, SubsystemHashes recorded) = RecordTwentyOrders();
        ReplayFile parsed = ReplayFile.Parse(replay.ToJson());
        Assert.Equal(20, parsed.Commands.Count(c => c.Command.Kind == UnitOrderCommand.KindName));

        ReplayPlayer first = ReplayPlayer.Start(parsed, SimTestData.Real);
        first.RunToEnd();
        ReplayPlayer second = ReplayPlayer.Start(parsed, SimTestData.Real);
        second.RunToEnd();

        Assert.Null(recorded.FindFirstMismatch(first.Simulation.ComputeHashes()));
        Assert.Equal(first.Hashes.Count, second.Hashes.Count);
        for (int i = 0; i < first.Hashes.Count; i++)
        {
            Assert.Null(first.Hashes.Entries[i].Hashes.FindFirstMismatch(second.Hashes.Entries[i].Hashes));
        }

        // Saved in the middle of the fight with orders (and some still queued), loaded and continued: the same end.
        foreach (long saveTick in new long[] { 41, 130 })
        {
            ReplayPlayer before = ReplayPlayer.Start(parsed, SimTestData.Real);
            before.RunTo(saveTick);
            Assert.True(before.Simulation.World!.CombatOrders.Count > 0);
            SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(before.Simulation), SimTestData.Real);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            var after = new ReplayPlayer(parsed, loaded.Simulation!);
            after.RunToEnd();
            Assert.Null(recorded.FindFirstMismatch(after.Simulation.ComputeHashes()));
        }
    }

    // A 64² game: six fighters of the player and two orc warriors spawned through commands, then twenty orders (some given
    // together "on pause", one naming a fighter that is dead by then) over 240 ticks.
    private static (ReplayFile Replay, SubsystemHashes Hashes) RecordTwentyOrders()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0xC5, 64));
        var recorder = new ReplayRecorder(sim);
        GameWorld world = sim.World!;
        Position heroAt = sim.Positions.Get(world.HeroEntity);
        (int hx, int hy) = (heroAt.TileX, heroAt.TileY);
        for (int i = 0; i < 6; i++)
        {
            recorder.Enqueue(new DevSpawnUnitCommand(i % 3 == 2 ? "unit_archer" : "unit_guard", "player", hx - 3 + i, hy - 2));
        }

        recorder.Enqueue(new DevSpawnUnitCommand("orc_warrior", "orc", hx + 12, hy + 10));
        recorder.Enqueue(new DevSpawnUnitCommand("orc_warrior", "orc", hx - 12, hy + 12));
        sim.Step();
        EntityId[] own = world.Combatants.Entities.ToArray().Where(e => e != world.HeroEntity && world.Combatants.Get(e).Faction == FactionIds.Player).ToArray();
        EntityId[] orcs = world.Combatants.Entities.ToArray().Where(e => world.Combatants.Get(e).Faction == Orc).ToArray();
        Assert.Equal((6, 2), (own.Length, orcs.Length));
        UnitSelection all = new(own);
        UnitSelection left = new(own.Take(3));
        UnitSelection right = new(own.Skip(3));

        void Order(ISimCommand command) => recorder.Enqueue(command);
        Order(UnitOrderTestExtensions.MoveOf(sim, all, hx + 6, hy + 4));
        sim.Step(15);
        Order(UnitOrderCommand.Hold(left));
        Order(UnitOrderTestExtensions.MoveOf(sim, right, hx - 6, hy + 5)); // two orders on one pause
        sim.Step(10);
        Order(UnitOrderCommand.Attack(left, orcs[0]));
        sim.Step(15);
        Order(UnitOrderCommand.Release(right));
        Order(UnitOrderCommand.Follow(right));
        Order(UnitOrderTestExtensions.MoveOf(sim, new UnitSelection([world.HeroEntity]), hx + 2, hy + 2));
        sim.Step(20);
        Order(UnitOrderCommand.Hold(all));
        sim.Step(5);
        Order(UnitOrderTestExtensions.MoveOf(sim, all, hx - 4, hy - 4));
        Order(UnitOrderCommand.Attack(right, orcs[1]));
        Order(UnitOrderCommand.Hold(new UnitSelection([own[0]])));
        sim.Step(20);
        Order(UnitOrderCommand.Release(left));
        sim.Step(10);
        Order(UnitOrderTestExtensions.MoveOf(sim, left, hx, hy + 8));
        Order(UnitOrderCommand.Follow(left));
        sim.Step(30);
        Order(UnitOrderCommand.Release(all));
        Order(UnitOrderTestExtensions.MoveOf(sim, all, hx + 3, hy - 6));
        sim.Step(20);
        recorder.Enqueue(new DevKillCommand(own[1]));
        sim.Step();
        Order(UnitOrderTestExtensions.MoveOf(sim, all, hx - 2, hy + 2)); // own[1] is stale by now
        Order(UnitOrderCommand.Attack(all, orcs[0]));
        sim.Step(30);
        Order(UnitOrderCommand.Release(all));
        sim.Step(30);
        Order(UnitOrderCommand.Hold(right));
        sim.Step(30);

        ReplayFile replay = recorder.ToReplay();
        return (replay, sim.ComputeHashes());
    }
}
