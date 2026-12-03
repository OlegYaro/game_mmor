using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Menu;

/// <summary>
/// An icon of the icon atlas (<c>art/atlas_icons.png</c>) drawn at a whole multiple of its 16-pixel art (FINAL-SPEC §2: 16, 32, 48,
/// 64…), centred in its box: the menus' buttons, cards, heads and tips (UI v2 wave 7).
/// </summary>
public partial class MenuIcon : Control
{
    private string? _id;
    private float _alpha = 1f;

    /// <summary>Icon <paramref name="id"/> (an id of <c>IconAtlasLayout</c>) at <paramref name="size"/> pixels.</summary>
    public MenuIcon(string? id, int size)
    {
        _id = id;
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(size, size);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public MenuIcon()
        : this(null, Tok.IconM)
    {
    }

    /// <summary>The icon shown (null: none).</summary>
    public string? Id
    {
        get => _id;
        set
        {
            _id = value;
            QueueRedraw();
        }
    }

    /// <summary>The icon's opacity (a pulse on the loading screen).</summary>
    public float Alpha
    {
        get => _alpha;
        set
        {
            _alpha = value;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float side = Math.Min(Size.X, Size.Y);
        float art = Math.Max(Tok.IconS, MathF.Floor(side / Tok.IconS) * Tok.IconS);
        var box = new Rect2(MathF.Round((Size.X - art) / 2), MathF.Round((Size.Y - art) / 2), art, art);
        IconAtlas.Draw(this, _id, box, Colors.White with { A = _alpha });
    }
}

/// <summary>
/// A button of the menus (FINAL-SPEC §5.9): an icon of 32 on the left, the title in the button type and, on a tall button, a second
/// line under it («День 23, сложность: Обычная»), the key cap on the right. The frame and the text colours are the Kit button's of
/// its kind (gold or wax for the main action, red text for leaving); the content is drawn here, so the icon stays a whole multiple of
/// its art and the title takes the colour of the button's state.
/// </summary>
public partial class MenuItemButton : KitButton
{
    private readonly string? _icon;
    private readonly KeyCap? _cap;
    private readonly bool _tall;
    private string _title;
    private string _sub = string.Empty;

    /// <summary>A button with the id <paramref name="id"/>, the title key <paramref name="titleKey"/>, an icon and a key.</summary>
    public MenuItemButton(string id, ButtonKind kind, string titleKey, string? icon = null, string? key = null, bool tall = false)
        : base(id, kind)
    {
        _icon = icon;
        _title = titleKey;
        _tall = tall;
        AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        if (key is not null)
        {
            _cap = new KeyCap(id + "Key", key);
            AddChild(_cap);
        }

        Measure();
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public MenuItemButton()
        : this("MenuItemButton", ButtonKind.Secondary, string.Empty)
    {
    }

    /// <summary>The title (a translation key or a text).</summary>
    public string Title
    {
        get => _title;
        set
        {
            _title = value ?? string.Empty;
            Measure();
            QueueRedraw();
        }
    }

    /// <summary>The second line of a tall button (already translated; empty: none).</summary>
    public string Sub
    {
        get => _sub;
        set
        {
            _sub = value ?? string.Empty;
            Measure();
            QueueRedraw();
        }
    }

    /// <summary>The key shown on the cap, or null.</summary>
    public string? Key => _cap?.Key;

    /// <summary>The height of a menu button: 48, a tall one (two lines) 72 (FINAL-SPEC §5.9).</summary>
    public static int HeightOf(bool tall) => tall ? (Tok.ButtonHeight * 2) - Tok.SpaceS : Tok.ButtonHeight + Tok.SpaceS;

    public override void _Ready()
    {
        _cap?.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight, LayoutPresetMode.Minsize, Tok.SpaceL);
        Measure();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what is (int)NotificationTranslationChanged or (int)NotificationThemeChanged)
        {
            Measure();
            QueueRedraw();
        }
        else if (what is (int)NotificationMouseEnter or (int)NotificationMouseExit)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float x = Tok.SpaceL;
        float mid = Size.Y / 2;
        if (_icon is not null)
        {
            int art = Tok.IconM;
            IconAtlas.Draw(this, _icon, new Rect2(x, MathF.Round(mid - (art / 2f)), art, art), Disabled ? Colors.White with { A = 0.5f } : Colors.White);
            x += art + Tok.SpaceM;
        }

        // A chosen tab (a toggled button of a group) takes the colour of a chosen tab and the accent stripe on its left edge.
        bool chosen = ToggleMode && ButtonPressed;
        Color ink = Disabled ? GetThemeColor("font_disabled_color")
            : chosen ? GetThemeColor("font_pressed_color", UiTheme.TabButton)
            : GetThemeColor(IsHovered() ? "font_hover_color" : "font_color");
        if (chosen)
        {
            DrawRect(new Rect2(0, Tok.SpaceS, 2, Size.Y - (Tok.SpaceS * 2)), Tok.AccentChosen);
        }

        Font font = GetThemeFont("font");
        int size = GetThemeFontSize("font_size");
        string title = Tr(_title);
        if (_sub.Length == 0 || UiTheme.FontOf(Tok.Caption) is not { } small)
        {
            HudDraw.Text(this, font, size, title, x, mid, ink);
            return;
        }

        float line = Tok.SpaceS + Tok.SpaceS + Tok.SpaceXs;
        HudDraw.Text(this, font, size, title, x, mid - (line / 2), ink);
        HudDraw.Text(this, small, Tok.Caption.Size, _sub, x, mid + (line / 2), ink with { A = ink.A * 0.85f });
    }

    // The width the content needs, as a minimum (a Button measures only its own text, which is empty here).
    private void Measure()
    {
        if (!IsInsideTree())
        {
            CustomMinimumSize = new Vector2(0, HeightOf(_tall));
            return;
        }

        float width = Tok.SpaceL * 2;
        if (_icon is not null)
        {
            width += Tok.IconM + Tok.SpaceM;
        }

        float text = HudDraw.Width(GetThemeFont("font"), GetThemeFontSize("font_size"), Tr(_title));
        if (_sub.Length > 0)
        {
            text = Math.Max(text, HudDraw.Width(UiTheme.FontOf(Tok.Caption), Tok.Caption.Size, _sub));
        }

        width += text;
        if (_cap is not null)
        {
            width += _cap.GetCombinedMinimumSize().X + Tok.SpaceM;
        }

        CustomMinimumSize = new Vector2(MathF.Ceiling(width), HeightOf(_tall));
    }
}

/// <summary>
/// A card of a choice (FINAL-SPEC §5.8 <c>.m-card</c>): an icon in a well of 48, the title and a line of what it means; the chosen one
/// has the accent ring and a check in its corner. Its frame is the Kit row (rest, under the pointer, chosen). Raises
/// <see cref="Pressed"/> on a click.
/// </summary>
public partial class ChoiceCard : PanelContainer
{
    private readonly Label _title;
    private readonly Label? _desc;
    private readonly MenuIcon _check;
    private bool _chosen;
    private bool _hover;
    private bool _disabled;

    /// <summary>A card with the id <paramref name="id"/>: an icon (or none), a title and a description (keys or texts; none for empty).</summary>
    public ChoiceCard(string id, string? icon, string title, string desc)
    {
        KitIds.Set(this, id);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ThemeTypeVariation = UiTheme.RowPanel;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        if (icon is not null)
        {
            var well = new PanelContainer { ThemeTypeVariation = UiTheme.InsetPanel, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkBegin };
            well.AddChild(new MenuIcon(icon, Tok.IconM));
            row.AddChild(well);
        }

        Content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        _title = UiTheme.Label(title, UiTheme.Strong);
        _title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Content.AddChild(_title);
        if (desc.Length > 0)
        {
            _desc = UiTheme.Label(desc, UiTheme.Muted);
            _desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Content.AddChild(_desc);
        }

        row.AddChild(Content);
        _check = new MenuIcon("state_check", Tok.IconS) { SizeFlagsVertical = SizeFlags.ShrinkBegin, Alpha = 0 };
        row.AddChild(_check);
        AddChild(MenuKit.Pad(row, Tok.SpaceXs, Tok.SpaceS));
        MouseEntered += () => SetHover(true);
        MouseExited += () => SetHover(false);
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public ChoiceCard()
        : this("ChoiceCard", null, string.Empty, string.Empty)
    {
    }

    /// <summary>Raised when the player clicks the card.</summary>
    public event Action? Pressed;

    /// <summary>The column of the title and the description (a card can add lines).</summary>
    public VBoxContainer Content { get; }

    /// <summary>The title label.</summary>
    public Label TitleLabel => _title;

    /// <summary>The description label, or null.</summary>
    public Label? DescLabel => _desc;

    /// <summary>True: the card is the chosen one of its group.</summary>
    public bool Chosen
    {
        get => _chosen;
        set
        {
            _chosen = value;
            Restyle();
        }
    }

    /// <summary>A disabled card is dimmed and ignores clicks; the reason goes in its tooltip.</summary>
    public void SetDisabled(string? reason)
    {
        _disabled = reason is not null;
        TooltipText = reason ?? string.Empty;
        Modulate = _disabled ? UiTheme.LockedTint : Colors.White;
        MouseDefaultCursorShape = _disabled ? CursorShape.Arrow : CursorShape.PointingHand;
    }

    /// <summary>Clicks the card as the player would (smoke tests and review shots).</summary>
    public void Press()
    {
        if (!_disabled)
        {
            Pressed?.Invoke();
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Press();
            AcceptEvent();
        }
    }

    private void SetHover(bool hover)
    {
        _hover = hover;
        Restyle();
    }

    private void Restyle()
    {
        ThemeTypeVariation = _chosen ? UiTheme.RowChosenPanel : _hover && !_disabled ? UiTheme.RowHoverPanel : UiTheme.RowPanel;
        _check.Alpha = _chosen ? 1f : 0f;
    }
}

/// <summary>
/// A window of the menus (FINAL-SPEC §5.9): the Kit window frame (glass with gold ticks / paper with leather corners) with a head —
/// icon, title, key cap, a line beside it and the close cross — a body and a foot of buttons. It keeps its size from the tokens and is
/// cut to the canvas less <c>window.edge</c> when the canvas is smaller (the body then scrolls); it stands in the middle of its parent.
/// </summary>
public partial class MenuWindow : PanelContainer
{
    private readonly Vector2 _design;
    private Vector2 _area;

    /// <summary>A window with the id <paramref name="id"/> of <paramref name="width"/> × <paramref name="height"/> (0: as tall as its content).</summary>
    public MenuWindow(string id, int width, int height, string? icon, string titleKey, string? key = null, bool scroll = true)
    {
        KitIds.Set(this, id);
        _design = new Vector2(width, height);
        ThemeTypeVariation = UiTheme.WindowPanel;
        MouseFilter = MouseFilterEnum.Stop;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Head = new HBoxContainer { Name = "Head", MouseFilter = MouseFilterEnum.Ignore };
        if (icon is not null)
        {
            Head.AddChild(new MenuIcon(icon, Tok.IconM));
        }

        TitleLabel = UiTheme.Label(titleKey, UiTheme.WindowTitle);
        Head.AddChild(TitleLabel);
        if (key is not null)
        {
            Head.AddChild(new KeyCap(id + "Key", key) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        }

        SubLabel = UiTheme.Label(string.Empty, UiTheme.Muted);
        SubLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SubLabel.VerticalAlignment = VerticalAlignment.Center;
        SubLabel.ClipText = true;
        Head.AddChild(SubLabel);
        CloseButton = new KitButton(id + "Close", ButtonKind.Icon, "×") { TooltipText = "ui.menu.close" };
        CloseButton.Pressed += () => CloseRequested?.Invoke();
        Head.AddChild(CloseButton);
        column.AddChild(Head);
        column.AddChild(new HSeparator());

        Body = new VBoxContainer { Name = "Body", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        if (scroll)
        {
            Scroll = new ScrollContainer { Name = "Scroll", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
            Scroll.AddChild(Body);
            column.AddChild(Scroll);
        }
        else
        {
            column.AddChild(Body);
        }

        column.AddChild(new HSeparator());
        Foot = new HBoxContainer { Name = "Foot", MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(Foot);
        AddChild(column);
        Fit(Vector2.Zero);
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public MenuWindow()
        : this("MenuWindow", Tok.WindowWidth(WindowClass.S), 0, null, string.Empty)
    {
    }

    /// <summary>Raised by the close cross (the owner closes the window).</summary>
    public event Action? CloseRequested;

    /// <summary>The head row.</summary>
    public HBoxContainer Head { get; }

    /// <summary>The title.</summary>
    public Label TitleLabel { get; }

    /// <summary>The line beside the title.</summary>
    public Label SubLabel { get; }

    /// <summary>The close cross.</summary>
    public KitButton CloseButton { get; }

    /// <summary>The body.</summary>
    public VBoxContainer Body { get; }

    /// <summary>The scroll around the body, or null for a body that does not scroll.</summary>
    public ScrollContainer? Scroll { get; }

    /// <summary>The foot row of buttons.</summary>
    public HBoxContainer Foot { get; }

    public override void _EnterTree() => Fit(GetParentAreaSize());

    public override void _Process(double delta)
    {
        if (IsVisibleInTree() && GetParentAreaSize() != _area)
        {
            Fit(GetParentAreaSize());
        }
    }

    /// <summary>Takes the size of the tokens cut to <paramref name="area"/> (the canvas; zero: uncut) and stands in the middle of the parent.</summary>
    public void Fit(Vector2 area)
    {
        _area = area;
        float width = _design.X;
        float height = _design.Y;
        if (area.X > 0)
        {
            width = Math.Min(width, area.X - (2 * Tok.WindowEdge));
            height = height > 0 ? Math.Min(height, area.Y - (2 * Tok.WindowEdge)) : 0;
        }

        CustomMinimumSize = new Vector2(width, height);
        SetAnchorsPreset(LayoutPreset.Center);
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.Both;
        OffsetLeft = OffsetRight = OffsetTop = OffsetBottom = 0;
    }
}

/// <summary>
/// A label set in a type token of its own, outside the theme's label steps: the logo (56 / 64) and the «voice» lines of the menus
/// (Cormorant italic / EB Garamond). It follows a switch of the interface style.
/// </summary>
public partial class TokenLabel : Label
{
    private readonly Func<TypeToken> _token;
    private readonly Func<Color> _color;
    private readonly bool _outline;

    /// <summary>A label of <paramref name="text"/> in the token and colour given (read again at each style switch).</summary>
    public TokenLabel(string text, Func<TypeToken> token, Func<Color> color, bool outline = false)
    {
        _token = token;
        _color = color;
        _outline = outline;
        Text = text;
        MouseFilter = MouseFilterEnum.Ignore;
        Restyle();
        UiTheme.StyleChanged += Restyle;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public TokenLabel()
        : this(string.Empty, () => Tok.Body, () => Tok.TextMain)
    {
    }

    public override void _ExitTree() => UiTheme.StyleChanged -= Restyle;

    public override void _EnterTree()
    {
        UiTheme.StyleChanged -= Restyle;
        UiTheme.StyleChanged += Restyle;
        Restyle();
    }

    private void Restyle()
    {
        TypeToken token = _token();
        LabelSettings = new LabelSettings
        {
            Font = UiTheme.FontOf(token),
            FontSize = token.Size,
            FontColor = _color(),
            OutlineSize = _outline ? Tok.SpaceS : 0,
            OutlineColor = Tok.LineDark with { A = 0.85f },
        };
    }
}

/// <summary>Small builders of the menus' layout (UI v2 wave 7).</summary>
public static class MenuKit
{
    /// <summary>A section head (FINAL-SPEC §3 «капитель-метка»): the small capitals and a hairline to the right.</summary>
    public static HBoxContainer Section(string key)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        Label label = UiTheme.Label(key, UiTheme.CapsLabel);
        label.Uppercase = true;
        row.AddChild(label);
        row.AddChild(new HSeparator { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        return row;
    }

    /// <summary><paramref name="content"/> with <paramref name="x"/> pixels on its sides and <paramref name="y"/> above and below.</summary>
    public static Control Pad(Control content, int x, int y)
    {
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        column.SizeFlagsHorizontal = content.SizeFlagsHorizontal;
        column.SizeFlagsVertical = content.SizeFlagsVertical;
        column.AddChild(Gap(0, y));
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        row.AddChild(Gap(Math.Max(0, x - Tok.SpaceXs), 0));
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(content);
        row.AddChild(Gap(Math.Max(0, x - Tok.SpaceXs), 0));
        column.AddChild(row);
        column.AddChild(Gap(0, y));
        return column;
    }

    /// <summary>An empty box of <paramref name="width"/> × <paramref name="height"/>.</summary>
    public static Control Gap(int width, int height) =>
        new() { CustomMinimumSize = new Vector2(width, height), MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>A box that takes the free room of its row or column.</summary>
    public static Control Fill() =>
        new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };

    /// <summary>
    /// A row of the settings (FINAL-SPEC §5.8, 48 high): the name in a column of <c>menu.settingLabel</c>, the control, a line of what it
    /// does.
    /// </summary>
    public static HBoxContainer Setting(string nameKey, Control control, string hintKey = "")
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.SettingRowHeight) };
        Label name = UiTheme.Label(nameKey, UiTheme.Strong);
        name.CustomMinimumSize = new Vector2(Tok.Menu.SettingLabel, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        row.AddChild(name);
        control.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(control);
        Label hint = UiTheme.Label(hintKey, UiTheme.Muted);
        hint.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        row.AddChild(hint);
        return row;
    }

    /// <summary>A line of a summary (FINAL-SPEC §5.9, the saves): the name, muted, in a fixed column, and the value.</summary>
    public static HBoxContainer Fact(string nameKey, Label value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Tok.RowHeight) };
        Label name = UiTheme.Label(nameKey, UiTheme.Muted);
        name.CustomMinimumSize = new Vector2(Tok.Menu.SettingLabel / 2, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(name);
        value.ThemeTypeVariation = UiTheme.Strong;
        value.VerticalAlignment = VerticalAlignment.Center;
        value.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        row.AddChild(value);
        return row;
    }
}
