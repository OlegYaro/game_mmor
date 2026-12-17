using Core.Fog;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Step 3b wave 3б.3 (A2-12, WLD-11): the traces of the raids on the ground, under the objects (a child of <see cref="WorldView.GroundFx"/>).
/// Only a look: nothing is stored, saved or written into the tiles; Core does not know it.
/// <list type="bullet">
/// <item><description>The town trail: dark trampled grass and footprints along the tiles the retreating raiders walked over in the town
/// (<see cref="RaidTrailRules"/>), fading over two game days. Each print has a pale rim, so it reads on grass and on stone alike.</description></item>
/// <item><description>The war paths of the camps worn by their raids (<see cref="MinimapMarks.WornWarPaths"/>): a strip of trodden grass along the
/// path, only on the tiles the player has explored.</description></item>
/// </list>
/// The ground plan is rebuilt once a second of game time (<see cref="PlanTicks"/>); the sign at the end of the town trail is the
/// <see cref="TrailSign"/>'s, which asks <see cref="Town"/> and <see cref="SignAt"/>.
/// </summary>
public sealed partial class RaidTrailLayer : Node2D
{
    /// <summary>Game ticks between two plans (the simulation runs 10 ticks a second).</summary>
    public const int PlanTicks = 10;

    // [на глаз] The look of the town trail: the trampled band under the prints, the dark print and its pale rim (alpha at full strength).
    private static readonly Color _band = new(0.16f, 0.12f, 0.06f, 0.42f);
    private static readonly Color _patch = new(0.12f, 0.08f, 0.04f, 0.42f);
    private static readonly Color _print = new(0.07f, 0.045f, 0.025f, 0.92f);
    private static readonly Color _rim = new(0.95f, 0.88f, 0.68f, 0.55f);
    private const float BandWidth = 9f;
    private const float PatchRadius = 8f;

    // [на глаз] The strip of a worn war path: a wide trodden edge and a bare middle (alpha), their widths in pixels.
    private static readonly Color _stripEdge = new(0.58f, 0.44f, 0.25f, 0.34f);
    private static readonly Color _stripMiddle = new(0.50f, 0.36f, 0.19f, 0.52f);
    private const float StripEdgeWidth = 13f;
    private const float StripMiddleWidth = 6f;

    // [на глаз] The faintest a town trail is drawn while it still lies there (of its full look): it fades to this, then goes.
    private const float FaintestShare = 0.25f;

    private readonly List<Vector2> _printPoints = [];
    private readonly List<Vector2> _printDirs = [];
    private readonly List<Vector2> _bandPoints = [];
    private readonly List<List<Vector2>> _strips = [];
    private WorldView? _view;
    private Simulation? _sim;
    private long _step = -1;
    private TownTrail? _town;
    private Vector2 _signAt;
    private int _signIndex = -1;
    private string _signature = string.Empty;

    /// <summary>The town trail shown now, or null (no raid retreated through the town, or it has faded).</summary>
    public TownTrail? Town => _town;

    /// <summary>
    /// World point where the trail's sign stands (valid while <see cref="HasSign"/>): step 4 wave 4.1 (AX48 (в)), the last tile of the town
    /// trail the player has explored, not its end, which may lie under the fog.
    /// </summary>
    public Vector2 SignAt => _signAt;

    /// <summary>The town trail is shown and one of its tiles is explored, so its sign has a place (<see cref="SignAt"/>).</summary>
    public bool HasSign => _town is not null && _signIndex >= 0;

    /// <summary>Footprints drawn now (tests and smoke read it).</summary>
    public int PrintCount => _town is null ? 0 : _printPoints.Count;

    /// <summary>Runs of trodden grass drawn now, along the worn war paths (tests and smoke read it).</summary>
    public int StripCount => _strips.Count;

    /// <summary>Starts following <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Clear();
        _view = view;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Brings the drawing in line with the simulation (once per <see cref="PlanTicks"/>); public for tests and the review screenshots.</summary>
    public void Refresh(bool force = false)
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            Clear();
            _sim = sim;
        }

        if (sim?.World is not { } world || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return;
        }

        long step = sim.Tick / PlanTicks;
        if (step == _step && !force)
        {
            return;
        }

        _step = step;
        TownTrail? town = RaidTrailRules.Of(sim);
        IReadOnlyList<IReadOnlyList<int>> paths = MinimapMarks.WornWarPaths(sim);
        int signIndex = town is { } t ? RaidTrailRules.SignIndex(t, world.Fog.IsExplored) : -1;
        // The fade shows in 1/20ths, so the drawing is rebuilt at most that often; a new trail, a path that grew or was seen further, or
        // a trail tile explored that moves the sign rebuilds it at once.
        string signature = $"{town?.LaidTick}:{town?.Points.Count}:{signIndex}:{(int)((town?.Strength ?? 0f) * 20f)}:{string.Join(',', paths.Select(p => p.Count))}";
        if (signature == _signature)
        {
            return;
        }

        _signature = signature;
        _town = town;
        _signIndex = signIndex;
        PlanTown(world, art, sim.Seed);
        PlanStrips(world, art, paths);
        QueueRedraw();
    }

    public override void _ExitTree() => Clear();

    /// <summary>Forgets everything drawn (a new game).</summary>
    public void Clear()
    {
        _town = null;
        _signIndex = -1;
        _sim = null;
        _step = -1;
        _signature = string.Empty;
        _printPoints.Clear();
        _printDirs.Clear();
        _bandPoints.Clear();
        _strips.Clear();
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (List<Vector2> strip in _strips)
        {
            DrawPolyline([.. strip], _stripEdge, StripEdgeWidth, antialiased: false);
            DrawPolyline([.. strip], _stripMiddle, StripMiddleWidth, antialiased: false);
        }

        if (_town is not { } town)
        {
            return;
        }

        float look = FaintestShare + ((1f - FaintestShare) * town.Strength);
        if (_bandPoints.Count > 1)
        {
            DrawPolyline([.. _bandPoints], _band with { A = _band.A * look }, BandWidth, antialiased: false);
        }

        for (int i = 0; i < _printPoints.Count; i++)
        {
            Vector2 at = _printPoints[i].Floor();
            if (i % 2 == 0)
            {
                // Trampled grass round every other print: a flat dark ellipse.
                DrawSetTransform(at, 0f, new Vector2(1f, 0.5f));
                DrawCircle(Vector2.Zero, PatchRadius, _patch with { A = _patch.A * look });
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }

            // A boot print: a pale rim under a dark sole and a toe pointing the way the raiders went.
            Vector2 ahead = _printDirs[i] * 3f;
            DrawRect(new Rect2(at - new Vector2(4, 3), new Vector2(9, 7)), _rim with { A = _rim.A * look });
            DrawRect(new Rect2(at - new Vector2(2, 1), new Vector2(5, 3)), _print with { A = _print.A * look });
            DrawRect(new Rect2((at + ahead - new Vector2(1, 1)).Floor(), new Vector2(3, 2)), _print with { A = _print.A * look });
        }
    }

    // The town trail's prints and the band joining its tiles, in world pixels.
    private void PlanTown(GameWorld world, WorldArt art, ulong seed)
    {
        _printPoints.Clear();
        _printDirs.Clear();
        _bandPoints.Clear();
        if (_town is not { } town)
        {
            return;
        }

        foreach (TrailPrint print in RaidTrailRules.PrintsOf(town, seed))
        {
            _printPoints.Add(EntityMotion.PointOfTileUnits(world, art, print.X, print.Y));
            Vector2 screen = new((print.DirX - print.DirY) * (float)Core.Geometry.IsoProjection.HalfWidth, (print.DirX + print.DirY) * (float)Core.Geometry.IsoProjection.HalfHeight);
            _printDirs.Add(screen.LengthSquared() < 1e-6f ? Vector2.Up : screen.Normalized());
        }

        // The band runs through the tiles in walking order, but never across a gap the trail did not cover.
        (int px, int py) = (town.Points[0].X, town.Points[0].Y);
        _bandPoints.Add(EntityMotion.PointOfTileUnits(world, art, px, py));
        for (int i = 1; i < town.Points.Count; i++)
        {
            (int x, int y) = town.Points[i];
            if (Math.Max(Math.Abs(x - px), Math.Abs(y - py)) <= RaidTrailRules.LinkTiles)
            {
                _bandPoints.Add(EntityMotion.PointOfTileUnits(world, art, x, y));
            }

            (px, py) = (x, y);
        }

        // Step 4 wave 4.1 (AX48 (в)): the sign at the last explored tile, never over the fog (no explored tile: no sign, HasSign).
        (int signX, int signY) = _signIndex >= 0 ? town.Points[_signIndex] : (town.EndX, town.EndY);
        _signAt = EntityMotion.PointOfTileUnits(world, art, signX, signY);
    }

    // The trodden strip of every worn war path: a point a tile along it, skipping what the player has not explored.
    private void PlanStrips(GameWorld world, WorldArt art, IReadOnlyList<IReadOnlyList<int>> paths)
    {
        _strips.Clear();
        int size = world.Size;
        foreach (IReadOnlyList<int> path in paths)
        {
            List<Vector2>? strip = null;
            for (int i = 1; i < path.Count; i++)
            {
                (float ax, float ay) = (path[i - 1] % size, path[i - 1] / size);
                (float bx, float by) = (path[i] % size, path[i] / size);
                int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(bx - ax), MathF.Abs(by - ay))));
                for (int s = 0; s <= steps; s++)
                {
                    float x = ax + ((bx - ax) * s / steps);
                    float y = ay + ((by - ay) * s / steps);
                    // The way between two nodes is a straight line here: it is not trodden where it would run over water or the unseen.
                    (int tx, int ty) = ((int)MathF.Round(x), (int)MathF.Round(y));
                    if (world.Fog.GetState(tx, ty) == FogState.Unknown || world.Map.Terrain.IsWater(tx, ty))
                    {
                        Close(ref strip);
                        continue;
                    }

                    (strip ??= []).Add(EntityMotion.PointOfTileUnits(world, art, x, y));
                }
            }

            Close(ref strip);
        }

        void Close(ref List<Vector2>? run)
        {
            if (run is { Count: > 1 })
            {
                _strips.Add(run);
            }

            run = null;
        }
    }
}
