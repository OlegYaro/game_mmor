using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Pathfinding;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using Core.Tests.War;
using Core.WorldGen;

namespace Core.Tests.Factions;

/// <summary>
/// Living and growing settlements (slice 1d, ADR 0015 «1d»; FR-WAR-09, FR-FAC-09): every level of the humans and the orcs has
/// a layout of its own that grows (a larger wall line, more towers, houses or huts and peaceful figures); the layout is
/// fitted to the ground without water under it or holes in its wall; a settlement on the map builds the next layout when it
/// grows; and the peaceful figures (townsfolk, orc peons) go to their work places, stay, go home now and then and at night,
/// the same after a load.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class SettlementLifeTests(ITestOutputHelper output)
{
    private static readonly string[] _humanLevels = ["human_village", "human_town", "human_castle"];
    private static readonly string[] _orcLevels = ["orc_camp", "orc_warcamp", "orc_stronghold"];

    private static byte Human => RaidTestWorld.Human;

    private static byte Orc => RaidTestWorld.Orc;

    [Theory]
    [InlineData("human", "house", "human_hall")]
    [InlineData("orc", "orc_hut", "orc_hall")]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-FAC-09")]
    public void LayoutsGrowWithTheLevel(string raceId, string home, string hall)
    {
        ContentCatalog content = SimTestData.Real;
        RaceDef race = content.Races.Single(r => r.Id == raceId);
        SettlementTemplateDef[] layouts = race.SettlementLevels
            .Select(l => content.SettlementTemplates.Single(t => t.Race == raceId && t.Level == l.Id)).ToArray();
        Assert.Equal(3, layouts.Length);

        int[] half = layouts.Select(t => t.Buildings.Where(b => b.Building == "wall").Max(b => Math.Max(Math.Abs(b.Dx), Math.Abs(b.Dy)))).ToArray();
        int[] towers = layouts.Select(t => t.Buildings.Count(b => b.Building == "tower")).ToArray();
        int[] homes = layouts.Select(t => t.Buildings.Count(b => b.Building == home)).ToArray();
        int[] all = layouts.Select(t => t.Buildings.Count).ToArray();
        int[] civilians = layouts.Select(t => t.Civilians).ToArray();
        int[] wallLevel = layouts.Select(t => t.Buildings.Where(b => b.Building == "wall").Max(b => b.Level)).ToArray();
        output.WriteLine($"{raceId}: wall half {string.Join("/", half)}, towers {string.Join("/", towers)}, {home} {string.Join("/", homes)}, buildings {string.Join("/", all)}, figures {string.Join("/", civilians)}");
        Assert.Equal([7, 9, 11], half);
        AssertGrows(towers);
        AssertGrows(homes);
        AssertGrows(all);
        AssertGrows(civilians);
        Assert.Equal([1, 1, 2], wallLevel);
        Assert.Equal(0, towers[0]);

        foreach (SettlementTemplateDef t in layouts)
        {
            // The hall 3×3 on the center, a gate in the south side of the wall line, peaceful figures that live in the homes.
            TemplateBuildingDef h = Assert.Single(t.Buildings, b => b.Building == hall);
            Assert.Equal((-1, -1), (h.Dx, h.Dy));
            Assert.Equal((0, half[Array.IndexOf(layouts, t)]), t.Buildings.Where(b => b.Building == "gate").Select(b => (b.Dx, b.Dy)).Single());
            Assert.Equal(home, t.CivilianHome);
            Assert.True(content.Get<UnitDef>(Id(content, t.CivilianUnit!)).Flees);
            Assert.Empty(t.CheckConsistency());
        }

        // Every building of a level that is no fortification stands on the same spot in the next one (a settlement on the map
        // keeps it when it grows), at the same or a higher level.
        for (int level = 1; level < layouts.Length; level++)
        {
            foreach (TemplateBuildingDef b in layouts[level - 1].Buildings.Where(b => b.Building is not ("wall" or "gate" or "tower" or "wall_stairs")))
            {
                Assert.Contains(layouts[level].Buildings, n => n.Building == b.Building && n.Dx == b.Dx && n.Dy == b.Dy && n.Level >= b.Level);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void HumanTownsGetFieldsWellsAndWorkshopsAndOrcsFiresByTheLevel()
    {
        ContentCatalog content = SimTestData.Real;
        int Count(string level, string building) => content.SettlementTemplates.Single(t => t.Level == level).Buildings.Count(b => b.Building == building);

        Assert.Equal([1, 2, 3], _humanLevels.Select(l => Count(l, "wheat_field")));
        // Iteration 2 (I2, question 5 option b): the well does nothing until fire arrives, so no human settlement has one.
        Assert.Equal([0, 0, 0], _humanLevels.Select(l => Count(l, "well")));
        Assert.Equal([0, 1, 2], _humanLevels.Select(l => Count(l, "forge") + Count(l, "smelter")));
        Assert.Equal(1, Count("human_castle", "barracks"));
        Assert.Equal([1, 2, 3], _orcLevels.Select(l => Count(l, "orc_bonfire")));
        Assert.Equal([0, 2, 6], _orcLevels.Select(l => Count(l, "tower")));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [Trait("Req", "FR-WAR-09")]
    public void EveryLevelComesOntoTheRealMapClosedAndDry(bool human, int level)
    {
        (Simulation sim, SettlementRecord s) = OnTheMap(human ? Human : Orc, level);
        GameWorld world = sim.World!;
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, s)!;
        List<EntityId> buildings = SettlementMaterializer.BuildingsOf(world, s.Id);
        (int cx, int cy) = SettlementMaterializer.CenterOf(sim, world, s);
        output.WriteLine($"{template.Id} at {s.X},{s.Y} (center {cx},{cy}): {buildings.Count} of {template.Buildings.Count} buildings");

        // Most of the layout stands (the clearing holds the old 17×17 part; the rest is fitted to the ground), none of it in
        // the water, and the wall line has no hole: from inside nobody walks out.
        Assert.True(buildings.Count * 10 >= template.Buildings.Count * 9, $"{buildings.Count} of {template.Buildings.Count}");
        Assert.True(Math.Max(Math.Abs(cx - s.X), Math.Abs(cy - s.Y)) <= SettlementTemplateDef.MaxShift);
        AssertDry(sim, buildings);
        AssertClosed(sim, s);

        // The peaceful figures of the race stand among the houses or huts; they are no part of the garrison.
        List<EntityId> civilians = SettlementMaterializer.CiviliansOf(sim, world, s);
        Assert.Equal(template.Civilians, civilians.Count);
        Assert.All(civilians, c => Assert.Equal(human ? "human_townsfolk" : "orc_peon", sim.Content.Get(world.Combatants.Get(c).Unit).Id));
        Assert.Empty(civilians.Intersect(SettlementMaterializer.GarrisonOf(sim, world, s)));

        // Its land is the largest layout and its shift.
        Assert.True(Construction.IsForeignSite(sim, s.X + SettlementTemplateDef.HalfLand, s.Y));
        Assert.False(Construction.IsForeignSite(sim, s.X + SettlementTemplateDef.HalfLand + 1, s.Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ALayoutNextToWaterKeepsOutOfItAndHasNoHole()
    {
        (Simulation sim, _, _) = PlayerRaidTestWorld.NewGame();
        GameWorld world = sim.World!;
        TerrainMap terrain = world.Map.Terrain;
        Territory territory = Construction.GetTerritory(sim)!.Value;

        // A human castle moved onto a dry spot whose 23×23 square has lake water in it (no river) and is clear of the others.
        int index = world.Factions.SettlementsList.FindIndex(r => r.Faction == Human && !territory.Contains(r.X, r.Y));
        (int x, int y) = FindShore(sim, territory);
        output.WriteLine($"shore site at {x},{y}");
        List<SettlementRecord> list = world.Factions.SettlementsList;
        list[index] = list[index] with { X = x, Y = y, Level = 2, Garrison = 0 };
        SettlementRecord s = PlayerRaidTestWorld.Materialize(sim, list[index]);

        List<EntityId> buildings = SettlementMaterializer.BuildingsOf(world, s.Id);
        output.WriteLine($"{buildings.Count} buildings, center {SettlementMaterializer.CenterOf(sim, world, s)}");
        Assert.NotEqual(EntityId.None, Raids.PlunderRules.HallOf(sim, world, s.Id));
        AssertDry(sim, buildings);
        AssertClosed(sim, s);
        Assert.True(terrain.Contains(x, y));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-FAC-09")]
    public void ASettlementOnTheMapBuildsTheNextLayoutWhenItGrows(bool human)
    {
        (Simulation sim, SettlementRecord s) = OnTheMap(human ? Human : Orc, 0);
        GameWorld world = sim.World!;
        int index = world.Factions.SettlementsList.FindIndex(r => r.Id == s.Id);
        (int cx, int cy) = SettlementMaterializer.CenterOf(sim, world, s);
        int before = SettlementMaterializer.BuildingsOf(world, s.Id).Count;
        int figures = SettlementMaterializer.CiviliansOf(sim, world, s).Count;
        for (int level = 1; level <= 2; level++)
        {
            world.Factions.SettlementsList[index] = world.Factions.SettlementsList[index] with { Level = level };
            SettlementRecord now = world.Factions.SettlementsList[index];
            SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, now)!;
            SettlementMaterializer.OnGrew(sim, world, index);
            List<EntityId> buildings = SettlementMaterializer.BuildingsOf(world, s.Id);
            int civilians = SettlementMaterializer.CiviliansOf(sim, world, now).Count;
            output.WriteLine($"{template.Id}: {before} -> {buildings.Count} buildings, {figures} -> {civilians} figures");

            // More buildings, the hall where it was, the new wall line closed and the old one gone, the new figures there.
            Assert.True(buildings.Count > before, $"{buildings.Count} after {before}");
            Assert.Equal((cx, cy), SettlementMaterializer.CenterOf(sim, world, now));
            Assert.Contains(buildings, e => Construction.DefOf(sim.Content, world.Buildings.Get(e)).Id == "tower");
            int oldHalf = level == 1 ? 7 : 9;
            Assert.DoesNotContain(buildings, e => IsWallAt(sim, e, cx, cy, oldHalf));
            Assert.Contains(buildings, e => IsWallAt(sim, e, cx, cy, oldHalf + 2));
            AssertDry(sim, buildings);
            AssertClosed(sim, now);
            Assert.Equal(template.Civilians, civilians);
            (before, figures) = (buildings.Count, civilians);
        }

        // Its houses stand at the castle's level now (raised in place).
        if (human)
        {
            Assert.All(SettlementMaterializer.BuildingsOf(world, s.Id).Where(e => Construction.DefOf(sim.Content, world.Buildings.Get(e)).Id == "house"),
                e => Assert.Equal(3, world.Buildings.Get(e).Level));
        }
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    public void ASettlementUnderFireGrowsOnlyAtItsNextMaterialization()
    {
        (Simulation sim, SettlementRecord s) = OnTheMap(Human, 0);
        GameWorld world = sim.World!;
        int index = world.Factions.SettlementsList.FindIndex(r => r.Id == s.Id);
        int before = SettlementMaterializer.BuildingsOf(world, s.Id).Count;
        EntityId fighter = SettlementMaterializer.GarrisonOf(sim, world, s)[0];
        world.Combatants.Get(fighter) = world.Combatants.Get(fighter) with { LastDamageTick = sim.Tick };

        world.Factions.SettlementsList[index] = world.Factions.SettlementsList[index] with { Level = 1 };
        SettlementMaterializer.OnGrew(sim, world, index);
        Assert.Equal(before, SettlementMaterializer.BuildingsOf(world, s.Id).Count);
    }

    [Fact]
    [Trait("Req", "FR-FAC-09")]
    [Trait("Req", "FR-WAR-09")]
    public void SettlementsOnTheMapBuildUpOnTheTenthAndTwentySecondDay()
    {
        WorldMap probe = WorldGenerator.Generate(new WorldGenRequest(FactionTestWorld.SmallSeed, FactionTestWorld.SmallSize, SimTestData.Real.WorldGen));
        Simulation sim = FactionTestWorld.NewSmallGame([new SettlementSite(Faction.Human, probe.Start.X, Math.Max(12, probe.Start.Y - 20))]);
        GameWorld world = sim.World!;
        SettlementMaterializer.Materialize(sim, world, 0);
        SettlementRecord s = world.Factions.Settlements[0];
        Assert.Equal(SettlementState.Active, s.State);
        (int Houses, int Wall) village = Shape(sim, s);

        FactionTestWorld.StepTo(sim, 10L * FactionTestWorld.TicksPerDay);
        Assert.Equal(1, world.Factions.Settlements[0].Level);
        Assert.Equal(SettlementState.Active, world.Factions.Settlements[0].State);
        (int Houses, int Wall) town = Shape(sim, s);

        FactionTestWorld.StepTo(sim, 22L * FactionTestWorld.TicksPerDay);
        Assert.Equal(2, world.Factions.Settlements[0].Level);
        (int Houses, int Wall) castle = Shape(sim, s);
        output.WriteLine($"village {village}, town {town}, castle {castle} (buildings that are no fortification, farthest wall)");
        // Iteration 2 (I2): the wells that made the village-to-town step grow in houses are gone; the town grows in its walls.
        Assert.True(village.Houses <= town.Houses && town.Houses < castle.Houses, $"{village} / {town} / {castle}");
        Assert.True(village.Wall < town.Wall && town.Wall < castle.Wall, $"{village} / {town} / {castle}");
        Assert.Equal(12, SettlementMaterializer.CiviliansOf(sim, world, world.Factions.Settlements[0]).Count);
    }

    // The settlement's buildings that are no fortification, and the farthest wall from its center (Chebyshev).
    private static (int Houses, int Wall) Shape(Simulation sim, SettlementRecord s)
    {
        GameWorld world = sim.World!;
        (int cx, int cy) = SettlementMaterializer.CenterOf(sim, world, s);
        int houses = 0;
        int wall = 0;
        foreach (EntityId e in SettlementMaterializer.BuildingsOf(world, s.Id))
        {
            Building b = world.Buildings.Get(e);
            if (Construction.LevelOf(sim.Content, b).Defense is { Kind: not "hall" } defense)
            {
                wall = defense.Kind == "wall" ? Math.Max(wall, Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Y - cy))) : wall;
            }
            else
            {
                houses++;
            }
        }

        return (houses, wall);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Req", "FR-WAR-09")]
    public void PeacefulFiguresGoToTheirWorkPlacesByDay(bool human)
    {
        (Simulation sim, SettlementRecord s) = OnTheMap(human ? Human : Orc, 1);
        GameWorld world = sim.World!;
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, s)!;
        SettlementSpots spots = SettlementMaterializer.SpotsOf(sim, world, s);
        Assert.Same(spots, SettlementMaterializer.SpotsOf(sim, world, s));
        Assert.True(spots.Work.Count >= (human ? 6 : 3), $"{spots.Work.Count} work places"); // humans: hall, market, storage, well, field, forge, posts
        List<EntityId> civilians = SettlementMaterializer.CiviliansOf(sim, world, s);
        var atWork = new HashSet<EntityId>();
        var atHome = new HashSet<EntityId>();
        for (int t = 0; t < (6 * template.CivilianWanderTicks) + 200; t++)
        {
            sim.Step();
            Assert.False(sim.Now.IsNight);
            foreach (EntityId c in civilians)
            {
                if (world.Movers.Get(c).IsMoving)
                {
                    continue;
                }

                (int x, int y) = CombatTestWorld.TileOf(sim, c);
                int tile = (y * world.Size) + x;
                if (spots.Work[c.Index % spots.Work.Count].Contains(tile))
                {
                    atWork.Add(c);
                }

                if (spots.Home.Contains(tile))
                {
                    atHome.Add(c);
                }
            }
        }

        output.WriteLine($"{civilians.Count} figures, {spots.Work.Count} work places: {atWork.Count} at work, {atHome.Count} at home");
        Assert.Equal(civilians.Count, atWork.Count);
        Assert.NotEmpty(atHome);
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ThePhaseOfTheDecisionSendsAFigureToWorkKeepsItOrSendsItHomeAndAtNightHome()
    {
        (Simulation sim, SettlementRecord s) = OnTheMap(Human, 1);
        GameWorld world = sim.World!;
        SettlementSpots spots = SettlementMaterializer.SpotsOf(sim, world, s);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        for (int index = 0; index < 12; index++)
        {
            for (long cycle = 0; cycle < 12; cycle++)
            {
                int spot = SettlementMaterializer.NextSpot(grid, world, spots, index, cycle, night: false, gathering: false);
                long round = cycle / 3;
                switch ((cycle + index) % 3)
                {
                    case 0:
                        Assert.Contains(spot, spots.Work[index % spots.Work.Count]);
                        break;
                    case 1:
                        Assert.Equal(-1, spot);
                        break;
                    default:
                        Assert.Contains(spot, (round + index) % 2 == 0 ? spots.Home : spots.Work[index % spots.Work.Count]);
                        break;
                }

                Assert.Contains(SettlementMaterializer.NextSpot(grid, world, spots, index, cycle, night: true, gathering: false), spots.Home);
                Assert.Contains(SettlementMaterializer.NextSpot(grid, world, spots, index, cycle, night: false, gathering: true), spots.Hall);
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "NFR-04")]
    public void PeacefulFiguresWalkTheSameInTwoGamesAndAfterALoad()
    {
        (Simulation a, SettlementRecord s) = OnTheMap(Human, 1);
        (Simulation b, _) = OnTheMap(Human, 1);
        a.Step(150);
        b.Step(150);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(a, new SaveWriteOptions()), a.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Simulation c = loaded.Simulation!;
        a.Step(1200);
        b.Step(1200);
        c.Step(1200);
        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        Assert.Null(a.ComputeHashes().FindFirstMismatch(c.ComputeHashes()));
        Assert.NotEmpty(SettlementMaterializer.CiviliansOf(c, c.World!, s));
    }

    // A game on the shared 512² map with the first settlement of `faction` abroad at `level` (full garrison) on the map.
    private static (Simulation Sim, SettlementRecord Record) OnTheMap(byte faction, int level)
    {
        (Simulation sim, _, _) = PlayerRaidTestWorld.NewGame();
        Territory territory = Construction.GetTerritory(sim)!.Value;
        List<SettlementRecord> list = sim.World!.Factions.SettlementsList;
        int index = list.FindIndex(r => r.Faction == faction && !territory.Contains(r.X, r.Y));
        list[index] = list[index] with { Level = level, Garrison = FactionIds.RaceOf(sim.Content, faction).SettlementLevels[level].Garrison };
        return (sim, PlayerRaidTestWorld.Materialize(sim, list[index]));
    }

    // No tile of the buildings is water or a river.
    private static void AssertDry(Simulation sim, List<EntityId> buildings)
    {
        GameWorld world = sim.World!;
        foreach (EntityId e in buildings)
        {
            Building b = world.Buildings.Get(e);
            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            for (int y = b.Y; y < b.Y + h; y++)
            {
                for (int x = b.X; x < b.X + w; x++)
                {
                    Assert.False(world.Map.Terrain.IsWater(x, y) || world.Map.Terrain.IsRiver(x, y), $"{Construction.DefOf(sim.Content, b).Id} on water at {x},{y}");
                }
            }
        }
    }

    // The wall line is closed: every tile of the layout's walls, gate and towers (turned the way its gate faces, on its
    // center) holds a fortification of the settlement or is no ground a walker could pass (water, a tree, off the map).
    private static void AssertClosed(Simulation sim, SettlementRecord s)
    {
        GameWorld world = sim.World!;
        SettlementTemplateDef template = SettlementMaterializer.TemplateOf(sim.Content, s)!;
        (int cx, int cy) = SettlementMaterializer.CenterOf(sim, world, s);
        EntityId gate = SettlementMaterializer.BuildingsOf(world, s.Id).Single(e => Construction.DefOf(sim.Content, world.Buildings.Get(e)).Id == "gate");
        int turns = SettlementMaterializer.FacingTurns(cx, cy, world.Buildings.Get(gate).X, world.Buildings.Get(gate).Y);
        PassabilityGrid grid = world.PathfinderFor(PathSide.Ai).Grid;
        int checkedTiles = 0;
        foreach (TemplateBuildingDef entry in template.Buildings.Where(b => b.Building is "wall" or "gate" or "tower"))
        {
            BuildingDef def = sim.Content.Buildings.Single(d => d.Id == entry.Building);
            (int w, int h) = Construction.FootprintOf(def, entry.Rotation);
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    (int tx, int ty) = SettlementMaterializer.Turn(entry.Dx + dx, entry.Dy + dy, turns);
                    int x = cx + tx;
                    int y = cy + ty;
                    EntityId occupant = world.Map.Terrain.Contains(x, y) ? world.Tiles.GetOccupant(x, y) : EntityId.None;
                    bool fortified = occupant != EntityId.None && world.Buildings.TryGet(occupant, out Building b) && b.Settlement == s.Id
                        && Construction.LevelOf(sim.Content, b).Defense is { Kind: not "hall" };
                    Assert.True(fortified || !grid.IsPassable(x, y), $"hole in the wall line of {template.Id} at {x},{y}");
                    checkedTiles++;
                }
            }
        }

        Assert.True(checkedTiles > 50);
    }

    // True when building `e` is a wall on the square ring `half` tiles from (cx, cy).
    private static bool IsWallAt(Simulation sim, EntityId e, int cx, int cy, int half)
    {
        Building b = sim.World!.Buildings.Get(e);
        return Construction.DefOf(sim.Content, b).Id == "wall" && Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Y - cy)) == half;
    }

    // A dry tile, at least 60 tiles from the player's center and 40 from every other site, whose 23×23 square around it has
    // lake water (and no river) on its rim but a dry 17×17 core.
    private static (int X, int Y) FindShore(Simulation sim, Territory territory)
    {
        GameWorld world = sim.World!;
        TerrainMap terrain = world.Map.Terrain;
        for (int y = 40; y < world.Size - 40; y += 3)
        {
            for (int x = 40; x < world.Size - 40; x += 3)
            {
                if (Math.Abs(x - territory.CenterX) + Math.Abs(y - territory.CenterY) < 60
                    || world.Factions.Settlements.Any(r => Math.Abs(r.X - x) + Math.Abs(r.Y - y) < 40))
                {
                    continue;
                }

                int water = 0;
                bool ok = true;
                for (int dy = -11; dy <= 11 && ok; dy++)
                {
                    for (int dx = -11; dx <= 11 && ok; dx++)
                    {
                        bool wet = terrain.IsWater(x + dx, y + dy);
                        ok = !terrain.IsRiver(x + dx, y + dy) && world.Tiles.GetEffectiveResource(x + dx, y + dy) == ResourceKind.None
                            && !(wet && Math.Max(Math.Abs(dx), Math.Abs(dy)) <= 8);
                        water += wet ? 1 : 0;
                    }
                }

                if (ok && water >= 6)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("no shore site on the map");
    }

    private static void AssertGrows(int[] values)
    {
        for (int i = 1; i < values.Length; i++)
        {
            Assert.True(values[i] > values[i - 1], string.Join("/", values));
        }
    }

    private static DefId Id(ContentCatalog content, string id) => content.TryGetId(id, out DefId def) ? def : throw new KeyNotFoundException(id);
}
