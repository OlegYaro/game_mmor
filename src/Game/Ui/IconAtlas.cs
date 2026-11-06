using Game.Sim;
using Godot;

namespace Game.Ui;

/// <summary>
/// The icon atlas of the running game (<c>art/atlas_icons.png</c>, drawn by ArtGen) and the map from game ids to its icons
/// (<c>data/ui/icons.json</c>), both read once. A missing atlas or file is not fatal: it is logged and the icons stay empty.
/// </summary>
public static class IconAtlas
{
    private static Texture2D? _texture;
    private static bool _textureLoaded;
    private static IconsFile? _icons;
    private static bool _iconsLoaded;

    /// <summary>The atlas texture; null when it is not imported.</summary>
    public static Texture2D? Texture
    {
        get
        {
            if (!_textureLoaded)
            {
                _textureLoaded = true;
                string path = "res://" + IconAtlasLayout.ResourcePath;
                _texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
                if (_texture is null)
                {
                    GD.PushWarning($"Icons: cannot load {path}; the icons stay empty.");
                }
            }

            return _texture;
        }
    }

    /// <summary>The map from game ids to icons; null when the file could not be read.</summary>
    public static IconsFile? Icons
    {
        get
        {
            if (!_iconsLoaded)
            {
                _iconsLoaded = true;
                _icons = Load();
            }

            return _icons;
        }
    }

    /// <summary>The place of icon <paramref name="iconId"/> in the atlas.</summary>
    public static Rect2 Region(string iconId) =>
        new(IconAtlasLayout.CellX(iconId), IconAtlasLayout.CellY(iconId), IconAtlasLayout.Cell, IconAtlasLayout.Cell);

    /// <summary>Draws icon <paramref name="iconId"/> into <paramref name="dest"/> of <paramref name="item"/>, tinted by <paramref name="modulate"/>.</summary>
    public static void Draw(CanvasItem item, string? iconId, Rect2 dest, Color modulate)
    {
        if (iconId is not null && Texture is { } texture && IconAtlasLayout.Has(iconId))
        {
            item.DrawTextureRectRegion(texture, dest, Region(iconId), modulate);
        }
    }

    /// <summary>The icon of top bar group <paramref name="group"/> (an item group or <c>residents</c>); null for an unknown one.</summary>
    public static string? GroupIcon(string group) => Icons is { } icons ? IconsFile.Lookup(icons.Groups, group) : null;

    /// <summary>The icon of order <paramref name="order"/> (<c>hold</c>, <c>follow</c>...); null for an unknown one.</summary>
    public static string? OrderIcon(string order) => Icons is { } icons ? IconsFile.Lookup(icons.Orders, order) : null;

    private static IconsFile? Load()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{IconsFile.Folder}/{IconsFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        if (text.Length == 0)
        {
            GD.PushWarning($"Icons: cannot read {path}; the icons stay empty.");
            return null;
        }

        try
        {
            return IconsFile.Parse(text);
        }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
        {
            GD.PushWarning($"Icons: {path} is invalid ({e.Message}); the icons stay empty.");
            return null;
        }
    }
}
