using Godot;

namespace Game.Ui;

/// <summary>
/// The one look of every menu and panel, built in code (no .tres): the palette of <c>docs/mockups/ui-mockups.html</c> (dark
/// translucent panels, accent blue, good/warn/bad, the yellow selection), rounded flat style boxes with a thin border for
/// panels, buttons, tabs, bars, tooltips and pop-ups, a font scale that stays readable at 1280×720 (the 1920×1080 design
/// space shrinks to two thirds there) and a spacing scale. <see cref="ApplyTo"/> gives the theme to the top controls of a
/// canvas layer (themes do not cross a <see cref="CanvasLayer"/>). Variations are named by the constants below; a control
/// picks one with <see cref="Control.ThemeTypeVariation"/>.
/// </summary>
public static class UiTheme
{
    /// <summary>Small text: secondary lines, hints, table headers.</summary>
    public const int FontSmall = 16;

    /// <summary>Normal text (the theme default).</summary>
    public const int FontNormal = 18;

    /// <summary>Titles of panels and windows.</summary>
    public const int FontTitle = 24;

    /// <summary>Big headings (pause and main menu).</summary>
    public const int FontHeading = 32;

    /// <summary>Spacing: tight.</summary>
    public const int SpaceS = 8;

    /// <summary>Spacing: normal (panel padding).</summary>
    public const int SpaceM = 12;

    /// <summary>Spacing: wide (gap to the screen edge).</summary>
    public const int SpaceL = 16;

    /// <summary>Corner radius of panels.</summary>
    public const int Radius = 8;

    /// <summary>Label variation: small muted text.</summary>
    public const string Muted = "MutedLabel";

    /// <summary>Label variation: small text in the normal colour.</summary>
    public const string Small = "SmallLabel";

    /// <summary>Label variation: panel and window titles.</summary>
    public const string Title = "TitleLabel";

    /// <summary>Label variation: big menu headings.</summary>
    public const string Heading = "HeadingLabel";

    /// <summary>Label variation: red text (a reason something is not possible).</summary>
    public const string BadText = "BadLabel";

    /// <summary>Label variation: green text.</summary>
    public const string GoodText = "GoodLabel";

    /// <summary>Label variation: amber text (warnings).</summary>
    public const string WarnText = "WarnLabel";

    /// <summary>PanelContainer variation: the lighter translucent strip of the HUD.</summary>
    public const string HudPanel = "HudPanel";

    /// <summary>PanelContainer variation: an inset block inside a panel.</summary>
    public const string InsetPanel = "InsetPanel";

    /// <summary>PanelContainer variation: a toast.</summary>
    public const string ToastPanel = "ToastPanel";

    /// <summary>PanelContainer variation: a red alarm block.</summary>
    public const string AlarmPanel = "AlarmPanel";

    /// <summary>Button variation: the main action (accent fill).</summary>
    public const string AccentButton = "AccentButton";

    /// <summary>Button variation of the trade button while a caravan stands (gold, not the blue of "Build"; it also pulses).</summary>
    public const string CaravanButton = "CaravanButton";

    /// <summary>Button variation: a destructive action (red border and text).</summary>
    public const string DangerButton = "DangerButton";

    /// <summary>Button variation: a category tab (toggle; the pressed tab is filled with the accent).</summary>
    public const string TabButton = "TabButton";

    /// <summary>Button variation: a building card (toggle; the chosen card has the yellow selection border).</summary>
    public const string CardButton = "CardButton";

    /// <summary>Button variation: a flat icon-like button (the window close cross).</summary>
    public const string FlatButton = "FlatButton";

    /// <summary>PanelContainer variation: the resource strip of the top bar (less see-through than the HUD strip, for contrast on a light map).</summary>
    public const string ResourcePanel = "ResourcePanel";

    /// <summary>PanelContainer variation: one slot of the resource strip.</summary>
    public const string ResourceSlot = "ResourceSlot";

    /// <summary>PanelContainer variation: a slot that runs low (amber border; the icon also gets a "!" badge).</summary>
    public const string ResourceSlotLow = "ResourceSlotLow";

    /// <summary>PanelContainer variation: a slot with nothing left (red, thicker border; the icon also gets a "!" badge).</summary>
    public const string ResourceSlotNone = "ResourceSlotNone";

    /// <summary>Narrowest resource slot (icon, number, trend mark), so the strip does not jump while numbers change.</summary>
    public const int SlotMinWidth = 112;

    /// <summary>Height of a resource slot.</summary>
    public const int SlotHeight = 38;

    /// <summary>Side of a resource icon in the strip.</summary>
    public const int ResourceIconSize = 28;

    /// <summary>ProgressBar variation: red fill (health running low).</summary>
    public const string BadBar = "BadBar";

    /// <summary>ProgressBar variation: amber fill.</summary>
    public const string WarnBar = "WarnBar";

    /// <summary>Panel background.</summary>
    public static readonly Color PanelBg = new(0.063f, 0.086f, 0.118f, 0.93f);

    /// <summary>HUD strip background (lighter, more see-through).</summary>
    public static readonly Color HudBg = new(0.055f, 0.078f, 0.11f, 0.82f);

    /// <summary>Second surface: buttons, insets.</summary>
    public static readonly Color Panel2 = Color.FromHtml("#212b36");

    /// <summary>Second surface under the pointer.</summary>
    public static readonly Color Panel2Hover = Color.FromHtml("#2b3846");

    /// <summary>Thin borders and separators.</summary>
    public static readonly Color Line = Color.FromHtml("#3a4858");

    /// <summary>Main text.</summary>
    public static readonly Color Ink = Color.FromHtml("#e3e9ef");

    /// <summary>Secondary text.</summary>
    public static readonly Color Mute = Color.FromHtml("#a6b3c0");

    /// <summary>Accent (selected tab, main button).</summary>
    public static readonly Color Accent = Color.FromHtml("#2f6aa8");

    /// <summary>Light accent (hover border, links, highlights on dark).</summary>
    public static readonly Color AccentLight = Color.FromHtml("#6aa5e0");

    /// <summary>Good / available.</summary>
    public static readonly Color Good = Color.FromHtml("#5cc07a");

    /// <summary>Warning.</summary>
    public static readonly Color Warn = Color.FromHtml("#e0aa42");

    /// <summary>Bad / missing / not possible.</summary>
    public static readonly Color Bad = Color.FromHtml("#ef7567");

    /// <summary>Selection (chosen card, focused row).</summary>
    public static readonly Color Selection = Color.FromHtml("#e6b422");

    private static Theme? _shared;

    /// <summary>The theme (built once).</summary>
    public static Theme Shared => _shared ??= Build();

    /// <summary>Gives the theme to every control directly under <paramref name="layer"/> (a canvas layer stops theme inheritance).</summary>
    public static void ApplyTo(Node layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        foreach (Node child in layer.GetChildren())
        {
            if (child is Control control)
            {
                control.Theme = Shared;
            }
        }
    }

    /// <summary>A flat rounded box.</summary>
    public static StyleBoxFlat Box(Color bg, Color border, int borderWidth = 1, int radius = Radius, int padX = SpaceM, int padY = SpaceS)
    {
        var box = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            AntiAliasing = true,
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius);
        box.ContentMarginLeft = padX;
        box.ContentMarginRight = padX;
        box.ContentMarginTop = padY;
        box.ContentMarginBottom = padY;
        return box;
    }

    /// <summary>A label with the translation key or text <paramref name="text"/> and a variation (null: normal text).</summary>
    public static Label Label(string text, string? variation = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (variation is not null)
        {
            label.ThemeTypeVariation = variation;
        }

        return label;
    }

    /// <summary>A small coloured dot (an item's category colour, a marker in a legend).</summary>
    public static Panel Dot(Color color, int size = 10)
    {
        var dot = new Panel { CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        dot.AddThemeStyleboxOverride("panel", Box(color, color.Darkened(0.5f), 1, size / 2, 0, 0));
        return dot;
    }

    /// <summary>Colour of an item category (the dot in front of resource names; there are no item icons yet).</summary>
    public static Color CategoryColor(string? category) => category switch
    {
        "food" => Color.FromHtml("#7cc46a"),
        "currency" => Color.FromHtml("#f2c94c"),
        "material" => Color.FromHtml("#8fb4d8"),
        _ => Color.FromHtml("#b68a5a"),
    };

    /// <summary>
    /// Colour of a top bar group (<c>Core.Content.ItemUiGroups</c>, plus <c>residents</c>): the fill of its icon. Each icon also
    /// has its own shape (<see cref="ResourceIcon"/>), so colour is never the only sign.
    /// </summary>
    public static Color GroupColor(string? group) => group switch
    {
        "food" => Color.FromHtml("#7cc46a"),
        "wood" => Color.FromHtml("#b68a5a"),
        "stone" => Color.FromHtml("#a3adb8"),
        "metal" => Color.FromHtml("#8fb4d8"),
        "weapon" => Color.FromHtml("#d5dbe2"),
        "money" => Color.FromHtml("#f2c94c"),
        "residents" => Color.FromHtml("#e3b48a"),
        _ => Mute,
    };

    private static Theme Build()
    {
        var theme = new Theme { DefaultFontSize = FontNormal };

        // Labels.
        theme.SetColor("font_color", "Label", Ink);
        theme.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0));
        Variation(theme, Muted, "Label");
        theme.SetColor("font_color", Muted, Mute);
        theme.SetFontSize("font_size", Muted, FontSmall);
        Variation(theme, Small, "Label");
        theme.SetFontSize("font_size", Small, FontSmall);
        Variation(theme, Title, "Label");
        theme.SetFontSize("font_size", Title, FontTitle);
        Variation(theme, Heading, "Label");
        theme.SetFontSize("font_size", Heading, FontHeading);
        Variation(theme, BadText, "Label");
        theme.SetColor("font_color", BadText, Bad);
        theme.SetFontSize("font_size", BadText, FontSmall);
        Variation(theme, GoodText, "Label");
        theme.SetColor("font_color", GoodText, Good);
        theme.SetFontSize("font_size", GoodText, FontSmall);
        Variation(theme, WarnText, "Label");
        theme.SetColor("font_color", WarnText, Warn);
        theme.SetFontSize("font_size", WarnText, FontSmall);
        theme.SetColor("default_color", "RichTextLabel", Ink);

        // Panels.
        StyleBoxFlat panel = Box(PanelBg, Line, 1, Radius, SpaceM, SpaceM);
        panel.ShadowColor = new Color(0, 0, 0, 0.35f);
        panel.ShadowSize = 6;
        theme.SetStylebox("panel", "PanelContainer", panel);
        theme.SetStylebox("panel", "Panel", Box(PanelBg, Line, 1, Radius, 0, 0));
        Variation(theme, HudPanel, "PanelContainer");
        theme.SetStylebox("panel", HudPanel, Box(HudBg, new Color(Line, 0.8f), 1, Radius, SpaceM, 6));
        Variation(theme, InsetPanel, "PanelContainer");
        theme.SetStylebox("panel", InsetPanel, Box(Panel2, Line, 1, 6, SpaceM, SpaceS));
        Variation(theme, ToastPanel, "PanelContainer");
        StyleBoxFlat toast = Box(new Color(0.07f, 0.1f, 0.14f, 0.95f), Line, 1, Radius, SpaceL, SpaceS);
        toast.BorderWidthLeft = 4;
        toast.BorderColor = AccentLight;
        theme.SetStylebox("panel", ToastPanel, toast);
        Variation(theme, AlarmPanel, "PanelContainer");
        theme.SetStylebox("panel", AlarmPanel, Box(new Color(Bad.Darkened(0.45f), 0.92f), Bad, 2, Radius, SpaceM, 6));
        Variation(theme, ResourcePanel, "PanelContainer");
        theme.SetStylebox("panel", ResourcePanel, Box(new Color(HudBg, 0.92f), new Color(Line, 0.8f), 1, Radius, SpaceS, 6));
        Variation(theme, ResourceSlot, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlot, Box(new Color(Panel2, 0.55f), new Color(Line, 0.55f), 1, 6, 6, 2));
        Variation(theme, ResourceSlotLow, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotLow, Box(new Color(Warn.Darkened(0.75f), 0.85f), Warn, 1, 6, 6, 2));
        Variation(theme, ResourceSlotNone, "PanelContainer");
        theme.SetStylebox("panel", ResourceSlotNone, Box(new Color(Bad.Darkened(0.7f), 0.85f), Bad, 2, 6, 6, 2));

        // Buttons.
        ButtonStyles(theme, "Button", Panel2, Panel2Hover, Accent, Line, AccentLight);
        theme.SetColor("font_color", "Button", Ink);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", Colors.White);
        theme.SetColor("font_hover_pressed_color", "Button", Colors.White);
        theme.SetColor("font_focus_color", "Button", Ink);
        theme.SetColor("font_disabled_color", "Button", new Color(Mute, 0.7f));
        theme.SetConstant("h_separation", "Button", SpaceS);

        Variation(theme, AccentButton, "Button");
        ButtonStyles(theme, AccentButton, Accent, Accent.Lightened(0.12f), Accent.Darkened(0.2f), Accent, AccentLight);
        Variation(theme, CaravanButton, "Button");
        ButtonStyles(theme, CaravanButton, Warn.Darkened(0.55f), Warn.Darkened(0.4f), Warn.Darkened(0.65f), Warn, Warn.Lightened(0.2f));
        theme.SetColor("font_color", CaravanButton, Colors.White);
        Variation(theme, DangerButton, "Button");
        ButtonStyles(theme, DangerButton, Panel2, new Color(Bad.Darkened(0.6f), 1f), Bad.Darkened(0.3f), Bad.Darkened(0.2f), Bad);
        theme.SetColor("font_color", DangerButton, Bad);
        theme.SetColor("font_hover_color", DangerButton, Bad.Lightened(0.2f));

        Variation(theme, TabButton, "Button");
        ButtonStyles(theme, TabButton, new Color(Panel2, 0.6f), Panel2Hover, Accent, new Color(Line, 0.6f), AccentLight);
        theme.SetStylebox("hover_pressed", TabButton, Box(Accent.Lightened(0.08f), AccentLight, 1, 6, SpaceM, 6));
        theme.SetColor("font_color", TabButton, Mute);
        theme.SetColor("font_pressed_color", TabButton, Colors.White);

        Variation(theme, CardButton, "Button");
        StyleBoxFlat card = Box(new Color(0.098f, 0.129f, 0.165f, 0.98f), Line, 1, Radius, SpaceS, SpaceS);
        StyleBoxFlat cardHover = Box(Color.FromHtml("#202b37"), AccentLight, 1, Radius, SpaceS, SpaceS);
        StyleBoxFlat cardChosen = Box(Color.FromHtml("#202b37"), Selection, 2, Radius, SpaceS, SpaceS);
        StyleBoxFlat cardDisabled = Box(new Color(0.08f, 0.1f, 0.13f, 0.95f), new Color(Line, 0.6f), 1, Radius, SpaceS, SpaceS);
        theme.SetStylebox("normal", CardButton, card);
        theme.SetStylebox("hover", CardButton, cardHover);
        theme.SetStylebox("pressed", CardButton, cardChosen);
        theme.SetStylebox("hover_pressed", CardButton, cardChosen);
        theme.SetStylebox("disabled", CardButton, cardDisabled);
        theme.SetStylebox("focus", CardButton, new StyleBoxEmpty());

        Variation(theme, FlatButton, "Button");
        theme.SetStylebox("normal", FlatButton, Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 0, 6, SpaceS, 2));
        theme.SetStylebox("hover", FlatButton, Box(Panel2Hover, Line, 1, 6, SpaceS, 2));
        theme.SetStylebox("pressed", FlatButton, Box(Accent, Accent, 1, 6, SpaceS, 2));
        theme.SetColor("font_color", FlatButton, Mute);

        // Menu buttons, option buttons and check boxes share the button look.
        foreach (string type in new[] { "MenuButton", "OptionButton" })
        {
            ButtonStyles(theme, type, Panel2, Panel2Hover, Accent, Line, AccentLight);
            theme.SetColor("font_color", type, Ink);
            theme.SetColor("font_disabled_color", type, Mute);
        }

        theme.SetColor("font_color", "CheckBox", Ink);
        theme.SetColor("font_pressed_color", "CheckBox", Ink);
        theme.SetColor("font_hover_color", "CheckBox", Colors.White);

        // Pop-up menus, dialogs, tooltips.
        theme.SetStylebox("panel", "PopupMenu", Box(PanelBg, Line, 1, 6, 4, 4));
        theme.SetStylebox("hover", "PopupMenu", Box(Accent, Accent, 0, 4, 4, 2));
        theme.SetColor("font_color", "PopupMenu", Ink);
        theme.SetColor("font_hover_color", "PopupMenu", Colors.White);
        theme.SetStylebox("panel", "PopupPanel", Box(PanelBg, Line, 1, 6, SpaceS, SpaceS));
        theme.SetStylebox("panel", "AcceptDialog", Box(PanelBg, Line, 0, 0, SpaceL, SpaceL));
        theme.SetStylebox("embedded_border", "Window", Box(PanelBg, Line, 1, Radius, 0, 0));
        theme.SetColor("title_color", "Window", Ink);
        theme.SetStylebox("panel", "TooltipPanel", Box(new Color(0.04f, 0.06f, 0.09f, 0.97f), Line, 1, 6, SpaceM, SpaceS));
        theme.SetColor("font_color", "TooltipLabel", Ink);
        theme.SetFontSize("font_size", "TooltipLabel", FontSmall);

        // Text input.
        theme.SetStylebox("normal", "LineEdit", Box(Panel2, Line, 1, 6, SpaceS, 6));
        theme.SetStylebox("focus", "LineEdit", Box(new Color(0, 0, 0, 0), AccentLight, 1, 6, SpaceS, 6));
        theme.SetColor("font_color", "LineEdit", Ink);

        // Bars.
        theme.SetStylebox("background", "ProgressBar", Box(new Color(0, 0, 0, 0.45f), Line, 1, 4, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Box(Good, Good, 0, 4, 0, 0));
        theme.SetColor("font_color", "ProgressBar", Ink);
        theme.SetFontSize("font_size", "ProgressBar", FontSmall - 2);
        Variation(theme, BadBar, "ProgressBar");
        theme.SetStylebox("fill", BadBar, Box(Bad, Bad, 0, 4, 0, 0));
        Variation(theme, WarnBar, "ProgressBar");
        theme.SetStylebox("fill", WarnBar, Box(Warn, Warn, 0, 4, 0, 0));

        // Tabs (TabContainer / TabBar), in case a panel uses them.
        theme.SetStylebox("tab_selected", "TabContainer", Box(Accent, Accent, 0, 6, SpaceM, 6));
        theme.SetStylebox("tab_unselected", "TabContainer", Box(Panel2, Line, 1, 6, SpaceM, 6));
        theme.SetStylebox("tab_hovered", "TabContainer", Box(Panel2Hover, AccentLight, 1, 6, SpaceM, 6));
        theme.SetStylebox("panel", "TabContainer", Box(PanelBg, Line, 1, Radius, SpaceM, SpaceM));

        // Scroll bars: slim.
        foreach (string bar in new[] { "VScrollBar", "HScrollBar" })
        {
            theme.SetStylebox("scroll", bar, Box(new Color(0, 0, 0, 0.25f), new Color(0, 0, 0, 0), 0, 4, 4, 4));
            theme.SetStylebox("grabber", bar, Box(Line, Line, 0, 4, 4, 4));
            theme.SetStylebox("grabber_highlight", bar, Box(Mute, Mute, 0, 4, 4, 4));
            theme.SetStylebox("grabber_pressed", bar, Box(AccentLight, AccentLight, 0, 4, 4, 4));
        }

        // Separators and containers.
        theme.SetConstant("separation", "VBoxContainer", SpaceS);
        theme.SetConstant("separation", "HBoxContainer", SpaceS);
        theme.SetConstant("h_separation", "GridContainer", SpaceM);
        theme.SetConstant("v_separation", "GridContainer", 6);
        theme.SetConstant("h_separation", "HFlowContainer", SpaceS);
        theme.SetConstant("v_separation", "HFlowContainer", SpaceS);
        theme.SetStylebox("separator", "HSeparator", Box(Line, Line, 0, 0, 0, 0));
        theme.SetConstant("separation", "HSeparator", 6);
        return theme;
    }

    private static void Variation(Theme theme, string name, string baseType) => theme.SetTypeVariation(name, baseType);

    private static void ButtonStyles(Theme theme, string type, Color normal, Color hover, Color pressed, Color border, Color hoverBorder)
    {
        theme.SetStylebox("normal", type, Box(normal, border, 1, 6, SpaceM, 6));
        theme.SetStylebox("hover", type, Box(hover, hoverBorder, 1, 6, SpaceM, 6));
        theme.SetStylebox("pressed", type, Box(pressed, pressed.Lightened(0.15f), 1, 6, SpaceM, 6));
        theme.SetStylebox("hover_pressed", type, Box(pressed.Lightened(0.06f), hoverBorder, 1, 6, SpaceM, 6));
        theme.SetStylebox("disabled", type, Box(new Color(normal, normal.A * 0.55f), new Color(border, 0.4f), 1, 6, SpaceM, 6));
        theme.SetStylebox("focus", type, new StyleBoxEmpty());
    }
}
