using Godot;

namespace Game.Ui.Kit;

/// <summary>The kinds of <see cref="KitPanel"/>.</summary>
public enum PanelKind
{
    /// <summary>Walnut with brass: a panel of a window.</summary>
    Window = 0,

    /// <summary>The see-through strip of the HUD over the world.</summary>
    Hud = 1,

    /// <summary>An inset block inside a panel.</summary>
    Inset = 2,

    /// <summary>Parchment, the paper (ADR 0041): the chronicle's pages, cards of a place, the outcome of the party; wears <see cref="UiTheme.Paper"/>.</summary>
    Parchment = 3,

    /// <summary>A block of the alert column (a raid announced).</summary>
    Alert = 4,

    /// <summary>A red alarm block.</summary>
    Alarm = 5,
}

/// <summary>
/// A panel of the Kit (iteration 2, В2, 04_ui_design.md §A6): a frame of the theme in one of the kinds, with the theme's own
/// padding and none of its own. A sheet of parchment takes the paper's theme, so everything on it is in «Пергамент».
/// </summary>
public partial class KitPanel : PanelContainer
{
    /// <summary>A panel of <paramref name="kind"/> with the id <paramref name="id"/>.</summary>
    public KitPanel(string id, PanelKind kind = PanelKind.Window)
    {
        KitIds.Set(this, id);
        Kind = kind;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public KitPanel()
    {
    }

    /// <summary>The kind; setting it changes the frame.</summary>
    public PanelKind Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            ThemeTypeVariation = VariationOf(value);
            if (value == PanelKind.Parchment)
            {
                Theme = UiTheme.Paper;
            }
            else if (Theme == UiTheme.Paper)
            {
                Theme = null;
            }
        }
    }

    private PanelKind _kind;

    /// <summary>The theme variation of a kind.</summary>
    public static string VariationOf(PanelKind kind) => kind switch
    {
        PanelKind.Hud => UiTheme.HudPanel,
        PanelKind.Inset => UiTheme.InsetPanel,
        PanelKind.Parchment => UiTheme.ParchmentPanel,
        PanelKind.Alert => UiTheme.AlertPanel,
        PanelKind.Alarm => UiTheme.AlarmPanel,
        _ => string.Empty,
    };
}
