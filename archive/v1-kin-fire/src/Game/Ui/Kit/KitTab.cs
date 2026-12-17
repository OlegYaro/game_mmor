using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// A tab of the Kit (iteration 2, В2, 04_ui_design.md §A6): a toggle with an icon (size.iconM), a caption and a counter badge; the
/// chosen tab is open downwards and merges with the body under it (the theme's pressed tab). A row of them is a <see cref="KitTabBar"/>.
/// </summary>
public partial class KitTab : Button
{
    private readonly Badge _count;

    /// <summary>A tab with the id <paramref name="id"/> and the translation key <paramref name="text"/>.</summary>
    public KitTab(string id, string text, Texture2D? icon = null)
    {
        KitIds.Set(this, id);
        Text = text;
        Icon = icon;
        ToggleMode = true;
        FocusMode = FocusModeEnum.None;
        ThemeTypeVariation = UiTheme.TabButton;
        CustomMinimumSize = new Vector2(0, Tok.TabHeight);
        _count = new Badge("Count", BadgeKind.Count) { Visible = false };
        AddChild(_count);
        _count.SetAnchorsPreset(LayoutPreset.TopRight);
        _count.GrowHorizontal = GrowDirection.Begin;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public KitTab()
        : this("KitTab", string.Empty)
    {
    }

    /// <summary>Shows a counter on the tab (hidden at 0).</summary>
    public void SetCount(int count) => _count.SetCount(count);
}
