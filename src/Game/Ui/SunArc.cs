using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The day's arc at the clock of the top bar (UI v2 wave 3, FINAL-SPEC §5.1): 22 × 16, a dotted half circle over the horizon line,
/// drawn solid in the accent up to the hour (the day runs from 06:00 to 22:00) with the sun and its glow at the end; at night the
/// sun sits on the horizon, dimmed.
/// </summary>
public partial class SunArc : Control
{
    private const int DayStart = 6;
    private const int DayEnd = 22;
    private const int Steps = 16;

    private float _minutes = 12 * 60;

    /// <summary>An arc; the clock sets the time.</summary>
    public SunArc()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        UiTheme.StyleChanged += QueueRedraw;
    }

    /// <summary>Sets the time of day (hours and minutes).</summary>
    public void SetTime(int hour, int minute)
    {
        float minutes = (hour * 60) + minute;
        if (!Mathf.IsEqualApprox(minutes, _minutes))
        {
            _minutes = minutes;
            QueueRedraw();
        }
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= QueueRedraw;

    public override Vector2 _GetMinimumSize() => new(Tok.SpaceXl - 2, Tok.SpaceL);

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        var centre = new Vector2(w / 2, h - 2);
        float r = (w / 2) - 2;
        float day = Math.Clamp((_minutes - (DayStart * 60)) / ((DayEnd - DayStart) * 60f), 0f, 1f);
        bool night = _minutes < DayStart * 60 || _minutes > DayEnd * 60;
        Color line = HudDraw.Hud.LineStrong;
        Color accent = HudDraw.Hud.Accent;

        // The dotted half circle, then the part the sun has walked.
        for (int i = 0; i < Steps; i += 2)
        {
            DrawArc(centre, r, Mathf.Pi + (Mathf.Pi * i / Steps), Mathf.Pi + (Mathf.Pi * (i + 1) / Steps), 2, line, 1.2f, antialiased: true);
        }

        if (day > 0 && !night)
        {
            DrawArc(centre, r, Mathf.Pi, Mathf.Pi + (Mathf.Pi * day), Steps, accent, 1.2f, antialiased: true);
        }

        DrawLine(new Vector2(0, h - 1.5f), new Vector2(w, h - 1.5f), line, 1f);
        float angle = Mathf.Pi + (Mathf.Pi * (night ? 0 : day));
        Vector2 sun = night ? new Vector2(centre.X, h - 2) : centre + new Vector2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
        Color glow = HudDraw.Hud.AccentLight with { A = night ? 0.12f : 0.3f };
        DrawCircle(sun, 4.2f, glow);
        DrawCircle(sun, 2.6f, night ? HudDraw.Hud.Muted : HudDraw.Hud.AccentLight);
    }
}
