using Godot;

namespace Game.Ui;

/// <summary>
/// Icons of the icon atlas as textures, for controls that take a <see cref="Texture2D"/> (the Kit's buttons, notices and chips); the
/// atlas and the map from game ids are <see cref="IconAtlas"/>'s. One texture per icon, made on first use. A missing atlas or an
/// unknown id gives null: the control then shows no icon.
/// </summary>
public static class IconTextures
{
    private static readonly Dictionary<string, AtlasTexture> _cache = new(StringComparer.Ordinal);

    /// <summary>The texture of icon <paramref name="iconId"/> (an id of <c>IconAtlasLayout</c>), or null.</summary>
    public static Texture2D? Of(string? iconId)
    {
        if (iconId is null || !IconAtlasLayout.Has(iconId) || IconAtlas.Texture is not { } atlas)
        {
            return null;
        }

        if (!_cache.TryGetValue(iconId, out AtlasTexture? texture) || !ReferenceEquals(texture.Atlas, atlas))
        {
            texture = new AtlasTexture { Atlas = atlas, Region = IconAtlas.Region(iconId) };
            _cache[iconId] = texture;
        }

        return texture;
    }

    /// <summary>The icon of window <paramref name="window"/> (<c>build</c>, <c>residents</c>, <c>stocks</c>...) in <c>data/ui/icons.json</c>.</summary>
    public static Texture2D? Window(string window) =>
        Of(IconAtlas.Icons is { } icons ? IconsFile.Lookup(icons.Windows, window) : null);

    /// <summary>The icon of state <paramref name="state"/> (<c>alert</c>, <c>check</c>, <c>lock</c>...) in <c>data/ui/icons.json</c>.</summary>
    public static Texture2D? State(string state) =>
        Of(IconAtlas.Icons is { } icons ? IconsFile.Lookup(icons.States, state) : null);

    /// <summary>The icon of top bar group <paramref name="group"/> (an item group, <c>residents</c>, <c>storage</c>).</summary>
    public static Texture2D? Group(string group) => Of(IconAtlas.GroupIcon(group));
}
