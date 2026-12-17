using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Geometry;
using Core.Jobs;
using Core.Siege;
using Core.Sim;
using Core.Tests.Sim;
using Game.World;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.World;

// Q19 (UX-27): the minimap as a desk — the marks of the player's fighters, of the enemies it sees and of its problems.
public sealed class MinimapMarksTests
{
    [Fact]
    public void OwnFightersAndTheHeroAreMarkedEnemiesOnlyWhereTheFogShowsThem()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        int size = world.Size;
        (int x, int y) = FlatArea(sim, 12, 4, level: false);
        EntityId own = Dummy(sim, x, y);

        // An orc in the dark corner of the map is not shown, whatever the war.
        (int fx, int fy) = PassableNear(sim, 2, 2);
        Assert.NotEqual(FogState.Visible, world.Fog.GetState(fx, fy));
        Spawn(sim, "orc_warrior", Orc, fx, fy);

        var marks = new List<MinimapMark>();
        MinimapMarks.Collect(sim, marks);
        Assert.Contains(new MinimapMark(Tile(sim, x, y), MinimapMarkKind.Own), marks);
        (int hx, int hy) = TileOf(sim, world.HeroEntity);
        Assert.Contains(new MinimapMark(Tile(sim, hx, hy), MinimapMarkKind.Hero), marks);
        Assert.DoesNotContain(new MinimapMark(Tile(sim, fx, fy), MinimapMarkKind.Enemy), marks);
        Assert.DoesNotContain(marks, m => m.Kind == MinimapMarkKind.Own && m.Tile == Tile(sim, hx, hy));

        // An orc in sight is an enemy exactly when the orcs are at war with the player.
        Spawn(sim, "orc_warrior", Orc, x + 8, y);
        Assert.Equal(FogState.Visible, world.Fog.GetState(x + 8, y));
        MinimapMarks.Collect(sim, marks);
        bool war = FactionRules.IsHostile(sim, FactionIds.Player, Orc);
        Assert.Equal(war, marks.Contains(new MinimapMark(Tile(sim, x + 8, y), MinimapMarkKind.Enemy)));
        Assert.All(marks, m => Assert.InRange(m.Tile, 0, (size * size) - 1));
        Assert.True(world.Combatants.Has(own));
    }

    [Fact]
    public void ABrokenWallIsABreachAndEveryBadgedBuildingAProblem()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 6, 4);
        EntityId wall = Fort(sim, "wall", x + 1, y + 1);
        var marks = new List<MinimapMark>();
        MinimapMarks.Collect(sim, marks);
        Assert.DoesNotContain(new MinimapMark(Tile(sim, x + 1, y + 1), MinimapMarkKind.Breach), marks);

        world.Durabilities.Get(wall) = world.Durabilities.Get(wall) with { Hp = 0 };
        MinimapMarks.Collect(sim, marks);
        Assert.Contains(new MinimapMark(Tile(sim, x + 1, y + 1), MinimapMarkKind.Breach), marks);

        // The problems are exactly the player's buildings whose badge is up, at their tile.
        var expected = new HashSet<int>();
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = world.Buildings.Values[i];
            bool broken = world.Durabilities.TryGet(buildings[i], out Durability d) && d.Hp <= 0 && b.State == BuildingState.Active;
            if (!broken && b.Settlement == Building.PlayerSettlement && BuildingBadges.StateOf(BuildingStatuses.Of(sim, buildings[i])) is not null)
            {
                expected.Add(Tile(sim, b.X, b.Y));
            }
        }

        Assert.Equal(expected, marks.Where(m => m.Kind == MinimapMarkKind.Problem).Select(m => m.Tile).ToHashSet());
    }

    [Fact]
    public void AClickOnTheMinimapFindsItsTileAndNothingOffTheMap()
    {
        const int Size = 64;
        foreach ((int x, int y) in new[] { (0, 0), (5, 7), (63, 63), (63, 0), (0, 63) })
        {
            (int px, int py) = IsoProjection.TileCenter(x, y);
            Assert.Equal((x, y), MinimapMarks.TileAt(px, py, Size));
        }

        (int ox, int oy) = IsoProjection.TileCenter(-3, 10);
        Assert.Null(MinimapMarks.TileAt(ox, oy, Size));
        (int fx, int fy) = IsoProjection.TileCenter(10, Size + 2);
        Assert.Null(MinimapMarks.TileAt(fx, fy, Size));
    }

    [Fact]
    public void AWorldWithoutAMapHasNoMarks()
    {
        var marks = new List<MinimapMark> { new(3, MinimapMarkKind.Own) };
        Assert.Equal(0, MinimapMarks.Collect(new Simulation(1, SimTestData.Real), marks));
        Assert.Empty(marks);
    }
}
