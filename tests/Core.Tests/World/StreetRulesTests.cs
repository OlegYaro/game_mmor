using ArtGen;
using Game.World;

namespace Core.Tests.World;

// Q21 (VIS-16): the street life of a town is placed from the tiles alone (the same town looks the same every time, only free tiles,
// only some houses and fields), a barrow or a cart keeps to its lane and mostly goes straight, never back unless the lane ends, and
// the street atlas is drawn outside data/art/atlas.json, so the content hash does not move.
public sealed class StreetRulesTests
{
    [Fact]
    public void SomeHousesHaveChildrenInFrontOnAFreeTileAndTheSameHouseAlwaysTheSame()
    {
        int with = 0, without = 0;
        for (int i = 0; i < 300; i++)
        {
            (int x, int y) = (i * 7 % 97, i * 13 % 89);
            (int X, int Y)? spot = StreetRules.PlaySpot(x, y, 2, 2, (_, _) => true);
            Assert.Equal(spot, StreetRules.PlaySpot(x, y, 2, 2, (_, _) => true));
            if (spot is not (int sx, int sy))
            {
                without++;
                continue;
            }

            with++;
            Assert.True((sy == y + 2 && sx >= x && sx < x + 2) || (sx == x + 2 && sy >= y && sy < y + 2), $"({sx}, {sy}) is not in front of the house at ({x}, {y})");
            Assert.Null(StreetRules.PlaySpot(x, y, 2, 2, (_, _) => false));
            Assert.Equal((x + 2, y + 1), StreetRules.PlaySpot(x, y, 2, 2, (tx, ty) => tx == x + 2 && ty == y + 1));
        }

        Assert.InRange(with, 60, 140);
        Assert.True(without > with);
        Assert.NotNull(StreetRules.DogSpot(5, 5, 3, 3, (_, _) => true));
        Assert.Null(StreetRules.DogSpot(5, 5, 3, 3, (_, _) => false));
    }

    [Fact]
    public void APenTakesFourFreeTilesBesideItsFieldAndNeverTheFieldItself()
    {
        int pens = 0, pigs = 0;
        for (int i = 0; i < 200; i++)
        {
            (int x, int y) = (20 + (i * 11 % 60), 20 + (i * 17 % 60));
            bool Field(int tx, int ty) => tx >= x && tx < x + 3 && ty >= y && ty < y + 3;
            (int X, int Y, PenKind Kind)? site = StreetRules.PenSite(x, y, 3, 3, (tx, ty) => !Field(tx, ty));
            if (site is not (int px, int py, PenKind kind))
            {
                continue;
            }

            pens++;
            pigs += kind == PenKind.Pig ? 1 : 0;
            foreach ((int tx, int ty) in new[] { (px, py), (px + 1, py), (px, py + 1), (px + 1, py + 1) })
            {
                Assert.False(Field(tx, ty), $"the pen at ({px}, {py}) stands on its field at ({x}, {y})");
                Assert.True(Math.Abs(tx - (x + 1)) <= 3 && Math.Abs(ty - (y + 1)) <= 3, "the pen is not beside its field");
            }

            Assert.Null(StreetRules.PenSite(x, y, 3, 3, (_, _) => false));

            // Only one side free: the pen goes there.
            Assert.Equal((x + 3, y, kind), StreetRules.PenSite(x, y, 3, 3, (tx, ty) => tx >= x + 3 && tx <= x + 4 && ty >= y && ty <= y + 1));
            Assert.InRange(StreetRules.HerdOf(px, py), 2, 3);
        }

        Assert.InRange(pens, 60, 140);
        Assert.InRange(pigs, 1, pens - 1);
    }

    [Fact]
    public void AVehicleKeepsToItsLaneMostlyStraightAndTurnsBackOnlyAtTheEnd()
    {
        // A road along y = 5 from x 0 to 20, crossed by one along x = 10.
        static bool Lane(int x, int y) => (y == 5 && x is >= 0 and <= 20) || (x == 10 && y is >= 0 and <= 12);
        int straight = 0, turned = 0;
        for (uint roll = 0; roll < 400; roll++)
        {
            (int X, int Y)? next = StreetRules.NextLane(10, 5, 9, 5, Lane, roll * 2654435761u);
            Assert.NotNull(next);
            Assert.NotEqual((9, 5), next);
            Assert.True(Lane(next.Value.X, next.Value.Y));
            if (next == (11, 5))
            {
                straight++;
            }
            else
            {
                turned++;
            }

            Assert.Equal((5, 5), StreetRules.NextLane(4, 5, 3, 5, Lane, roll));
        }

        Assert.True(straight > turned * 2, $"{straight} straight, {turned} turned");
        Assert.True(turned > 0);
        Assert.Equal((19, 5), StreetRules.NextLane(20, 5, 19, 5, Lane, 7));
        Assert.Null(StreetRules.NextLane(50, 50, 50, 50, Lane, 7));
        Assert.True(StreetRules.NextLane(3, 5, 3, 5, Lane, 7) is (2, 5) or (4, 5));
    }

    [Fact]
    public void ACartCreaksNowAndThenAndItsHorseSnortsMoreRarely()
    {
        // Q23 (VIS-36): on a new tile a cart creaks about once in three, its horse snorts about once in seven, mostly it is quiet.
        int creaks = 0, snorts = 0, quiet = 0;
        for (uint roll = 0; roll < 2100; roll++)
        {
            switch (StreetRules.CartSound(roll * 2654435761u))
            {
                case StreetRules.CartCreakSound: creaks++; break;
                case StreetRules.HorseSnortSound: snorts++; break;
                case null: quiet++; break;
                default: Assert.Fail("an unknown sound"); break;
            }
        }

        Assert.InRange(snorts, 200, 400);
        Assert.InRange(creaks, 500, 800);
        Assert.True(quiet > creaks + snorts, $"{quiet} quiet, {creaks} creaks, {snorts} snorts");
        Assert.Equal(StreetRules.HorseSnortSound, StreetRules.CartSound(0));
    }

    [Fact]
    public void TheStreetAtlasHoldsEveryCellInsideItsSizeAndStaysOutOfTheContentTable()
    {
        Canvas atlas = StreetArt.Atlas();
        Assert.Equal((StreetAtlasLayout.Width, StreetAtlasLayout.Height), (atlas.Width, atlas.Height));
        var used = new HashSet<(int, int)>();
        foreach (StreetCell cell in StreetAtlasLayout.Cells)
        {
            Assert.True(cell.X + (cell.Width * cell.Frames) <= StreetAtlasLayout.Width && cell.Y + cell.Height <= StreetAtlasLayout.Height, cell.Id);
            Assert.InRange(cell.OriginX, 0, cell.Width - 1);
            Assert.InRange(cell.OriginY, 0, cell.Height - 1);
            for (int f = 0; f < cell.Frames; f++)
            {
                Canvas frame = StreetArt.Draw(cell.Id, f);
                Assert.Equal((cell.Width, cell.Height), (frame.Width, frame.Height));
                Assert.True(Enumerable.Range(0, frame.Width * frame.Height).Any(i => frame.IsSet(i % frame.Width, i / frame.Width)), $"{cell.Id} frame {f} is empty");
            }

            for (int y = cell.Y; y < cell.Y + cell.Height; y += 4)
            {
                for (int x = cell.X; x < cell.X + (cell.Width * cell.Frames); x += 4)
                {
                    Assert.True(used.Add((x, y)), $"{cell.Id} overlaps another cell at ({x}, {y})");
                }
            }
        }

        foreach (string id in new[] { StreetAtlasLayout.DogTrot, StreetAtlasLayout.DogSit, StreetAtlasLayout.DogBark, StreetAtlasLayout.Pig, StreetAtlasLayout.PenBack, StreetAtlasLayout.PenFront })
        {
            Assert.True(StreetAtlasLayout.Has(id), id);
        }

        Assert.All(Enumerable.Range(0, StreetAtlasLayout.ChildVariants), v => Assert.True(StreetAtlasLayout.Has(StreetAtlasLayout.ChildRun + v) && StreetAtlasLayout.Has(StreetAtlasLayout.ChildIdle + v)));
        Assert.All(Enumerable.Range(0, StreetAtlasLayout.CartVariants), v => Assert.True(StreetAtlasLayout.Has(StreetAtlasLayout.Cart + v)));
        Assert.All(Enumerable.Range(0, StreetAtlasLayout.BarrowVariants), v => Assert.True(StreetAtlasLayout.Has(StreetAtlasLayout.Barrow + v)));
        Assert.All(Enumerable.Range(0, StreetAtlasLayout.SheepVariants), v => Assert.True(StreetAtlasLayout.Has(StreetAtlasLayout.Sheep + v)));
        Assert.Throws<KeyNotFoundException>(() => StreetAtlasLayout.Cell("no_such_cell"));

        // Not a cell of the content table: the street changes no content hash.
        ArtOutput art = ArtGenerator.Generate();
        Assert.DoesNotContain(art.Cells, c => StreetAtlasLayout.Has(c.Id));
        Assert.DoesNotContain(StreetAtlasLayout.AtlasId, art.AtlasJson, StringComparison.Ordinal);
    }
}
