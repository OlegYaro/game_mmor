using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The one top bar (FR-UI-01; UI v2 wave 3, FINAL-SPEC §5.1, mockups 01 and 05): a strip 40 high across the whole top edge on the
/// HUD's surface (glass or leather) with its bottom hairline, and in one row with margins of 8: the clock (the day's arc, the time in
/// the number type, «День 23 · Лето, 5-й» muted), a divider, the speed switch with «Ждать до…» beside it (concept rework step 1,
/// wave 3), a divider, the <see cref="ResourceBar"/> (six groups,
/// a divider, residents and storages), then the free space and the tools on the right — «Вести» and «Письма» with their counts,
/// «?» (the keys) and the menu's lines. Overlap is impossible by construction: the row hands its width to its parts, the clock,
/// the speed and the tools take their minimum, and the resources take the rest (on a narrow bar their changes hide first, see
/// <see cref="ResourceBar.TrendsCompact"/>). The bar never grows: what sits under it (the dock, the alerts, the task, the windows)
/// keeps clear of <see cref="Bottom"/>. <see cref="Hud"/> fills the texts and answers the buttons.
/// </summary>
public partial class TopBar : Control
{
    /// <summary>
    /// Space the windows keep free at the top (<see cref="ToggleWindow"/>): the bar (40), a gap and the satellites under it — the
    /// urgent banner, the task ribbon and the herald's strip (FINAL-SPEC §5.3: y 48, up to 80 high). The smoke test checks the bar,
    /// the herald and the news counter stay above it.
    /// </summary>
    public const int ClearBelow = 136;

    /// <summary>The clock part on the left (the arc, the time and the date).</summary>
    public Control Clock { get; private set; } = null!;

    /// <summary>The day's arc of the clock.</summary>
    public SunArc Sun { get; private set; } = null!;

    /// <summary>The time («14:20»).</summary>
    public Label Time { get; private set; } = null!;

    /// <summary>The date («День 23 · Лето, 5-й»).</summary>
    public Label Date { get; private set; } = null!;

    /// <summary>The speed switch.</summary>
    public SpeedSwitch Speed { get; private set; } = null!;

    /// <summary>«Ждать до…» beside the speed (concept rework step 1, wave 3, UX-19): its menu of goals, or the goal on and its cancel.</summary>
    public HudButton Wait { get; private set; } = null!;

    /// <summary>The resource strip in the middle.</summary>
    public ResourceBar Resources { get; private set; } = null!;

    /// <summary>The tools on the right: «Вести», «Письма», «?» and the menu.</summary>
    public HBoxContainer Tools { get; private set; } = null!;

    /// <summary>«Вести» (the chronicle of the news) with the count of the unread.</summary>
    public HudButton News { get; private set; } = null!;

    /// <summary>«Письма» (the last letter again) with the count of the letters not yet read again.</summary>
    public HudButton Letters { get; private set; } = null!;

    /// <summary>«?»: the keys in its tooltip.</summary>
    public HudButton Help { get; private set; } = null!;

    /// <summary>The menu's lines (the pause menu, like Esc).</summary>
    public HudButton Menu { get; private set; } = null!;

    /// <summary>Bottom edge of the bar in its parent's coordinates.</summary>
    public float Bottom => Position.Y + Size.Y;

    public override void _Ready()
    {
        Name = "TopBar";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopWide);
        OffsetLeft = 0;
        OffsetRight = 0;
        OffsetTop = 0;
        OffsetBottom = Tok.TopBarHeight;
        CustomMinimumSize = new Vector2(0, Tok.TopBarHeight);

        // The strip: the HUD's surface as a frame without content margins (the row places itself).
        var strip = new Panel { Name = "Strip", ThemeTypeVariation = UiTheme.HudPanel, MouseFilter = MouseFilterEnum.Stop };
        strip.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(strip);

        var row = new HBoxContainer { Name = "Row", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        row.OffsetLeft = Tok.SpaceS;
        row.OffsetRight = -Tok.SpaceS;
        AddChild(row);

        var clock = new HBoxContainer { Name = "Clock", MouseFilter = MouseFilterEnum.Stop, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        Sun = new SunArc { Name = "Sun" };
        Time = UiTheme.Label(string.Empty, UiTheme.Strong);
        Time.Name = "Time";
        Time.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        Date = UiTheme.Label(string.Empty, UiTheme.Muted);
        Date.Name = "Date";
        Date.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        clock.AddChild(Sun);
        clock.AddChild(Time);
        clock.AddChild(Date);
        Clock = clock;
        row.AddChild(clock);
        row.AddChild(new HudSeparator(vertical: true));

        Speed = new SpeedSwitch("Speeds") { TooltipText = "ui.hud.speed_tooltip" };
        row.AddChild(Speed);
        Wait = new HudButton("HudWait", "ui.warp.button") { TooltipText = "ui.warp.button_tip" };
        row.AddChild(Wait);
        row.AddChild(new HudSeparator(vertical: true));

        Resources = new ResourceBar { Name = "ResourceBar" };
        row.AddChild(Resources);

        Tools = new HBoxContainer { Name = "Tools", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        News = new HudButton("HudNews", "ui.hud.news") { TooltipText = "ui.hud.news_tip" };
        Letters = new HudButton("HudLetters", "ui.hud.letters") { TooltipText = "ui.hud.letters_tip" };
        Help = new HudButton("HudHelp", "?") { TooltipText = "ui.hud.hints" };
        Menu = new HudButton("HudMenu", string.Empty, HudGlyph.Menu) { TooltipText = "ui.hud.menu_tip" };
        Tools.AddChild(News);
        Tools.AddChild(Letters);
        Tools.AddChild(Help);
        Tools.AddChild(Menu);
        row.AddChild(Tools);
    }

    /// <summary>
    /// Lays the bar out now instead of on the next frame (containers sort their children deferred): every container in the
    /// bar sorts, parents first, twice. The smoke test measures right after.
    /// </summary>
    public void LayoutNow()
    {
        for (int pass = 0; pass < 2; pass++)
        {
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
