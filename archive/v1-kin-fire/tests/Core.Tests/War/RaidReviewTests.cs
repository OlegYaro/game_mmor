using Core.Buildings;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CaptiveTalkWorld;

namespace Core.Tests.War;

/// <summary>
/// The review of the last raid (concept rework step 3b, wave 3б.16, A2-29, <see cref="RaidReview"/>): the town stretch of the raiders' way, the storage
/// the loot went from, the tips of building (a tower over a way nothing covers, a wall between the approach and the storage) and nothing superfluous —
/// a covered way gets no tip, a raid that carried nothing gets no wall; read only, the same state gives the same review.
/// </summary>
public sealed class RaidReviewTests
{
    private static Simulation Fresh() => NewGame(SimTestData.Real, withLodge: false).Sim;

    // The last raid of the first orc camp, in at `entry`, its way back laid from the record with packs on it (or without).
    private static void Raid(Simulation sim, int entry, bool packs)
    {
        GameWorld world = sim.World!;
        SettlementRecord camp = world.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        world.Factions.GraceUntilTick = long.MaxValue / 4;
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, entry, sim.Tick, RaidOutcome.Retreated, 2, 3);
        RaidTrail trail = TrailRules.LayFromRecord(sim, world)!;
        world.Factions.Trails.Set(trail with { Marks = [.. trail.Marks.Select(m => m with { Kind = packs ? TrailMarkKind.Pack : TrailMarkKind.Path })] });
    }

    private static int Tile(Simulation sim, int x, int y) => (y * sim.World!.Size) + x;

    private static Territory Town(Simulation sim) => Construction.GetTerritory(sim)!.Value;

    // The entry on the east edge of the town.
    private static int EastEdge(Simulation sim) => Tile(sim, Town(sim).CenterX + Town(sim).Radius, Town(sim).CenterY);

    // A flat free spot for a building of width × height within four tiles of `tile`, the nearest first.
    private static (int X, int Y) FlatNear(Simulation sim, int tile, int width, int height)
    {
        int size = sim.World!.Size;
        for (int ring = 0; ring <= 4; ring++)
        {
            for (int y = (tile / size) - ring; y <= (tile / size) + ring; y++)
            {
                for (int x = (tile % size) - ring; x <= (tile % size) + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - (tile % size)), Math.Abs(y - (tile / size))) == ring && SiegeTestWorld.IsFlat(sim, x, y, width, height, level: true))
                    {
                        return (x, y);
                    }
                }
            }
        }

        throw new InvalidOperationException($"no flat spot near tile {tile}");
    }

    // Without a last raid there is nothing to review.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void ThereIsNoReviewWithoutALastRaid()
    {
        Simulation sim = Fresh();
        Assert.Null(RaidReview.Of(sim, null));
        Assert.Null(RaidReview.Of(sim, sim.World!.Factions.LastRaid));
    }

    // The way starts at the entry and keeps the town stretch of the way back in the order written; the side is the entry's.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheWayStartsAtTheEntryAndKeepsTheTownStretch()
    {
        Simulation sim = Fresh();
        int entry = EastEdge(sim);
        Raid(sim, entry, packs: true);
        GameWorld world = sim.World!;
        Territory town = Town(sim);
        RaidTrail trail = TrailRules.OfLastRaid(world)!;
        int[] stretch = [Tile(sim, town.CenterX + 3, town.CenterY), Tile(sim, town.CenterX + 6, town.CenterY)];
        world.Factions.Trails.Set(trail with { TownTiles = stretch });

        RaidReview review = RaidReview.Of(sim, world.Factions.LastRaid)!;

        Assert.Equal((entry, RaidOutcome.Retreated, 2, 3), (review.EntryTile, review.Outcome, review.Fallen, review.Fled));
        Assert.Equal([entry, stretch[0], stretch[1]], review.Path);
        Assert.Equal(CompassDirection.East, review.Side);
    }

    // A way nothing covers gets a tower on the approach (the middle between the center and the entry); a tower near it takes the tip away.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void AnUncoveredApproachGetsATowerTipAndATowerTakesItAway()
    {
        Simulation sim = Fresh();
        Raid(sim, EastEdge(sim), packs: false);
        GameWorld world = sim.World!;

        RaidReview before = RaidReview.Of(sim, world.Factions.LastRaid)!;
        ReviewTip tip = Assert.Single(before.Tips);
        Assert.Equal((ReviewAdvice.Tower, "tower"), (tip.Kind, tip.BuildingId));
        Assert.Equal(CompassDirection.East, tip.Side);
        Assert.Empty(before.Loot);
        Territory town = Town(sim);
        Assert.True(town.Contains(tip.Tile % world.Size, tip.Tile / world.Size), "the tip stands on the player's ground");

        (int x, int y) = FlatNear(sim, tip.Tile, 3, 3);
        SiegeTestWorld.Fort(sim, "tower", x, y);
        Assert.Empty(RaidReview.Of(sim, world.Factions.LastRaid)!.Tips);
    }

    // The packs went from the storage: a wall between the approach and it is a tip, and a wall near that place takes it away.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void LootCarriedFromAStorageGetsAWallOnTheWayToIt()
    {
        Simulation sim = Fresh();
        GameWorld world = sim.World!;
        Raid(sim, EastEdge(sim), packs: true);
        int storage = Assert.Single(RaidReview.Of(sim, world.Factions.LastRaid)!.Loot);
        RaidReview review = RaidReview.Of(sim, world.Factions.LastRaid)!;
        ReviewTip wall = Assert.Single(review.Tips, t => t.Kind == ReviewAdvice.Wall);
        Assert.Equal("wall", wall.BuildingId);
        Assert.Equal(ReviewAdvice.Tower, review.Tips[0].Kind);

        (int x, int y) = FlatNear(sim, wall.Tile, 1, 1);
        SiegeTestWorld.Fort(sim, "wall", x, y);
        Assert.DoesNotContain(RaidReview.Of(sim, world.Factions.LastRaid)!.Tips, t => t.Kind == ReviewAdvice.Wall);
    }

    // A raid that carried nothing home gets no wall tip and no loot icon; the guards of the town are listed where they stand.
    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void ARaidThatCarriedNothingGetsNoWallTipAndTheGuardsAreListed()
    {
        Simulation sim = Fresh();
        Raid(sim, EastEdge(sim), packs: false);
        for (int i = 0; i < 3; i++)
        {
            sim.Enqueue(new SpawnResidentCommand("guard"));
        }

        sim.Step(2);
        RaidReview review = RaidReview.Of(sim, sim.World!.Factions.LastRaid)!;
        Assert.Empty(review.Loot);
        Assert.DoesNotContain(review.Tips, t => t.Kind == ReviewAdvice.Wall);
        Assert.True(review.Defenders.Count >= 3, $"guards listed: {review.Defenders.Count}");
    }

    // The same state gives the same review, and reading it changes nothing (the hashes stay).
    [Fact]
    [Trait("Req", "FR-UI-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheReviewIsDeterministicAndReadOnly()
    {
        Simulation sim = Fresh();
        Raid(sim, EastEdge(sim), packs: true);
        var before = sim.ComputeHashes();
        RaidReview a = RaidReview.Of(sim, sim.World!.Factions.LastRaid)!;
        RaidReview b = RaidReview.Of(sim, sim.World.Factions.LastRaid)!;
        Assert.Equal(a.Path, b.Path);
        Assert.Equal(a.Loot, b.Loot);
        Assert.Equal(a.Defenders, b.Defenders);
        Assert.Equal(a.Tips, b.Tips);
        Assert.Null(before.FindFirstMismatch(sim.ComputeHashes()));
    }
}
