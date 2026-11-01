using Godot;

namespace Game.Ui;

/// <summary>
/// The one top bar (FR-UI-01, docs/research/resource-bar.md variant A, 30.10.2026): a box anchored across the whole top edge
/// with three parts side by side — the clock (date, season, speed; built by <see cref="Hud"/>) on the left, the
/// <see cref="ResourceBar"/> in the middle and the <see cref="WindowButtons"/> on the right. Overlap is impossible by
/// construction: the box hands out its width (screen width minus the edge gaps) to the three parts, the clock and the buttons
/// take their minimum width, and the resource strip takes the rest and wraps its slots inside it instead of growing. The bar
/// is as tall as its tallest part; what sits under it (the alert column, the windows) keeps clear of <see cref="Bottom"/>.
/// </summary>
public partial class TopBar : HBoxContainer
{
    /// <summary>Distance of the bar from the top edge.</summary>
    public const int TopGap = 12;

    /// <summary>
    /// Space the windows keep free at the top (<see cref="ToggleWindow"/>): the bar (at most two rows of buttons, about 80
    /// pixels, from <see cref="TopGap"/>) plus a gap. The smoke test checks the bar stays above it.
    /// </summary>
    public const int ClearBelow = 124;

    /// <summary>The clock part on the left.</summary>
    public Control Clock { get; private set; } = null!;

    /// <summary>The resource strip in the middle.</summary>
    public ResourceBar Resources { get; private set; } = null!;

    /// <summary>The window buttons on the right.</summary>
    public WindowButtons Buttons { get; private set; } = null!;

    /// <summary>Bottom edge of the bar in its parent's coordinates.</summary>
    public float Bottom => Position.Y + Size.Y;

    /// <summary>Fills the bar with its three parts (once, from the owner's <c>_Ready</c>).</summary>
    public void Fill(Control clock, ResourceBar resources, WindowButtons buttons)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(buttons);
        Name = "TopBar";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopWide);
        OffsetLeft = UiTheme.SpaceL;
        OffsetRight = -UiTheme.SpaceL;
        OffsetTop = TopGap;
        OffsetBottom = TopGap;
        GrowVertical = GrowDirection.End;
        AddThemeConstantOverride("separation", UiTheme.SpaceM);
        Clock = clock;
        Resources = resources;
        Buttons = buttons;
        clock.SizeFlagsHorizontal = SizeFlags.Fill;
        clock.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        AddChild(clock);
        resources.Name = "ResourceBar";
        AddChild(resources);
        buttons.Name = "WindowButtons";
        AddChild(buttons);
        resources.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        resources.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        buttons.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        buttons.SizeFlagsVertical = SizeFlags.ShrinkBegin;
    }

    /// <summary>
    /// Lays the bar out now instead of on the next frame (containers sort their children deferred): every container in the
    /// bar sorts, parents first, twice, so the wrapping strip settles its height. The smoke test measures right after.
    /// </summary>
    public void LayoutNow()
    {
        for (int pass = 0; pass < 2; pass++)
        {
            // The bar's own height follows its minimum on the next frame too; take it now.
            float height = GetCombinedMinimumSize().Y;
            if (!Mathf.IsEqualApprox(Size.Y, height))
            {
                Size = new Vector2(Size.X, height);
            }

            Sort(this);
        }
    }

    private static void Sort(Node node)
    {
        if (node is Container container)
        {
            container.Notification((int)Container.NotificationSortChildren);
        }

        foreach (Node child in node.GetChildren())
        {
            Sort(child);
        }
    }
}
