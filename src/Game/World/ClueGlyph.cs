using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>
/// The mark of a clue card of the board (step 3b wave 3б.5, A2-04): a round plate with a drawn sign — an arrow along the clue's direction (as
/// the map shows it, isometric), a ruler, a leaf, a shield, a ring or a flag (<see cref="SearchGlyph"/>). Drawn, so it needs no atlas piece.
/// </summary>
public partial class ClueGlyph : Control
{
    private SearchGlyph _glyph;
    private Vector2 _arrow = Vector2.Up;

    /// <summary>A mark without a sign yet.</summary>
    public ClueGlyph()
    {
        CustomMinimumSize = new Vector2(Tok.IconM + Tok.SpaceXs, Tok.IconM + Tok.SpaceXs);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkBegin;
    }

    /// <summary>The sign drawn now.</summary>
    public SearchGlyph Glyph => _glyph;

    /// <summary>The direction an arrow points at on the screen (unit length), or up when the clue has none.</summary>
    public Vector2 Arrow => _arrow;

    /// <summary>Draws <paramref name="glyph"/>; an arrow points along the tile step (<paramref name="x"/>, <paramref name="y"/>) as the isometric map shows it.</summary>
    public void Set(SearchGlyph glyph, int x, int y)
    {
        _glyph = glyph;
        _arrow = ScreenArrow(x, y);
        QueueRedraw();
    }

    /// <summary>The unit vector on the isometric screen of the tile step (<paramref name="x"/>, <paramref name="y"/>); up for no step.</summary>
    public static Vector2 ScreenArrow(int x, int y)
    {
        (float sx, float sy) = SearchText.ScreenStep(x, y);
        return new Vector2(sx, sy);
    }

    public override void _Draw()
    {
        Vector2 c = Size / 2;
        float r = (Math.Min(Size.X, Size.Y) / 2) - 1;
        DrawCircle(c, r, Tok.SurfaceRaised);
        DrawArc(c, r, 0, Mathf.Tau, 28, Tok.LineStrong, 1.5f);
        float u = r * 0.62f;
        switch (_glyph)
        {
            case SearchGlyph.Compass:
                Vector2 tip = c + (_arrow * u);
                Vector2 tail = c - (_arrow * u);
                Vector2 side = new Vector2(-_arrow.Y, _arrow.X) * (u * 0.5f);
                DrawLine(tail, tip, Tok.AccentGoldLight, 2.5f);
                DrawLine(tip, tip - (_arrow * (u * 0.7f)) + side, Tok.AccentGoldLight, 2.5f);
                DrawLine(tip, tip - (_arrow * (u * 0.7f)) - side, Tok.AccentGoldLight, 2.5f);
                break;
            case SearchGlyph.Distance:
                DrawLine(c + new Vector2(-u, 0), c + new Vector2(u, 0), Tok.AccentGoldLight, 2f);
                for (int i = -2; i <= 2; i++)
                {
                    float tick = Math.Abs(i) == 2 ? u * 0.6f : u * 0.35f;
                    DrawLine(c + new Vector2(i * u / 2, -tick), c + new Vector2(i * u / 2, tick), Tok.AccentGoldLight, 1.5f);
                }

                break;
            case SearchGlyph.Biome:
                DrawColoredPolygon([c + new Vector2(0, -u), c + new Vector2(u * 0.8f, 0), c + new Vector2(0, u), c + new Vector2(-u * 0.8f, 0)], Tok.StateGood);
                DrawLine(c + new Vector2(0, u), c + new Vector2(0, -u * 0.5f), Tok.SurfaceRaised, 1.2f);
                break;
            case SearchGlyph.Brand:
                DrawColoredPolygon([c + new Vector2(-u * 0.8f, -u), c + new Vector2(u * 0.8f, -u), c + new Vector2(u * 0.8f, u * 0.1f), c + new Vector2(0, u), c + new Vector2(-u * 0.8f, u * 0.1f)],
                    Tok.AccentGold);
                break;
            case SearchGlyph.Empty:
                DrawArc(c, u * 0.8f, 0, Mathf.Tau, 20, Tok.TextMuted, 2f);
                DrawLine(c + new Vector2(-u * 0.5f, u * 0.5f), c + new Vector2(u * 0.5f, -u * 0.5f), Tok.TextMuted, 2f);
                break;
            default:
                DrawLine(c + new Vector2(-u * 0.6f, u), c + new Vector2(-u * 0.6f, -u), Tok.TextMain, 2f);
                DrawColoredPolygon([c + new Vector2(-u * 0.6f, -u), c + new Vector2(u, -u * 0.45f), c + new Vector2(-u * 0.6f, u * 0.1f)], Tok.StateBad);
                break;
        }
    }
}
