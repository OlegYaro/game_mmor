using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Buildings;

/// <summary>
/// Wave 1b (SIM-017): a wall may not close the settlement's center off from the land outside its territory; the last piece
/// of a closed ring is refused with <see cref="BuildResult.SealsCenter"/>, a ring with a gate is fine.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class EnclosureTests
{
    // The tiles of a square ring of walls `r` tiles out from the center's footprint (Chebyshev), row by row.
    private static List<(int X, int Y)> Ring(Simulation sim, int r)
    {
        Building center = sim.World!.Buildings.Get(Construction.FindCenter(sim));
        (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, center), center.Rotation);
        var tiles = new List<(int, int)>();
        for (int y = center.Y - r; y < center.Y + h + r; y++)
        {
            for (int x = center.X - r; x < center.X + w + r; x++)
            {
                if (x == center.X - r || x == center.X + w + r - 1 || y == center.Y - r || y == center.Y + h + r - 1)
                {
                    tiles.Add((x, y));
                }
            }
        }

        return tiles;
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    [Trait("Req", "FR-WAR-12")]
    public void TheLastWallOfARingAroundTheCenterIsRefusedAndAGateIsFine()
    {
        Simulation sim = NewGame();
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        List<(int X, int Y)> ring = Ring(sim, 3);
        Assert.All(ring, t => Assert.True(sim.World!.Pathfinder.Grid.IsPassable(t.X, t.Y), $"{t} is not open land"));
        // The gap is in the middle of the bottom edge (a corner gap lets nobody through: no step cuts a corner).
        (int lx, int ly) = ring[^3];
        foreach ((int x, int y) in ring.Where(t => t != (lx, ly)))
        {
            War.SiegeTestWorld.Fort(sim, "wall", x, y);
        }

        Assert.True(Enclosure.SealsCenter(sim, sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "wall")), lx, ly, 1, 1));
        GiveCost(sim, "wall", 1);
        Assert.Equal(BuildResult.SealsCenter, Construction.CheckPlacement(sim, "wall", lx, ly, 0).Reason);
        Assert.Equal(BuildResult.SealsCenter, Order(sim, new PlaceBuildingCommand("wall", lx, ly)).Result);

        // A gate in the gap is fine: it is passable for the settlement.
        Assert.False(Enclosure.SealsCenter(sim, sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "gate")), lx, ly, 1, 1));

        // A wall away from the ring closes nothing; nor does any wall without a center.
        Assert.False(Enclosure.SealsCenter(sim, sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "wall")), lx, ly + 6, 1, 1));
        Assert.False(Enclosure.SealsCenter(new Simulation(1, sim.Content), sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "wall")), lx, ly, 1, 1));

        // A house is no fortification: the check does not look at it.
        Assert.False(Enclosure.SealsCenter(sim, sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "house")), lx, ly, 1, 1));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void TheLastWallOfAPocketAroundTheHeroIsRefusedToo()
    {
        // The bot "spam_wall" walled its own hero into a one-tile pocket (02.11.2026): the hero is checked like the center.
        Simulation sim = NewGame();
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        Position hero = sim.Positions.Get(sim.World!.HeroEntity);
        (int hx, int hy) = (hero.TileX + 8, hero.TileY);
        sim.Enqueue(new MoveHeroCommand(hx, hy));
        for (int i = 0; i < 600 && (sim.Positions.Get(sim.World.HeroEntity).TileX, sim.Positions.Get(sim.World.HeroEntity).TileY) != (hx, hy); i++)
        {
            sim.Step();
        }

        Assert.Equal((hx, hy), (sim.Positions.Get(sim.World.HeroEntity).TileX, sim.Positions.Get(sim.World.HeroEntity).TileY));
        (int X, int Y)[] pocket = [(hx - 1, hy - 1), (hx, hy - 1), (hx + 1, hy - 1), (hx - 1, hy), (hx + 1, hy), (hx - 1, hy + 1), (hx + 1, hy + 1)];
        foreach ((int x, int y) in pocket)
        {
            War.SiegeTestWorld.Fort(sim, "wall", x, y);
        }

        BuildingDef wall = sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "wall"));
        Assert.True(Enclosure.SealsCenter(sim, wall, hx, hy + 1, 1, 1));
        Assert.False(Enclosure.SealsCenter(sim, wall, hx + 3, hy + 3, 1, 1));
    }

    [Fact]
    [Trait("Req", "FR-BUILD-01")]
    public void ARingWiderThanTheSearchCapIsLeftAlone()
    {
        // The data's cap (enclosureRadius) bounds the search: inside a ring wider than it the settlement has land enough.
        ContentCatalog capped = WithConstruction(text => text.Replace("\"enclosureRadius\": 96", "\"enclosureRadius\": 4", StringComparison.Ordinal));
        Simulation sim = NewGame(capped);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Build(sim, "campfire");
        List<(int X, int Y)> ring = Ring(sim, 6);
        Assert.All(ring, t => Assert.True(sim.World!.Pathfinder.Grid.IsPassable(t.X, t.Y), $"{t} is not open land"));
        (int lx, int ly) = ring[^3];
        foreach ((int x, int y) in ring.Where(t => t != (lx, ly)))
        {
            War.SiegeTestWorld.Fort(sim, "wall", x, y);
        }

        Assert.False(Enclosure.SealsCenter(sim, sim.Content.Get<BuildingDef>(Jobs.JobTestWorld.Item(sim, "wall")), lx, ly, 1, 1));
    }

    private static ContentCatalog WithConstruction(Func<string, string> edit)
    {
        InMemoryContentSource source = new();
        foreach (ContentFile file in Core.Tests.Content.TestPaths.LoadDataSource().GetFiles())
        {
            string text = file.Path == "balance/construction.json" ? edit(file.Text) : file.Text;
            Assert.True(file.Path != "balance/construction.json" || text != file.Text);
            source.Add(file.Path, text);
        }

        ContentLoadResult result = ContentCatalog.Load(source);
        return result.Catalog ?? throw new InvalidOperationException(string.Join("\n", result.Errors));
    }
}
