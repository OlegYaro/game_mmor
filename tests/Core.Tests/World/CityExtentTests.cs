using Core.Buildings;
using Core.Geometry;
using Core.Sim;
using Core.Tests.Content;
using Core.Tests.Sim.Strategies;
using Game.World;

namespace Core.Tests.World;

/// <summary>
/// Whether the widest zoom step needs an overview step below it (iteration 2, И8, question 1 of docs/iteration2/06_plan.md:
/// «0,25, если город не влезает»): the <c>design</c> bot plays 60 days on the 1024² and 2048² maps (the fortress era comes
/// by then, docs/iteration2/baseline.md §3), and the built-up part of its settlement — every building's diamond with the
/// tallest art above it — must fit the screen at the widest step of <c>data/ui/camera.json</c> on the 1920×1080 logical viewport
/// with the top bar and the bottom strip of the HUD taken off. Category <c>Simulation</c>:
/// <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class CityExtentTests(ITestOutputHelper output)
{
    // The logical viewport (project.godot: 1920×1080, canvas_items/expand never shows less) and the HUD rows over the map.
    private const float ViewWidth = 1920f;
    private const float ViewHeight = 1080f;
    private const float HudRows = 160f;

    // The tallest building art stands about this far above its footprint's top (town hall, keep, towers).
    private const int ArtRise = 160;

    private static readonly (ulong Seed, int Size)[] _games = [(1001, 1024), (2002, 1024), (1001, 2048), (3003, 2048)];

    [Fact]
    [Trait("Category", "Simulation")]
    [Trait("Req", "FR-UI-05")]
    public void TheBuiltUpTownFitsTheWidestStep()
    {
        CameraFile camera = CameraFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, CameraFile.Folder, CameraFile.FileName)));
        float widest = camera.Steps[0];
        float fitWidth = ViewWidth / widest;
        float fitHeight = (ViewHeight - HudRows) / widest;
        StrategyEntry design = StrategyCatalog.All.Single(e => e.Name == "design");
        var extents = new (float Width, float Height, int Buildings, string Era)[_games.Length];
        Parallel.For(0, _games.Length, i =>
        {
            Simulation? played = null;
            StrategyRunner.Run(design, _games[i].Seed, _games[i].Size, Difficulty.Normal, 60, bot => played = bot.Sim);
            extents[i] = Extent(played!);
        });

        for (int i = 0; i < _games.Length; i++)
        {
            (float width, float height, int buildings, string era) = extents[i];
            output.WriteLine($"seed {_games[i].Seed}, {_games[i].Size}²: {buildings} buildings, era {era}, built-up part {width:F0}×{height:F0} world px, the widest step {widest} shows {fitWidth:F0}×{fitHeight:F0}");
            Assert.True(buildings > 0, "the bot built nothing");
            Assert.True(width <= fitWidth && height <= fitHeight, $"seed {_games[i].Seed}: the town ({width:F0}×{height:F0}) does not fit {fitWidth:F0}×{fitHeight:F0}; an overview step is needed");
        }
    }

    // The world-pixel bounding box of the player's buildings: each footprint's diamond, its art rising above the top corner.
    private static (float Width, float Height, int Buildings, string Era) Extent(Simulation sim)
    {
        GameWorld world = sim.World!;
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;
        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            if (building.Settlement != Building.PlayerSettlement)
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
            (int topX, int topY) = IsoProjection.TileCenter(building.X, building.Y);
            (int rightX, _) = IsoProjection.TileCenter(building.X + width - 1, building.Y);
            (int leftX, _) = IsoProjection.TileCenter(building.X, building.Y + height - 1);
            (_, int bottomY) = IsoProjection.TileCenter(building.X + width - 1, building.Y + height - 1);
            minX = Math.Min(minX, leftX - IsoProjection.HalfWidth);
            maxX = Math.Max(maxX, rightX + IsoProjection.HalfWidth);
            minY = Math.Min(minY, topY - IsoProjection.HalfHeight - ArtRise);
            maxY = Math.Max(maxY, bottomY + IsoProjection.HalfHeight);
            count++;
        }

        string era = world.ReachedEra.IsValid ? sim.Content.Get(world.ReachedEra).Id : "-";
        return count == 0 ? (0, 0, 0, era) : (maxX - minX, maxY - minY, count, era);
    }
}
