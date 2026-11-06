using Godot;

namespace Game.Ui.Kit;

/// <summary>The fills of <see cref="Bar"/>.</summary>
public enum BarKind
{
    /// <summary>Green: health, a cycle, a filled store that is fine.</summary>
    Good = 0,

    /// <summary>Amber: near the limit.</summary>
    Warn = 1,

    /// <summary>Red: low health, a full store.</summary>
    Bad = 2,

    /// <summary>Brass: a quantity without a judgement (the strength of a squad).</summary>
    Neutral = 3,
}

/// <summary>
/// A bar of the Kit (iteration 2, В2): a value of a maximum in one of four fills, without the percent text (the number goes in a
/// label or the tooltip next to it). <see cref="KindFor"/> picks warn from 80 % and bad at 100 % (the storage cells, B3).
/// </summary>
public partial class Bar : ProgressBar
{
    /// <summary>A bar with the id <paramref name="id"/>.</summary>
    public Bar(string id, BarKind kind = BarKind.Good)
    {
        KitIds.Set(this, id);
        ShowPercentage = false;
        MinValue = 0;
        MouseFilter = MouseFilterEnum.Pass;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        CustomMinimumSize = new Vector2(Tok.IconXl, Tok.SpaceM);
        Kind = kind;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public Bar()
        : this("Bar")
    {
    }

    /// <summary>The fill.</summary>
    public BarKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            ThemeTypeVariation = value switch
            {
                BarKind.Warn => UiTheme.WarnBar,
                BarKind.Bad => UiTheme.BadBar,
                BarKind.Neutral => UiTheme.NeutralBar,
                _ => string.Empty,
            };
        }
    }

    private BarKind _kind;

    /// <summary>The fill for a share in permille of a store: warn from 800, bad from 1000, good below.</summary>
    public static BarKind KindFor(int permille) => permille >= 1000 ? BarKind.Bad : permille >= 800 ? BarKind.Warn : BarKind.Good;

    /// <summary>Shows <paramref name="value"/> of <paramref name="max"/> (a max of 0 or less shows an empty bar).</summary>
    public void Set(long value, long max)
    {
        MaxValue = Math.Max(1, max);
        Value = Math.Clamp(value, 0, Math.Max(0, max));
    }
}
