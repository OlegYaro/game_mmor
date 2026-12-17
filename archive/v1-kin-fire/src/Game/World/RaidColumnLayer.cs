using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Step 3b wave 3б.3 (VIS-25, WLD-11): the column of a raid walking in and the survivors walking away, drawn over the fog
/// (<see cref="Atmosphere.OverFogZ"/>, a child of <see cref="WorldView"/>). The world layers draw nobody on land the player has not explored,
/// and a raid appears dozens of tiles out, so this layer draws each fighter there as a small dark figure with its dust, and a flicker of
/// torchlight over every third as the light fails (<see cref="RaidApproachRules.IsDusk"/>; torches also burn over fighters on explored land,
/// where the combat layer draws the figure itself). The figures leave the fog's edge as they come into the explored land and the combat
/// layer takes them over. Only a look: nothing here touches the simulation.
/// </summary>
public sealed partial class RaidColumnLayer : Node2D
{
    // [на глаз] The dark figure: body and head in pixels, its colour; a walk-in is a little darker than a retreat (the loaded ones are paler).
    private static readonly Color _figure = new(0.10f, 0.08f, 0.09f, 0.92f);
    private static readonly Color _loaded = new(0.20f, 0.14f, 0.10f, 0.92f);
    private static readonly Color _shadow = new(0f, 0f, 0f, 0.28f);
    private static readonly Vector2 _body = new(3f, 6f);
    private static readonly Vector2 _head = new(2f, 2f);

    // [на глаз] The dust of the column: puffs a second's walk behind a figure, their colour, the radius they start with and grow by.
    private static readonly Color _dust = new(0.52f, 0.40f, 0.26f, 0.42f);
    private const int DustPuffs = 3;
    private const float DustRadiusFrom = 3f;
    private const float DustRadiusStep = 2.5f;
    private const float DustRise = 4f;
    private const float DustWindX = 5f;

    // [на глаз] A torch: the flame (a flicker of two colours) held this high over the feet, and its halo's radius and colour.
    private static readonly Color _flameHot = new(1.00f, 0.86f, 0.38f, 1f);
    private static readonly Color _flameCool = new(0.95f, 0.45f, 0.12f, 1f);
    private static readonly Color _halo = new(1.00f, 0.62f, 0.22f, 0.22f);
    private const float TorchHeight = 9f;
    private const float HaloRadius = 11f;

    private readonly List<ColumnFigure> _figures = [];
    private readonly List<Vector2> _spots = [];
    private WorldView? _view;
    private Simulation? _sim;
    private bool _dusk;

    /// <summary>When set, dusk (torches) shown instead of what the game clock says (review screenshots and smoke tests).</summary>
    public bool? ForcedDusk { get; set; }

    /// <summary>Fighters of raids on the map now (tests and smoke read it).</summary>
    public int FigureCount => _figures.Count;

    /// <summary>Fighters drawn here as a figure with its dust now: those on unexplored land.</summary>
    public int InFogCount => _figures.Count(f => f.InFog);

    /// <summary>Torches burning now.</summary>
    public int TorchCount => _dusk ? _figures.Count(f => f.Torch) : 0;

    /// <summary>True while the light is failing and the torches burn.</summary>
    public bool Dusk => _dusk;

    /// <summary>Starts following <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
        ZIndex = Atmosphere.OverFogZ;
        ZAsRelative = false;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Reads the column from the simulation now (every frame while a raid is on the map); public for tests and the review screenshots.</summary>
    public void Refresh()
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            _sim = sim;
            _figures.Clear();
        }

        bool had = _figures.Count > 0;
        if (sim?.World is not { } world || !_view!.IsBound || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            _figures.Clear();
            if (had)
            {
                QueueRedraw();
            }

            return;
        }

        RaidApproachRules.Column(sim, _figures);
        _dusk = ForcedDusk ?? RaidApproachRules.IsDusk(sim.Now.Hour, sim.Calendar.NightStartHour);
        _spots.Clear();
        foreach (ColumnFigure figure in _figures)
        {
            Vector2 feet = EntityMotion.GroundPoint(figure.Position);
            _spots.Add(feet - new Vector2(0, EntityMotion.Lift(world, art, figure.TileX, figure.TileY)));
        }

        if (had || _figures.Count > 0)
        {
            // The walkers and the flames move all the time: redraw while anybody is on the map, once more after the last one left.
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_view is null)
        {
            return;
        }

        Rect2 view = _view.Camera.VisibleWorldRect.Grow(32f);
        double seconds = Time.GetTicksMsec() / 1000.0;
        for (int i = 0; i < _figures.Count; i++)
        {
            Vector2 at = _spots[i].Floor();
            if (!view.HasPoint(at))
            {
                continue;
            }

            ColumnFigure figure = _figures[i];
            if (figure.InFog)
            {
                DrawWalker(at, figure, seconds);
            }

            if (_dusk && figure.Torch)
            {
                DrawTorch(at, figure.Entity.Index, seconds);
            }
        }
    }

    // A small dark figure on its shadow, with the puffs of its dust rising behind it.
    private void DrawWalker(Vector2 at, ColumnFigure figure, double seconds)
    {
        for (int p = DustPuffs - 1; p >= 0; p--)
        {
            // Each puff is a step older than the one before: further back, higher, wider and thinner.
            float t = (p + 1f) / (DustPuffs + 1f);
            float sway = MathF.Sin((float)(seconds * 1.7) + (figure.Entity.Index * 1.3f) + p) * 1.5f;
            Vector2 where = at + new Vector2((DustWindX * (p + 1)) + sway, -DustRise * (p + 1));
            DrawCircle(where, DustRadiusFrom + (DustRadiusStep * p), _dust with { A = _dust.A * (1f - t) });
        }

        DrawSetTransform(at, 0f, new Vector2(1f, 0.5f));
        DrawCircle(Vector2.Zero, 4f, _shadow);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        Color colour = figure.Retreating ? _loaded : _figure;
        DrawRect(new Rect2(at + new Vector2(-_body.X / 2f, -_body.Y), _body), colour);
        DrawRect(new Rect2(at + new Vector2(-_head.X / 2f, -_body.Y - _head.Y), _head), colour);
    }

    // A flame held over the feet, flickering between two colours, in a soft halo; each torch flickers on its own beat.
    private void DrawTorch(Vector2 at, int index, double seconds)
    {
        float beat = (MathF.Sin((float)(seconds * 11.0) + (index * 2.1f)) + 1f) / 2f;
        Vector2 flame = at + new Vector2(3f, -TorchHeight);
        DrawCircle(flame, HaloRadius + (beat * 2f), _halo with { A = _halo.A * (0.7f + (0.3f * beat)) });
        DrawRect(new Rect2(flame + new Vector2(-1f, -2f), new Vector2(2f, 3f)), _flameCool.Lerp(_flameHot, beat));
        DrawRect(new Rect2(flame + new Vector2(0f, 1f), new Vector2(1f, 3f)), _figure);
    }
}
