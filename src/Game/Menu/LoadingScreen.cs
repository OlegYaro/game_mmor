using System.Globalization;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Menu;

/// <summary>
/// The loading screen (UI v2 wave 7, FINAL-SPEC §5.9 screen 16): over the world behind the menu, the emblem and the name, a panel of
/// 800 with what is being made («Создание мира…», the seed, size, difficulty and goal), a bar and the steps of the load — done, the one
/// running (pulsing), waiting — and under it a tip from the locale (<c>ui.tip.N</c>, «1 из 11», → for the next). The steps are the real
/// stages <c>Main</c> runs one after another (the world on a worker thread, the scene, the view, the first frame); the bar fills by
/// steps done, with a light running over the step in progress, so it never shows a progress that is not measured.
/// </summary>
public partial class LoadingScreen : Control
{
    // Seconds a tip stays before the next one.
    private const float TipSeconds = 8f;

    private readonly List<(Label Text, StepDot Dot)> _steps = [];
    private readonly List<string> _tips = [];
    private Label _title = null!;
    private Label _detail = null!;
    private Label _count = null!;
    private LoadingBar _bar = null!;
    private HFlowContainer _stepRow = null!;
    private MenuIcon _clock = null!;
    private Label _tip = null!;
    private Label _tipCount = null!;
    private int _step;
    private int _tipIndex;
    private float _tipTime;
    private float _time;

    /// <summary>The step running, 0-based (smoke tests).</summary>
    public int Step => _step;

    /// <summary>The number of steps.</summary>
    public int StepCount => _steps.Count;

    /// <summary>The shield of the family shown under the name (hidden until <see cref="ShowFamily"/>).</summary>
    public CrestView Crest { get; private set; } = null!;

    /// <summary>Shows the arms of the family whose town is being made (a new game); null hides them (a loaded save, whose seed is not yet read).</summary>
    public void ShowFamily(Game.World.FamilyArms? arms) => Crest.Family = arms;

    /// <summary>The tip shown, 0-based, and the number of tips in the locale.</summary>
    public (int Index, int Count) Tip => (_tipIndex, _tips.Count);

    public override void _Ready()
    {
        Name = nameof(LoadingScreen);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ProcessMode = ProcessModeEnum.Always;
        var shade = new Panel { ThemeTypeVariation = UiTheme.ScrimPanel, MouseFilter = MouseFilterEnum.Ignore };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);

        // The emblem and the name over the world.
        var hero = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
        hero.SetAnchorsPreset(LayoutPreset.CenterTop);
        hero.GrowHorizontal = GrowDirection.Both;
        hero.OffsetLeft = hero.OffsetRight = 0;
        hero.OffsetTop = hero.OffsetBottom = Tok.Menu.LoadingTop;
        hero.AddChild(new MenuIcon("win_hero", Tok.IconL * 2) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
        hero.AddChild(new TokenLabel("ui.menu.game_title", () => Tok.Cinema, () => Tok.Of(ThemeConfig.Active.Colors.Hud.AccentLight), outline: true) { HorizontalAlignment = HorizontalAlignment.Center });
        hero.AddChild(new TokenLabel("ui.menu.working_title", () => Tok.Label, () => Tok.HudMuted, outline: true)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Uppercase = true,
        });
        // Step 4 wave 4.8 (VIS-15): the arms of the family whose town is being made, under the name.
        Crest = new CrestView(Tok.IconL * 2) { Name = "FamilyCrest", SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        hero.AddChild(Crest);
        AddChild(hero);

        // The panel of the load.
        var stack = new VBoxContainer { Name = "LoadingStack", MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.Menu.Loading, 0) };
        stack.SetAnchorsPreset(LayoutPreset.Center);
        stack.GrowHorizontal = GrowDirection.Both;
        stack.GrowVertical = GrowDirection.Begin;
        stack.AnchorTop = stack.AnchorBottom = 1f;
        stack.OffsetLeft = stack.OffsetRight = 0;
        stack.OffsetTop = stack.OffsetBottom = -(Tok.Menu.LoadingTop / 2);
        var panel = new PanelContainer { Name = "LoadingPanel", ThemeTypeVariation = UiTheme.WindowPanel, MouseFilter = MouseFilterEnum.Ignore };
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _clock = new MenuIcon("state_clock", Tok.IconM);
        head.AddChild(_clock);
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        _title = UiTheme.Label(string.Empty, UiTheme.Title);
        words.AddChild(_title);
        _detail = UiTheme.Label(string.Empty, UiTheme.Muted);
        _detail.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        words.AddChild(_detail);
        head.AddChild(words);
        _count = UiTheme.Label(string.Empty, UiTheme.AccentNumbers);
        _count.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _count.VerticalAlignment = VerticalAlignment.Center;
        head.AddChild(_count);
        column.AddChild(head);
        _bar = new LoadingBar();
        column.AddChild(_bar);
        _stepRow = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_stepRow);
        panel.AddChild(column);
        stack.AddChild(panel);
        stack.AddChild(MenuKit.Gap(0, Tok.SpaceXxl));

        // The tip.
        var tipPanel = new PanelContainer { Name = "TipPanel", ThemeTypeVariation = UiTheme.WindowPanel, MouseFilter = MouseFilterEnum.Stop };
        var tipRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tipRow.AddChild(new MenuIcon("group_storage", Tok.IconL));
        var tipWords = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.TightColumn };
        tipWords.AddChild(MenuKit.Section("ui.loading.tip"));
        _tip = UiTheme.Label(string.Empty);
        _tip.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        tipWords.AddChild(_tip);
        tipRow.AddChild(tipWords);
        _tipCount = UiTheme.Label(string.Empty, UiTheme.Muted);
        _tipCount.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _tipCount.VerticalAlignment = VerticalAlignment.Center;
        tipRow.AddChild(_tipCount);
        tipRow.AddChild(new KeyCap("TipNextKey", "→") { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        tipPanel.AddChild(tipRow);
        tipPanel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                NextTip();
            }
        };
        stack.AddChild(tipPanel);
        AddChild(stack);
        ReadTips();
    }

    /// <summary>
    /// Starts a load: the title (a key), the line of what is being made (already formatted) and the keys of its steps; the first one
    /// runs. The tip starts at <paramref name="tipStart"/> (Main passes a new one each time).
    /// </summary>
    public void Begin(string titleKey, string detail, IReadOnlyList<string> stepKeys, int tipStart)
    {
        ArgumentNullException.ThrowIfNull(stepKeys);
        _title.Text = titleKey;
        _detail.Text = detail;
        foreach (Node child in _stepRow.GetChildren())
        {
            _stepRow.RemoveChild(child);
            child.QueueFree();
        }

        _steps.Clear();
        foreach (string key in stepKeys)
        {
            var item = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var dot = new StepDot();
            item.AddChild(dot);
            Label text = UiTheme.Label(key, UiTheme.Muted);
            text.VerticalAlignment = VerticalAlignment.Center;
            item.AddChild(text);
            _stepRow.AddChild(item);
            _steps.Add((text, dot));
        }

        _tipIndex = _tips.Count > 0 ? ((tipStart % _tips.Count) + _tips.Count) % _tips.Count : 0;
        _tipTime = 0;
        ShowTip();
        SetStep(0);
    }

    /// <summary>Marks the steps before <paramref name="index"/> done and runs <paramref name="index"/> (the step count: all done).</summary>
    public void SetStep(int index)
    {
        _step = Math.Clamp(index, 0, _steps.Count);
        for (int i = 0; i < _steps.Count; i++)
        {
            StepState state = i < _step ? StepState.Done : i == _step ? StepState.Running : StepState.Waiting;
            _steps[i].Dot.State = state;
            _steps[i].Text.ThemeTypeVariation = state == StepState.Running ? UiTheme.Strong : state == StepState.Done ? string.Empty : UiTheme.Muted;
        }

        _bar.Set(_step, _steps.Count);
        _count.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.loading.step_of"), Math.Min(_step + 1, _steps.Count), _steps.Count);
    }

    /// <summary>Shows the next tip (→ or a click on the tip).</summary>
    public void NextTip()
    {
        if (_tips.Count > 0)
        {
            _tipIndex = (_tipIndex + 1) % _tips.Count;
            _tipTime = 0;
            ShowTip();
        }
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        _clock.Alpha = 0.55f + (0.45f * MathF.Abs(MathF.Cos(_time * Mathf.Pi / 1.2f)));
        _tipTime += (float)delta;
        if (_tipTime >= TipSeconds)
        {
            NextTip();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Right })
        {
            NextTip();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && _tip is not null)
        {
            ReadTips();
            ShowTip();
        }
    }

    // The tips of the locale: ui.tip.1, ui.tip.2… up to the first key without a text.
    private void ReadTips()
    {
        _tips.Clear();
        for (int i = 1; i < 100; i++)
        {
            string key = "ui.tip." + i.ToString(CultureInfo.InvariantCulture);
            if (TranslationServer.Translate(key).ToString() == key)
            {
                break;
            }

            _tips.Add(key);
        }
    }

    private void ShowTip()
    {
        if (_tips.Count == 0)
        {
            _tip.GetParent().GetParent().GetParent<Control>().Visible = false;
            return;
        }

        _tip.Text = _tips[_tipIndex];
        _tipCount.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.loading.tip_of"), _tipIndex + 1, _tips.Count);
    }
}

/// <summary>The state of a step of the load.</summary>
public enum StepState
{
    /// <summary>Not begun.</summary>
    Waiting,

    /// <summary>Running now.</summary>
    Running,

    /// <summary>Done.</summary>
    Done,
}

/// <summary>The dot before a step of the load: a hollow ring (waiting), the accent pulsing (running), the «good» dot (done).</summary>
public partial class StepDot : Control
{
    private StepState _state;
    private float _time;

    public StepDot()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(Tok.SpaceM, Tok.SpaceM);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>The state shown.</summary>
    public StepState State
    {
        get => _state;
        set
        {
            _state = value;
            QueueRedraw();
        }
    }

    public override void _Process(double delta)
    {
        if (_state == StepState.Running)
        {
            _time += (float)delta;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        float r = Tok.SpaceXs;
        Vector2 c = Size / 2;
        var box = new Rect2(c - new Vector2(r, r), new Vector2(r * 2, r * 2));
        switch (_state)
        {
            case StepState.Done:
                HudDraw.Round(this, box, Tok.StateGood, r);
                break;
            case StepState.Running:
                float glow = 0.5f + (0.5f * MathF.Abs(MathF.Cos(_time * Mathf.Pi / 1.2f)));
                HudDraw.Round(this, box.Grow(2), Tok.AccentChosen with { A = 0.35f * glow }, r + 2);
                HudDraw.Round(this, box, Tok.AccentChosen, r);
                break;
            default:
                HudDraw.Ring(this, box, Tok.TextMuted, r, 1.5f);
                break;
        }
    }
}

/// <summary>
/// The bar of the load (FINAL-SPEC §5.9: 8 high, with a light): sunk in the panel, filled by the steps done, a light running over the
/// segment of the step in progress (it moves, it does not grow: nothing there is measured).
/// </summary>
public partial class LoadingBar : Control
{
    private int _done;
    private int _count = 1;
    private float _time;

    public LoadingBar()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(0, Tok.SpaceS);
    }

    /// <summary>Shows <paramref name="done"/> of <paramref name="count"/> steps done.</summary>
    public void Set(int done, int count)
    {
        _done = done;
        _count = Math.Max(1, count);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = Size.Y / 2;
        var track = new Rect2(Vector2.Zero, Size);
        HudDraw.Round(this, track, Tok.SurfaceInset, r);
        float step = Size.X / _count;
        float filled = step * Math.Min(_done, _count);
        if (filled > 0)
        {
            HudDraw.Gradient(this, new Rect2(0, 0, filled, Size.Y), Tok.AccentGoldLight.Lerp(Tok.AccentChosen, 0.5f), Tok.AccentChosen, r);
        }

        if (_done < _count)
        {
            // The light: a soft band crossing the running step's segment every 1.6 seconds.
            float band = step / 3;
            float t = _time / 1.6f % 1f;
            float x = filled + ((step + band) * t) - band;
            var light = new Rect2(Math.Max(filled, x), 0, Math.Min(band, filled + step - Math.Max(filled, x)), Size.Y);
            if (light.Size.X > 0)
            {
                HudDraw.Round(this, light, Tok.AccentChosen with { A = 0.45f }, r);
            }
        }

        HudDraw.Ring(this, track, Tok.LineHair, r);
    }
}
