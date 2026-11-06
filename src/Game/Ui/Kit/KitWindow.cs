using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// The window of the Kit (iteration 2, В2, 04_ui_design.md §A6): one frame, one head and one close cross for every window. The
/// width is the class's token (S 480, M 760, L 1100), the height at most window.maxHeight; the head holds an icon (size.iconL),
/// the title in type.title, the tabs, «?» with the help in its tooltip, and the cross whose tooltip names the key (not the title);
/// the body scrolls; the footer holds the actions on the right. Opening, closing, Esc, the key and the refresh come from
/// <see cref="ToggleWindow"/>. A derived window fills <see cref="BuildBody"/> and, with tabs, reacts to <see cref="TabChosen"/>.
/// </summary>
public abstract partial class KitWindow : ToggleWindow
{
    /// <summary>The class of the window.</summary>
    protected abstract WindowClass Class { get; }

    /// <summary>The icon of the head, or null.</summary>
    protected virtual Texture2D? HeadIcon => null;

    /// <summary>The translation keys of the tabs (none: no tab bar).</summary>
    protected virtual IReadOnlyList<string> TabKeys => [];

    /// <summary>The translation key of the help under «?» (null: no «?»).</summary>
    protected virtual string? HelpKey => null;

    /// <summary>The tab bar, or null without tabs.</summary>
    public KitTabBar? Tabs { get; private set; }

    /// <summary>The scrolled body.</summary>
    public VBoxContainer Body { get; private set; } = null!;

    /// <summary>The footer with the actions (right-aligned).</summary>
    public HBoxContainer Footer { get; private set; } = null!;

    /// <inheritdoc/>
    protected sealed override Vector2 WindowSize => new(Tok.WindowWidth(Class), Tok.WindowMaxHeight);

    /// <inheritdoc/>
    protected sealed override bool ScrollsContent => false;

    /// <summary>Raised with the index of the tab the player chose.</summary>
    public event Action<int>? TabChosen;

    /// <summary>Builds the controls of the body and the footer, once.</summary>
    protected abstract void BuildBody(VBoxContainer body, HBoxContainer footer);

    /// <inheritdoc/>
    protected override void BuildHead(HBoxContainer head)
    {
        ArgumentNullException.ThrowIfNull(head);
        if (HeadIcon is { } icon)
        {
            head.AddChild(new TextureRect
            {
                Name = "Icon",
                Texture = icon,
                MouseFilter = MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
            });
        }

        Label title = UiTheme.Label(TitleKey, UiTheme.WindowTitle);
        title.Name = "Title";
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        if (TabKeys.Count > 0)
        {
            Tabs = new KitTabBar("Tabs") { NumberKeys = true };
            for (int i = 0; i < TabKeys.Count; i++)
            {
                Tabs.Add("Tab" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), TabKeys[i]);
            }

            Tabs.TabChosen += index => TabChosen?.Invoke(index);
            head.AddChild(Tabs);
        }

        if (HelpKey is { } help)
        {
            head.AddChild(new KitButton("Help", ButtonKind.Ghost, "?") { TooltipText = help });
        }
    }

    /// <inheritdoc/>
    protected sealed override void BuildContent(VBoxContainer column)
    {
        ArgumentNullException.ThrowIfNull(column);
        // The cross names the window's key (the title does not).
        CloseButton.TooltipText = Tr("ui.window.close") + " (" + OS.GetKeycodeString(ToggleKey) + ")";
        CloseButton.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        var scroll = new ScrollContainer
        {
            Name = "Scroll",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        Body = new VBoxContainer { Name = "Body", SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        scroll.AddChild(Body);
        column.AddChild(scroll);
        Footer = new HBoxContainer { Name = "Footer", Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(Footer);
        BuildBody(Body, Footer);
        Footer.Visible = Footer.GetChildCount() > 0;
    }
}
