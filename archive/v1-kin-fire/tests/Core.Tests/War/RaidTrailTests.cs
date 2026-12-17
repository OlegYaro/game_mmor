using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Heroes;
using Core.Tests.Sim;

namespace Core.Tests.War;

/// <summary>
/// The raid's trail on the world map (concept rework step 3b, A2-01; <see cref="TrailRules"/>, <see cref="RaidTrails"/>): the way there laid when
/// the raid is decided, the way back when its survivors walk home, a mark a travel cell and at most <see cref="RaidTrailDef.MaxMarks"/>, the
/// bonuses of the way back, the cooling by whole days, the newest trails kept, the same on the same seed, saved and loaded.
/// </summary>
public sealed class RaidTrailTests
{
    private static RaidTrailDef Rules => SimTestData.Real.Raids.Trail!;

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheWayThereIsLaidWhenTheRaidIsDecidedAndTheWayBackWhenItsSurvivorsWalkHome()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2);
        GameWorld world = sim.World!;
        RaidTestWorld.EndGrace(sim);
        Assert.True(world.Factions.Trails.IsDefault);

        PartyRecord party = RaidTestWorld.ForceRaid(sim);
        RaidTrail there = Assert.Single(world.Factions.Trails.All);
        Assert.True(StrategicSettlements.TryGet(world, party.Source, out SettlementRecord camp));
        Assert.Equal((TrailLeg.Approach, party.Id, party.Source, party.Faction, sim.Tick), (there.Leg, there.Party, there.Source, there.Faction, there.LaidTick));
        Assert.Equal((party.EntryTile, (camp.Y * world.Size) + camp.X), (there.Marks[0].Tile, there.Marks[^1].Tile)); // from the town's end
        Assert.InRange(there.Marks.Count, 2, Rules.MaxMarks);
        int hand = SearchRules.PersonalityStrength(sim, party.Source); // step 3b (A2-15): the clan's hand on both ways
        Assert.All(there.Marks, m => Assert.Equal(TrailRules.StrengthOf(Rules, RaidParty.CountOf(party.Composition)) + hand, m.Strength));
        Assert.Null(TrailRules.OfLastRaid(world)); // no raid has ended yet

        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        RaidRules.BeginRetreat(sim, party.Id);
        HeroTestWorld.StepUntil(sim, () => world.Factions.Parties.Count == 0 || world.Factions.Parties[0].State == PartyState.Returning, 9000);
        Assert.Equal(2, world.Factions.Trails.All.Count);
        RaidTrail back = world.Factions.Trails.All[^1];
        PartyRecord home = Assert.Single(world.Factions.Parties);
        Assert.Equal((TrailLeg.Retreat, party.Id, there.Id + 1), (back.Leg, back.Party, back.Id));
        Assert.Equal((home.EntryTile, there.Marks[^1].Tile), (back.Marks[0].Tile, back.Marks[^1].Tile));
        int survivors = RaidParty.CountOf(home.Composition);
        Assert.Equal(TrailRules.RetreatStrengthOf(Rules, survivors, home.StacksTaken > 0, brokenWithFugitives: false) + hand, back.Marks[0].Strength);
        Assert.All(back.Marks.Skip(1).SkipLast(1), m => Assert.Contains(m.Kind, new[] { TrailMarkKind.Halt, back.Marks[0].Kind }));
        Assert.Equal(back, TrailRules.OfLastRaid(world)); // the way back is the one followed
        Assert.Contains(back.Marks.Select((m, i) => (m, i)), p => p.m.Kind == TrailMarkKind.Halt == (p.i > 0 && p.i < back.LastMark && p.i % Rules.HaltEveryMarks == 0));
    }

    // Step 3b (A2-12): the town stretch of the way back — begun when the raid turns, the tiles of its fighters inside the land every few ticks and
    // every few tiles, the tile where a carrier fell with his loot, at most townMaxTiles; then the marks beyond the town; the same on the same seed.
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "NFR-04")]
    public void TheWayBackBeginsInTheTownWhereTheRaidersWalkedAndALoadFell()
    {
        RaidTrail[] runs = [.. Enumerable.Range(0, 2).Select(run => TownStretch(out Simulation _, out int _))];
        Assert.Equal(runs[0], runs[1]);

        RaidTrail back = TownStretch(out Simulation sim, out int fell);
        GameWorld world = sim.World!;
        int size = world.Size;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        IReadOnlyList<int> town = back.TownTileList;
        Assert.InRange(town.Count, 2, Rules.TownMaxTiles);
        Assert.Contains(fell, town);
        Assert.Equal(town.Count, town.Distinct().Count());
        Assert.All(town, t => Assert.True(territory.Contains(t % size, t / size)));
        List<int> walked = [.. town.Where(t => t != fell)];
        for (int i = 0; i < walked.Count; i++)
        {
            for (int j = i + 1; j < walked.Count; j++)
            {
                Assert.True(Math.Max(Math.Abs((walked[i] % size) - (walked[j] % size)), Math.Abs((walked[i] / size) - (walked[j] / size))) >= Rules.TownSpacingTiles);
            }
        }

        // The survivors walked home: the same trail has its marks beyond the town now, and it is the one followed.
        Assert.True(back.Marks.Count >= 2);
        Assert.Equal(TrailLeg.Retreat, back.Leg);
        Assert.Equal(back, TrailRules.OfLastRaid(world));

        // Saved and loaded with its stretch; a stretch on a way there, off the map or too long is refused.
        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(world.Factions.Trails.All, copy.World!.Factions.Trails.All);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        RaidTrailsDto good = world.Factions.Trails.Write()!;
        RaidTrailDto there = good.Trails.First(t => t.Leg == "approach");
        RaidTrailDto dto = good.Trails.First(t => t.Leg == "retreat");
        Assert.Equal(town, dto.TownTiles);
        Assert.Null(RaidTrails.Read(sim, good with { Trails = [dto with { Marks = [], FurthestRead = 0 }] })); // a way back still walked in the town
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [there with { TownTiles = [1] }] }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [dto with { TownTiles = [size * size] }] }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [dto with { TownTiles = [.. Enumerable.Range(0, RaidTrails.MostTownTiles + 1)] }] }));
    }

    // A raid of the 64² town turned to retreat on the map: a carrier with his load is killed on the way out, the others walk home.
    private static RaidTrail TownStretch(out Simulation sim, out int fell)
    {
        (sim, Core.Entities.EntityId storage) = RaidTestWorld.NewTown(villagers: 1);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.Fill(sim, storage, "wood", 30);
        RaidTestWorld.EndGrace(sim);
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 90);
        RaidTestWorld.StepUntil(sim, PartyState.Engaged);
        Assert.True(RaidRules.BeginRetreat(sim, party.Id));
        RaidTrail begun = world.Factions.Trails.All[^1];
        Assert.Equal((TrailLeg.Retreat, party.Id, 0), (begun.Leg, begun.Party, begun.Marks.Count));
        Assert.Null(TrailRules.OfLastRaid(world)); // nothing to follow yet
        Simulation running = sim;
        CombatTestWorld.StepUntil(sim, () => running.World!.CombatEvents.Any(e => e.Kind == Combat.CombatEventKind.LootTaken), 3000);
        Core.Entities.EntityId thief = world.CombatEvents.First(e => e.Kind == Combat.CombatEventKind.LootTaken).Subject;
        Core.Entities.Position at = sim.Positions.Get(thief);
        sim.Enqueue(new DevKillCommand(thief));
        sim.Step(2);
        fell = (at.TileY * world.Size) + at.TileX;
        RaidTestWorld.StepUntil(sim, null);
        Assert.Equal(PartyState.Returning, RaidTestWorld.Party(sim).State);
        return world.Factions.Trails.All.Single(t => t.Party == party.Id && t.Leg == TrailLeg.Retreat);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void TheWayBackIsStrongerWithLootAndFugitivesAndEveryTrailCoolsByTheDay()
    {
        Assert.Equal(Rules.BaseStrength + (5 * Rules.PerFighter), TrailRules.StrengthOf(Rules, 5));
        Assert.Equal(Rules.MaxStrength, TrailRules.StrengthOf(Rules, 500));
        Assert.Equal(Rules.BaseStrength, TrailRules.StrengthOf(Rules, -3));
        int plain = TrailRules.RetreatStrengthOf(Rules, 5, loot: false, brokenWithFugitives: false);
        Assert.Equal(TrailRules.StrengthOf(Rules, 5) + Rules.RetreatBonus, plain);
        Assert.Equal(plain + Rules.LootBonus, TrailRules.RetreatStrengthOf(Rules, 5, loot: true, brokenWithFugitives: false));
        Assert.Equal(plain + Rules.FledBonus, TrailRules.RetreatStrengthOf(Rules, 5, loot: false, brokenWithFugitives: true));

        long day = new Calendar(SimTestData.Real.Time).TicksPerDay;
        var trail = new RaidTrail(1, 1, 1, 1, TrailLeg.Retreat, day, [new TrailMark(0, TrailMarkKind.Path, 800), new TrailMark(1, TrailMarkKind.Path, 800)], 0);
        Assert.Equal(800, TrailRules.StrengthAt(Rules, trail, trail.Marks[1], 0, day)); // before it was laid: whole
        Assert.Equal(800, TrailRules.StrengthAt(Rules, trail, trail.Marks[1], (day * 2) - 1, day)); // not yet a whole day
        Assert.Equal(800 * (1000 - Rules.DecayPermillePerDay) / 1000, TrailRules.StrengthAt(Rules, trail, trail.Marks[1], day * 2, day));
        Assert.Equal(800 * (1000 - (3 * Rules.DecayPermillePerDay)) / 1000, TrailRules.StrengthAt(Rules, trail, trail.Marks[1], day * 4, day));
        Assert.Equal(0, TrailRules.StrengthAt(Rules, trail, trail.Marks[1], day * 1000, day));
        Assert.False(TrailRules.IsCold(Rules, trail, trail.Marks[1], day, day));
        Assert.True(TrailRules.IsCold(Rules, trail, trail.Marks[1], day * 1000, day));
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void ALongRouteIsThinnedEvenlyWithItsEndsAndTheNewestTrailsAreKept()
    {
        List<int> route = [.. Enumerable.Range(100, 90)];
        List<int> thin = TrailRules.Thin(route, Rules.MaxMarks);
        Assert.Equal(Rules.MaxMarks, thin.Count);
        Assert.Equal((100, 189), (thin[0], thin[^1]));
        Assert.Equal(thin.Order(), thin);
        Assert.Equal(route.Take(5), TrailRules.Thin([.. route.Take(5)], Rules.MaxMarks));

        var trails = new RaidTrails();
        for (int i = 0; i < Rules.MaxTrails + 2; i++)
        {
            RaidTrail laid = trails.Add(new RaidTrail(0, 5, 1, i, TrailLeg.Approach, i, [new TrailMark(i, TrailMarkKind.Path, 300)], 0), Rules.MaxTrails);
            Assert.Equal(RaidTrails.FirstId + i, laid.Id);
        }

        Assert.Equal(Rules.MaxTrails, trails.All.Count);
        Assert.Equal(Enumerable.Range(RaidTrails.FirstId + 2, Rules.MaxTrails), trails.All.Select(t => t.Id));
        Assert.False(trails.TryGet(RaidTrails.FirstId, out _));
        Assert.Equal(RaidTrails.FirstId + Rules.MaxTrails + 2, trails.NextId);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheTrailsAreTheSameOnTheSameSeedAndKeptInTheSave()
    {
        RaidTrail[][] runs = [.. Enumerable.Range(0, 2).Select(run =>
        {
            Assert.InRange(run, 0, 1);
            (Simulation one, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2);
            RaidTestWorld.EndGrace(one);
            RaidTestWorld.ForceRaid(one);
            return one.World!.Factions.Trails.All.ToArray();
        })];
        Assert.Equal(runs[0], runs[1]);

        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 3, guards: 2);
        GameWorld world = sim.World!;
        RaidTestWorld.EndGrace(sim);
        SubsystemHashes before = sim.ComputeHashes();
        RaidTestWorld.ForceRaid(sim);
        RaidTrail laid = Assert.Single(world.Factions.Trails.All);
        world.Factions.Trails.Set(laid with { FurthestRead = 1 });
        Assert.NotNull(before.FindFirstMismatch(sim.ComputeHashes()));

        Simulation copy = SiegeWorksTests.RoundTrip(sim);
        Assert.Equal(world.Factions.Trails.All, copy.World!.Factions.Trails.All);
        Assert.Equal(world.Factions.Trails.NextId, copy.World.Factions.Trails.NextId);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        sim.Step(300);
        copy.Step(300);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));

        // A broken block is refused: an id from the future, an unknown leg or kind, a mark off the map, a mark read beyond the last.
        RaidTrailsDto good = world.Factions.Trails.Write()!;
        RaidTrailDto first = good.Trails[0];
        Assert.Null(RaidTrails.Read(sim, good));
        Assert.Null(RaidTrails.Read(sim, null));
        Assert.NotNull(RaidTrails.Read(sim, good with { NextId = first.Id }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [first with { Leg = "sideways" }] }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [first with { Marks = [first.Marks[0] with { Kind = "smoke" }] }] }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [first with { Marks = [first.Marks[0] with { Tile = world.Size * world.Size }] }] }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [first with { FurthestRead = first.Marks.Count }] }));
        Assert.NotNull(RaidTrails.Read(sim, good with { Trails = [first with { Marks = [] }] }));
    }
}
