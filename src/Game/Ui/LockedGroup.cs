using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The folded group of the buildings that are not open yet at the end of the build shelf's row (UI v2 wave 6, CONTROLS §4.5 A, mockup
/// 03_build): a lock and «Откроется: Ратуша ур. 2», their names in a muted line, their dark silhouettes and «3 здания · развернуть ›». A
/// click unfolds the locked tiles behind it (and folds them back). Drawn in code from the active style's tokens on a dashed well.
/// </summary>
public partial class LockedGroup : Button
{
    private readonly List<Texture2D?> _shapes = [];
    private string _names = string.Empty;
    private string _line = string.Empty;
    private bool _open;

    /// <summary>A folded group.</summary>
    public LockedGroup()
    {
        FocusMode = FocusModeEnum.None;
        Flat = true;
        ThemeTypeVariation = UiTheme.GhostButton;
        TextureFilter = TextureFilterEnum.Nearest;
        CustomMinimumSize = new Vector2(BuildingCard.TileWidth + Tok.IconXl + Tok.SpaceS, BuildingCard.TileHeight);
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += QueueRedraw;
        MouseExited += QueueRedraw;
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>The title as shown («Откроется: Ратуша ур. 2»).</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>The fold line as shown («3 здания · развернуть ›»).</summary>
    public string Line => _line;

    /// <summary>Fills the group: its title, the names, the fold line, the silhouettes and whether the tiles behind it show.</summary>
    public void Set(string title, string names, string line, IReadOnlyList<Texture2D?> shapes, bool open)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        if (Title == title && _names == names && _line == line && _open == open && _shapes.SequenceEqual(shapes))
        {
            return;
        }

        (Title, _names, _line, _open) = (title, names, line, open);
        _shapes.Clear();
        _shapes.AddRange(shapes);
        TooltipText = names;
        QueueRedraw();
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override void _Draw()
    {
        bool parchment = UiTheme.Style == UiStyleId.Parchment;
        var box = new Rect2(Vector2.Zero, Size);
        float radius = parchment ? 6 : 3;
        HudDraw.Round(this, box, Tok.SurfaceInset, radius);
        DrawDashedBox(box.Grow(-1), IsHovered() ? Tok.AccentGold : Tok.LineStrong);

        // The silhouettes: the buildings' art as dark shapes along the bottom.
        float x = Tok.SpaceS;
        float shapeHeight = Tok.IconL;
        foreach (Texture2D? shape in _shapes.Take(3))
        {
            if (shape is null)
            {
                continue;
            }

            Vector2 size = shape.GetSize();
            float scale = Math.Min(Tok.IconXl / size.X, shapeHeight / size.Y);
            Vector2 shown = (size * scale).Round();
            DrawTextureRect(shape, new Rect2(new Vector2(x, box.End.Y - shown.Y - Tok.SpaceXs), shown), false, Tok.TextMain with { A = parchment ? 0.22f : 0.35f });
            x += shown.X * 0.7f;
        }

        Font? strong = UiTheme.FontOf(Tok.Strong);
        Font? small = UiTheme.FontOf(Tok.Caption);
        float left = Tok.SpaceS;
        float middle = Tok.SpaceS + (Tok.Strong.Size / 2f);
        if (BuildIcons.State("lock") is { } lockIcon)
        {
            DrawTextureRect(lockIcon, new Rect2(left, middle - (Tok.IconS / 2f), Tok.IconS, Tok.IconS), false);
        }

        float textLeft = left + Tok.IconS + Tok.SpaceXs;
        float width = box.Size.X - textLeft - Tok.SpaceS;
        HudDraw.Text(this, strong, Tok.Strong.Size, Cut(strong, Tok.Strong.Size, Title, width), textLeft, middle, Tok.TextMain);
        float namesMiddle = middle + Tok.Strong.Size + Tok.SpaceXs;
        HudDraw.Text(this, small, Tok.Caption.Size, Cut(small, Tok.Caption.Size, _names, box.Size.X - (2 * Tok.SpaceS)), left, namesMiddle, Tok.TextMuted);
        float lineMiddle = namesMiddle + Tok.Caption.Size + Tok.SpaceXs;
        HudDraw.Text(this, small, Tok.Caption.Size, _line, left, lineMiddle, IsHovered() ? Tok.AccentGold : Tok.TextMuted);
    }

    // A one-pixel dashed outline (the mockup's «coming later» well).
    private void DrawDashedBox(Rect2 box, Color color)
    {
        Vector2[] corners = [box.Position, new Vector2(box.End.X, box.Position.Y), box.End, new Vector2(box.Position.X, box.End.Y), box.Position];
        for (int i = 0; i < 4; i++)
        {
            DrawDashedLine(corners[i], corners[i + 1], color, 1f, Tok.SpaceXs, true);
        }
    }

    private static string Cut(Font? font, int size, string text, float width)
    {
        if (font is null || HudDraw.Width(font, size, text) <= width)
        {
            return text;
        }

        for (int n = text.Length - 1; n > 1; n--)
        {
            string cut = text[..n].TrimEnd() + "…";
            if (HudDraw.Width(font, size, cut) <= width)
            {
                return cut;
            }
        }

        return text;
    }
}
