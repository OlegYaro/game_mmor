using System.Globalization;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>
/// Readability of the Kit windows (iteration 2, В15, 04_ui_design §C2): every window of the Kit, on every tab, in both interface styles, in Russian and in English, on the
/// canvases of a 1280×720 window (125 %: 1536×864) and a 2560×1440 one (100 %: 1920×1080). The layout is run by hand (the smoke has no frames).
/// Checks: the window lies inside its root; no text is cut (a label narrower than its text, an autowrapped label that lost lines); no child sticks
/// out of its box container or of the window, and siblings of a box do not overlap; the body of the window does not need a horizontal scroll, and
/// a vertical one only when it holds a list or a scroll of its own; every button is at least as big as the theme's smallest one. Returns null when
/// everything passed, otherwise the reason.
/// </summary>
public static class UiReadabilitySmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_readability";
    private const float Slack = 1.5f;

    // The canvases of the two windows the plan names: the project stretches to 1920×1080, the interface step divides it («Auto»: 125 % up to 800 high).
    private static readonly (string Name, int Width, int Height, int Percent)[] _screens = [("1280x720", 1920, 1080, 125), ("2560x1440", 1920, 1080, 100)];

    private static readonly string[] _locales = ["ru", "en"];

    // Windows whose body may scroll on a low window (UI v2 wave 5): the hubs lay several zones side by side and under each other for 1920×1080
    // («Вождь»: the goal's road, three zones and the talents; «Склад и торговля»: the baskets, the table, the thin items and the cells beside
    // the exchange; «Люди»: the trades' gauges and the presets beside the residents); on 1280×720 their body scrolls. Listed with the reason.
    private static readonly string[] _mayScroll = ["HeroWindow", "StorageWindow", "ResidentsWindow"];

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        string previous = TranslationServer.GetLocale();
        try
        {
            if (!host.Initialize(dir))
            {
                return "readability: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "readability: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            if (PacifyScenario.BuildTown(host) is { } town)
            {
                return "readability: " + town;
            }

            return Run(root.UiRoot) ?? UiStyleSmoke.Check(root) ?? RingsSmoke.Check(host, root);
        }
        finally
        {
            TranslationServer.SetLocale(previous);
            root?.QueueFree();
            host.QueueFree();
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? Run(UiRoot ui)
    {
        var windows = new List<KitWindow>();
        Collect(ui, windows);
        // UI v2 wave 4: «Производство» is gone (its orders live in the building card, its summary in «Назначения»). Wave 5: the hubs merged
        // the trade into «Склад и торговля», the chronicle into «Вождь», the army and the factions into «Мир и войско» (no Kit window: the map).
        if (windows.Count < 3)
        {
            return $"readability: found {windows.Count} Kit windows, expected at least 3";
        }

        int checks = 0;
        int min = Math.Min(Tok.ButtonCompactHeight, Tok.TabHeight);
        UiStyleId before = UiTheme.Style;
        try
        {
            foreach (UiStyleId style in UiPrefs.Styles)
            {
                // UI v2 wave 1: both interface styles (their type sizes differ: window titles 28 / 34, card titles 32 / 36).
                UiTheme.Use(style);
                if (RunStyle(ui, windows, min, UiPrefs.Id(style), ref checks) is { } problem)
                {
                    return problem;
                }
            }
        }
        finally
        {
            UiTheme.Use(before);
        }

        GD.Print($"Smoke readability: {windows.Count} windows, {checks} views (crystal and parchment, ru and en, 1280x720 and 2560x1440): no cut text, no overlap, no stray scroll, buttons ≥ {min} px");
        return null;
    }

    private static string? RunStyle(UiRoot ui, List<KitWindow> windows, int min, string style, ref int checks)
    {
        foreach (string locale in _locales)
        {
            TranslationServer.SetLocale(locale);
            ui.GetTree().Root.PropagateNotification((int)Node.NotificationTranslationChanged); // the labels take the new language now, not on idle
            foreach ((string name, int width, int height, int percent) in _screens)
            {
                (float rootWidth, float rootHeight) = UiScaleMath.RootSize(width, height, percent);
                ui.Size = new Vector2(rootWidth, rootHeight);
                foreach (KitWindow window in windows)
                {
                    window.FitToScreen();
                    window.Open();
                    int tabs = Math.Max(1, window.Tabs?.Tabs.Count ?? 1);
                    for (int tab = 0; tab < tabs; tab++)
                    {
                        if (window.Tabs is { } bar && tab < bar.Tabs.Count)
                        {
                            bar.Tabs[tab].EmitSignal(BaseButton.SignalName.Pressed);
                        }

                        window.Refresh();
                        for (int pass = 0; pass < 3; pass++)
                        {
                            Layout(window); // a wrapped label asks for its height once it has its width: more passes
                        }

                        if (Inspect(ui, window, min) is { } problem)
                        {
                            window.Close();
                            return $"readability: {window.GetType().Name} tab {tab} [{style}, {locale}, {name}]: {problem}";
                        }

                        checks++;
                    }

                    window.Close();
                }
            }
        }

        return null;
    }

    private static void Collect(Node node, List<KitWindow> into)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is KitWindow window && child is not SmokeKitWindow)
            {
                into.Add(window);
            }

            Collect(child, into);
        }
    }

    // The engine sorts containers on idle; the smoke has no frames, so it sorts them top down at once.
    private static void Layout(Control control)
    {
        if (!control.Visible)
        {
            return;
        }

        if (control is Container)
        {
            control.Notification((int)Container.NotificationSortChildren);
        }

        if (control is Label { AutowrapMode: not TextServer.AutowrapMode.Off })
        {
            control.UpdateMinimumSize(); // the label has its width now: its height follows (the engine does it on idle)
        }

        foreach (Node child in control.GetChildren())
        {
            if (child is Control c)
            {
                Layout(c);
            }
        }
    }

    private static string? Inspect(UiRoot ui, KitWindow window, int minButton)
    {
        // The window's box from its anchors (a hub of UI v2 wave 5 is anchored top left, the others centred) and offsets.
        var rect = new Rect2(new Vector2(window.AnchorLeft * ui.Size.X, window.AnchorTop * ui.Size.Y) + new Vector2(window.OffsetLeft, window.OffsetTop),
            window.CustomMinimumSize);
        if (rect.Position.X < -Slack || rect.Position.Y < -Slack || rect.End.X > ui.Size.X + Slack || rect.End.Y > ui.Size.Y + Slack)
        {
            return $"the window {rect} is outside its root {ui.Size}";
        }

        ScrollContainer? scroll = window.GetNodeOrNull<ScrollContainer>("Column/Scroll");
        if (scroll is null)
        {
            return "no body scroll";
        }

        float bodyWidth = window.Body.GetCombinedMinimumSize().X;
        if (bodyWidth > scroll.Size.X + Slack)
        {
            return $"the body needs {bodyWidth:0} px, the window gives {scroll.Size.X:0}: a horizontal scroll";
        }

        float bodyHeight = window.Body.GetCombinedMinimumSize().Y;
        if (bodyHeight > scroll.Size.Y + Slack && !HoldsScroll(window.Body))
        {
            if (_mayScroll.Contains(window.GetType().Name))
            {
                GD.Print($"Smoke readability note: {window.GetType().Name} body {bodyHeight:0} of {scroll.Size.Y:0} scrolls (allowed)");
                return Walk(window, window, scroll, minButton);
            }

            string parts = string.Join(", ", window.Body.GetChildren().OfType<Control>().Where(k => k.Visible).Select(k => $"{k.Name} {k.GetCombinedMinimumSize().X:0}x{k.GetCombinedMinimumSize().Y:0} (size {k.Size.X:0}x{k.Size.Y:0})"));
            return $"the body is {bodyHeight:0} px high in a window of {scroll.Size.Y:0}: the body scrolls with no list of its own to scroll [{parts}]";
        }

        return Walk(window, window, scroll, minButton);
    }

    private static bool HoldsScroll(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is KitList or ScrollContainer || HoldsScroll(child))
            {
                return true;
            }
        }

        return false;
    }

    // Every shown control of the window: its text, its place in its box, its size.
    private static string? Walk(KitWindow window, Control control, ScrollContainer scroll, int minButton)
    {
        foreach (Node child in control.GetChildren())
        {
            if (child is not Control { Visible: true } c)
            {
                continue;
            }

            if (Problem(window, c, scroll, minButton) is { } problem)
            {
                return $"{window.GetPathTo(c)}: {problem}";
            }

            if (Walk(window, c, scroll, minButton) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    private static string? Problem(KitWindow window, Control c, ScrollContainer scroll, int minButton)
    {
        if (c is Label label && label.Text.Length > 0)
        {
            string shown = label.Tr(label.Text);
            Font font = label.GetThemeFont("font");
            int size = label.GetThemeFontSize("font_size");
            if (label.AutowrapMode == TextServer.AutowrapMode.Off)
            {
                float text = font.GetStringSize(shown, HorizontalAlignment.Left, -1, size).X;
                if (text > label.Size.X + Slack && label.Size.X > 0)
                {
                    return $"the text '{Short(shown)}' is {text:0} px wide in a label of {label.Size.X:0}";
                }
            }
            else if (label.GetLineCount() > label.GetVisibleLineCount())
            {
                return $"the text '{Short(shown)}' lost {label.GetLineCount() - label.GetVisibleLineCount()} lines";
            }
        }

        if (c is BaseButton and not CheckBox and not CheckButton && c.Size.Y + Slack < minButton)
        {
            return $"the button is {c.Size.X:0}×{c.Size.Y:0}, the smallest of the theme is {minButton}";
        }

        // Outside the window's box (the body's height is the scroll's business: only the width counts there).
        Rect2 global = c.GetGlobalRect();
        Rect2 box = window.GetGlobalRect();
        float scale = c.GetGlobalTransform().Scale.X;
        float slack = Slack * scale;
        if (global.End.X > box.End.X + slack || global.Position.X < box.Position.X - slack)
        {
            return $"sticks out of the window sideways ({global.Position.X:0}..{global.End.X:0} against {box.Position.X:0}..{box.End.X:0})";
        }

        return c is BoxContainer or GridContainer ? Overlap(c) : null;
    }

    // The children of a box lie one beside another: none sticks out of the box, none sits on a sibling.
    private static string? Overlap(Control box)
    {
        Rect2 own = new(Vector2.Zero, box.Size);
        List<Control> shown = [.. box.GetChildren().OfType<Control>().Where(k => k.Visible && k.Size.X > 0 && k.Size.Y > 0)];
        for (int i = 0; i < shown.Count; i++)
        {
            Rect2 a = shown[i].GetRect();
            if (a.End.X > own.End.X + Slack || a.Position.X < -Slack)
            {
                return $"the child '{shown[i].Name}' {a} sticks out of its box {own}";
            }

            for (int j = i + 1; j < shown.Count; j++)
            {
                Rect2 overlap = a.Intersection(shown[j].GetRect());
                if (overlap.Size.X > Slack && overlap.Size.Y > Slack)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"'{shown[i].Name}' {a} overlaps '{shown[j].Name}' {shown[j].GetRect()}");
                }
            }
        }

        return null;
    }

    private static string Short(string text) => text.Length <= 40 ? text.ReplaceLineEndings(" ") : text[..40].ReplaceLineEndings(" ") + "…";
}
