using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Factions;
using Core.Tests.Sim;
using Core.Tests.War;
using Game.World;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.World;

/// <summary>
/// Step 3b, wave 3б.15 «Дым и вороны» (A2-39), the view's rules (<see cref="SmokeCrowRules"/>): a column of smoke over every camp Core says is seen,
/// with the open investigation of its raid; crows over up to three fresh marks of the last raid's trail and over the place of a fight with dead for a
/// day; the sign stands over the nearest column.
/// </summary>
public sealed class SmokeCrowRulesTests
{
    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void AColumnRisesOverACampSeenFromTheChiefWithTheInvestigationOfItsRaid()
    {
        Simulation sim = NewGame(out SettlementRecord camp, out Territory town);
        GameWorld world = sim.World!;
        int range = SimTestData.Real.Campaign.Scouting!.Search!.Smoke!.RangeTiles;
        (int x, int y) = Toward(world, camp, town, range / 2);
        sim.Positions.Set(world.HeroEntity, Position.FromTile(x, y));

        SmokeColumn column = Assert.Single(SmokeCrowRules.ColumnsOf(sim), c => c.Settlement == camp.Id);
        Assert.Equal((camp.X, camp.Y, false, 0), (column.X, column.Y, column.Gathering, column.Investigation));

        // Step 4 wave 4.1 (P-324): «Дым над туманом» only while the camp's tile is under the fog.
        Assert.False(world.Fog.IsExplored(camp.X, camp.Y));
        Assert.True(SmokeCrowRules.OverFog(sim, column));
        Assert.False(SmokeCrowRules.OverFog(sim, column with { X = -1 }));
        Assert.False(SmokeCrowRules.OverFog(new Simulation(1, SimTestData.Real), column));
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Assert.False(SmokeCrowRules.OverFog(sim, column));
        sim = NewGame(out camp, out town);
        world = sim.World!;
        sim.Positions.Set(world.HeroEntity, Position.FromTile(x, y));

        PartyRecord raid = new(1, camp.Faction, PartyKind.Raid, camp.Id, Building.PlayerSettlement, 60, [], PartyState.Marching, sim.Tick, sim.Tick, sim.Tick + 1000,
            sim.Tick, -1, 0, FactionTable.Never);
        SearchRules.Open(sim, world, raid);
        int opened = Assert.Single(world.Investigations.All).Id;
        Assert.Equal(opened, Assert.Single(SmokeCrowRules.ColumnsOf(sim), c => c.Settlement == camp.Id).Investigation);

        // Far from every tower and the chief: no smoke.
        (int fx, int fy) = Toward(world, camp, town, -range * 2);
        sim.Positions.Set(world.HeroEntity, Position.FromTile(fx, fy));
        Assert.True(Assert.Single(SearchRules.WatchPointsOf(sim)).Chief); // no tower
        Assert.DoesNotContain(SmokeCrowRules.ColumnsOf(sim), c => c.Settlement == camp.Id);
    }

    [Fact]
    [Trait("Req", "FR-WAR-07")]
    public void CrowsCircleOverUpToThreeFreshMarksAndOverAFightWithDeadForADay()
    {
        Simulation sim = NewGame(out SettlementRecord camp, out Territory town);
        GameWorld world = sim.World!;
        Assert.Empty(SmokeCrowRules.CrowSpotsOf(sim));

        // A way back of eight marks, the last two weak: three flocks spread over the six fresh ones.
        int size = world.Size;
        List<TrailMark> marks = [.. Enumerable.Range(1, 8).Select(step => Toward(world, camp, town, (step * 10) - (int)Length(camp, town)))
            .Select((p, i) => new TrailMark((p.Y * size) + p.X, TrailMarkKind.Path, i < 6 ? 900 : 300))];
        world.Factions.Trails.Add(new RaidTrail(0, camp.Id, camp.Faction, 5, TrailLeg.Retreat, sim.Tick, marks, 0), 3);
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, marks[0].Tile, sim.Tick, RaidOutcome.Retreated, 0, 0);
        IReadOnlyList<(int X, int Y)> spots = SmokeCrowRules.CrowSpotsOf(sim);
        Assert.Equal(SmokeCrowRules.MostTrailFlocks, spots.Count);
        Assert.Equal([marks[0].Tile, marks[2].Tile, marks[5].Tile], spots.Select(s => (s.Y * size) + s.X));

        // A fight with dead: the crows come to the place the raid broke in too, and leave it after a day; a place already circled counts once.
        int fight = (town.CenterY * size) + town.CenterX;
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, fight, sim.Tick, RaidOutcome.Retreated, 3, 0);
        Assert.Equal(SmokeCrowRules.MostTrailFlocks + 1, SmokeCrowRules.CrowSpotsOf(sim).Count);
        long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, fight, sim.Tick - (SmokeCrowRules.BattleHours * hour) - 1, RaidOutcome.Retreated, 3, 0);
        Assert.Equal(SmokeCrowRules.MostTrailFlocks, SmokeCrowRules.CrowSpotsOf(sim).Count);
        world.Factions.LastRaid = new LastRaidRecord(camp.Id, camp.Faction, marks[0].Tile, sim.Tick, RaidOutcome.Retreated, 3, 0);
        Assert.Equal(SmokeCrowRules.MostTrailFlocks, SmokeCrowRules.CrowSpotsOf(sim).Count);
    }

    [Fact]
    [Trait("Req", "FR-UI-04")]
    public void TheSignStandsOverTheNearestColumnACampSoughtFirst()
    {
        SmokeColumn quiet = new(2, 10, 10, false, 0);
        SmokeColumn sought = new(3, 30, 10, true, 4);
        Assert.Equal(-1, SmokeCrowRules.Nearest([], 0, 0));
        Assert.Equal(0, SmokeCrowRules.Nearest([quiet, sought], 12, 10));
        Assert.Equal(1, SmokeCrowRules.Nearest([quiet, sought], 25, 10));
        Assert.Equal(1, SmokeCrowRules.Nearest([quiet, sought], 20, 10)); // halfway: the camp sought
    }

    private static Simulation NewGame(out SettlementRecord camp, out Territory town)
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(SimTestData.Real),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        Build(sim, "campfire");
        camp = sim.World!.Factions.Settlements.First(r => r.Faction == CombatTestWorld.Orc);
        town = Construction.GetTerritory(sim)!.Value;
        return sim;
    }

    private static long Length(SettlementRecord camp, Territory town) =>
        RaidParty.ISqrt((((long)camp.X - town.CenterX) * (camp.X - town.CenterX)) + (((long)camp.Y - town.CenterY) * (camp.Y - town.CenterY)));

    // The tile `along` tiles from the camp on the town's line (negative: towards the town).
    private static (int X, int Y) Toward(GameWorld world, SettlementRecord camp, Territory town, int along)
    {
        long dx = camp.X - town.CenterX;
        long dy = camp.Y - town.CenterY;
        long length = Math.Max(1, Length(camp, town));
        int last = world.Size - 3;
        return ((int)Math.Clamp(camp.X + (dx * along / length), 2, last), (int)Math.Clamp(camp.Y + (dy * along / length), 2, last));
    }
}
