using Game.Cinema;
using Godot;

namespace Game.Ui;

/// <summary>
/// A letter (ADR 0019, <c>docs/audit/_atm_4_cinema.md</c> §2.4): a parchment card in the middle of the screen with a wax seal
/// (its shape tells the kind of news without colour: a red triangle a threat, a green circle good news, a blue square trade and
/// neighbours), a title, the text written letter by letter with a drop cap, the signature, and the buttons: «Показать» (when the
/// news has a place), an extra action (the bell for a raid, the market for a caravan) and «Понял». A click on the text finishes
/// the writing. The director decides when it shows and whether the game pauses meanwhile.
/// </summary>
public partial class LetterCard : PanelContainer
{
    /// <summary>Width of the card in design pixels.</summary>
    public const float CardWidth = 620;

    private const string OkKey = "letter.button.ok";
    private const string ShowKey = "letter.button.show";

    private TextureRect _seal = null!;
    private Label _title = null!;
    private RichTextLabel _body = null!;
    private Label _signature = null!;
    private Button _show = null!;
    private Button _extra = null!;
    private Button _ok = null!;
    private TypeWriter _writer = null!;

    /// <summary>The player closed the letter.</summary>
    public event Action? Closed;

    /// <summary>The player asked to see the place.</summary>
    public event Action? ShowRequested;

    /// <summary>The player pressed the extra action.</summary>
    public event Action? ExtraRequested;

    /// <summary>The card shown, or null.</summary>
    public MomentCard? Card { get; private set; }

    /// <summary>The written text as shown (smoke tests).</summary>
    public string BodyText => _body.GetParsedText();

    /// <summary>The title as shown (smoke tests).</summary>
    public string TitleText => _title.Text;

    /// <summary>True when the letter is fully written.</summary>
    public bool IsWritten => _writer.IsDone;

    public override void _Ready()
    {
        Name = "LetterCard";
        Visible = false;
        ThemeTypeVariation = UiTheme.LetterPanel;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(CardWidth, 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        AddChild(column);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", UiTheme.SpaceM);
        _seal = new TextureRect
        {
            CustomMinimumSize = new Vector2(48, 48),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            TextureFilter = TextureFilterEnum.Nearest,
        };
        head.AddChild(_seal);
        _title = UiTheme.Label(string.Empty, UiTheme.LetterTitle);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        head.AddChild(_title);
        column.AddChild(head);

        _body = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            ThemeTypeVariation = UiTheme.LetterRich,
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            // The wrap width is known before the first layout, so the card is not measured one letter wide (and screen tall).
            CustomMinimumSize = new Vector2(CardWidth - 96, 0),
        };
        _body.GuiInput += OnBodyInput;
        column.AddChild(_body);
        _writer = new TypeWriter(_body);

        _signature = UiTheme.Label(string.Empty, UiTheme.Signature, HorizontalAlignment.Right);
        _signature.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(_signature);

        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", UiTheme.SpaceS);
        _show = UiKit.Button(ShowKey, () => ShowRequested?.Invoke());
        _extra = UiKit.Button(string.Empty, () => ExtraRequested?.Invoke());
        _extra.ThemeTypeVariation = UiTheme.DangerButton;
        _ok = UiKit.Button(OkKey, Close);
        _ok.ThemeTypeVariation = UiTheme.AccentButton;
        _ok.CustomMinimumSize = new Vector2(140, 40);
        buttons.AddChild(_show);
        buttons.AddChild(_extra);
        buttons.AddChild(_ok);
        column.AddChild(buttons);
    }

    /// <summary>
    /// Shows <paramref name="card"/>: <paramref name="extraKey"/> names the extra action (empty: none), <paramref name="instant"/>
    /// shows the text at once, <paramref name="charsPerSecond"/> is the writing speed.
    /// </summary>
    public void Present(MomentCard card, string extraKey, bool instant, float charsPerSecond)
    {
        ArgumentNullException.ThrowIfNull(card);
        Card = card;
        _seal.Texture = UiTheme.Piece(card.Seal switch
        {
            SealKind.Threat => "seal_threat",
            SealKind.Diplomacy => "seal_diplomacy",
            _ => "seal_good",
        });
        _seal.Visible = _seal.Texture is not null;
        _title.Text = LineText.Of(card.LetterTitle);
        _body.Text = DropCap(LineText.Of(card.LetterBody));
        _signature.Text = card.Signature is null ? string.Empty : "— " + LineText.Of(card.Signature);
        _show.Visible = card.Moment.HasPlace;
        _extra.Visible = extraKey.Length > 0;
        _extra.Text = extraKey;
        _writer.CharsPerSecond = charsPerSecond;
        Visible = true;
        // As small as its content (a shorter letter than the last one shrinks), then in the middle of the screen.
        Centre();
        _writer.Start(instant);
    }

    /// <summary>Closes the letter.</summary>
    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        Card = null;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _writer.Advance(delta);
            Centre();
        }
    }

    // In the middle of the screen, a little above it (the letter reads like a page held up), on whole pixels.
    private void Centre()
    {
        // Back to the content's size: a rich text measured before its width was known can leave the card too tall.
        if (Size != GetCombinedMinimumSize())
        {
            ResetSize();
        }

        Vector2 screen = GetViewportRect().Size;
        Position = new Vector2(MathF.Round((screen.X - Size.X) / 2), MathF.Round(Math.Max(UiTheme.SpaceL, (screen.Y - Size.Y) * 0.42f)));
    }

    // Esc closes the letter before the pause menu sees it.
    public override void _Input(InputEvent @event)
    {
        if (Visible && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }

    private void OnBodyInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && !_writer.IsDone)
        {
            _writer.Finish();
            AcceptEvent();
        }
    }

    // The first letter bigger, in the title font and the seal's ink (the illuminated initial of a manuscript).
    private static string DropCap(string text)
    {
        string safe = text.Replace("[", "[lb]", StringComparison.Ordinal);
        if (safe.Length == 0)
        {
            return safe;
        }

        string color = UiTheme.PaperTitle.ToHtml(false);
        return $"[font_size={UiTheme.FontLetter + 16}][color=#{color}]{safe[0]}[/color][/font_size]{safe[1..]}";
    }
}
