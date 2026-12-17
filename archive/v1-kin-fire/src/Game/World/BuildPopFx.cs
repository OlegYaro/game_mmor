using Game.Ui;
using Godot;

namespace Game.World;

/// <summary>
/// Q14 (A1-36): the one-shot over a finished building — a ring of dust puffs drifting out from its footprint and, for the player's
/// building, the words of what it gave («+2 места») rising over the roof. Drawn in code over the world (like the floating text),
/// it frees itself after <see cref="BuildJuice.LabelSeconds"/>.
/// </summary>
public partial class BuildPopFx : Node2D
{
    // Light dust of the ground, a little see-through.
    private static readonly Color _dust = new(0.86f, 0.80f, 0.68f, 0.75f);

    // The text is drawn at twice the size and scaled down, as the floating text does, so it stays sharp at the default 2x zoom.
    private const float TextScale = 0.5f;

    private readonly float _halfWidth;
    private readonly float _roof;
    private readonly string _text;
    private Label? _label;
    private double _age;

    /// <summary>A pop for a footprint <paramref name="halfWidth"/> pixels wide each side, <paramref name="roof"/> pixels high, with <paramref name="text"/> (empty: dust only).</summary>
    public BuildPopFx(float halfWidth, float roof, string text)
    {
        _halfWidth = Math.Max(8f, halfWidth);
        _roof = roof;
        _text = text;
        Name = "BuildPop";
        ZIndex = FloatingText.ZLayer;
        ZAsRelative = false;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public BuildPopFx()
        : this(16f, 32f, string.Empty)
    {
    }

    /// <summary>The words shown over the roof (smoke tests read it).</summary>
    public string Text => _text;

    public override void _Ready()
    {
        if (_text.Length == 0)
        {
            return;
        }

        _label = new Label
        {
            Text = _text,
            Scale = new Vector2(TextScale, TextScale),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = UiTheme.Hud,
            ThemeTypeVariation = UiTheme.WorldPopupText,
        };
        AddChild(_label);
    }

    public override void _Process(double delta)
    {
        _age += delta;
        if (_age >= BuildJuice.LabelSeconds)
        {
            QueueFree();
            return;
        }

        float t = (float)(_age / BuildJuice.LabelSeconds);
        if (_label is not null)
        {
            Vector2 size = _label.GetCombinedMinimumSize() * TextScale;
            _label.Position = new Vector2(-size.X / 2, -_roof - size.Y - (18f * t));
            _label.Modulate = Colors.White with { A = t < 0.7f ? 1f : 1f - ((t - 0.7f) / 0.3f) };
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        // The dust settles in the first half of the pop's life.
        float t = (float)Math.Min(1.0, _age / (BuildJuice.LabelSeconds * 0.5));
        if (t >= 1f)
        {
            return;
        }

        for (int i = 0; i < BuildJuice.DustPuffs; i++)
        {
            (double x, double y) = BuildJuice.PuffAt(i, t);
            var at = new Vector2((float)x * _halfWidth, ((float)y * _halfWidth) - (6f * t));
            float radius = 3f + (5f * t);
            DrawCircle(at, radius, _dust with { A = _dust.A * (1f - t) });
        }
    }
}
