using Core.Content;
using Godot;

namespace Game.Ui;

/// <summary>
/// Icons of the icon atlas as textures for the Kit components (the chips of a price, the tabs, the lock): each icon is an
/// <see cref="AtlasTexture"/> cut once from <c>art/atlas_icons.png</c>; an id the atlas does not have gives null and the control
/// shows no icon. Which game id shows which icon is <c>data/ui/icons.json</c>.
/// </summary>
public static class BuildIcons
{
    private static readonly Dictionary<string, AtlasTexture?> _cache = [];
    private static readonly Dictionary<string, Texture2D> _scaled = [];

    /// <summary>The texture of icon <paramref name="iconId"/> of the atlas, or null.</summary>
    public static Texture2D? Icon(string? iconId)
    {
        if (iconId is null || !IconAtlasLayout.Has(iconId))
        {
            return null;
        }

        if (!_cache.TryGetValue(iconId, out AtlasTexture? texture))
        {
            texture = IconAtlas.Texture is { } atlas ? new AtlasTexture { Atlas = atlas, Region = IconAtlas.Region(iconId), FilterClip = true } : null;
            _cache[iconId] = texture;
        }

        return texture;
    }

    /// <summary>
    /// Icon <paramref name="iconId"/> drawn at <paramref name="side"/> pixels: for a <see cref="Button"/>, which shows its icon at the
    /// size of the texture (a <see cref="TextureRect"/> scales its own). Falls back to the atlas cell when the atlas image cannot be read.
    /// </summary>
    public static Texture2D? Icon(string? iconId, int side)
    {
        if (Icon(iconId) is not AtlasTexture cell)
        {
            return null;
        }

        string key = iconId + "@" + side.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!_scaled.TryGetValue(key, out Texture2D? texture))
        {
            Image? image = cell.Atlas.GetImage();
            if (image is null || image.IsCompressed())
            {
                texture = cell;
            }
            else
            {
                Image part = image.GetRegion(new Rect2I((int)cell.Region.Position.X, (int)cell.Region.Position.Y, (int)cell.Region.Size.X, (int)cell.Region.Size.Y));
                part.Resize(side, side, Image.Interpolation.Lanczos);
                texture = ImageTexture.CreateFromImage(part);
            }

            _scaled[key] = texture;
        }

        return texture;
    }

    /// <summary>The icon of item <paramref name="itemId"/>, else of its top bar group, else null.</summary>
    public static Texture2D? Item(ContentCatalog content, string itemId)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (IconAtlas.Icons is not { } icons)
        {
            return null;
        }

        string? icon = IconsFile.Lookup(icons.Items, itemId);
        if (icon is null && content.TryGet(itemId, out ItemDef item) && item.UiGroup is { } group)
        {
            icon = IconsFile.Lookup(icons.Groups, group);
        }

        return Icon(icon);
    }

    /// <summary>The icon of state <paramref name="state"/> (<c>lock</c>, <c>worker</c>...), or null.</summary>
    public static Texture2D? State(string state) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.States, state)) : null;
}
