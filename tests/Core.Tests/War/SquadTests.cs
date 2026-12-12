using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The squads as entities and their morale (iteration 2, Б7, Б8, 03_combat_design §3, §16; ADR 0034): how the squads form, what a
/// regrouping keeps, the orders of a squad, the loss of heart, the rout and the rally with their events, the charge, the side of a blow.
/// </summary>
public sealed class SquadTests
{
    private static SquadsDef Rules => SimTestData.Real.Combat.SquadRules;

    private static MoraleDef MoraleRules => SimTestData.Real.Combat.MoraleRules;

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void FightersFormSquadsOfTheirFactionAndUnitNoLargerThanSquadMax()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        Assert.Equal(24, Rules.SquadMax); // step 4 wave 4.6 (A3-25): a regiment of 24
        (int x, int y) = FlatArea(sim, Rules.SquadMax + 2, 4, level: false);
        var warriors = new List<EntityId>();
        for (int i = 0; i < Rules.SquadMax + 1; i++)
        {
            warriors.Add(Spawn(sim, "orc_warrior", Orc, x + i, y));
        }

        EntityId archer = Spawn(sim, "orc_archer", Orc, x, y + 2);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);

        SquadRecord[] squads = [.. Squads.All(sim)];
        Assert.Equal([Rules.SquadMax, 1, 1], squads.Select(s => s.Members.Count));
        Assert.Equal(warriors.Take(Rules.SquadMax), squads[0].Members);
        Assert.Equal([archer], squads.Single(s => s.Role == SquadType.Ranged).Members);
        Assert.All(squads, s => Assert.True(Squads.IsGarrison(s) && s.Number == 0 && s.Party == SquadRecord.NoParty));
        Assert.Equal(MoraleRules.StartOf("orc_warrior"), squads[0].Morale);
        Assert.Equal(squads.Length + 1, world.Combat.NextSquadId);

        // A fighter that falls leaves its squad; a squad left empty is gone, its id never comes back.
        int lone = squads[1].Id;
        CombatRules.Damage(sim, warriors[^1], 10_000, EntityId.None);
        sim.Step();
        Assert.False(Squads.TryGetById(world, lone, out _));
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.Equal(squads.Length + 1, world.Combat.NextSquadId);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ASquadGoesWithItsMembersIntoAPartyAndOneThatGoesAloneLeavesIt()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 4, level: false);
        EntityId[] warriors = [.. Enumerable.Range(0, 3).Select(i => Spawn(sim, "orc_warrior", Orc, x + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int id = Assert.Single(Squads.All(sim)).Id;

        // All three go out with party 7: the squad keeps its id and morale and is the party's now (its rally point, its judgement).
        foreach (EntityId warrior in warriors)
        {
            world.PartyMembers.Add(warrior, new PartyMember(7, PartyRole.Fighter));
        }

        sim.Step();
        Assert.True(Squads.TryGetById(world, id, out SquadRecord squad));
        Assert.Equal((7, 3), (squad.Party, squad.Members.Count));

        // One comes back alone: it leaves the party's squad and finds a squad of its own at the next think.
        world.PartyMembers.Remove(warriors[0]);
        sim.Step();
        Assert.True(Squads.TryGetById(world, id, out squad));
        Assert.Equal((7, 2), (squad.Party, squad.Members.Count));
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, warriors[0], out SquadRecord home));
        Assert.Equal(SquadRecord.NoParty, home.Party);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AHotkeySquadHoldsAtMostSquadMaxFightersOfALineAndTakesTheLowestMorale()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, Rules.SquadMax + 2, 4, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, Rules.SquadMax + 1).Select(i => Posted(sim, x + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int index = world.Combat.SquadIndexOf(guards[0]);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Morale = 450 };

        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([world.HeroEntity, .. guards])));
        sim.Step();

        Assert.Equal(guards.Take(Rules.SquadMax), Squads.Members(sim, 1));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Subject == world.HeroEntity && e.Reason == Squads.NotInLine);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.OrderSkipped && e.Subject == guards[^1] && e.Reason == CommandOrders.TooManyUnits);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord squad));
        Assert.Equal((450, FactionIds.Player, SquadType.Melee), (squad.Morale, squad.Faction, squad.Role));
        Assert.Equal(0, Squads.NumberOf(sim, guards[^1])); // the one left over forms a squad of its own
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void FallenMembersBreakTheSquadWhichFleesFasterAndRalliesAtItsPoint()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 4, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 6).Select(i => Posted(sim, x + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord squad));
        Assert.Equal((6, 600, MoraleState.Steady), (squad.Members.Count, squad.Morale, squad.State));
        int share = MoraleRules.LossPenalty / 6;
        Dictionary<EntityId, CombatOrder> posts = guards.ToDictionary(g => g, g => world.CombatOrders.Get(g));

        // The leader falls: its share and the leader's own; below steady the squad wavers.
        CombatRules.Damage(sim, squad.Leader, 10_000, EntityId.None);
        Assert.True(Squads.TryGetById(world, squad.Id, out squad));
        Assert.Equal((600 - share - MoraleRules.LeaderPenalty, MoraleState.Wavering), (squad.Morale, squad.State));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.SquadWavering);

        // Two more: below the threshold it breaks; its fighters flee, take no order and walk at one and a half times their pace.
        CombatRules.Damage(sim, guards[5], 10_000, EntityId.None);
        CombatRules.Damage(sim, guards[4], 10_000, EntityId.None);
        Assert.True(Squads.TryGetById(world, squad.Id, out squad));
        Assert.Equal(MoraleState.Routing, squad.State);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.SquadRouted && e.Reason == Core.Combat.Morale.CauseLosses);
        Assert.All(squad.Members.Where(m => CombatRules.IsAlive(sim, m)), m => Assert.True(Squads.IsFleeing(world, m)));
        Assert.Equal(Squads.Routing, CommandOrders.WhyNot(sim, world, guards[1]));
        sim.Step(2);
        Assert.True(AgentMovement.TryGetPace(sim, world, guards[1], out _, out int rate),
            $"a fleeing fighter walks: at {TileOf(sim, guards[1])}, rally {Squads.RallyTile(sim, world, squad)}, order {world.CombatOrders.Get(guards[1])}");
        Assert.Equal(1000L * MoraleRules.FleeSpeedPermille / 1000, rate);

        // At its rally point, after its time and with nobody near, it stands again at the rally morale.
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.SquadRallied), 3000);
        Assert.True(Squads.TryGetById(world, squad.Id, out squad));
        Assert.Equal((MoraleState.Rallying, MoraleRules.RallyMorale), (squad.State, squad.Morale));
        Assert.All(squad.Members, m => Assert.False(Squads.IsFleeing(world, m)));
        int rally = Squads.RallyTile(sim, world, squad);
        Assert.InRange(AgentMovement.Distance(TileOf(sim, squad.Leader).X, TileOf(sim, squad.Leader).Y, rally % world.Size, rally / world.Size), 0,
            MoraleRules.RallyReachTiles);

        // 25.11.2026 (ADR 0034 «Возврат на пост»): the posts are kept and wait while the squad holds where it rallied; with nobody at its
        // posts it goes back to them at its next judgement (wavering below steadyMin) and the posts pull it back.
        List<EntityId> living = [.. squad.Members.Where(m => CombatRules.IsAlive(sim, m))];
        Assert.All(living, m => Assert.Equal(posts[m], world.CombatOrders.Get(m)));
        Assert.All(living, m => Assert.True(Core.Combat.Morale.Waits(world, m, world.CombatOrders.Get(m))));
        int id = squad.Id;
        StepUntil(sim, () => Squads.TryGetById(world, id, out SquadRecord s) && s.State != MoraleState.Rallying, MoraleRules.RecalcTicks + 1);
        Assert.True(Squads.TryGetById(world, id, out squad));
        Assert.Equal(squad.Morale >= MoraleRules.SteadyMin ? MoraleState.Steady : MoraleState.Wavering, squad.State);
        Assert.All(living, m => Assert.False(Core.Combat.Morale.Waits(world, m, world.CombatOrders.Get(m))));
        StepUntil(sim, () => living.All(m => TileOf(sim, m) == (posts[m].Tile % world.Size, posts[m].Tile / world.Size)), 600);
    }

    /// <summary>
    /// Step 4, wave 4.2 (AX65): a fighter of a broken squad that no way leads home from (a search that gives only a part of the way) walks
    /// that part with its rally point itself as the goal, so it counts as on its way home and searches again only every
    /// <c>approachRepathTicks</c>; it used to take the part's end as its goal and search again in every tick.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "NFR-02")]
    public void AFighterFleeingFartherThanOneSearchWalksThePartOfTheWayWithItsRallyPointAsTheGoal()
    {
        // The storm stand's map (ArmyScaleBenchmarkTests): the town at the hero's start, the guards 40 tiles short of the nearest orc
        // camp, about 750 tiles from home, where one search (AgentMovement.NodeLimit) finds only a part of the way.
        int size = 2048;
        Simulation sim = Simulation.CreateNewGame(Core.Tests.Jobs.JobTestWorld.Quiet, new NewGameOptions(1001, size, Difficulty.Normal), null,
            Core.Tests.Sim.Strategies.StrategyRunner.Map(1001, size));
        sim.Step();
        GameWorld world = sim.World!;
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        (int sx, int sy) = TileOf(sim, world.HeroEntity);
        SettlementRecord camp = world.Factions.SettlementsList.Where(s => s.Faction == Orc)
            .OrderBy(s => ((long)(s.X - sx) * (s.X - sx)) + ((long)(s.Y - sy) * (s.Y - sy))).First();
        List<EntityId> guards = [.. Enumerable.Range(0, 6).Select(i => Posted(sim, camp.X - 40 + (i % 3), camp.Y + (i / 3)))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord squad));
        int rally = Squads.RallyTile(sim, world, squad);
        (int rx, int ry) = (rally % world.Size, rally / world.Size);
        Core.Pathfinding.Pathfinder pathfinder = world.PathfinderFor(Core.Pathfinding.PathSide.Player);
        Assert.Equal(Core.Pathfinding.PathStatus.Partial, AgentMovement.FindPath(pathfinder, Tile(sim, TileOf(sim, guards[0]).X, TileOf(sim, guards[0]).Y), rally,
            MoraleRules.RallyReachTiles, []).Status);

        // Three fall: the squad breaks and flees.
        foreach (EntityId fallen in squad.Members.Where(m => m != squad.Leader).Take(2).Append(squad.Leader).ToList())
        {
            CombatRules.Damage(sim, fallen, 10_000, EntityId.None);
        }

        Assert.True(Squads.TryGetById(world, squad.Id, out squad));
        Assert.Equal(MoraleState.Routing, squad.State);
        EntityId runner = squad.Members.First(m => CombatRules.IsAlive(sim, m));
        int before = AgentMovement.Distance(TileOf(sim, runner).X, TileOf(sim, runner).Y, rx, ry);
        sim.Step(2);
        Core.Heroes.Mover mover = world.Movers.Get(runner);
        Assert.True(mover.IsMoving, "the runner sets off");
        Assert.Equal(rally, mover.Goal);
        int end = mover.Path[^1];
        Assert.True(AgentMovement.Distance(end % size, end / size, rx, ry) > MoraleRules.RallyReachTiles, "its way is a part of the way home");

        // It goes on towards home.
        sim.Step(60);
        (int ax, int ay) = TileOf(sim, runner);
        Assert.True(AgentMovement.Distance(ax, ay, rx, ry) < before, $"the runner came nearer home ({ax},{ay}; rally {rx},{ry})");
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-05")]
    public void ARalliedSquadHoldsWhileItsPostsAreOutnumberedAndGoesBackOnceTheOddsAllow()
    {
        // 25.11.2026 (W3B4-5, W5F1-3): a rallied squad of the player used to hold where it rallied for good — the garrison gave up the town
        // and the field stands ended in a stand-off at 6000 ticks. It holds while the enemy at its posts outnumbers it (returnOddsPermille,
        // the 6-against-10 of scenario 8 stays out of the fight) and goes back once the odds there allow.
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 4, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 4).Select(i => Posted(sim, x + 2 + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord squad));
        int id = squad.Id;
        Dictionary<EntityId, CombatOrder> posts = guards.ToDictionary(g => g, g => world.CombatOrders.Get(g));
        Break(sim, guards[0]);

        // Seven orc warriors take the posts and hold there (7 × 30 against 4 × 30: above returnOddsPermille 1500).
        List<EntityId> orcs = [];
        for (int i = 0; i < 7; i++)
        {
            (int ox, int oy) = PassableNear(sim, x + 1 + i, y + 2);
            EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
            Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, Tile(sim, ox, oy), EntityId.None, CombatStance.Hold, sim.Tick)));
            orcs.Add(orc);
        }

        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.SquadRallied), 3000);
        sim.Step(10 * MoraleRules.RecalcTicks);
        Assert.True(Squads.TryGetById(world, id, out squad));
        Assert.Equal(MoraleState.Rallying, squad.State);
        Assert.All(guards, g => Assert.Equal(posts[g], world.CombatOrders.Get(g)));
        Assert.All(guards, g => Assert.True(Core.Combat.Morale.Waits(world, g, world.CombatOrders.Get(g))));
        int rally = Squads.RallyTile(sim, world, squad);
        Assert.All(guards, g => Assert.InRange(AgentMovement.Distance(TileOf(sim, g).X, TileOf(sim, g).Y, rally % world.Size, rally / world.Size), 0,
            MoraleRules.RallyReachTiles + CombatRules.SeparationRings));

        // Recovered morale alone does not take it back while its posts are outnumbered: it stays rallying, holding.
        int index = world.Combat.SquadIndexOf(guards[0]);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Morale = MoraleRules.SteadyMin + 100 };
        Core.Combat.Morale.Judge(sim, world, index, Core.Combat.Morale.CauseLosses);
        sim.Step(2 * MoraleRules.RecalcTicks);
        Assert.True(Squads.TryGetById(world, id, out squad));
        Assert.Equal(MoraleState.Rallying, squad.State);

        // An order the player gives since the rally is carried out at once; the others' posts still wait.
        var move = new CombatOrder(CombatOrderKind.Move, rally, EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true);
        Assert.True(CombatRules.SetOrder(sim, guards[3], move));
        Assert.False(Core.Combat.Morale.Waits(world, guards[3], world.CombatOrders.Get(guards[3])));
        Assert.True(Core.Combat.Morale.Waits(world, guards[0], world.CombatOrders.Get(guards[0])));

        // Four of the orcs fall: three against four, the squad goes back to its posts and stands.
        foreach (EntityId orc in orcs.Take(4))
        {
            CombatRules.Damage(sim, orc, 10_000, EntityId.None);
        }

        StepUntil(sim, () => Squads.TryGetById(world, id, out SquadRecord s) && s.State != MoraleState.Rallying, MoraleRules.RecalcTicks + 1);
        Assert.True(Squads.TryGetById(world, id, out squad));
        Assert.Equal(MoraleState.Steady, squad.State);
        Assert.False(Core.Combat.Morale.Waits(world, guards[0], world.CombatOrders.Get(guards[0])));
        Assert.Contains(sim.Log.GetEvents(), e => e.Category == CombatRules.LogCategory && e.Render().Contains("goes back to its posts", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ABrokenSquadCorneredAtItsRallyPointRalliesWithAnEnemyNear()
    {
        // 25.11.2026 (W5F1-3, the test raid): the guards fled to their barracks, the orcs held the posts five tiles off and their archers shot the
        // fleeing — who never fought back and never rallied, «no enemy near» — one by one. At its rally point the squad now rallies after its
        // time and cornerTicks more even with an enemy near.
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 8, 4, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 4).Select(i => Posted(sim, x + 2 + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord squad));
        int rally = Squads.RallyTile(sim, world, squad);
        Break(sim, guards[0]);
        long routed = sim.Tick;

        // An orc holds three tiles from the rally point: within oddsRadiusTiles of the squad there.
        (int ox, int oy) = PassableNear(sim, (rally % world.Size) + 3, rally / world.Size);
        EntityId orc = Spawn(sim, "orc_warrior", Orc, ox, oy);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, Tile(sim, ox, oy), EntityId.None, CombatStance.Hold, sim.Tick)));

        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.SquadRallied), 3000);
        Assert.True(sim.Tick - routed >= MoraleRules.RoutTicks + MoraleRules.CornerTicks);
        Assert.True(CombatRules.IsAlive(sim, orc));
        Assert.True(Squads.TryGet(world, guards[0], out squad));
        Assert.Equal(MoraleState.Rallying, squad.State);
        (int lx, int ly) = TileOf(sim, squad.Leader);
        Assert.InRange(AgentMovement.Distance(lx, ly, ox, oy), 0, MoraleRules.OddsRadiusTiles); // the enemy was near: no quiet rally
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheReturnMoraleIsNoLowerThanTheRallyMorale()
    {
        Assert.Empty(MoraleRules.CheckConsistency());
        Assert.Contains((MoraleRules with { ReturnMorale = MoraleRules.RallyMorale - 1 }).CheckConsistency(), p => p.Path == "returnMorale");
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-15")]
    public void AStormThePlayerOrderedGoesOnAfterTheRally()
    {
        // Wave 5-F1 (W3B4-4): the player's stormers broke at the gate, fled and rallied, then stood at the town's centre with «hold» until
        // the end of the stand («Direct» 0 of 6). The player's order to storm outlives the rout; a post does not (the test above).
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 12, level: false);
        EntityId gate = Fort(sim, "gate", x + 4, y + 10);
        List<EntityId> guards = [.. Enumerable.Range(0, 4).Select(i => Posted(sim, x + 3 + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int front = Tile(sim, x + 4, y + 9);
        var storm = new CombatOrder(CombatOrderKind.Objective, front, gate, CombatStance.Aggressive, sim.Tick, ByPlayer: true);
        foreach (EntityId guard in guards)
        {
            Assert.True(CombatRules.SetOrder(sim, guard, storm));
        }

        sim.Step();
        Break(sim, guards[0]);
        StepUntil(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.SquadRallied), 3000);
        Assert.All(guards, g => Assert.Equal(storm, world.CombatOrders.Get(g)));
        Assert.All(guards, g => Assert.False(Squads.IsFleeing(world, g)));
        StepUntil(sim, () => guards.All(g => AgentMovement.Distance(TileOf(sim, g).X, TileOf(sim, g).Y, x + 4, y + 9) <= sim.Content.Combat.ContactTiles), 600);

        // A storm order that ended at a broken gate (LadderOrders: «hold» aggressively, of the player) goes on after a rally too.
        Break(sim, guards[0]);
        foreach (EntityId guard in guards)
        {
            world.CombatOrders.Get(guard) = storm with { Kind = CombatOrderKind.Hold, Target = EntityId.None };
        }

        long rallies = world.CombatEvents.Count(e => e.Kind == CombatEventKind.SquadRallied);
        StepUntil(sim, () => world.CombatEvents.Count(e => e.Kind == CombatEventKind.SquadRallied) > rallies, 3000);
        Assert.All(guards, g => Assert.Equal(storm with { Kind = CombatOrderKind.Hold, Target = EntityId.None }, world.CombatOrders.Get(g)));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AFleeingFighterIsLetGoButByAPursuerWithinItsTicksAndTiles()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 14, 4, level: false);
        EntityId guard = Posted(sim, x, y);
        EntityId warrior = Spawn(sim, "orc_warrior", Orc, x + 3, y);
        EntityId wolf = Spawn(sim, "wolf", Orc, x + 3, y + 1);
        int reach = sim.Content.Get<UnitDef>(Id(sim, "orc_archer")).Range;
        EntityId archer = Spawn(sim, "orc_archer", Orc, x + reach, y + 2);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.MayStrike(sim, world, warrior, guard));

        Break(sim, guard);
        Assert.False(Squads.MayStrike(sim, world, warrior, guard)); // three tiles away: no chase
        Assert.True(Squads.MayStrike(sim, world, wolf, guard));
        Assert.True(Squads.MayStrike(sim, world, archer, guard)); // a shooter looses from where it stands, within its range
        Put(sim, archer, x + reach + 1, y + 2);
        Assert.False(Squads.MayStrike(sim, world, archer, guard)); // and does not walk after it
        Put(sim, warrior, x + 1, y);
        Assert.True(Squads.MayStrike(sim, world, warrior, guard)); // a blow in passing
        Put(sim, wolf, x + Rules.PursueTiles + 1, y);
        Assert.False(Squads.MayStrike(sim, world, wolf, guard));
        Put(sim, wolf, x + 1, y + 1);
        Assert.True(Squads.TryGet(world, guard, out SquadRecord broken));
        int index = world.Combat.SquadIndexOf(guard);
        world.Combat.SquadsList[index] = broken with { StateTick = sim.Tick - Rules.PursueTicks - 1 };
        Assert.False(Squads.MayStrike(sim, world, wolf, guard)); // its time ran out, however close
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ARiderChargesASquadThatDoesNotHoldOncePerVolley()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 4, level: false);
        EntityId guard = Posted(sim, x, y);
        EntityId second = Posted(sim, x + 1, y);
        EntityId rider = Spawn(sim, "wolf_rider", Orc, x + 6, y);
        EntityId other = Spawn(sim, "wolf_rider", Orc, x + 7, y);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int before = MoraleOf(world, guard);

        Assert.True(Core.Combat.Morale.TryCharge(sim, world, rider, guard));
        Assert.True(Core.Combat.Morale.TryCharge(sim, world, other, guard)); // the second rider strikes in the same volley
        Assert.Equal(before - Rules.ChargeMoralePenalty, MoraleOf(world, guard)); // once per contact
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.SquadCharged && world.Combatants.Has(e.Subject));
        sim.Step();
        Assert.False(Core.Combat.Morale.TryCharge(sim, world, rider, guard)); // a blow later in the fight is none

        // A squad that holds takes no charge.
        Assert.True(Squads.TryGet(world, guard, out SquadRecord squad));
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([guard, second])));
        sim.Step();
        squad = Squads.Of(sim).Single();
        sim.Enqueue(new SquadOrderCommand(squad.Id, SquadOrderKind.Hold, -1, 0, EntityId.None, false));
        sim.Step(Rules.ChargeTiles * sim.Content.Get<UnitDef>(world.Combatants.Get(rider).Unit).StepTicks + 1);
        Assert.True(Squads.Holds(world, Squads.Of(sim).Single()));
        Assert.False(Core.Combat.Morale.TryCharge(sim, world, rider, guard));
    }

    [Theory]
    [InlineData(0, 1, "Front")]
    [InlineData(1, 1, "Front")]
    [InlineData(1, 0, "Flank")]
    [InlineData(-1, 0, "Flank")]
    [InlineData(0, -1, "Rear")]
    [InlineData(-1, -1, "Rear")]
    [Trait("Req", "FR-COMBAT")]
    public void TheSideOfABlowIsJudgedAgainstTheSquadsFacing(int dx, int dy, string side)
    {
        const int Size = 64;
        int target = (10 * Size) + 10;
        Assert.Equal(side, Core.Combat.Morale.SideOf(Squads.DefaultFacing, target, target + (dy * Size) + dx, Size).ToString());
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ASquadAttacksInPairsFallsBackHoldsGoesRoundAndQueues()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 16, 16, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 4).Select(i => Posted(sim, x + i, y))];
        List<EntityId> orcs = [.. Enumerable.Range(0, 3).Select(i => Spawn(sim, "orc_warrior", Orc, x + i, y + 14))];
        foreach (EntityId orc in orcs)
        {
            Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, Tile(sim, TileOf(sim, orc).X, TileOf(sim, orc).Y), EntityId.None,
                CombatStance.Hold, sim.Tick)));
        }

        sim.Enqueue(new SetSquadCommand(1, new UnitSelection(guards)));
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int own = Squads.Of(sim).Single().Id;
        Assert.True(Squads.TryGet(world, orcs[0], out SquadRecord enemy));

        // Turned down: no squad of ours, our own squad as a target, an order of nothing.
        sim.Enqueue(new SquadOrderCommand(enemy.Id, SquadOrderKind.Hold, -1, 0, EntityId.None, false));
        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Attack, -1, own, EntityId.None, false));
        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.None, -1, 0, EntityId.None, false));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == Squads.NoSquad);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == SquadOrders.NotAnEnemySquad);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == SquadOrders.BadOrder);

        // Attack: the line marches out, and in contact each slot takes its pair — at most two of ours on one of three.
        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Attack, -1, enemy.Id, EntityId.None, false));
        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Hold, Tile(sim, x + 2, y), 0, EntityId.None, true));
        sim.Step();
        Assert.Equal((SquadOrderKind.Attack, 1), (Squads.Of(sim).Single().Order.Kind, Squads.Of(sim).Single().Queue.Count));
        Assert.All(guards, g => Assert.Equal(CombatOrderKind.Move, world.CombatOrders.Get(g).Kind));
        StepUntil(sim, () => guards.All(g => world.CombatOrders.Get(g).Kind == CombatOrderKind.Attack), 1500);
        Assert.All(guards.GroupBy(g => world.CombatOrders.Get(g).Target), group => Assert.True(group.Count() <= 2));
        Assert.All(guards, g => Assert.Contains(world.CombatOrders.Get(g).Target, orcs));

        // The enemy squad is gone: the queued hold starts, the line walks back and holds; a charge into it is none.
        foreach (EntityId orc in orcs)
        {
            CombatRules.Damage(sim, orc, 10_000, EntityId.None);
        }

        StepUntil(sim, () => Squads.Of(sim).Single().Order.Kind == SquadOrderKind.Hold, 50);
        Assert.Empty(Squads.Of(sim).Single().Queue);
        Assert.True(Squads.Holds(world, Squads.Of(sim).Single()));

        // Fall back: once the cost of the retreat, never a rout; the order is done once the line stands.
        int before = Squads.Of(sim).Single().Morale;
        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Retreat, Tile(sim, x + 2, y + 6), 0, EntityId.None, false));
        sim.Step();
        Assert.Equal(before - Rules.RetreatMoralePenalty, Squads.Of(sim).Single().Morale);
        StepUntil(sim, () => Squads.Of(sim).Single().Order.Kind == SquadOrderKind.None, 1500);

        // An order of a member alone drops the squad's order; a full queue is turned down.
        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Hold, -1, 0, EntityId.None, false));
        for (int i = 0; i <= Rules.QueueMax; i++)
        {
            sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Hold, Tile(sim, x + i, y), 0, EntityId.None, true));
        }

        sim.Step();
        Assert.Equal(Rules.QueueMax, Squads.Of(sim).Single().Queue.Count);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Reason == SquadOrders.QueueFull);
        sim.Enqueue(UnitOrderCommand.Hold(new UnitSelection([guards[0]])));
        sim.Step();
        Assert.Equal(SquadOrder.None, Squads.Of(sim).Single().Order);
        Assert.Empty(Squads.Of(sim).Single().Queue);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AFlankGoesOverItsWaypointBesideTheEnemyThenAttacks()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 16, 16, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 3).Select(i => Posted(sim, x + 6 + i, y))];
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 7, y + 12);
        Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Hold, Tile(sim, x + 7, y + 12), EntityId.None, CombatStance.Hold, sim.Tick)));
        sim.Enqueue(new SetSquadCommand(2, new UnitSelection(guards)));
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int own = Squads.Of(sim).Single().Id;
        Assert.True(Squads.TryGet(world, orc, out SquadRecord enemy));

        sim.Enqueue(new SquadOrderCommand(own, SquadOrderKind.Flank, -1, enemy.Id, EntityId.None, false));
        sim.Step();
        SquadOrder flank = Squads.Of(sim).Single().Order;
        Assert.Equal(SquadOrderKind.Flank, flank.Kind);
        (int wx, int wy) = (flank.Waypoint % world.Size, flank.Waypoint / world.Size);
        Assert.Equal((Rules.FlankOffsetTiles, 12), (Math.Abs(wx - (x + 7)), wy - y)); // beside the orc, across our way to it
        StepUntil(sim, () => Squads.Of(sim).Single().Order.Kind == SquadOrderKind.Attack, 1500);
        Assert.Equal(-1, Squads.Of(sim).Single().Order.Waypoint);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void ASquadTakesTheWallAsASquadAndIsJudgedThereWhilePostsOnTheWallAreNot()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 6);
        EntityId tower = Fort(sim, "tower", x + 4, y + 1);
        List<EntityId> archers = [.. Enumerable.Range(0, 2).Select(i => Soldier(sim, "archer", x + i, y + 4))];
        sim.Enqueue(new CommandStationCommand(new UnitSelection(archers), tower));
        StepUntil(sim, () => archers.All(a => world.SiegeHooks.RaiseAt((TileOf(sim, a).Y * world.Size) + TileOf(sim, a).X) > 0), 1500);
        sim.Enqueue(new SetSquadCommand(3, new UnitSelection(archers)));
        sim.Step();
        SquadRecord squad = Squads.Of(sim).Single();
        Assert.True(Squads.OnPosts(sim, world, squad), "archers on a tower by a station are on posts");

        sim.Enqueue(new SquadOrderCommand(squad.Id, SquadOrderKind.TakeWall, -1, 0, tower, false));
        sim.Step();
        squad = Squads.Of(sim).Single();
        Assert.Equal(SquadOrderKind.TakeWall, squad.Order.Kind);
        Assert.False(Squads.OnPosts(sim, world, squad), "a squad that took the wall is judged");

        // «Собрать отряд»: down from the posts, the order dropped.
        sim.Enqueue(new GatherSquadCommand(squad.Id));
        sim.Step();
        Assert.Equal(SquadOrder.None, Squads.Of(sim).Single().Order);
        sim.Enqueue(new GatherSquadCommand(9999));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == GatherSquadCommand.KindName && e.Reason == Squads.NoSquad);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInTheMiddleOfAFieldFightGoesOnTickForTick()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 11, 11, level: false);
        List<EntityId> guards = [.. Enumerable.Range(0, 6).Select(i => Posted(sim, x + 2 + i, y + 3))];
        for (int i = 0; i < 9; i++)
        {
            EntityId orc = Spawn(sim, i < 7 ? "orc_warrior" : "wolf", Orc, x + 1 + i, y + 10);
            Assert.True(CombatRules.SetOrder(sim, orc, new CombatOrder(CombatOrderKind.Objective, Tile(sim, x + 5, y + 3), EntityId.None, CombatStance.Aggressive, sim.Tick)));
        }

        // Saved while the squad breaks and the wolves chase: the twin goes on alike, and saves alike.
        StepUntil(sim, () => guards.Any(g => CombatRules.IsAlive(sim, g) && Squads.IsFleeing(world, g)), 3000);
        sim.Step(3);
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(Squads.All(sim), Squads.All(twin));
        for (int i = 1; i <= 300; i++)
        {
            sim.Step();
            twin.Step();
            if (i % 25 == 0)
            {
                Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));
            }
        }

        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(twin));
    }

    // A guard on a ground post with the alarm's stance «defend» (no order of the player): its squad is judged.
    private static EntityId Posted(Simulation sim, int x, int y)
    {
        (int px, int py) = PassableNear(sim, x, y);
        EntityId guard = Soldier(sim, "guard", px, py);
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, Tile(sim, px, py), EntityId.None, CombatStance.Defend, sim.Tick)));
        return guard;
    }

    private static int MoraleOf(GameWorld world, EntityId member) => Squads.TryGet(world, member, out SquadRecord squad) ? squad.Morale : -1;

    // Breaks the squad of `member` at once (its morale to 0, judged).
    private static void Break(Simulation sim, EntityId member)
    {
        GameWorld world = sim.World!;
        int index = world.Combat.SquadIndexOf(member);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Morale = 0 };
        Core.Combat.Morale.Judge(sim, world, index, Core.Combat.Morale.CauseLosses);
        Assert.True(Squads.IsFleeing(world, member));
    }
}
