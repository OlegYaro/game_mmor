using Core.Battle;
using Game.Battle;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui.Battle;

/// <summary>
/// The intro of the battle mode (iteration 2, Б22 part 1, 04_ui_design §B13 «Вход и выход», 03_combat_design §17.2): a strip at the top
/// with the battle's name and side («Набег! Орки с направления: север») and the phases of a defence «Угроза · Расстановка · Бой · Итог»
/// with the phase now in strong type. It stays <c>data/ui/battle.json introSeconds</c> (0.6 s) on real time, the pause included, and a
/// click skips it.
/// </summary>
public partial class BattleIntro : Control
{
    /// <summary>Node name under the interface root.</summary>
    public const string NodeName = "BattleIntro";

    /// <summary>The phases of a defence in their order.</summary>
    public static IReadOnlyList<BattlePhase> DefencePhases { get; } = [BattlePhase.Threat, BattlePhase.Deploy, BattlePhase.Fight, BattlePhase.Result];

    private readonly List<Label> _phases = [];
    private KitPanel _panel = null!;
    private Label _title = null!;
    private double _left;

    /// <summary>The title as shown (smoke tests read it).</summary>
    public string TitleText => _title.Text;

    /// <summary>The phase strip as shown, the phases joined by « · » (smoke tests read it).</summary>
    public string PhasesText => string.Join(" · ", _phases.Select(p => p.Text));

    /// <summary>The phase shown in strong type, or null.</summary>
    public BattlePhase? Current { get; private set; }

    public override void _Ready()
    {
        Name = NodeName;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        var center = new CenterContainer { Name = "Center", MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        center.OffsetTop = Tok.SpaceXxl * 2;
        AddChild(center);
        _panel = new KitPanel("BattleIntro", PanelKind.Alarm) { MouseFilter = MouseFilterEnum.Stop };
        _panel.GuiInput += OnPanelInput;
        center.AddChild(_panel);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, Alignment = BoxContainer.AlignmentMode.Center };
        _panel.AddChild(column);
        _title = UiTheme.Label(string.Empty, UiTheme.CinemaTitle, HorizontalAlignment.Center);
        _title.Name = "Title";
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(_title);
        var row = new HBoxContainer { Name = "Phases", MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow, Alignment = BoxContainer.AlignmentMode.Center };
        column.AddChild(row);
        foreach (BattlePhase phase in DefencePhases)
        {
            if (_phases.Count > 0)
            {
                row.AddChild(UiTheme.Label("·", UiTheme.Muted));
            }

            Label label = UiTheme.Label(BattleModeRules.PhaseKey(phase), UiTheme.Muted);
            label.Name = "Phase" + phase;
            _phases.Add(label);
            row.AddChild(label);
        }
    }

    /// <summary>Shows the intro with <paramref name="title"/> (translated) at <paramref name="phase"/> for <paramref name="seconds"/>.</summary>
    public void Play(string title, BattlePhase phase, double seconds)
    {
        _title.Text = title;
        Current = phase;
        for (int i = 0; i < _phases.Count; i++)
        {
            _phases[i].Text = Tr(BattleModeRules.PhaseKey(DefencePhases[i]));
            _phases[i].ThemeTypeVariation = DefencePhases[i] == phase ? UiTheme.Strong : UiTheme.Muted;
        }

        _left = Math.Max(0, seconds);
        Visible = _left > 0;
    }

    /// <summary>Hides the intro at once (a click, or the mode left).</summary>
    public void Skip()
    {
        _left = 0;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _left -= delta;
        if (_left <= 0)
        {
            Skip();
        }
    }

    private void OnPanelInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true })
        {
            Skip();
            _panel.AcceptEvent();
        }
    }
}
