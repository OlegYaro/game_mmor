using System.Globalization;
using System.Text;

namespace ArtGen;

/// <summary>One cell of the atlas table.</summary>
/// <param name="Id">Tile cell id (<c>meadow_h2_v1</c>) or object id (<c>tree</c>).</param>
/// <param name="Atlas">Atlas id: <c>tiles</c>, <c>objects</c> or <c>buildings</c>.</param>
/// <param name="Kind"><c>tile</c>, <c>object</c> or <c>building</c>.</param>
/// <param name="X">Left edge in the atlas image.</param>
/// <param name="Y">Top edge in the atlas image.</param>
/// <param name="W">Width.</param>
/// <param name="H">Height.</param>
/// <param name="OriginX">Cell pixel (x) that sits on the map cell's ground diamond centre (buildings: bottom corner of the footprint diamond).</param>
/// <param name="OriginY">Cell pixel (y) that sits on the map cell's ground diamond centre (buildings: bottom corner of the footprint diamond).</param>
/// <param name="Height">Height level of a tile (0 for objects and buildings).</param>
/// <param name="Variant">Colour variant of a tile (0 for objects); construction stage 0..3 of a building frame.</param>
/// <param name="Frames">Animation frames; frames 1.. lie to the right of the cell, each W wide (1 for a still cell).</param>
/// <param name="FrameMs">Milliseconds per animation frame (0 for a still cell).</param>
/// <param name="Anchors">Named pixels as offsets from the origin (a finished house's <c>chimney</c>); null when there are none.</param>
public sealed record AtlasCell(string Id, string Atlas, string Kind, int X, int Y, int W, int H, int OriginX, int OriginY, int Height, int Variant, int Frames = 1, int FrameMs = 0,
    IReadOnlyList<(string Name, int X, int Y)>? Anchors = null);

/// <summary>Everything the generator produces; all of it is a pure function of the code.</summary>
/// <param name="Tiles">Tile atlas image.</param>
/// <param name="Objects">Object atlas image.</param>
/// <param name="Cells">The table, in file order.</param>
/// <param name="TilesPng">Encoded tile atlas.</param>
/// <param name="ObjectsPng">Encoded object atlas.</param>
/// <param name="Buildings">Building atlas image.</param>
/// <param name="BuildingsPng">Encoded building atlas.</param>
/// <param name="AtlasJson">Text of data/art/atlas.json.</param>
/// <param name="SchemaJson">Text of data/art/atlas.schema.json.</param>
/// <param name="BuildingsEmit">The light of the building atlas (ADR 0016): same layout, lit windows and fires of the finished frames, transparent elsewhere.</param>
/// <param name="BuildingsEmitPng">Encoded light atlas.</param>
/// <param name="Creatures">The creature atlas (ADR 0018): dolls, animals, the caravan, the mill's sails.</param>
/// <param name="CreaturesPng">Encoded creature atlas.</param>
public sealed record ArtOutput(Canvas Tiles, Canvas Objects, Canvas Buildings, IReadOnlyList<AtlasCell> Cells, byte[] TilesPng, byte[] ObjectsPng, byte[] BuildingsPng, string AtlasJson, string SchemaJson,
    Canvas BuildingsEmit, byte[] BuildingsEmitPng, Canvas Creatures, byte[] CreaturesPng);

/// <summary>Builds the placeholder atlases and the lookup table.</summary>
public static class ArtGenerator
{
    /// <summary>Repo-relative output paths.</summary>
    public const string TilesPath = "src/Game/art/atlas_tiles.png";

    /// <summary>Repo-relative output path of the object atlas.</summary>
    public const string ObjectsPath = "src/Game/art/atlas_objects.png";

    /// <summary>Repo-relative output path of the building atlas.</summary>
    public const string BuildingsPath = "src/Game/art/atlas_buildings.png";

    /// <summary>Repo-relative output path of the light atlas of the buildings (ADR 0016).</summary>
    public const string BuildingsEmitPath = "src/Game/art/atlas_buildings_emit.png";

    /// <summary>Repo-relative output path of the creature atlas (ADR 0018).</summary>
    public const string CreaturesPath = "src/Game/art/atlas_creatures.png";

    /// <summary>Colour of a lit window pane in the light atlas.</summary>
    public static readonly Rgba WindowLight = Rgba.Hex(0xFFB547);

    /// <summary>Colour of a fire pixel in the light atlas.</summary>
    public static readonly Rgba FireLight = Rgba.Hex(0xFFC45A);

    /// <summary>Repo-relative output path of the table.</summary>
    public const string TablePath = "data/art/atlas.json";

    /// <summary>Repo-relative output path of the table's schema.</summary>
    public const string SchemaPath = "data/art/atlas.schema.json";

    private const int TilesAtlasWidth = 512;
    private const int BuildingsAtlasWidth = 512;

    /// <summary>Builds all outputs in memory.</summary>
    public static ArtOutput Generate()
    {
        List<AtlasCell> cells = [];

        // Tile cells, ordered by height then kind then variant; shelf-packed left to right.
        List<(string Id, int Kind, int Height, int Variant)> tiles = [];
        for (int h = 0; h <= TileArt.MaxHeight; h++)
        {
            for (int k = 0; k < TileArt.Kinds.Count; k++)
            {
                if (h > 0 && !TileArt.Kinds[k].Raisable)
                {
                    continue;
                }

                for (int v = 0; v < TileArt.Variants; v++)
                {
                    tiles.Add(($"{TileArt.Kinds[k].Id}_h{h}_v{v}", k, h, v));
                }
            }
        }

        // Shelf packing left to right; an animated cell reserves room for all its frames so they stay on one row.
        List<(int X, int Y)> positions = [];
        int cx = 0;
        int cy = 0;
        int shelfHeight = 0;
        foreach ((string _, int kind, int h, int _) in tiles)
        {
            int ch = TileArt.CellHeight(h);
            int frames = TileArt.FramesOf(kind);
            if (cx + (TileArt.TileWidth * frames) > TilesAtlasWidth)
            {
                cx = 0;
                cy += shelfHeight;
                shelfHeight = 0;
            }

            positions.Add((cx, cy));
            cx += TileArt.TileWidth * frames;
            shelfHeight = Math.Max(shelfHeight, ch);
        }

        // Road and edge overlays (32x16) get their own shelves below the tiles; every shelf y is a multiple of 8, so the atlas grid stays 32x8.
        int overlayY = cy + shelfHeight;
        int overlayRows = 1 + ((EdgeArt.Kinds.Count * (EdgeArt.Masks - 1) * EdgeArt.Variants) + (OverlayArt.KerbMasks - 1) + (2 * OverlayArt.Variants) + (TilesAtlasWidth / EdgeArt.Width) - 1) / (TilesAtlasWidth / EdgeArt.Width);
        Canvas tileAtlas = new(TilesAtlasWidth, overlayY + (OverlayArt.Height * overlayRows));
        for (int i = 0; i < tiles.Count; i++)
        {
            (string id, int kind, int height, int variant) = tiles[i];
            int frames = TileArt.FramesOf(kind);
            for (int f = 0; f < frames; f++)
            {
                Canvas cell = TileArt.Draw(kind, height, variant, f);
                tileAtlas.Blit(cell, 0, 0, cell.Width, cell.Height, positions[i].X + (f * TileArt.TileWidth), positions[i].Y);
            }

            Pt origin = TileArt.Origin(height);
            cells.Add(new AtlasCell(id, "tiles", "tile", positions[i].X, positions[i].Y, TileArt.TileWidth, TileArt.CellHeight(height), origin.X, origin.Y, height, variant,
                frames, TileArt.FrameMsOf(kind)));
        }

        int overlayX = 0;
        foreach (string kind in OverlayArt.Kinds)
        {
            for (int v = 0; v < OverlayArt.Variants; v++)
            {
                tileAtlas.Blit(OverlayArt.Draw(kind, v), 0, 0, OverlayArt.Width, OverlayArt.Height, overlayX, overlayY);
                cells.Add(new AtlasCell(OverlayArt.CellId(kind, v), "tiles", "overlay", overlayX, overlayY, OverlayArt.Width, OverlayArt.Height, OverlayArt.Origin.X, OverlayArt.Origin.Y, 0, v));
                overlayX += OverlayArt.Width;
            }
        }

        // Edge overlays continue on the following shelves.
        int edgeX = 0;
        int edgeY = overlayY + OverlayArt.Height;
        foreach (string kind in EdgeArt.Kinds)
        {
            for (int mask = 1; mask < EdgeArt.Masks; mask++)
            {
                for (int v = 0; v < EdgeArt.Variants; v++)
                {
                    if (edgeX + EdgeArt.Width > TilesAtlasWidth)
                    {
                        edgeX = 0;
                        edgeY += EdgeArt.Height;
                    }

                    tileAtlas.Blit(EdgeArt.Draw(kind, mask, v), 0, 0, EdgeArt.Width, EdgeArt.Height, edgeX, edgeY);
                    cells.Add(new AtlasCell(EdgeArt.CellId(kind, mask, v), "tiles", "overlay", edgeX, edgeY, EdgeArt.Width, EdgeArt.Height, EdgeArt.Origin.X, EdgeArt.Origin.Y, 0, v));
                    edgeX += EdgeArt.Width;
                }
            }
        }

        // Step 3a: the kerbs of the built roads continue on the same shelves.
        for (int mask = 1; mask < OverlayArt.KerbMasks; mask++)
        {
            if (edgeX + OverlayArt.Width > TilesAtlasWidth)
            {
                edgeX = 0;
                edgeY += OverlayArt.Height;
            }

            tileAtlas.Blit(OverlayArt.Kerb(mask), 0, 0, OverlayArt.Width, OverlayArt.Height, edgeX, edgeY);
            cells.Add(new AtlasCell(OverlayArt.KerbId(mask), "tiles", "overlay", edgeX, edgeY, OverlayArt.Width, OverlayArt.Height, OverlayArt.Origin.X, OverlayArt.Origin.Y, 0, 0));
            edgeX += OverlayArt.Width;
        }

        // Step 3a: the straight pieces of the packed road with wheel ruts, along x and along y.
        foreach (bool alongX in new[] { true, false })
        {
            for (int v = 0; v < OverlayArt.Variants; v++)
            {
                if (edgeX + OverlayArt.Width > TilesAtlasWidth)
                {
                    edgeX = 0;
                    edgeY += OverlayArt.Height;
                }

                tileAtlas.Blit(OverlayArt.RoadRuts(alongX, v), 0, 0, OverlayArt.Width, OverlayArt.Height, edgeX, edgeY);
                cells.Add(new AtlasCell(OverlayArt.RutCellId(alongX, v), "tiles", "overlay", edgeX, edgeY, OverlayArt.Width, OverlayArt.Height, OverlayArt.Origin.X, OverlayArt.Origin.Y, 0, v));
                edgeX += OverlayArt.Width;
            }
        }

        // Objects: 8 columns of 32 px; a cell takes ceil(Frames x Width / 32) slots in one row, so frames never wrap.
        List<(ObjectArt.Spec Spec, int X, int Y)> objectPlaced = [];
        int slot = 0;
        int objectRow = 0;
        foreach (ObjectArt.Spec spec in ObjectArt.Specs)
        {
            int slots = ((spec.Width * spec.Frames) + ObjectArt.CellSize - 1) / ObjectArt.CellSize;
            if (slot + slots > ObjectArt.Columns)
            {
                slot = 0;
                objectRow++;
            }

            objectPlaced.Add((spec, slot * ObjectArt.CellSize, objectRow * ObjectArt.CellSize));
            slot += slots;
        }

        Canvas objectAtlas = new(ObjectArt.Columns * ObjectArt.CellSize, (objectRow + 1) * ObjectArt.CellSize);
        foreach ((ObjectArt.Spec spec, int x, int y) in objectPlaced)
        {
            for (int f = 0; f < spec.Frames; f++)
            {
                objectAtlas.Blit(spec.Frame(f), 0, 0, spec.Width, ObjectArt.CellSize, x + (f * spec.Width), y);
            }

            cells.Add(new AtlasCell(spec.Id, "objects", "object", x, y, spec.Width, ObjectArt.CellSize, ObjectArt.Origin.X, ObjectArt.Origin.Y, 0, 0, spec.Frames, spec.Frames > 1 ? spec.FrameMs : 0));
        }

        Canvas buildingAtlas = PackBuildings(cells);
        Canvas emit = Emit(buildingAtlas, cells);
        Canvas creatures = CreatureArt.Pack(cells);
        return new ArtOutput(tileAtlas, objectAtlas, buildingAtlas, cells, PngWriter.Encode(tileAtlas), PngWriter.Encode(objectAtlas), PngWriter.Encode(buildingAtlas),
            BuildJson(tileAtlas, objectAtlas, buildingAtlas, creatures, cells), Schema, emit, PngWriter.Encode(emit), creatures, PngWriter.Encode(creatures));
    }

    // The light atlas: every glowing pixel of a finished frame (stage 3) in its light colour, nothing else. Construction stages stay
    // dark: an unfinished house has no fire inside.
    private static Canvas Emit(Canvas buildings, List<AtlasCell> cells)
    {
        Canvas emit = new(buildings.Width, buildings.Height);
        foreach (AtlasCell cell in cells)
        {
            if (cell.Atlas != "buildings" || cell.Variant != BuildingArt.Stages - 1)
            {
                continue;
            }

            for (int y = cell.Y; y < cell.Y + cell.H; y++)
            {
                for (int x = cell.X; x < cell.X + cell.W; x++)
                {
                    Glow glow = buildings.GlowAt(x, y);
                    if (glow != Glow.None)
                    {
                        emit.Set(x, y, glow == Glow.Fire ? FireLight : WindowLight);
                    }
                }
            }
        }

        return emit;
    }

    // Variant of the front parapet frame of a finished tower (BuildingArt.DrawTowerFront).
    private const int TowerFrontVariant = 100;

    // Variant of the finished frame without the sails of a mill (BuildingArt.DrawBare, ADR 0018).
    private const int BareVariant = 101;

    // First variant of the era frames of a house (VIS-11): 200 + the index in BuildingArt.HouseEras.
    private const int EraVariantBase = 200;

    // Frames of variable size, shelf-packed left to right in building, level, stage order. A wall also has a frame per neighbour
    // mask (stages 2 and 3), wall stairs one per side they lean on (every stage), a finished tower its front parapet; the
    // plain frame comes first.
    private static Canvas PackBuildings(List<AtlasCell> cells)
    {
        List<(BuildingSpec Spec, int Level, int Stage, int Variant, int X, int Y)> placed = [];
        int cx = 0;
        int cy = 0;
        int shelfHeight = 0;
        foreach (BuildingSpec b in BuildingArt.All)
        {
            List<(int Level, int Stage, int Variant)> frames = [];
            for (int level = 1; level <= b.Levels; level++)
            {
                for (int stage = 0; stage < BuildingArt.Stages; stage++)
                {
                    frames.Add((level, stage, -1));
                }

                if (b.Id == "wall")
                {
                    foreach (int stage in BuildingArt.MaskedStages)
                    {
                        for (int mask = 1; mask < BuildingArt.WallMasks; mask++)
                        {
                            frames.Add((level, stage, mask));
                        }
                    }
                }
                else if (b.Id == "tower")
                {
                    frames.Add((level, BuildingArt.Stages - 1, TowerFrontVariant));
                }
                else if (BuildingArt.SailBuildings.Contains(b.Id))
                {
                    frames.Add((level, BuildingArt.Stages - 1, BareVariant));
                }
                else if (b.Id == "house")
                {
                    for (int era = 0; era < BuildingArt.HouseEras.Count; era++)
                    {
                        frames.Add((level, BuildingArt.Stages - 1, EraVariantBase + era));
                    }
                }
                else if (b.Id == "wall_stairs")
                {
                    for (int stage = 0; stage < BuildingArt.Stages; stage++)
                    {
                        for (int side = 0; side < BuildingArt.StairSides; side++)
                        {
                            frames.Add((level, stage, side));
                        }
                    }
                }
            }

            foreach ((int level, int stage, int variant) in frames)
            {
                int w = BuildingArt.FrameWidth(b);
                if (cx + w > BuildingsAtlasWidth)
                {
                    cx = 0;
                    cy += shelfHeight;
                    shelfHeight = 0;
                }

                placed.Add((b, level, stage, variant, cx, cy));
                cx += w;
                shelfHeight = Math.Max(shelfHeight, BuildingArt.FrameHeight(b));
            }
        }

        Canvas atlas = new(BuildingsAtlasWidth, cy + shelfHeight);
        foreach ((BuildingSpec b, int level, int stage, int variant, int x, int y) in placed)
        {
            bool eraFrame = variant >= EraVariantBase && variant < EraVariantBase + BuildingArt.HouseEras.Count;
            string? era = eraFrame ? BuildingArt.HouseEras[variant - EraVariantBase] : null;
            Canvas frame = variant < 0 ? BuildingArt.Draw(b, level, stage)
                : variant == BareVariant ? BuildingArt.DrawBare(b, level)
                : eraFrame ? BuildingArt.DrawEra(b, level, era!)
                : b.Id == "wall" ? BuildingArt.DrawWall(b, level, stage, variant)
                : b.Id == "tower" ? BuildingArt.DrawTowerFront(b, level)
                : BuildingArt.DrawStairs(b, level, stage, variant);
            atlas.Blit(frame, 0, 0, frame.Width, frame.Height, x, y);
            Pt origin = BuildingArt.Origin(b);
            IReadOnlyList<(string Name, int X, int Y)> anchors = variant < 0 || variant == BareVariant || eraFrame ? BuildingArt.Anchors(b, level, stage, era) : [];
            string id = variant < 0 ? BuildingArt.FrameId(b.Id, level, stage)
                : variant == BareVariant ? BuildingArt.BareFrameId(b.Id, level)
                : eraFrame ? BuildingArt.EraFrameId(b.Id, level, era!)
                : b.Id == "wall" ? BuildingArt.MaskedFrameId(b.Id, level, stage, variant)
                : b.Id == "tower" ? BuildingArt.FrontFrameId(b.Id, level)
                : BuildingArt.StairsFrameId(level, stage, variant);
            cells.Add(new AtlasCell(id, "buildings", "building", x, y, frame.Width, frame.Height, origin.X, origin.Y, 0, stage, 1, 0,
                anchors.Count == 0 ? null : anchors));
        }

        // The materials go into the alpha channel last: the light atlas above still reads the glow, not the alpha.
        atlas.BakeMaterials();
        return atlas;
    }

    private static string BuildJson(Canvas tiles, Canvas objects, Canvas buildings, Canvas creatures, List<AtlasCell> cells)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        StringBuilder sb = new();
        sb.Append("{\n");
        sb.Append("  \"$schema\": \"./atlas.schema.json\",\n");
        sb.Append(inv, $"  \"tileWidth\": {TileArt.TileWidth},\n");
        sb.Append(inv, $"  \"tileHeight\": {TileArt.TileHeight},\n");
        sb.Append(inv, $"  \"heightStep\": {TileArt.HeightStep},\n");
        sb.Append("  \"atlases\": [\n");
        sb.Append(inv, $"    {{ \"id\": \"tiles\", \"file\": \"art/atlas_tiles.png\", \"width\": {tiles.Width}, \"height\": {tiles.Height} }},\n");
        sb.Append(inv, $"    {{ \"id\": \"objects\", \"file\": \"art/atlas_objects.png\", \"width\": {objects.Width}, \"height\": {objects.Height} }},\n");
        sb.Append(inv, $"    {{ \"id\": \"buildings\", \"file\": \"art/atlas_buildings.png\", \"width\": {buildings.Width}, \"height\": {buildings.Height} }},\n");
        sb.Append(inv, $"    {{ \"id\": \"buildings_emit\", \"file\": \"art/atlas_buildings_emit.png\", \"width\": {buildings.Width}, \"height\": {buildings.Height} }},\n");
        sb.Append(inv, $"    {{ \"id\": \"{CreatureArt.AtlasId}\", \"file\": \"art/atlas_creatures.png\", \"width\": {creatures.Width}, \"height\": {creatures.Height} }}\n");
        sb.Append("  ],\n");
        sb.Append("  \"cells\": [\n");
        for (int i = 0; i < cells.Count; i++)
        {
            AtlasCell c = cells[i];
            sb.Append(inv, $"    {{ \"id\": \"{c.Id}\", \"atlas\": \"{c.Atlas}\", \"kind\": \"{c.Kind}\", \"x\": {c.X}, \"y\": {c.Y}, \"w\": {c.W}, \"h\": {c.H}, \"originX\": {c.OriginX}, \"originY\": {c.OriginY}, \"height\": {c.Height}, \"variant\": {c.Variant}, \"frames\": {c.Frames}, \"frameMs\": {c.FrameMs}");
            if (c.Anchors is { Count: > 0 } anchors)
            {
                sb.Append(", \"anchors\": { ");
                sb.Append(string.Join(", ", anchors.Select(a => string.Create(inv, $"\"{a.Name}\": [{a.X}, {a.Y}]"))));
                sb.Append(" }");
            }

            sb.Append(" }");
            sb.Append(i + 1 < cells.Count ? ",\n" : "\n");
        }

        sb.Append("  ]\n}\n");
        return sb.ToString();
    }

    /// <summary>JSON schema of data/art/atlas.json (hand written; the file is not a content definition list).</summary>
    public const string Schema = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "title": "AtlasTable",
          "type": "object",
          "additionalProperties": false,
          "required": ["tileWidth", "tileHeight", "heightStep", "atlases", "cells"],
          "properties": {
            "$schema": { "type": "string" },
            "tileWidth": { "type": "integer", "minimum": 1 },
            "tileHeight": { "type": "integer", "minimum": 1 },
            "heightStep": { "type": "integer", "minimum": 0 },
            "atlases": {
              "type": "array",
              "minItems": 1,
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["id", "file", "width", "height"],
                "properties": {
                  "id": { "type": "string", "pattern": "^[a-z][a-z0-9_]*$" },
                  "file": { "type": "string", "minLength": 1 },
                  "width": { "type": "integer", "minimum": 1 },
                  "height": { "type": "integer", "minimum": 1 }
                }
              }
            },
            "cells": {
              "type": "array",
              "minItems": 1,
              "items": {
                "type": "object",
                "additionalProperties": false,
                "required": ["id", "atlas", "kind", "x", "y", "w", "h", "originX", "originY", "height", "variant", "frames", "frameMs"],
                "properties": {
                  "id": { "type": "string", "pattern": "^[a-z][a-z0-9_]*$" },
                  "atlas": { "type": "string", "pattern": "^[a-z][a-z0-9_]*$" },
                  "kind": { "enum": ["tile", "object", "building", "overlay"] },
                  "x": { "type": "integer", "minimum": 0 },
                  "y": { "type": "integer", "minimum": 0 },
                  "w": { "type": "integer", "minimum": 1 },
                  "h": { "type": "integer", "minimum": 1 },
                  "originX": { "type": "integer", "minimum": 0, "description": "Cell pixel on the ground diamond centre; for kind building: x of the bottom corner of the footprint diamond (frame width / 2)." },
                  "originY": { "type": "integer", "minimum": 0, "description": "Cell pixel on the ground diamond centre; for kind building: y of the bottom corner of the footprint diamond (frame height - 1)." },
                  "height": { "type": "integer", "minimum": 0, "maximum": 3 },
                  "variant": { "type": "integer", "minimum": 0, "description": "Colour variant of a tile; for kind building: construction stage 0..3 (marking, planks, scaffolding, finished)." },
                  "frames": { "type": "integer", "minimum": 1, "description": "Animation frames; frames 1.. lie to the right of the cell, each w wide (1 for a still cell)." },
                  "frameMs": { "type": "integer", "minimum": 0, "description": "Milliseconds per animation frame (0 for a still cell)." },
                  "anchors": {
                    "type": "object",
                    "description": "Optional named pixels as [x, y] offsets from the origin (y negative is up), e.g. chimney on a finished house frame.",
                    "additionalProperties": { "type": "array", "items": { "type": "integer" }, "minItems": 2, "maxItems": 2 }
                  }
                }
              }
            }
          }
        }
        """ + "\n";

    /// <summary>Finds the repository root by walking up to Game.sln.</summary>
    public static string FindRepoRoot(string start)
    {
        DirectoryInfo? dir = new(start);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Game.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Game.sln not found above " + start);
    }
}
