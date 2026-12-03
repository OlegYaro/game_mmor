using ArtGen;
using Game.Ui;

namespace Core.Tests.Art;

/// <summary>
/// The interface atlases (ADR 0019, UI v2 wave 1): one per interface style, ArtGen draws each the same way every time and the
/// committed PNG is that drawing; the pieces are unique, inside the atlas, apart, drawn in every style, and a frame's 9-slice
/// margins leave a middle to stretch; the styles really differ in their frames and share their pictures.
/// </summary>
public sealed class UiAtlasTests
{
    public static TheoryData<string> Styles() => [.. UiAtlasLayout.Styles];

    [Theory]
    [MemberData(nameof(Styles))]
    public void TheCommittedAtlasIsWhatArtGenDraws(string style)
    {
        byte[] drawn = UiArt.Png(style);

        Assert.Equal(drawn, UiArt.Png(style));
        PngContent.AssertCommittedMatches(UiArt.AtlasPath(style), drawn);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void PiecesAreUniqueApartDrawnAndStretchable(string style)
    {
        IReadOnlyList<UiPiece> pieces = UiAtlasLayout.Pieces;
        Canvas atlas = UiArt.Generate(style);

        Assert.Equal(pieces.Count, pieces.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal((UiAtlasLayout.Width, UiAtlasLayout.Height), (atlas.Width, atlas.Height));
        foreach (UiPiece p in pieces)
        {
            Assert.True(p.X >= 0 && p.Y >= 0 && p.X + p.Width <= UiAtlasLayout.Width && p.Y + p.Height <= UiAtlasLayout.Height, p.Id);
            Assert.True(p.Left + p.Right < p.Width && p.Top + p.Bottom < p.Height, $"{p.Id}: the margins leave no middle");
            Assert.All(pieces.Where(o => o.Id != p.Id), o => Assert.False(
                p.X < o.X + o.Width && o.X < p.X + p.Width && p.Y < o.Y + o.Height && o.Y < p.Y + p.Height, $"{p.Id} overlaps {o.Id}"));
            Assert.True(Drawn(atlas, p) > p.Width * p.Height / 8, $"{style}: {p.Id} is nearly empty ({Drawn(atlas, p)} pixels)");
        }

        Assert.Throws<KeyNotFoundException>(() => UiAtlasLayout.Get("no_such_piece"));
    }

    [Fact]
    public void TheStylesDifferInTheirFramesAndShareTheirPictures()
    {
        Canvas crystal = UiArt.Generate("crystal");
        Canvas parchment = UiArt.Generate("parchment");
        foreach (UiPiece p in UiAtlasLayout.Pieces)
        {
            bool same = Same(crystal, parchment, p);
            bool styled = p.Fine || p.Id.StartsWith("cursor_", StringComparison.Ordinal);
            Assert.True(styled ? !same : same, $"{p.Id}: {(styled ? "the styles draw it alike" : "a picture differs between the styles")}");
        }
    }

    private static int Drawn(Canvas atlas, UiPiece p)
    {
        int drawn = 0;
        for (int y = p.Y; y < p.Y + p.Height; y++)
        {
            for (int x = p.X; x < p.X + p.Width; x++)
            {
                drawn += atlas.Get(x, y).A > 0 ? 1 : 0;
            }
        }

        return drawn;
    }

    private static bool Same(Canvas a, Canvas b, UiPiece p)
    {
        for (int y = p.Y; y < p.Y + p.Height; y++)
        {
            for (int x = p.X; x < p.X + p.Width; x++)
            {
                if (a.Get(x, y) != b.Get(x, y))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
