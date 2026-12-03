using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Core.WorldGen;
using static Core.Tests.Jobs.JobTestWorld;
using Fight = Core.Tests.War.CombatTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// Concept rework step 1 (AX23): a gatherer takes no node a hostile fighter watches (<see cref="JobDanger"/>,
/// <c>economy.json jobDangerTiles</c>). On the 2048 map of seed 3003 the stonemasons of <c>design</c> walked one by one to the quarry
/// where the two orcs of a place of power stood, and 48 residents died there in 90 days without an alarm.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class JobDangerTests
{
    private static readonly Lazy<ContentCatalog> _noDanger = new(() => Core.Tests.Sim.SimTestData.WithFiles(
        ("balance/economy.json", json => json
            .Replace("\"arrivalFreeSlotPoints\": 25", "\"arrivalFreeSlotPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalFoodPoints\": 25", "\"arrivalFoodPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalNoRaidPoints\": 20", "\"arrivalNoRaidPoints\": 0", StringComparison.Ordinal)
            .Replace("\"arrivalEraPoints\": [ 0, 10, 20, 30 ]", "\"arrivalEraPoints\": [ 0, 0, 0, 0 ]", StringComparison.Ordinal)
            .Replace("\"jobDangerTiles\": 12", "\"jobDangerTiles\": 0", StringComparison.Ordinal))));

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    [Trait("Req", "FR-COMBAT")]
    public void AStonemasonPassesTheQuarryAnOrcGuardWatchesAndTakesItAgainOnceTheGuardIsDead()
    {
        (Simulation sim, _) = NewSettlement();
        int radius = sim.Content.Economy.JobDangerTiles;
        Assert.True(radius > 0, "the real data watch the work places");
        (int Nearest, int GuardX, int GuardY, int Safe) at = GuardedQuarry(sim, radius);

        EntityId guard = Guard(sim, "orc_warrior", at.GuardX, at.GuardY);
        EntityId mason = Spawn(sim, "stonemason");

        Assert.Equal(JobKind.Quarry, JobOf(sim, mason).Kind);
        Assert.Equal(at.Safe, JobOf(sim, mason).TargetTile); // not the nearest stone: the orc stands by it
        Assert.True(Distance(sim, at.Safe, at.GuardX, at.GuardY) > radius);

        // The guard falls: the next stonemason takes the nearest stone again.
        CombatRules.Damage(sim, guard, 10_000, EntityId.None);
        sim.Step();
        EntityId second = Spawn(sim, "stonemason");
        Assert.Equal(JobKind.Quarry, JobOf(sim, second).Kind);
        Assert.Equal(at.Nearest, JobOf(sim, second).TargetTile);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void APeonThatFleesAndAFighterOfThePlayerWatchNothingAndARadiusOfZeroTurnsTheCheckOff()
    {
        // A peon of the orcs flees and never fights: the nearest stone is taken.
        (Simulation sim, _) = NewSettlement();
        int radius = sim.Content.Economy.JobDangerTiles;
        (int Nearest, int GuardX, int GuardY, _) = GuardedQuarry(sim, radius);
        Guard(sim, "orc_peon", GuardX, GuardY);
        Assert.Equal(Nearest, JobOf(sim, Spawn(sim, "stonemason")).TargetTile);

        // A fighter of the player there is no danger either.
        (Simulation own, _) = NewSettlement();
        (int ownNearest, int ownX, int ownY, _) = GuardedQuarry(own, radius);
        Fight.Spawn(own, "unit_guard", Core.Factions.FactionIds.Player, ownX, ownY);
        Assert.Equal(ownNearest, JobOf(own, Spawn(own, "stonemason")).TargetTile);

        // jobDangerTiles 0: the stonemason walks to the orc as before step 1.
        (Simulation off, _) = NewSettlement(_noDanger.Value);
        Assert.Equal(0, off.Content.Economy.JobDangerTiles);
        (int offNearest, int offX, int offY, _) = GuardedQuarry(off, radius);
        Guard(off, "orc_warrior", offX, offY);
        Assert.Equal(offNearest, JobOf(off, Spawn(off, "stonemason")).TargetTile);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void TheSameGuardGivesTheSameChoiceInTwoGames()
    {
        int First()
        {
            (Simulation sim, _) = NewSettlement();
            (_, int x, int y, _) = GuardedQuarry(sim, sim.Content.Economy.JobDangerTiles);
            Guard(sim, "orc_archer", x, y);
            EntityId mason = Spawn(sim, "stonemason");
            sim.Step(200);
            return JobOf(sim, mason).TargetTile;
        }

        Assert.Equal(First(), First());
    }

    // The stone nearest to the meeting tile, a passable tile next to it for the guard, and the nearest stone farther than the radius
    // from that tile (the one a stonemason takes while the guard stands).
    private static (int Nearest, int GuardX, int GuardY, int Safe) GuardedQuarry(Simulation sim, int radius)
    {
        int spawnTile = Core.Residents.Arrivals.MeetingTiles(sim)[0];
        List<int> stones = NodesByRing(sim, ResourceKind.Stone, (spawnTile % sim.World!.Size, spawnTile / sim.World.Size));
        Assert.True(stones.Count >= 2, "the test settlement has stone around it");
        int nearest = stones[0];
        (int gx, int gy) = Fight.PassableNear(sim, nearest % sim.World.Size, nearest / sim.World.Size);
        int safe = stones.FirstOrDefault(s => Distance(sim, s, gx, gy) > radius, -1);
        Assert.True(safe >= 0, "a stone lies out of the guard's reach");
        return (nearest, gx, gy, safe);
    }

    // An AI fighter holding its post on (x, y) like the guard of a place of power (LairRules: melee defending, shooters holding).
    private static EntityId Guard(Simulation sim, string unit, int x, int y)
    {
        EntityId fighter = Fight.Spawn(sim, unit, Fight.Orc, x, y);
        bool ranged = sim.Content.Get<UnitDef>(Fight.Id(sim, unit)).IsRanged;
        int post = (y * sim.World!.Size) + x;
        Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, post, EntityId.None, ranged ? CombatStance.Hold : CombatStance.Defend, sim.Tick)));
        return fighter;
    }

    private static int Distance(Simulation sim, int tile, int x, int y) =>
        Math.Max(Math.Abs((tile % sim.World!.Size) - x), Math.Abs((tile / sim.World.Size) - y));
}
