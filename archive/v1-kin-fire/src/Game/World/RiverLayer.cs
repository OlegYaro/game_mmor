using Core.Fog;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>
/// The rivers of one chunk drawn as a ribbon over the land (ADR 0010). Each explored river tile links to its downstream
/// neighbour (<see cref="TerrainMap.GetRiverDirection"/>) and to every neighbour that flows into it, and draws one half-segment
/// per link from its lifted centre to just past the midpoint towards the linked neighbour's lifted centre; the neighbour
/// (possibly in another chunk) draws the other half. Strokes: earth banks tinted by the bank biome, then water, then light
/// dashes that move downstream in <see cref="Phases"/> steps. Everything is computed in <see cref="Rebuild"/>; <see cref="_Draw"/>
/// only issues the precomputed draw calls; the dashes are drawn by a child, so a new flow phase redraws only them. With the water effect on (ADR 0016, <see cref="ApplyWater"/>) the water is drawn in
/// two strokes, a shallow edge and a narrower deep middle, over a foam stroke on its edge, and <c>river.gdshader</c> adds
/// sun glints and breaks the foam up; with it off the river is the single water stroke of before.
/// </summary>
public sealed partial class RiverLayer : Node2D
{
    /// <summary>Width of the bank stroke in pixels.</summary>
    public const float BankWidth = 14f;

    /// <summary>Width of the water stroke in pixels.</summary>
    public const float WaterWidth = 10f;

    /// <summary>Width of the highlight dashes in pixels.</summary>
    public const float HighlightWidth = 2f;

    /// <summary>Number of flow animation phases (one full dash period).</summary>
    public const int Phases = 4;

    /// <summary>Milliseconds one flow phase is shown.</summary>
    public const int PhaseMs = 250;

    // Each half-segment reaches this far past the midpoint, so the neighbour's half meets it without a seam.
    private const float Overlap = 1f;

    // Highlight dashes: length, period along the flow (moves Period / Phases px per phase) and offset to the left of the flow.
    private const float DashLength = 3f;
    private const float DashPeriod = 8f;
    private const float DashSide = 2f;

    private const int ChunkTiles = ChunkCoord.Size * ChunkCoord.Size;

    /// <summary>Width of the foam stroke under the water (its edge shows past the water).</summary>
    public const float FoamWidth = 12f;

    /// <summary>Width of the deep middle of the water.</summary>
    public const float DeepWidth = 4f;

    // Alpha marks the shader reads: water and foam strokes (river.gdshader).
    private const float WaterTag = 253f / 255f;
    private const float FoamTag = 254f / 255f;

    private static readonly Color _water = Color.FromHtml("#4A88CC");
    private static readonly Color _highlight = Color.FromHtml("#8FC3EC");

    // The water look in use (ApplyWater); a change bumps StyleVersion and every river redraws on its next phase.
    private static bool _styled;
    private static Color _shallow = _water;
    private static Color _deep = _water;
    private static Color _foam = _water;

    // Bank earth per land kind (meadow, forest, mountain, wasteland): the dark warm earth of the old river sides (#7A5C3E)
    // mixed with the biome's ground colour from tools/ArtGen/TileArt.cs and darkened.
    private static readonly Color[] _banks =
    [
        Bank("#6FAE4E"),
        Bank("#3F7F45"),
        Bank("#8C8C8A"),
        Bank("#C4A672"),
    ];

    private readonly short[] _links = new short[ChunkTiles];
    private readonly List<Vector2>[] _bankBuild = [[], [], [], []];
    private readonly List<Vector2> _waterBuild = [];
    private readonly List<Vector2>[] _dashBuild = [[], [], [], []];
    private readonly List<(Vector2 Centre, int Bank)> _discs = [];

    private Vector2[][] _bankLines = [[], [], [], []];
    private Vector2[] _waterLines = [];
    private Vector2[][] _dashes = [[], [], [], []];
    private ChunkCoord _coord;
    private int _phase;
    private int _drawnStyle = -1;

    // The flow dashes are drawn by a child, so a new flow phase redraws only them and not the whole ribbon.
    private readonly FlowDashes _flow;

    /// <summary>Creates an empty layer.</summary>
    public RiverLayer()
    {
        Array.Fill(_links, (short)-1);
        Material = WaterMaterial;
        _flow = new FlowDashes { Name = "Flow", River = this };
        AddChild(_flow);
    }

    /// <summary>The river water material shared by every river layer (parameters in <c>river.gdshader</c>).</summary>
    public static ShaderMaterial WaterMaterial { get; } = new() { Shader = GD.Load<Shader>("res://World/river.gdshader") };

    /// <summary>Version of the water look; bumped by <see cref="ApplyWater"/> when it changes.</summary>
    public static int StyleVersion { get; private set; }

    /// <summary>True while the water is drawn with depth, foam and glints.</summary>
    public static bool Styled => _styled;

    /// <summary>
    /// Sets the water look (ADR 0016): depth colours, foam and glints when <paramref name="on"/> and data exist, else the plain
    /// stroke. Cheap to call every frame; the rivers redraw only when the look changed.
    /// </summary>
    public static void ApplyWater(WaterSettings? water, bool on)
    {
        bool styled = on && water is not null;
        Color shallow = styled ? Color.FromHtml(water!.Shallow) : _water;
        Color deep = styled ? Color.FromHtml(water!.Deep) : _water;
        Color foam = styled ? Color.FromHtml(water!.Foam) : _water;
        if (styled != _styled || shallow != _shallow || deep != _deep || foam != _foam)
        {
            (_styled, _shallow, _deep, _foam) = (styled, shallow, deep, foam);
            StyleVersion++;
        }

        WaterMaterial.SetShaderParameter("enabled", styled ? 1f : 0f);
        if (water is not null)
        {
            WaterMaterial.SetShaderParameter("glint_color", Color.FromHtml(water.Glint));
            WaterMaterial.SetShaderParameter("glint_density", water.GlintDensity);
            WaterMaterial.SetShaderParameter("glint_speed", water.GlintSpeed);
            WaterMaterial.SetShaderParameter("foam_density", water.FoamDensity);
        }
    }

    /// <summary>Half-segments (one per link of a drawn tile) built by the last <see cref="Rebuild"/>.</summary>
    public int SegmentCount => _waterLines.Length / 2;

    /// <summary>River tiles drawn (explored river tiles of the chunk).</summary>
    public int TileCount => _discs.Count;

    /// <summary>Flow phase shown, 0..<see cref="Phases"/>-1.</summary>
    public int Phase => _phase;

    /// <summary>Bank colour of a land biome.</summary>
    public static Color BankColor(Biome biome) => _banks[BankIndex(biome)];

    /// <summary>
    /// Links of river tile (<paramref name="x"/>, <paramref name="y"/>): bit d (index into <see cref="TerrainMap.Directions"/>)
    /// is set for the downstream neighbour and for every neighbour whose own flow points at this tile. 0 for a tile that is no
    /// river or has no links (an isolated tile is drawn as a disc). Neighbours outside the map are not linked.
    /// </summary>
    public static int LinkMask(TerrainMap terrain, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        if (!terrain.Contains(x, y) || !terrain.IsRiver(x, y))
        {
            return 0;
        }

        IReadOnlyList<(int Dx, int Dy)> directions = TerrainMap.Directions;
        int mask = 0;
        int own = terrain.GetRiverDirection(x, y);
        if (own != TerrainMap.NoDirection && terrain.Contains(x + directions[own].Dx, y + directions[own].Dy))
        {
            mask |= 1 << own;
        }

        for (int d = 0; d < directions.Count; d++)
        {
            int nx = x + directions[d].Dx;
            int ny = y + directions[d].Dy;
            if (!terrain.Contains(nx, ny) || !terrain.IsRiver(nx, ny))
            {
                continue;
            }

            int flow = terrain.GetRiverDirection(nx, ny);
            if (flow != TerrainMap.NoDirection && nx + directions[flow].Dx == x && ny + directions[flow].Dy == y)
            {
                mask |= 1 << d;
            }
        }

        return mask;
    }

    /// <summary>
    /// Links drawn for tile (<paramref name="x"/>, <paramref name="y"/>) of this chunk (see <see cref="LinkMask"/>), or -1 when the
    /// tile is not drawn (no river, unexplored, or outside the chunk).
    /// </summary>
    public int DrawnLinks(int x, int y)
    {
        int lx = x - (_coord.X * ChunkCoord.Size);
        int ly = y - (_coord.Y * ChunkCoord.Size);
        return (uint)lx < ChunkCoord.Size && (uint)ly < ChunkCoord.Size ? _links[(ly * ChunkCoord.Size) + lx] : -1;
    }

    /// <summary>
    /// Recomputes the strokes of chunk <paramref name="coord"/> from the terrain; <paramref name="fogChunk"/> holds the fog state
    /// of each tile of the chunk (row-major, <see cref="FogState"/> values). Unexplored tiles draw nothing.
    /// </summary>
    public void Rebuild(GameWorld world, WorldArt art, ChunkCoord coord, ReadOnlySpan<byte> fogChunk)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(art);
        _coord = coord;
        Array.Fill(_links, (short)-1);
        _discs.Clear();
        _waterBuild.Clear();
        foreach (List<Vector2> lines in _bankBuild)
        {
            lines.Clear();
        }

        foreach (List<Vector2> dashes in _dashBuild)
        {
            dashes.Clear();
        }

        TerrainMap terrain = world.Map.Terrain;
        IReadOnlyList<(int Dx, int Dy)> directions = TerrainMap.Directions;
        int x0 = coord.X * ChunkCoord.Size;
        int y0 = coord.Y * ChunkCoord.Size;
        for (int ly = 0; ly < ChunkCoord.Size; ly++)
        {
            for (int lx = 0; lx < ChunkCoord.Size; lx++)
            {
                int local = (ly * ChunkCoord.Size) + lx;
                int x = x0 + lx;
                int y = y0 + ly;
                if (fogChunk[local] == (byte)FogState.Unknown || !terrain.Contains(x, y) || !terrain.IsRiver(x, y))
                {
                    continue;
                }

                int mask = LinkMask(terrain, x, y);
                _links[local] = (short)mask;
                int bank = BankIndex(terrain.GetBiome(x, y));
                Vector2 centre = Lifted(terrain, art, x, y);
                _discs.Add((centre, bank));
                int downstream = terrain.GetRiverDirection(x, y);
                for (int d = 0; d < directions.Count; d++)
                {
                    if ((mask & (1 << d)) == 0)
                    {
                        continue;
                    }

                    Vector2 other = Lifted(terrain, art, x + directions[d].Dx, y + directions[d].Dy);
                    Vector2 along = (other - centre).Normalized();
                    Vector2 end = ((centre + other) * 0.5f) + (along * Overlap);
                    _bankBuild[bank].Add(centre);
                    _bankBuild[bank].Add(end);
                    _waterBuild.Add(centre);
                    _waterBuild.Add(end);
                    if (d == downstream)
                    {
                        AddDashes(centre, end);
                    }
                    else
                    {
                        AddDashes(end, centre);
                    }
                }
            }
        }

        for (int b = 0; b < _bankBuild.Length; b++)
        {
            _bankLines[b] = [.. _bankBuild[b]];
        }

        for (int p = 0; p < Phases; p++)
        {
            _dashes[p] = [.. _dashBuild[p]];
        }

        _waterLines = [.. _waterBuild];
        QueueRedraw();
        _flow.QueueRedraw();
    }

    /// <summary>Drops every stroke (the chunk goes back to the pool).</summary>
    public void Clear()
    {
        Array.Fill(_links, (short)-1);
        _discs.Clear();
        _bankLines = [[], [], [], []];
        _dashes = [[], [], [], []];
        _waterLines = [];
        QueueRedraw();
        _flow.QueueRedraw();
    }

    /// <summary>Shows flow phase <paramref name="phase"/> (redraws only when it changes and there is a river to animate).</summary>
    public void SetPhase(int phase)
    {
        phase = ((phase % Phases) + Phases) % Phases;
        if (_drawnStyle != StyleVersion && _discs.Count > 0)
        {
            QueueRedraw();
        }

        if (phase == _phase)
        {
            return;
        }

        _phase = phase;
        if (_discs.Count > 0)
        {
            _flow.QueueRedraw();
        }
    }

    /// <summary>Flow phase for a clock reading in milliseconds (shared by every chunk so the river moves in step).</summary>
    public static int PhaseAt(ulong msec) => (int)(msec / PhaseMs % Phases);

    /// <inheritdoc/>
    public override void _Draw()
    {
        _drawnStyle = StyleVersion;
        if (_discs.Count == 0)
        {
            return;
        }

        for (int b = 0; b < _bankLines.Length; b++)
        {
            if (_bankLines[b].Length > 0)
            {
                DrawMultiline(_bankLines[b], _banks[b], BankWidth, antialiased: false);
            }
        }

        // Discs at the tile centres round the joins of bends (and are the whole river of an isolated tile).
        foreach ((Vector2 centre, int bank) in _discs)
        {
            DrawCircle(centre, BankWidth / 2f, _banks[bank], filled: true, width: -1f, antialiased: false);
        }

        if (_styled)
        {
            DrawWater(FoamWidth, _foam with { A = FoamTag });
        }

        DrawWater(WaterWidth, _shallow with { A = WaterTag });
        if (_styled)
        {
            DrawWater(DeepWidth, _deep with { A = WaterTag });
        }

    }

    // The light dashes of the current flow phase, over the water.
    private void DrawFlow(Node2D canvas)
    {
        if (_dashes[_phase].Length > 0)
        {
            canvas.DrawMultiline(_dashes[_phase], _highlight, HighlightWidth, antialiased: false);
        }
    }

    private sealed partial class FlowDashes : Node2D
    {
        public RiverLayer? River { get; set; }

        public override void _Draw() => River?.DrawFlow(this);
    }

    // One stroke of the ribbon: the half-segments and the discs at the tile centres.
    private void DrawWater(float width, Color colour)
    {
        if (_waterLines.Length > 0)
        {
            DrawMultiline(_waterLines, colour, width, antialiased: false);
        }

        foreach ((Vector2 centre, _) in _discs)
        {
            DrawCircle(centre, width / 2f, colour, filled: true, width: -1f, antialiased: false);
        }
    }

    // Short light dashes along the flow from `from` to `to`, shifted a little to the left of the flow; one list per phase, each
    // phase moving the dashes DashPeriod / Phases pixels downstream.
    private void AddDashes(Vector2 from, Vector2 to)
    {
        Vector2 delta = to - from;
        float length = delta.Length();
        if (length < 1f)
        {
            return;
        }

        Vector2 along = delta / length;
        Vector2 side = new Vector2(along.Y, -along.X) * DashSide;
        for (int phase = 0; phase < Phases; phase++)
        {
            List<Vector2> dashes = _dashBuild[phase];
            for (float start = (phase * DashPeriod / Phases) - DashPeriod; start < length; start += DashPeriod)
            {
                float a = Math.Max(start, 0f);
                float b = Math.Min(start + DashLength, length);
                if (b - a < 1f)
                {
                    continue;
                }

                dashes.Add(from + side + (along * a));
                dashes.Add(from + side + (along * b));
            }
        }
    }

    // Lifted centre of a tile's top face (the neighbour of a link may lie in another chunk; the terrain is global).
    private static Vector2 Lifted(TerrainMap terrain, WorldArt art, int x, int y)
    {
        int height = art.VisualHeight(terrain.GetBiome(x, y), terrain.GetFeatures(x, y), terrain.GetHeight(x, y));
        (int px, int py) = IsoProjection.TileCenter(x, y, height);
        return new Vector2(px, py);
    }

    private static int BankIndex(Biome biome) => biome switch
    {
        Biome.Forest => 1,
        Biome.Mountain => 2,
        Biome.Wasteland => 3,
        _ => 0,
    };

    private static Color Bank(string biomeGround) => Color.FromHtml("#7A5C3E").Lerp(Color.FromHtml(biomeGround), 0.3f).Darkened(0.2f);
}
