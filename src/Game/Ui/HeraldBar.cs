using Game.Cinema;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The herald (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.5): a strip in the middle under the top bar with the horn and one
/// line of news in the present tense («Купцы у ворот!»), written letter by letter; it stays <see cref="HoldSeconds"/> after it
/// is written, then the next line comes. A line already waiting is not queued twice; a click finishes the writing, «Взглянуть»
/// shows the place. The director places it under the bar. It is the «important» level of the news (04_ui_design.md §B9, the
/// feed's own levels are <see cref="ToastHost"/>'s): one line at a time, written, held <see cref="HoldSeconds"/> (8 in
/// <c>data/ui/cinema.json</c>) and faded, never over a window: the windows keep below <see cref="TopBar.ClearBelow"/>.
/// </summary>
public partial class HeraldBar : PanelContainer
{
    /// <summary>Most lines that wait (the oldest goes first).</summary>
    public const int QueueLimit = 4;

    /// <summary>
    /// Width of the strip in design pixels: the strip is centred, so on the smallest canvas (1536 wide at 125 %) it still ends left
    /// of the news feed at the right (<see cref="ToastHost.FeedRegion"/>).
    /// </summary>
    public const float StripWidth = 640;

    private const double FadeSeconds = 0.35;

    private readonly List<MomentCard> _queue = [];
    private Label _text = null!;
    private Button _look = null!;
    private TypeWriter _writer = null!;
    private MomentCard? _current;
    private double _left;

    /// <summary>Seconds a written line stays.</summary>
    public double HoldSeconds { get; set; } = 6;

    /// <summary>Letters written per second.</summary>
    public float CharsPerSecond { get; set; } = 25;

    /// <summary>Show lines whole at once.</summary>
    public bool Instant { get; set; }

    /// <summary>The player asked to see the place of the line.</summary>
    public event Action<MomentCard>? LookRequested;

    /// <summary>The line shown, or empty (smoke tests).</summary>
    public string CurrentText => _current is null ? string.Empty : _text.Text;

    /// <summary>Lines spoken so far.</summary>
    public int Spoken { get; private set; }

    public override void _Ready()
    {
        Name = "HeraldBar";
        Visible = false;
        ThemeTypeVariation = UiTheme.HeraldPanel;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(StripWidth, 0);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(row);
        var horn = new TextureRect
        {
            Texture = UiTheme.Piece("horn"),
            CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        row.AddChild(horn);
        _text = UiTheme.Label(string.Empty, UiTheme.HeraldText);
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.VerticalAlignment = VerticalAlignment.Center;
        _text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        row.AddChild(_text);
        _writer = new TypeWriter(_text);
        _look = new Button { Text = "herald.look", FocusMode = FocusModeEnum.None, ThemeTypeVariation = UiTheme.FlatButton, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _look.Pressed += () =>
        {
            if (_current is not null)
            {
                LookRequested?.Invoke(_current);
            }
        };
        row.AddChild(_look);
        GuiInput += OnInput;
    }

    /// <summary>Queues a line (a card with a herald line); one already waiting with the same text is dropped.</summary>
    public void Say(MomentCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (card.Herald is null)
        {
            return;
        }

        string text = LineText.Of(card.Herald);
        if (_queue.Any(c => LineText.Of(c.Herald) == text) || (_current is not null && _text.Text == text))
        {
            return;
        }

        if (_queue.Count == QueueLimit)
        {
            _queue.RemoveAt(0);
        }

        _queue.Add(card);
    }

    /// <summary>Drops the shown line and everything waiting.</summary>
    public void Clear()
    {
        _queue.Clear();
        _current = null;
        Visible = false;
    }

    public override void _Process(double delta) => Advance(delta);

    /// <summary>Writes, holds and changes the lines (every frame; smoke tests call it directly).</summary>
    public void Advance(double delta)
    {
        if (_current is null)
        {
            if (_queue.Count == 0)
            {
                return;
            }

            _current = _queue[0];
            _queue.RemoveAt(0);
            _text.Text = LineText.Of(_current.Herald);
            _look.Visible = _current.Moment.HasPlace;
            _writer.CharsPerSecond = CharsPerSecond;
            _writer.Start(Instant);
            _left = HoldSeconds;
            Modulate = Colors.White;
            Visible = true;
            Spoken++;
            return;
        }

        _writer.Advance(delta);
        if (!_writer.IsDone)
        {
            return;
        }

        _left -= delta;
        Modulate = Colors.White with { A = (float)Math.Clamp(_left / FadeSeconds, 0, 1) };
        if (_left <= 0)
        {
            _current = null;
            Visible = false;
        }
    }

    private void OnInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && !_writer.IsDone)
        {
            _writer.Finish();
            AcceptEvent();
        }
    }
}
