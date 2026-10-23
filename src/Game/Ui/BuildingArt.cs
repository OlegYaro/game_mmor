using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// Building pictures for the menus: the finished frame <c>{id}_l{level}_s3</c> of the building atlas (ADR 0010) cut out as an
/// <see cref="AtlasTexture"/> and shown pixel-sharp (nearest filter) in a <see cref="TextureRect"/> that keeps the aspect.
/// The atlas table and image are loaded once and shared; a missing frame shows nothing (the card still has its name).
/// </summary>
public static class BuildingArt
{
    private const string AtlasId = "buildings";

    private static readonly Dictionary<string, AtlasTexture?> _cache = [];
    private static AtlasTable? _table;
    private static Texture2D? _texture;
    private static bool _failed;

    /// <summary>The picture of <paramref name="buildingId"/> at <paramref name="level"/> (falls back to level 1), or null.</summary>
    public static AtlasTexture? Frame(string buildingId, int level = 1)
    {
        string key = buildingId + "#" + level;
        if (_cache.TryGetValue(key, out AtlasTexture? cached))
        {
            return cached;
        }

        AtlasTexture? frame = null;
        if (Load(out AtlasTable table, out Texture2D texture)
            && (table.TryGetBuildingFrame(buildingId, level, 3, out AtlasCell cell) || table.TryGetBuildingFrame(buildingId, 1, 3, out cell)))
        {
            frame = new AtlasTexture
            {
                Atlas = texture,
                Region = new Rect2(cell.Region.Position, cell.Region.Size),
                FilterClip = true,
            };
        }

        _cache[key] = frame;
        return frame;
    }

    /// <summary>An empty picture box of <paramref name="size"/> that keeps the aspect and draws pixels sharp.</summary>
    public static TextureRect Icon(Vector2 size) => new()
    {
        CustomMinimumSize = size,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>Shows the picture of <paramref name="buildingId"/> in <paramref name="icon"/> (no change when it already does).</summary>
    public static void SetIcon(TextureRect icon, string buildingId, int level = 1)
    {
        ArgumentNullException.ThrowIfNull(icon);
        AtlasTexture? frame = Frame(buildingId, level);
        if (!ReferenceEquals(icon.Texture, frame))
        {
            icon.Texture = frame;
        }
    }

    private static bool Load(out AtlasTable table, out Texture2D texture)
    {
        table = _table!;
        texture = _texture!;
        if (_table is not null && _texture is not null)
        {
            return true;
        }

        if (_failed)
        {
            return false;
        }

        if (!AtlasTable.TryLoad(out AtlasTable loaded, out string error))
        {
            _failed = true;
            GD.PushWarning($"BuildingArt: {error}; menus show no building pictures.");
            return false;
        }

        AtlasImage? image = loaded.Images.FirstOrDefault(i => i.Id == AtlasId);
        Texture2D? loadedTexture = image is not null && ResourceLoader.Exists(image.ResourcePath) ? GD.Load<Texture2D>(image.ResourcePath) : null;
        if (loadedTexture is null)
        {
            _failed = true;
            GD.PushWarning($"BuildingArt: the '{AtlasId}' atlas image cannot be loaded; menus show no building pictures.");
            return false;
        }

        _table = loaded;
        _texture = loadedTexture;
        table = loaded;
        texture = loadedTexture;
        return true;
    }
}
