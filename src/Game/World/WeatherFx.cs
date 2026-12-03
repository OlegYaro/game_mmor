using Core.Sim;
using Game.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Q22 (VIS-19): the weather over the world as a picture, nothing more: rain in thin slanted streaks under a cooler sky, a
/// thunderstorm with heavier rain, a darker sky and a lightning flash now and then, a blizzard of snow driven sideways through
/// whitened air. The day's weather comes from <see cref="WeatherRules"/> (the world's seed, the day, the hour, the winter); it
/// fades in and out, and a new kind waits until the old one has faded. Drawn over the visible part of the world just under the
/// colour grade, with streaks of a fixed size on screen at any zoom; the count follows the effects quality. «Погода» in the settings
/// (<see cref="UserSettings.Weather"/>) turns it off. Reads Core only; it never changes the simulation, and no mechanics depend on it.
/// </summary>
public partial class WeatherFx : Node2D
{
    /// <summary>Z of the weather: over the fog (100) and the mist, under the colour grade (<see cref="Atmosphere.PostFxZ"/>).</summary>
    public const int WeatherZ = Atmosphere.PostFxZ - 1;

    // [на глаз] How fast the shown strength follows the day's weather (per second).
    private const float FadePerSecond = 0.5f;

    // [на глаз] Streaks or flakes at full strength and the best quality; the quality scales them.
    private const int RainDrops = 260;
    private const int StormDrops = 420;
    private const int BlizzardFlakes = 360;

    // [на глаз] Lightning: seconds between strikes at full strength, the flash's length and its brightest white (kept mild).
    private const float StrikeMin = 5f;
    private const float StrikeMax = 14f;
    private const float FlashSeconds = 0.35f;
    private const float FlashAlpha = 0.3f;

    private WorldView? _view;
    private double _time;
    private float _strength;
    private WeatherKind _kind;
    private float _flash;
    private float _nextStrike = StrikeMin;
    private Vector2[] _bolt = [];
    private LifeMath.Dice _dice = new(0x3EA7u);

    /// <summary>The weather shown now (after the fades).</summary>
    public WeatherNow Current => new(_kind, _strength);

    /// <summary>The weather the day asks for now (before the fades); clear when «Погода» is off.</summary>
    public WeatherNow Target { get; private set; } = WeatherNow.Clear;

    /// <summary>A weather shown whatever the day says (review shots and the smoke); null follows the day.</summary>
    public WeatherNow? Forced { get; set; }

    /// <summary>Streaks or flakes drawn in the last frame.</summary>
    public int Drops { get; private set; }

    /// <summary>Lightning strikes since the start (the smoke).</summary>
    public int Strikes { get; private set; }

    /// <summary>Starts following <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
        ZIndex = WeatherZ;
    }

    /// <summary>Jumps to the target weather at once (review shots and the smoke).</summary>
    public void Settle()
    {
        Target = TargetNow();
        _kind = Target.Kind;
        _strength = Target.Strength;
    }

    public override void _Process(double delta) => Advance(delta);

    /// <summary>Moves the weather on by <paramref name="delta"/> seconds; public for the smoke.</summary>
    public void Advance(double delta)
    {
        _time += delta;
        float step = (float)delta;
        Target = TargetNow();

        // A new kind waits until the old one has faded away.
        float goal = Target.Kind == _kind || _strength <= 0f ? Target.Strength : 0f;
        if (_strength <= 0f)
        {
            _kind = Target.Kind;
        }

        _strength = goal > _strength ? Math.Min(goal, _strength + (FadePerSecond * step)) : Math.Max(goal, _strength - (FadePerSecond * step));
        // Q25: at «Тряска и вспышки: нет» the storm keeps its rain and dark sky but never strikes.
        if (_kind == WeatherKind.Storm && _strength > 0.6f && ShakeRules.Lightning(Sim.UserSettings.Shake) > 0f)
        {
            _nextStrike -= step * _strength;
            if (_nextStrike <= 0f)
            {
                Strike();
            }
        }

        _flash = Math.Max(0f, _flash - (step / FlashSeconds));
        Drops = _strength > 0f ? (int)(Capacity(_kind) * QualityShare() * _strength) : 0;
        Visible = _view is not null && (_strength > 0f || _flash > 0f);
        if (Visible)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_view is null)
        {
            return;
        }

        Rect2 rect = _view.Camera.VisibleWorldRect;
        float screenWidth = Math.Max(1f, GetViewportRect().Size.X);
        float px = rect.Size.X / screenWidth;
        DrawRect(rect, Sky(_kind, _strength));
        float t = (float)(_time % 10000.0);
        for (int i = 0; i < Drops; i++)
        {
            float u = Unit(i, 1), v = Unit(i, 2), pace = 0.75f + (0.5f * Unit(i, 3));
            switch (_kind)
            {
                case WeatherKind.Blizzard:
                {
                    // Flakes driven sideways with a little sway, a square of 1 or 2 screen pixels.
                    float y = Frac(v + (t * 0.32f * pace));
                    float x = Frac(u + (t * 0.55f * pace) + (0.02f * MathF.Sin((t * 3f) + (i * 0.7f))));
                    float size = (i % 3 == 0 ? 2f : 1f) * px;
                    DrawRect(new Rect2(rect.Position + new Vector2(x * rect.Size.X, y * rect.Size.Y), new Vector2(size, size)), new Color(1f, 1f, 1f, 0.85f));
                    break;
                }

                default:
                {
                    // Streaks falling with a slant (the storm's wind is stronger), a fixed length on screen.
                    bool storm = _kind == WeatherKind.Storm;
                    float slant = storm ? 0.35f : 0.12f;
                    float y = Frac(v + (t * (storm ? 2.3f : 1.6f) * pace));
                    float x = Frac(u - (y * slant * rect.Size.Y / rect.Size.X));
                    Vector2 top = rect.Position + new Vector2(x * rect.Size.X, y * rect.Size.Y);
                    float length = (storm ? 14f : 10f) * px;
                    Vector2 down = new Vector2(-slant, 1f).Normalized() * length;
                    DrawLine(top, top + down, new Color(0.78f, 0.85f, 0.96f, storm ? 0.55f : 0.45f), px);
                    break;
                }
            }
        }

        if (_flash > 0f)
        {
            DrawRect(rect, new Color(1f, 1f, 0.97f, _flash * FlashAlpha * ShakeRules.Lightning(Sim.UserSettings.Shake)));
            if (_flash > 0.5f && _bolt.Length > 1)
            {
                Vector2[] points = new Vector2[_bolt.Length];
                for (int k = 0; k < _bolt.Length; k++)
                {
                    points[k] = rect.Position + (_bolt[k] * rect.Size);
                }

                DrawPolyline(points, new Color(1f, 1f, 0.92f, 0.9f), 2f * px);
            }
        }
    }

    /// <summary>The tint laid over the world by a weather at a strength: cooler for rain, dark for a storm, white for a blizzard.</summary>
    public static Color Sky(WeatherKind kind, float strength) => kind switch
    {
        WeatherKind.Rain => new Color(0.10f, 0.13f, 0.20f, 0.10f * strength),
        WeatherKind.Storm => new Color(0.05f, 0.06f, 0.11f, 0.24f * strength),
        WeatherKind.Blizzard => new Color(0.90f, 0.94f, 1f, 0.18f * strength),
        _ => new Color(0f, 0f, 0f, 0f),
    };

    // Streaks or flakes of a kind at full strength.
    private static int Capacity(WeatherKind kind) => kind switch
    {
        WeatherKind.Rain => RainDrops,
        WeatherKind.Storm => StormDrops,
        WeatherKind.Blizzard => BlizzardFlakes,
        _ => 0,
    };

    // The share of the streaks the effects quality draws.
    private static float QualityShare() => UserSettings.Effects switch
    {
        EffectsQuality.Low => 0.4f,
        EffectsQuality.Medium => 0.7f,
        _ => 1f,
    };

    // The weather the day asks for: the forced one, nothing when «Погода» is off or there is no world, else the rules.
    private WeatherNow TargetNow()
    {
        if (Forced is { } forced)
        {
            return forced;
        }

        if (!UserSettings.Weather || _view?.Simulation is not { World: not null } sim)
        {
            return WeatherNow.Clear;
        }

        CalendarDate now = sim.Now;
        return WeatherRules.At(sim.Seed, now.Day, now.Hour + (now.Minute / 60f), Core.Economy.Seasons.IsWinter(sim));
    }

    // A lightning strike: the flash and a jagged bolt from the top of the screen down to somewhere in its upper half.
    private void Strike()
    {
        Strikes++;
        _flash = 1f;
        _nextStrike = _dice.Range(StrikeMin, StrikeMax);
        int steps = 6 + _dice.Below(4);
        float x = _dice.Range(0.15f, 0.85f);
        float bottom = _dice.Range(0.3f, 0.55f);
        _bolt = new Vector2[steps + 1];
        for (int k = 0; k <= steps; k++)
        {
            _bolt[k] = new Vector2(x, bottom * k / steps);
            x += _dice.Range(-0.03f, 0.03f);
        }
    }

    // A value in [0, 1) for drop i and a salt, the same every frame.
    private static float Unit(int i, uint salt) => (LifeMath.Hash(i, 100 + salt) % 10007) / 10007f;

    private static float Frac(float x) => x - MathF.Floor(x);
}
