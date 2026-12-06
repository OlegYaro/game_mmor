using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Menu;

/// <summary>
/// The picture on a card of «Меню стройки» (UI v2 wave 7): the shelf at the bottom (seven category icons over a row of tiles) or the
/// ring at the cursor (the seven categories as medallions round the pointer), drawn with the HUD's tokens and the atlas's icons.
/// </summary>
public partial class BuildMenuPreview : Control
{
    private static readonly string[] _categories = ["cat_housing", "cat_food", "cat_mining", "cat_crafts", "cat_military", "cat_defense", "cat_other"];
    private static readonly string[] _tiles = ["state_home", "item_wheat", "bld_mill", "item_bread"];
    private readonly BuildMenuMode _mode;

    /// <summary>A picture of <paramref name="mode"/>, <c>menu.previewWidth</c> × <c>menu.previewShort</c>.</summary>
    public BuildMenuPreview(BuildMenuMode mode)
    {
        _mode = mode;
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Tok.Menu.PreviewWidth, Tok.Menu.PreviewShort);
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public BuildMenuPreview()
        : this(BuildMenuMode.Shelf)
    {
    }

    public override void _Draw()
    {
        var all = new Rect2(Vector2.Zero, Size);
        float u = Size.Y / Tok.Menu.PreviewShort * Tok.SpaceXs;
        MenuArt.Map(this, all, u);
        int icon = Tok.IconS;
        if (_mode == BuildMenuMode.Shelf)
        {
            var shelf = new Rect2(u * 4, Size.Y - (u * 22), Size.X - (u * 8), u * 22);
            HudDraw.Gradient(this, shelf, HudDraw.Hud.Bg, HudDraw.Hud.BgEnd, u / 2);
            HudDraw.Ring(this, shelf, HudDraw.Hud.Edge, u / 2);
            for (int i = 0; i < _categories.Length; i++)
            {
                var cell = new Rect2(shelf.Position.X + (u * 2) + (i * (icon + u * 2)), shelf.Position.Y + u, icon + u, icon + u);
                if (i == 1)
                {
                    HudDraw.Round(this, cell, HudDraw.Hud.AccentTint, u / 2);
                    HudDraw.Ring(this, cell, HudDraw.Hud.Accent, u / 2);
                }

                IconAtlas.Draw(this, _categories[i], new Rect2(cell.Position + new Vector2(u / 2, u / 2), new Vector2(icon, icon)), Colors.White);
            }

            float tile = (shelf.Size.X - (u * 4) - (u * 3 * 2)) / _tiles.Length;
            for (int i = 0; i < _tiles.Length; i++)
            {
                var box = new Rect2(shelf.Position.X + (u * 2) + (i * (tile + (u * 2))), shelf.Position.Y + (u * 7), tile, u * 13);
                if (i == 2)
                {
                    box.Position -= new Vector2(0, u);
                }

                HudDraw.Round(this, box, HudDraw.Hud.Button, u / 2);
                HudDraw.Ring(this, box, i == 2 ? HudDraw.Hud.Accent : HudDraw.Hud.LineStrong, u / 2);
                IconAtlas.Draw(this, _tiles[i], new Rect2(box.GetCenter() - new Vector2(icon, icon + u * 2), new Vector2(icon * 2, icon * 2)), Colors.White);
                HudDraw.Round(this, new Rect2(box.Position.X + (u * 2), box.End.Y - (u * 2.5f), box.Size.X - (u * 4), u), HudDraw.Hud.Muted, u / 2);
            }
        }
        else
        {
            Vector2 centre = new(Size.X / 2, Size.Y / 2);
            float radius = Size.Y / 2 - (u * 5);
            HudDraw.Round(this, new Rect2(centre - new Vector2(u * 2, u * 2), new Vector2(u * 4, u * 4)), HudDraw.Hud.Accent, u * 2);
            for (int i = 0; i < _categories.Length; i++)
            {
                float angle = (-Mathf.Pi / 2) + (i * Mathf.Tau / _categories.Length);
                Vector2 at = centre + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius);
                float half = (icon / 2f) + u;
                var medal = new Rect2(at - new Vector2(half, half), new Vector2(half * 2, half * 2));
                HudDraw.Round(this, medal.Grow(1), HudDraw.Hud.Edge, half + 1);
                HudDraw.Round(this, medal, i == 1 ? HudDraw.Hud.AccentTint.Lerp(HudDraw.Hud.Bg, 0.3f) : HudDraw.Hud.Bg, half);
                IconAtlas.Draw(this, _categories[i], new Rect2(at - new Vector2(icon / 2f, icon / 2f), new Vector2(icon, icon)), Colors.White);
            }
        }

        HudDraw.Ring(this, all, Tok.LineDark with { A = 0.6f }, Tok.SpaceXs - 1);
    }
}

/// <summary>The ground under the previews: the map's grass in two tones with a few darker tufts.</summary>
internal static class MenuArt
{
    public static void Map(CanvasItem item, Rect2 box, float u)
    {
        Color grass = Tok.Of(Tok.Scene.Leaf);
        HudDraw.Gradient(item, box, grass.Darkened(0.2f), grass.Darkened(0.45f), Tok.SpaceXs - 1);
        for (int i = 0; i < 24; i++)
        {
            // A fixed scatter (the same picture every frame): the R2 low-discrepancy sequence.
            float x = box.Position.X + (((0.5f + (i * 0.7548777f)) % 1f) * box.Size.X);
            float y = box.Position.Y + (((0.5f + (i * 0.5698403f)) % 1f) * box.Size.Y);
            HudDraw.Round(item, new Rect2(x, y, u * 2, u * 1.5f), grass.Darkened(0.55f), u);
        }
    }
}
