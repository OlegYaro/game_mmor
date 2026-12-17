using Godot;

namespace Game.Ui;

/// <summary>
/// Resident portraits of the running game (UI v2 wave 2, FINAL-SPEC §6): the atlas <c>art/atlas_portraits.png</c> drawn by ArtGen
/// and one <see cref="AtlasTexture"/> per portrait, made on first use. The layout and the choice of a face are
/// <see cref="PortraitAtlasLayout"/>'s, so a resident shows the same face in every window (Assignments, the building card, the
/// plates on the map). A missing atlas or an unknown id gives null: the control then shows no portrait. The texture is 24×24
/// logical pixels stored ×4; draw it at a whole multiple of 24 (48 in a 36 frame, cropped) with nearest filtering.
/// </summary>
public static class PortraitAtlas
{
    private static readonly Dictionary<string, AtlasTexture> _cache = new(StringComparer.Ordinal);
    private static Texture2D? _texture;
    private static bool _loaded;

    /// <summary>The atlas texture; null when it is not imported.</summary>
    public static Texture2D? Texture
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                string path = "res://" + PortraitAtlasLayout.ResourcePath;
                _texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
                if (_texture is null)
                {
                    GD.PushWarning($"Portraits: cannot load {path}; the portraits stay empty.");
                }
            }

            return _texture;
        }
    }

    /// <summary>The place of portrait <paramref name="portraitId"/> in the atlas.</summary>
    public static Rect2 Region(string portraitId) =>
        new(PortraitAtlasLayout.CellX(portraitId), PortraitAtlasLayout.CellY(portraitId), PortraitAtlasLayout.Cell, PortraitAtlasLayout.Cell);

    /// <summary>The texture of portrait <paramref name="portraitId"/> (an id of <see cref="PortraitAtlasLayout"/>), or null.</summary>
    public static Texture2D? Of(string? portraitId)
    {
        if (portraitId is null || !PortraitAtlasLayout.Has(portraitId) || Texture is not { } atlas)
        {
            return null;
        }

        if (!_cache.TryGetValue(portraitId, out AtlasTexture? texture) || !ReferenceEquals(texture.Atlas, atlas))
        {
            texture = new AtlasTexture { Atlas = atlas, Region = Region(portraitId) };
            _cache[portraitId] = texture;
        }

        return texture;
    }

    /// <summary>
    /// The portrait of a resident: <paramref name="seed"/> is a stable number of it (its name index), <paramref name="profession"/>
    /// its profession id (null or unknown: a face without a profession), <paramref name="feminine"/> the kind of face when known.
    /// </summary>
    public static Texture2D? ForResident(int seed, string? profession, bool? feminine = null) =>
        Of(PortraitAtlasLayout.For(seed, profession, feminine));

    /// <summary>The hero's portrait.</summary>
    public static Texture2D? Hero() => Of(PortraitAtlasLayout.For(0, PortraitAtlasLayout.Hero));

    /// <summary>Draws portrait <paramref name="portraitId"/> into <paramref name="dest"/> of <paramref name="item"/>, tinted by <paramref name="modulate"/>.</summary>
    public static void Draw(CanvasItem item, string? portraitId, Rect2 dest, Color modulate)
    {
        if (portraitId is not null && Texture is { } texture && PortraitAtlasLayout.Has(portraitId))
        {
            item.DrawTextureRectRegion(texture, dest, Region(portraitId), modulate);
        }
    }
}
