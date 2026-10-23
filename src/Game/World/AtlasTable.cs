using System.Text.Json;
using Game.Sim;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace Game.World;

/// <summary>One cell of a placeholder art atlas (<c>data/art/atlas.json</c>, ADR 0010).</summary>
/// <param name="Id">Art id, e.g. <c>meadow_h2_v1</c> or <c>tree</c>.</param>
/// <param name="Atlas">Atlas id (<c>tiles</c>, <c>objects</c> or <c>buildings</c>).</param>
/// <param name="Kind"><c>tile</c>, <c>object</c> or <c>building</c>.</param>
/// <param name="Region">Pixel rectangle in the atlas image.</param>
/// <param name="Origin">
/// Pixel inside <paramref name="Region"/> that sits on the tile's ground centre. For <c>building</c> cells it is the bottom corner
/// of the footprint diamond (frame width / 2, frame height - 1).
/// </param>
/// <param name="Height">Height step the art is drawn for.</param>
/// <param name="Variant">Variant number; for <c>building</c> cells the construction stage 0..3.</param>
/// <param name="Frames">Animation frames; frames 1.. lie to the right of <paramref name="Region"/>, each as wide (1 for a still cell).</param>
/// <param name="FrameMs">Milliseconds per animation frame (0 for a still cell).</param>
/// <param name="Anchors">
/// Optional named pixels as offsets from <paramref name="Origin"/> (y negative is up), e.g. <c>chimney</c> on a finished house
/// frame; null when the cell has none.
/// </param>
public sealed record AtlasCell(string Id, string Atlas, string Kind, Rect2I Region, Vector2I Origin, int Height, int Variant, int Frames = 1, int FrameMs = 0, IReadOnlyDictionary<string, Vector2I>? Anchors = null)
{
    /// <summary>The anchor <paramref name="name"/> as an offset from the origin, or null when the cell has no such anchor.</summary>
    public Vector2I? AnchorOf(string name) => Anchors is not null && Anchors.TryGetValue(name, out Vector2I offset) ? offset : null;
}

/// <summary>One atlas image of the table.</summary>
/// <param name="Id">Atlas id.</param>
/// <param name="ResourcePath">Path of the image under <c>res://</c>.</param>
public sealed record AtlasImage(string Id, string ResourcePath);

/// <summary>
/// The "art id → atlas cell" table. Replacing the placeholder art means replacing the PNGs and this table; the renderer
/// only looks cells up by id.
/// </summary>
public sealed class AtlasTable
{
    private const string TableFile = "art/atlas.json";

    private readonly Dictionary<string, AtlasCell> _cells;

    private AtlasTable(int tileWidth, int tileHeight, int heightStep, IReadOnlyList<AtlasImage> images, Dictionary<string, AtlasCell> cells)
    {
        TileWidth = tileWidth;
        TileHeight = tileHeight;
        HeightStep = heightStep;
        Images = images;
        _cells = cells;
    }

    /// <summary>Tile diamond width.</summary>
    public int TileWidth { get; }

    /// <summary>Tile diamond height.</summary>
    public int TileHeight { get; }

    /// <summary>Lift of one height step in pixels.</summary>
    public int HeightStep { get; }

    /// <summary>Atlas images.</summary>
    public IReadOnlyList<AtlasImage> Images { get; }

    /// <summary>All cells.</summary>
    public IEnumerable<AtlasCell> Cells => _cells.Values;

    /// <summary>Looks a cell up by art id.</summary>
    public bool TryGet(string id, out AtlasCell cell) => _cells.TryGetValue(id, out cell!);

    /// <summary>Looks a building frame up: <paramref name="level"/> is 1-based, <paramref name="stage"/> 0 (marking), 1 (planks), 2 (scaffolding) or 3 (finished).</summary>
    public bool TryGetBuildingFrame(string building, int level, int stage, out AtlasCell cell) =>
        TryGet($"{building}_l{level}_s{stage}", out cell) && cell.Kind == "building";

    /// <summary>
    /// Looks a building frame up with a neighbour <paramref name="mask"/> (a wall joined to its neighbours: <c>wall_l1_s3_m5</c>), falling
    /// back to the plain frame of the same level and stage when the art has no frame for that mask (an early stage, mask 0).
    /// </summary>
    public bool TryGetBuildingFrame(string building, int level, int stage, int mask, out AtlasCell cell) =>
        (mask > 0 && TryGet($"{building}_l{level}_s{stage}_m{mask}", out cell) && cell.Kind == "building") || TryGetBuildingFrame(building, level, stage, out cell);

    /// <summary>
    /// Looks the frame of wall stairs up that lean on <paramref name="side"/> (0 +x, 1 +y, 2 -x, 3 -y: <c>wall_stairs_l1_s3_d2</c>), falling
    /// back to the plain frame when the art has none.
    /// </summary>
    public bool TryGetStairsFrame(string building, int level, int stage, int side, out AtlasCell cell) =>
        (side >= 0 && TryGet($"{building}_l{level}_s{stage}_d{side}", out cell) && cell.Kind == "building") || TryGetBuildingFrame(building, level, stage, out cell);

    /// <summary>Reads the table from the content data folder (<see cref="GodotContentSource.ResolveDataRoot"/>).</summary>
    public static bool TryLoad(out AtlasTable table, out string error)
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{TableFile}";
        using GodotFileAccess? file = GodotFileAccess.Open(path, GodotFileAccess.ModeFlags.Read);
        if (file is null)
        {
            table = null!;
            error = $"Cannot read the art table '{path}': {GodotFileAccess.GetOpenError()}.";
            return false;
        }

        try
        {
            table = Parse(file.GetAsText());
            error = string.Empty;
            return true;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            table = null!;
            error = $"Art table '{path}' is invalid: {e.Message}";
            return false;
        }
    }

    /// <summary>Parses the JSON text of the table.</summary>
    /// <exception cref="JsonException">Malformed JSON.</exception>
    /// <exception cref="KeyNotFoundException">A required property is missing.</exception>
    public static AtlasTable Parse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        var images = new List<AtlasImage>();
        foreach (JsonElement atlas in root.GetProperty("atlases").EnumerateArray())
        {
            images.Add(new AtlasImage(atlas.GetProperty("id").GetString()!, "res://" + atlas.GetProperty("file").GetString()));
        }

        var cells = new Dictionary<string, AtlasCell>(StringComparer.Ordinal);
        foreach (JsonElement c in root.GetProperty("cells").EnumerateArray())
        {
            var cell = new AtlasCell(
                c.GetProperty("id").GetString()!,
                c.GetProperty("atlas").GetString()!,
                c.GetProperty("kind").GetString()!,
                new Rect2I(Int(c, "x"), Int(c, "y"), Int(c, "w"), Int(c, "h")),
                new Vector2I(Int(c, "originX"), Int(c, "originY")),
                Int(c, "height"),
                Int(c, "variant"),
                c.TryGetProperty("frames", out JsonElement frames) ? frames.GetInt32() : 1,
                c.TryGetProperty("frameMs", out JsonElement frameMs) ? frameMs.GetInt32() : 0,
                c.TryGetProperty("anchors", out JsonElement anchors) ? ParseAnchors(anchors) : null);
            if (!cells.TryAdd(cell.Id, cell))
            {
                throw new InvalidOperationException($"Duplicate art id '{cell.Id}'.");
            }
        }

        return new AtlasTable(Int(root, "tileWidth"), Int(root, "tileHeight"), Int(root, "heightStep"), images, cells);
    }

    private static int Int(JsonElement element, string name) => element.GetProperty(name).GetInt32();

    // "anchors": { "name": [x, y], ... } (offsets from the origin).
    private static Dictionary<string, Vector2I> ParseAnchors(JsonElement anchors)
    {
        var result = new Dictionary<string, Vector2I>(StringComparer.Ordinal);
        foreach (JsonProperty anchor in anchors.EnumerateObject())
        {
            if (anchor.Value.GetArrayLength() != 2)
            {
                throw new FormatException($"Anchor '{anchor.Name}' must be [x, y].");
            }

            result.Add(anchor.Name, new Vector2I(anchor.Value[0].GetInt32(), anchor.Value[1].GetInt32()));
        }

        return result;
    }
}
