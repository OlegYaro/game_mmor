using ArtGen;
using Core.Tests.Content;
using Game.Ui;

namespace Core.Tests.Art;

/// <summary>
/// The interface atlas (ADR 0019): ArtGen draws it the same way every time and the committed PNG is that drawing; the pieces
/// are unique, inside the atlas, apart, drawn, and a frame's 9-slice margins leave a middle to stretch.
/// </summary>
public sealed class UiAtlasTests
{
    [Fact]
    public void TheCommittedAtlasIsWhatArtGenDraws()
    {
        byte[] drawn = UiArt.Png();

        Assert.Equal(drawn, UiArt.Png());
        Assert.Equal(drawn, File.ReadAllBytes(Path.Combine(TestPaths.Root, UiArt.AtlasPath)));
    }

    [Fact]
    public void PiecesAreUniqueApartDrawnAndStretchable()
    {
        IReadOnlyList<UiPiece> pieces = UiAtlasLayout.Pieces;
        Canvas atlas = UiArt.Generate();

        Assert.Equal(pieces.Count, pieces.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal((UiAtlasLayout.Width, UiAtlasLayout.Height), (atlas.Width, atlas.Height));
        foreach (UiPiece p in pieces)
        {
            Assert.True(p.X >= 0 && p.Y >= 0 && p.X + p.Width <= UiAtlasLayout.Width && p.Y + p.Height <= UiAtlasLayout.Height, p.Id);
            Assert.True(p.Left + p.Right < p.Width && p.Top + p.Bottom < p.Height, $"{p.Id}: the margins leave no middle");
            Assert.All(pieces.Where(o => o.Id != p.Id), o => Assert.False(
                p.X < o.X + o.Width && o.X < p.X + p.Width && p.Y < o.Y + o.Height && o.Y < p.Y + p.Height, $"{p.Id} overlaps {o.Id}"));
            int drawn = 0;
            for (int y = p.Y; y < p.Y + p.Height; y++)
            {
                for (int x = p.X; x < p.X + p.Width; x++)
                {
                    drawn += atlas.Get(x, y).A > 0 ? 1 : 0;
                }
            }

            Assert.True(drawn > p.Width * p.Height / 8, $"{p.Id} is nearly empty ({drawn} pixels)");
        }

        Assert.Throws<KeyNotFoundException>(() => UiAtlasLayout.Get("no_such_piece"));
    }
}
