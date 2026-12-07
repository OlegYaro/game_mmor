using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Heroes;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Tests.Sim;
using Core.WorldGen;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Residents;

/// <summary>
/// Newcomers (FR-NPC-01, FR-NPC-02): the morning roll from the events stream (step 2, wave 2.3a: the only one of the day; a young
/// settlement's group comes together), where they appear and how they walk in, their name, skills, profession and home.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class ArrivalTests
{
    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void NewcomersComeOnlyAtTheMorningHour()
    {
        Simulation sim = NewResidentGame(Certain);
        Settle(sim, houses: 2);
        long morning = ArrivalTick(sim, 0);
        Assert.Equal(2250, morning); // 06:00 of day 0: 6 of 24 hours of a 9000-tick day

        StepTo(sim, morning - 1);
        Assert.Equal(0, sim.World!.Residents.Count);
        sim.Step();
        Assert.Equal(1, sim.World.Residents.Count);
        Assert.Equal(ResidentEventKind.Arrived, sim.World.ResidentEvents[^1].Kind);
        Assert.Equal(morning, sim.World.ResidentEvents[^1].Tick);

        // Step 2, wave 2.3a: no second roll in the afternoon any more; the next newcomers come the next morning.
        StepTo(sim, ArrivalTick(sim, 1) - 1);
        Assert.Equal(1, sim.World.Residents.Count);
        Assert.Equal(ArrivalTick(sim, 1), Arrivals.NextArrivalTick(sim));
        sim.Step();
        Assert.Equal(2, sim.World.Residents.Count);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void AYoungSettlementsGroupComesTogetherUpToTheFreePlaces()
    {
        // Two come on one morning below arrivalGroupBelowResidents; three places: two on day 0, the last one on day 1.
        Simulation sim = NewResidentGame(WithEconomy(Groups));
        Settle(sim, houses: 2);
        Spawn(sim);
        StepTo(sim, ArrivalTick(sim, 0) + 1);
        ResidentEvent[] first = sim.World!.ResidentEvents.Where(e => e.Kind == ResidentEventKind.Arrived).ToArray();
        Assert.Equal(2, first.Length);
        Assert.All(first, e => Assert.Equal(ArrivalTick(sim, 0), e.Tick));
        Assert.NotEqual(first[0].Resident, first[1].Resident);
        Assert.All(first, e => Assert.NotEqual(EntityId.None, ResidentOf(sim, e.Resident).Home));

        StepTo(sim, ArrivalTick(sim, 1) + 1);
        Assert.Equal(4, sim.World.Residents.Count);
        StepTo(sim, ArrivalTick(sim, 2) + 1);
        Assert.Equal(4, sim.World.Residents.Count); // no place left
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "NFR-04")]
    public void TheRollUsesTheEventsStreamOnlyWhenAllThreeReasonsHold()
    {
        Simulation sim = NewResidentGame();
        Build(sim, "campfire");
        Xoshiro256State before = sim.Rng[RngStreamId.Events].GetState();
        StepTo(sim, ArrivalTick(sim, 0) + 1);
        Assert.Equal(before, sim.Rng[RngStreamId.Events].GetState()); // no places, nobody, no roll

        // A house and a resident without food (the resident eats): still no roll.
        Build(sim, "house");
        Build(sim, "house");
        Spawn(sim);
        before = sim.Rng[RngStreamId.Events].GetState();
        StepTo(sim, ArrivalTick(sim, 1) + 1);
        Assert.False(Arrivals.ComputeOdds(sim).Fed);
        Assert.Equal(before, sim.Rng[RngStreamId.Events].GetState());

        // With food: one permille roll, then (only on success) the name and the twelve skills of each of the group.
        Feed(sim);
        StepTo(sim, ArrivalTick(sim, 2) - 1);
        ArrivalOdds odds = Arrivals.ComputeOdds(sim);
        // Step 3a, wave 3а.3 (A1-09): the town's prosperity adds its small share to the morning's chance.
        int bonus = sim.Content.Economy.ArrivalProsperityChancePermille * Core.Economy.Prosperity.Of(sim) / Core.Economy.Prosperity.Max;
        Assert.True(bonus > 0);
        Assert.Equal((sim.Content.Economy.ArrivalChancePermille + bonus, bonus, 2), (odds.ChancePermille, odds.ProsperityChancePermille, odds.People));
        var expected = new Xoshiro256StarStar(sim.Rng[RngStreamId.Events].GetState());
        bool arrives = expected.ChancePermille(odds.ChancePermille);
        for (int person = 0; arrives && person < odds.People; person++)
        {
            expected.NextInt(sim.Content.Names[0].Names.Count);
            for (int i = 0; i < SkillSet.Count; i++)
            {
                expected.NextInt(sim.Content.Economy.InitialSkillMax + 1);
            }
        }

        sim.Step();

        Assert.Equal(1 + (arrives ? odds.People : 0), sim.World!.Residents.Count);
        Assert.Equal(expected.GetState(), sim.Rng[RngStreamId.Events].GetState());
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "FR-NPC-02")]
    public void OnASmallMapWithoutSitesTheNewcomerWalksInFromTheNearestEdge()
    {
        Simulation sim = NewResidentGame(Certain);
        EntityId[] houses = Settle(sim, houses: 1);
        Assert.Empty(sim.World!.Map.SettlementSites);
        StepTo(sim, ArrivalTick(sim, 0));

        EntityId newcomer = Newest(sim);
        Resident resident = ResidentOf(sim, newcomer);
        ResidentEvent arrived = sim.World.ResidentEvents[^1];
        (int cx, int cy) = CenterTile(sim);
        Assert.Equal(ResidentState.Arriving, resident.State);
        AssertComesFromTheNearestEdge(sim, arrived.X, arrived.Y);
        Assert.Equal(houses[0], resident.Home);
        Assert.Equal("builder", sim.Content.Get(resident.Profession).Id); // wave 1b: without a want, a newcomer is a laborer
        Assert.Equal(sim.Content.Get<ProfessionDef>(resident.Profession).Id, arrived.Profession);
        Assert.Equal(ResidentRules.NameOf(sim.Content, resident), arrived.Name);
        Assert.Contains(arrived.Name, Assert.Single(sim.Content.Names).Names);
        Assert.All(resident.Skills.ToArray(), level => Assert.InRange(level, 0, sim.Content.Economy.InitialSkillMax));
        Assert.Equal(Core.Jobs.WorkPriorities.ForProfession(sim.Content.Get<ProfessionDef>(resident.Profession)), resident.Priorities);
        Assert.Equal(Core.Jobs.ResidentJob.Idle(sim.Tick), sim.World.Jobs.Get(newcomer));
        Assert.Equal(new Core.Fog.Revealer(Core.Fog.RevealerKind.Villager), sim.World.Revealers.Get(newcomer));
        Mover mover = sim.World.Movers.Get(newcomer);
        Assert.True(mover.IsMoving);
        Assert.Contains(mover.Goal, Arrivals.MeetingTiles(sim));

        // It walks in at the resident pace and waits for work next to the campfire.
        HeroTestWorldStepUntil(sim, () => ResidentOf(sim, newcomer).State == ResidentState.Idle);
        Assert.False(sim.World.Movers.Get(newcomer).IsMoving);
        (int x, int y) = TileOf(sim, newcomer);
        Assert.Equal(1, Core.Sim.AgentMovement.Distance(x, y, cx, cy));
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void TheNewcomerComesFromTheNearestSiteOfGoodPeople()
    {
        Simulation sim = NewLargeGame(Certain);
        SettlementSite site = Assert.Single(sim.World!.Map.SettlementSites, s => !WorldNames.IsEvil(s.Faction));
        Settle(sim, houses: 1);

        StepTo(sim, ArrivalTick(sim, 0));

        ResidentEvent arrived = Assert.Single(sim.World.ResidentEvents, e => e.Kind == ResidentEventKind.Arrived);
        int radius = sim.Content.WorldGen.Settlements.SiteSize / 2;
        Assert.InRange(Core.Sim.AgentMovement.Distance(arrived.X, arrived.Y, site.X, site.Y), 0, radius);
        Assert.True(sim.World.Pathfinder.Grid.IsPassable(arrived.X, arrived.Y));
        Assert.Equal(ResidentState.Arriving, ResidentOf(sim, arrived.Resident).State);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    public void WithoutACenterThereIsNoSpawnTileAndTheNewcomerWalksToTheNearestMeetingTile()
    {
        Simulation sim = NewResidentGame();
        Assert.Empty(Arrivals.MeetingTiles(sim));
        Assert.Equal(-1, Arrivals.FindSpawnTile(sim, []));
        Assert.Equal(-1, Arrivals.FindSpawnTile(new Simulation(1, SimTestData.Real), [1]));
        Assert.Equal(-1, Arrivals.NearestMeetingTile(sim.World!, -1, [1]));

        Build(sim, "campfire");
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        Assert.InRange(meeting.Count, 1, 8);
        Assert.Equal(meeting.Order().ToArray(), meeting);
        int spawn = Arrivals.FindSpawnTile(sim, meeting);
        PassabilityGrid grid = sim.World!.Pathfinder.Grid;
        AssertComesFromTheNearestEdge(sim, grid.XOf(spawn), grid.YOf(spawn));
        int nearest = Arrivals.NearestMeetingTile(sim.World, spawn, meeting);
        Assert.True(sim.World.Pathfinder.IsReachable(spawn, nearest));
        Assert.All(meeting, tile => Assert.True(
            DistanceSquared(grid.XOf(nearest), grid.YOf(nearest), grid.XOf(spawn), grid.YOf(spawn))
            <= DistanceSquared(grid.XOf(tile), grid.YOf(tile), grid.XOf(spawn), grid.YOf(spawn))));
    }

    [Fact]
    [Trait("Req", "FR-NPC-02")]
    public void NewcomersFillTheShortTradesButLeaveTheLaborersTheirFloor()
    {
        // Step 2 wave 2.3в (CUT-01): the trades' want is automatic (labor.json: a farmer per 4 residents, a lumberjack per 5, a
        // stonemason per 8, half as many again while their stock is short), so this test runs on the real labor data. The first
        // newcomer is a mouth to feed: the farmers are short (no floor of laborers), and it comes as a farmer; the lumberjacks and
        // stonemasons leave the laborers their floor.
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(Heroes.HeroTestWorld.Seed, 64, Difficulty.Normal), null,
            Buildings.BuildingTestWorld.SharedMap);
        Settle(sim, houses: 2);
        EntityId first = Spawn(sim);
        Assert.Equal("farmer", sim.Content.Get(ResidentOf(sim, first).Profession).Id);
        sim.Step();
        Assert.Equal("farmer", sim.Content.Get(ResidentOf(sim, first).Profession).Id);
        string second = sim.Content.Get(ResidentOf(sim, Spawn(sim)).Profession).Id;
        Assert.True(second is "builder" or "farmer", second); // no laborer yet: the wood and the stone wait for the floor

        for (int i = 0; i < 6; i++)
        {
            Spawn(sim);
        }

        sim.Step();
        GameWorld world = sim.World!;
        LaborBalanceDef labor = sim.Content.Labor;
        int gatherers = 0;
        for (int t = 0; t < labor.Wants.Count; t++)
        {
            // A newcomer or a laborer never makes a trade larger than its want (a want is a floor only for the player's own pins).
            int have = Wants.CountOf(world, Jobs.JobTestWorld.Item(sim, labor.Wants[t].Profession));
            Assert.True(have <= Wants.WantOf(sim, t), $"{labor.Wants[t].Profession}: {have} of want {Wants.WantOf(sim, t)}");
            gatherers += labor.Wants[t].MinLaborers > 0 ? have : 0;
        }

        // The lumberjacks and the stonemasons take a laborer only while two stay for the building sites (step 1, P0-01).
        Assert.True(gatherers == 0 || Wants.FreeLaborers(sim, world) >= labor.Wants.Max(w => w.MinLaborers));
        Assert.Equal("blacksmith", sim.Content.Get(ResidentOf(sim, Spawn(sim, "blacksmith")).Profession).Id);
    }

    [Fact]
    [Trait("Req", "FR-NPC-01")]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfTheSameArrivalsGiveTheSameHashes()
    {
        ContentCatalog groups = WithEconomy(Groups);
        Simulation a = NewResidentGame(groups);
        Simulation b = NewResidentGame(groups);
        Settle(a, houses: 2);
        Settle(b, houses: 2);

        StepTo(a, ArrivalTick(a, 1) + 300);
        StepTo(b, ArrivalTick(b, 1) + 300);

        Assert.Equal(4, a.World!.Residents.Count); // two on each morning
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
    }

    // A storage with food for many days.
    private static void Feed(Simulation sim) => StoreFood(sim, Build(sim, "storage"), 1000);

    private static long DistanceSquared(int ax, int ay, int bx, int by) => ((long)(ax - bx) * (ax - bx)) + ((long)(ay - by) * (ay - by));

    // The spawn lies on the perpendicular from the map side nearest to the center, and no tile between that side and the
    // spawn is reachable land.
    private static void AssertComesFromTheNearestEdge(Simulation sim, int x, int y)
    {
        (int cx, int cy) = CenterTile(sim);
        PassabilityGrid grid = sim.World!.Pathfinder.Grid;
        int last = grid.Size - 1;
        (int dx, int dy, int distance) = new[] { (0, -1, cy), (-1, 0, cx), (1, 0, last - cx), (0, 1, last - cy) }.MinBy(s => s.Item3);
        Assert.True(dx == 0 ? x == cx : y == cy, $"spawn {x},{y} is not on the line from the nearest side to {cx},{cy}");
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        for (int step = distance; step > 0; step--)
        {
            int tx = cx + (dx * step);
            int ty = cy + (dy * step);
            bool reachable = grid.IsPassable(tx, ty) && meeting.Any(t => sim.World.Pathfinder.IsReachable(grid.Index(tx, ty), t));
            if (tx == x && ty == y)
            {
                Assert.True(reachable);
                return;
            }

            Assert.False(reachable, $"{tx},{ty} is reachable land before the spawn {x},{y}");
        }

        Assert.Fail($"spawn {x},{y} is not between the nearest side and the center");
    }

    private static void HeroTestWorldStepUntil(Simulation sim, Func<bool> done) => Heroes.HeroTestWorld.StepUntil(sim, done, limit: 2000);
}
