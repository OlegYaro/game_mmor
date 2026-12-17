using ArtGen;

namespace Core.Tests.Art;

// VIS-01: the places to visit carry no Latin word (CHEST, RUINS, SITE...) on the map; a gold ring on the ground marks them as a goal.
public sealed class PlaceMarkTests
{
    private static readonly string[] _places =
        ["poi_chest", "poi_ruins", "poi_lair", "poi_lair_old_mine", "poi_lair_quarry", "poi_lair_grove", "poi_lair_farmstead", "poi_lair_taken", "settlement_site"];

    // The old label: white glyphs on a black box across the cell's middle rows (BitmapFont.DrawLabel at y 17).
    private static readonly Rgba _labelWhite = new(250, 250, 250);

    [Fact]
    public void APlaceToVisitHasTheGoldRingAndNoLabel()
    {
        foreach (string id in _places)
        {
            Canvas c = ObjectArt.Draw(id);

            // The ring's corners left, right and under the lifted icon are gold or its black edge.
            Assert.True(c.IsSet(7, 19) && c.IsSet(25, 19) && c.IsSet(16, 24), id);
            int white = 0;
            for (int y = 14; y < 24; y++)
            {
                for (int x = 0; x < c.Width; x++)
                {
                    if (c.Get(x, y) == _labelWhite)
                    {
                        white++;
                    }
                }
            }

            Assert.True(white < 6, $"{id}: {white} label-white pixels in the label rows");
        }
    }

    [Fact]
    public void APlunderedPlaceHasNoRing()
    {
        foreach (string id in new[] { "poi_chest_open", "poi_ruins_open" })
        {
            Canvas c = ObjectArt.Draw(id);
            // It stands on the ground (base near y 22), nothing lies under it where the ring's bottom corner would be.
            Assert.False(c.IsSet(16, 24), id);
        }
    }
}
