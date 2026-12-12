using Core.Combat;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tests.War;
using Core.Travel;
using static Core.Tests.Travel.TravelTestWorld;

namespace Core.Tests.Travel;

/// <summary>
/// Travel across the world map (M5 slice C5, FR-WORLD-16, FR-WORLD-12; ADR 0015 «С5»): only to explored land, with the
/// companions picked; the time follows the route's length and the slowest member; the members are off the map on the way, the
/// settlement goes on; arrival at the target, interruption by a threat at home and cancelling at the reached point of the route.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class TravelTests
{
    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void TravelTimeFollowsTheRouteAndTheSlowestMember()
    {
        (Simulation sim, EntityId farmer, _) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;

        TravelPlan alone = TravelRules.Plan(sim, x, y, []);
        TravelPlan withFarmer = TravelRules.Plan(sim, x, y, [farmer]);

        Assert.True(alone.CanStart, alone.Refusal.ToString());
        Assert.True(withFarmer.CanStart, withFarmer.Refusal.ToString());
        (int hx, int hy) = HeroTile(sim);
        Assert.True(TravelRoute.TryPlan(world, (hy * world.Size) + hx, alone.TargetTile, sim.Content.Travel.CellTiles, out int[] route, out long cost));
        Assert.Equal(route, alone.Route);
        // ceil(cost × step ticks × timePermille / (10 × 1000)): the hero walks a plain tile in 2 ticks, a resident in 3.
        long Expected(int stepTicks) => Math.Max(sim.Content.Travel.MinTicks, ((cost * stepTicks * sim.Content.Travel.TimePermille) + 9999) / 10_000);
        Assert.Equal(Expected(sim.Content.Hero.StepTicks), alone.Ticks);
        Assert.Equal(Expected(sim.Content.Economy.ResidentStepTicks), withFarmer.Ticks);
        Assert.True(withFarmer.Ticks > alone.Ticks);
        Assert.Equal([world.HeroEntity, farmer], withFarmer.Members);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void UnexploredLandIsReachedOnlyOnFoot()
    {
        Simulation sim = Buildings.BuildingTestWorld.NewGame(Jobs.JobTestWorld.Quiet);
        sim.Step();
        GameWorld world = sim.World!;
        (int hx, int hy) = HeroTile(sim);
        int x = hx < world.Size / 2 ? world.Size - 2 : 1;
        int y = hy < world.Size / 2 ? world.Size - 2 : 1;
        Assert.Equal(Core.Fog.FogState.Unknown, world.Fog.GetState(x, y));

        sim.Enqueue(new TravelCommand(x, y, default));
        sim.Step();

        Assert.Equal((TravelEventKind.Refused, "unexplored"), (LastEvent(sim).Kind, LastEvent(sim).Reason));
        Assert.Null(world.Factions.Travel);
        Assert.Equal(TravelRefusal.OutsideMap, TravelRules.Plan(sim, -1, 5, []).Refusal);
        Assert.Equal(TravelRefusal.TooNear, TravelRules.Plan(sim, hx + 1, hy, []).Refusal);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void NoTravelInAFightAnAlarmOrWithBadCompanions()
    {
        (Simulation sim, EntityId farmer, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        (int hx, int hy) = HeroTile(sim);
        GameWorld world = sim.World!;

        Assert.Equal(TravelRefusal.BadCompanion, TravelRules.Plan(sim, x, y, [world.HeroEntity]).Refusal);
        Assert.Equal(TravelRefusal.BadCompanion, TravelRules.Plan(sim, x, y, [farmer, farmer]).Refusal);
        Assert.Equal(TravelRefusal.TooManyCompanions, TravelRules.Plan(sim, x, y, Enumerable.Repeat(farmer, sim.Content.Travel.MaxCompanions + 1).ToArray()).Refusal);
        CombatTestWorld.Put(sim, guard, hx + 30 < world.Size ? hx + 30 : hx - 30, hy);
        Assert.Equal(TravelRefusal.CompanionTooFar, TravelRules.Plan(sim, x, y, [guard]).Refusal);

        (int ox, int oy) = CombatTestWorld.PassableAt(sim, hx, hy, 5);
        EntityId orc = RaidTestWorld.Orcish(sim, "orc_warrior", ox, oy);
        Assert.Equal(TravelRefusal.InCombat, TravelRules.Plan(sim, x, y, [farmer]).Refusal);
        sim.Entities.Destroy(orc);

        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        sim.Enqueue(new TravelCommand(x, y, new UnitSelection([farmer])));
        sim.Step();
        Assert.Equal((TravelEventKind.Refused, "threat"), (LastEvent(sim).Kind, LastEvent(sim).Reason));
        Assert.Null(world.Factions.Travel);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-WORLD-12")]
    public void ThePartyIsOffTheMapOnTheWayAndArrivesAtTheTarget()
    {
        (Simulation sim, EntityId farmer, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;
        EntityId hero = world.HeroEntity;
        Position heroFrom = sim.Positions.Get(hero);

        TravelRecord travel = Start(sim, (x, y), guard);

        Assert.Equal([hero, guard], travel.Members);
        Assert.Equal(sim.Tick, travel.StartTick);
        Assert.Equal(HeroActivity.Travelling, world.Heroes.Get(hero).Activity);
        Assert.Equal(ResidentState.Travelling, world.Residents.Get(guard).State);
        Assert.NotEqual(CombatantConditions.None, world.Combatants.Get(guard).Flags & CombatantConditions.Sheltered);
        Assert.True(TravelRules.IsAway(world, guard) && !TravelRules.IsAway(world, farmer));
        Assert.True(world.Factions.Travel is not null && TravelRules.IsTravelling(sim));

        // Orders do not reach the travelling hero.
        sim.Enqueue(new MoveHeroCommand(heroFrom.TileX + 1, heroFrom.TileY, false));
        sim.Step(5);
        Assert.Equal(heroFrom, sim.Positions.Get(hero));
        Assert.Equal(HeroActivity.Travelling, world.Heroes.Get(hero).Activity);

        CombatTestWorld.StepUntil(sim, () => world.Factions.Travel is null, 10_000);

        Assert.Equal(travel.ArriveTick, sim.Tick);
        TravelEvent arrived = LastEvent(sim);
        Assert.Equal((TravelEventKind.Arrived, travel.TargetTile), (arrived.Kind, arrived.Tile));
        int size = world.Size;
        (int hx, int hy) = HeroTile(sim);
        Assert.Equal((travel.TargetTile % size, travel.TargetTile / size), (hx, hy));
        (int gx, int gy) = CombatTestWorld.TileOf(sim, guard);
        Assert.True(AgentMovement.Distance(gx, gy, hx, hy) <= sim.Content.Travel.PlaceRadiusTiles);
        Assert.NotEqual((hx, hy), (gx, gy));
        Assert.Equal((HeroActivity.Idle, HeroStopReason.Arrived), (world.Heroes.Get(hero).Activity, world.Heroes.Get(hero).LastStop));
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(guard).State);
        Assert.Equal(CombatantConditions.None, world.Combatants.Get(guard).Flags & CombatantConditions.Sheltered);
        Assert.True(world.Fog.IsVisible(hx, hy));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void TheSettlementGoesOnWhileThePartyTravels()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;
        TravelRecord travel = Start(sim, (x, y));
        (int gx, int gy) = CombatTestWorld.TileOf(sim, guard);
        (int tx, int ty) = CombatTestWorld.PassableAt(sim, gx, gy, 6);
        long day = sim.Now.Day;

        // The guard left at home walks where the player sends it, and the clock and the factions' hours go on.
        sim.EnqueueMove(new UnitSelection([guard]), tx, ty);
        sim.Step((int)(travel.ArriveTick - sim.Tick - 1));

        Assert.NotNull(world.Factions.Travel);
        Assert.NotEqual((gx, gy), CombatTestWorld.TileOf(sim, guard));
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(guard).State);
        Assert.True(sim.Now.Day >= day);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void TheAlarmStopsThePartyAtTheReachedPointOfTheRoute()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;
        TravelRecord travel = Start(sim, (x, y), guard);
        long half = (travel.ArriveTick - travel.StartTick) / 2;
        sim.Step((int)half - 1);

        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();

        Assert.Null(world.Factions.Travel);
        TravelEvent stopped = LastEvent(sim);
        Assert.Equal((TravelEventKind.Interrupted, TravelRules.AlarmReason), (stopped.Kind, stopped.Reason));
        int point = TravelRoute.TileAt(travel.Route, world.Size, sim.Tick - travel.StartTick, travel.ArriveTick - travel.StartTick);
        int expected = TravelRoute.FreeTilesAround(world, point, world.Pathfinder.Connectivity.GetComponent(travel.TargetTile), 1, sim.Content.Travel.PlaceRadiusTiles)[0];
        Assert.Equal(expected, stopped.Tile);
        (int hx, int hy) = HeroTile(sim);
        Assert.Equal(expected, (hy * world.Size) + hx);
        Assert.NotEqual(travel.StartTile, expected);
        Assert.NotEqual(travel.TargetTile, expected);
        Assert.Equal(HeroStopReason.Stopped, world.Heroes.Get(world.HeroEntity).LastStop);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(guard).State);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void AnAnnouncedRaidStopsTheParty()
    {
        (Simulation sim, _, _) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;
        RaidTestWorld.EndGrace(sim);
        Start(sim, (x, y));

        long arrive = world.Factions.Travel!.ArriveTick;
        sim.Step(5);

        // The test raid warns at once (the warning raises the alarm in the same tick), before the party would arrive.
        sim.Enqueue(new DevTestRaidCommand(3, "auto", false));
        sim.Step();

        Assert.Null(world.Factions.Travel);
        Assert.True(sim.Tick < arrive);
        TravelEvent stopped = LastEvent(sim);
        Assert.Equal(TravelEventKind.Interrupted, stopped.Kind);
        Assert.Contains(stopped.Reason, new[] { TravelRules.AlarmReason, TravelRules.RaidReason });
        Assert.NotNull(TravelRules.ThreatAtHome(sim, world));
        Assert.True(AlarmRules.IsOn(sim));
    }

    // Step 4 wave 4.9 removed the screen «В пути» and the battle mode's guard of a travel (review of 12.12.2026, ADR 0043): a battle during the march is
    // safe because Core never has a theatre the mode shows and a travel at once — the warning that opens the city's defence stops the trip in its own
    // tick, no trip starts while the defence is open, and the mode opens on the deployment with the hero back on the map.
    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    [Trait("Req", "FR-COMBAT")]
    public void ABattleDuringTheMarchOpensOnlyWithTheHeroBackOnTheMap()
    {
        (Simulation sim, _, EntityId guard) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;
        RaidTestWorld.EndGrace(sim);
        TravelRecord travel = Start(sim, (x, y), guard);
        Battle.BattleTestWorld.Step(sim, 5);

        // A full raid (12 fighters): its deployment opens the mode by itself.
        sim.Enqueue(new DevTestRaidCommand(12, "auto", false));
        Battle.BattleTestWorld.Step(sim);
        Core.Battle.BattleTheatre theatre = Assert.IsType<Core.Battle.BattleTheatre>(Core.Battle.BattleRules.CityTheatre(world));
        Assert.Equal(Core.Battle.BattleScale.Full, theatre.Scale);
        Assert.False(TravelRules.IsTravelling(sim));
        Assert.True(sim.Tick < travel.ArriveTick);
        Assert.Equal(TravelEventKind.Interrupted, LastEvent(sim).Kind);
        Assert.Equal(TravelRefusal.Threat, TravelRules.Plan(sim, x, y, []).Refusal);

        // Every tick to the end of the battle: whenever the mode would show a theatre, nobody travels and the hero stands on the map.
        int shownTicks = 0;
        for (int i = 0; i < 20_000 && theatre.IsOpen; i++)
        {
            if (Game.Battle.BattleModeRules.Shown(world) is not null)
            {
                shownTicks++;
                Assert.False(TravelRules.IsTravelling(sim));
                Assert.NotEqual(HeroActivity.Travelling, world.Heroes.Get(world.HeroEntity).Activity);
                Assert.False(world.Residents.TryGet(guard, out Resident companion) && companion.State == ResidentState.Travelling); // he may fall
            }

            sim.Enqueue(new TravelCommand(x, y, default)); // the player tries to set out again: refused while the defence is open
            Battle.BattleTestWorld.Step(sim);
        }

        Assert.True(shownTicks > 0);
        Assert.DoesNotContain(world.TravelEvents, e => e.Kind == TravelEventKind.Started && e.Tick > travel.StartTick);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void CancellingStopsThePartyWhereItHasGotTo()
    {
        (Simulation sim, EntityId farmer, _) = NewTown();
        (int x, int y) = Target(sim);
        GameWorld world = sim.World!;

        sim.Enqueue(new TravelCancelCommand());
        sim.Step();
        Assert.Equal((TravelEventKind.Refused, "not_travelling"), (LastEvent(sim).Kind, LastEvent(sim).Reason));

        TravelRecord travel = Start(sim, (x, y), farmer);
        sim.Step(10);
        Assert.Equal(TravelRefusal.AlreadyTravelling, TravelRules.Plan(sim, x, y, []).Refusal);
        int now = TravelRules.CurrentTile(sim);
        sim.Enqueue(new TravelCancelCommand());
        sim.Step();

        Assert.Null(world.Factions.Travel);
        TravelEvent cancelled = LastEvent(sim);
        Assert.Equal(TravelEventKind.Cancelled, cancelled.Kind);
        int point = TravelRoute.TileAt(travel.Route, world.Size, sim.Tick - travel.StartTick, travel.ArriveTick - travel.StartTick);
        Assert.True(AgentMovement.Distance(point % world.Size, point / world.Size, now % world.Size, now / world.Size) <= 2);
        (int hx, int hy) = HeroTile(sim);
        Assert.True(AgentMovement.Distance(hx, hy, point % world.Size, point / world.Size) <= sim.Content.Travel.PlaceRadiusTiles);
        Assert.NotEqual(ResidentState.Travelling, world.Residents.Get(farmer).State);
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void RouteTileAtSplitsTheLengthWithIntegers()
    {
        int[] route = [0, 10, 10 + (10 * 64)];   // 10 east, then 10 south on a 64-wide map: length 200

        Assert.Equal(200, TravelRoute.Length(route, 64));
        Assert.Equal(0, TravelRoute.TileAt(route, 64, 0, 4));
        Assert.Equal(5, TravelRoute.TileAt(route, 64, 1, 4));
        Assert.Equal(10, TravelRoute.TileAt(route, 64, 2, 4));
        Assert.Equal(10 + (5 * 64), TravelRoute.TileAt(route, 64, 3, 4));
        Assert.Equal(route[^1], TravelRoute.TileAt(route, 64, 4, 4));
        Assert.Equal(route[^1], TravelRoute.TileAt(route, 64, 9, 4));
    }

    [Fact]
    [Trait("Req", "FR-WORLD-16")]
    public void ARouteAcrossABiggerMapUsesTheCellGraph()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0xC5, 256));
        GameWorld world = sim.World!;
        (int hx, int hy) = HeroTile(sim);
        (int tx, int ty) = (hx < 128 ? 220 : 30, hy < 128 ? 220 : 30);
        Pathfinder pathfinder = world.Pathfinder;
        (int gx, int gy) = CombatTestWorld.PassableNear(sim, tx, ty);
        if (!pathfinder.IsReachable(hx, hy, gx, gy))
        {
            return; // an island: nothing to plan on this seed
        }

        Assert.True(TravelRoute.TryPlan(world, (hy * 256) + hx, (gy * 256) + gx, 16, out int[] route, out long cost));

        Assert.True(route.Length > 2);
        Assert.Equal((hy * 256) + hx, route[0]);
        Assert.Equal((gy * 256) + gx, route[^1]);
        Assert.True(cost >= PathCosts.Octile(gx - hx, gy - hy, pathfinder.Grid.MinStraightCost, pathfinder.Grid.MinDiagonalCost));
        Assert.True(TravelRoute.TryPlan(world, (hy * 256) + hx, (gy * 256) + gx, 16, out int[] again, out long againCost));
        Assert.Equal(route, again);
        Assert.Equal(cost, againCost);
    }
}
