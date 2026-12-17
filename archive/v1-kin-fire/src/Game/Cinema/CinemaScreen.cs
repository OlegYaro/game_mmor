using System.Globalization;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Cinema;

/// <summary>
/// The screen layer of the cinema (ADR 0019), over the HUD and the black bars (layer 91), under the toasts: the scene title and
/// its line (they fade in, stay and fade out on their own), and while a raid on the player is announced the arrow at the edge
/// of the screen pointing to where it will come out, with the game hours and minutes left, and a cold haze along that edge.
/// Nothing here takes the mouse.
/// </summary>
public partial class CinemaScreen : CanvasLayer
{
    /// <summary>Canvas layer: over the bars (90), under the toasts (100).</summary>
    public const int ScreenLayer = 91;

    private const float FadeIn = 0.45f;
    private const float FadeOut = 0.7f;
    private const float ArrowSize = 48f;
    private const float HazeDepth = 220f;

    private Control _root = null!;
    private Label _title = null!;
    private Label _subtitle = null!;
    private TypeWriter _subWriter = null!;
    private TextureRect _arrow = null!;
    private Label _countdown = null!;
    private TextureRect _haze = null!;
    private float _titleLeft;
    private float _titleTotal;

    /// <summary>The title shown, or empty (smoke tests).</summary>
    public string TitleText => _title.Visible ? _title.Text : string.Empty;

    /// <summary>Step 3b wave 3б.17 (VIS-31): the sheet with the scout's way for the scene «Лагерь найден».</summary>
    public FoundMapView Map { get; private set; } = null!;

    /// <summary>True while the raid arrow shows (smoke tests).</summary>
    public bool ArrowShown => _arrow.Visible;

    /// <summary>Letters of the subtitle written per second.</summary>
    public float CharsPerSecond { get; set; } = 25;

    /// <summary>Show the subtitle whole at once.</summary>
    public bool Instant { get; set; }

    public override void _Ready()
    {
        Name = "CinemaScreen";
        Layer = ScreenLayer;
        // The interface root of this layer (ADR 0032), unscaled: the raid arrow stands on the world's screen positions.
        _root = UiRoot.Attach(this, scaled: false);

        _haze = new TextureRect
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = Haze(),
        };
        _root.AddChild(_haze);

        var titles = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        titles.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        titles.AnchorTop = 0.22f;
        titles.AnchorBottom = 0.5f;
        _root.AddChild(titles);
        _title = UiTheme.Label(string.Empty, UiTheme.CinemaTitle, HorizontalAlignment.Center);
        _title.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
        _title.Visible = false;
        titles.AddChild(_title);
        _subtitle = UiTheme.Label(string.Empty, UiTheme.CinemaSubtitle, HorizontalAlignment.Center);
        _subtitle.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _subtitle.Visible = false;
        titles.AddChild(_subtitle);
        _subWriter = new TypeWriter(_subtitle);

        // Step 3b wave 3б.17 (VIS-31): the sheet with the scout's way, under the title's lines, over the lower half of the screen.
        Map = new FoundMapView();
        Map.AnchorLeft = 0.33f;
        Map.AnchorRight = 0.67f;
        Map.AnchorTop = 0.45f;
        Map.AnchorBottom = 0.9f;
        _root.AddChild(Map);

        _arrow = new TextureRect
        {
            Visible = false,
            Texture = UiTheme.Piece("arrow"),
            Size = new Vector2(ArrowSize, ArrowSize),
            PivotOffset = new Vector2(ArrowSize / 2, ArrowSize / 2),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _root.AddChild(_arrow);
        _countdown = UiTheme.Label(string.Empty, UiTheme.NumbersText, HorizontalAlignment.Center);
        _countdown.Visible = false;
        _countdown.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
        _root.AddChild(_countdown);
    }

    /// <summary>Shows a title and its line for <paramref name="seconds"/> (with the fades); empty texts hide them.</summary>
    public void ShowTitle(string title, string subtitle, float seconds)
    {
        _title.Text = title;
        _subtitle.Text = subtitle;
        _title.Visible = title.Length > 0;
        _subtitle.Visible = subtitle.Length > 0;
        _titleTotal = Math.Max(seconds, FadeIn + FadeOut);
        _titleLeft = _titleTotal;
        _subWriter.CharsPerSecond = CharsPerSecond;
        _subWriter.Start(Instant);
        SetTitleAlpha(0f);
    }

    /// <summary>Hides the title at once (a skipped scene keeps no title).</summary>
    public void HideTitle()
    {
        _titleLeft = 0;
        _title.Visible = false;
        _subtitle.Visible = false;
    }

    /// <summary>
    /// Points the arrow at <paramref name="screenTarget"/> (screen pixels) with <paramref name="minutesLeft"/> game minutes left:
    /// when the target is on screen the arrow stands over it, otherwise at the edge towards it with the haze along that edge.
    /// Null hides both.
    /// </summary>
    public void PointAt(Vector2? screenTarget, long minutesLeft, int margin)
    {
        if (screenTarget is not Vector2 target)
        {
            _arrow.Visible = false;
            _countdown.Visible = false;
            _haze.Visible = false;
            return;
        }

        Vector2 size = _root.Size;
        Vector2 centre = size / 2;
        Rect2 inner = new(new Vector2(margin, margin), size - new Vector2(2 * margin, 2 * margin));
        Vector2 at;
        float angle;
        if (inner.HasPoint(target))
        {
            at = target - new Vector2(0, ArrowSize);
            angle = MathF.PI / 2; // pointing down at the place
            _haze.Visible = false;
        }
        else
        {
            Vector2 dir = (target - centre).Normalized();
            float tx = dir.X == 0 ? float.MaxValue : ((dir.X > 0 ? inner.End.X : inner.Position.X) - centre.X) / dir.X;
            float ty = dir.Y == 0 ? float.MaxValue : ((dir.Y > 0 ? inner.End.Y : inner.Position.Y) - centre.Y) / dir.Y;
            at = centre + (dir * Math.Min(tx, ty));
            angle = dir.Angle();
            PlaceHaze(dir, size);
        }

        _arrow.Visible = _arrow.Texture is not null;
        _arrow.Position = at - (_arrow.Size / 2);
        _arrow.Rotation = angle;
        _countdown.Visible = true;
        _countdown.Text = string.Create(CultureInfo.InvariantCulture, $"{minutesLeft / 60}:{minutesLeft % 60:D2}");
        _countdown.ResetSize();
        _countdown.Position = at + new Vector2(-_countdown.Size.X / 2, (ArrowSize / 2) + 2);
    }

    public override void _Process(double delta)
    {
        if (_titleLeft <= 0)
        {
            return;
        }

        _titleLeft -= (float)delta;
        _subWriter.Advance(delta);
        float shown = _titleTotal - _titleLeft;
        float alpha = Math.Min(Math.Clamp(shown / FadeIn, 0f, 1f), Math.Clamp(_titleLeft / FadeOut, 0f, 1f));
        SetTitleAlpha(alpha);
        if (_titleLeft <= 0)
        {
            HideTitle();
        }
    }

    private void SetTitleAlpha(float alpha)
    {
        _title.Modulate = new Color(1, 1, 1, alpha);
        _subtitle.Modulate = new Color(1, 1, 1, alpha);
    }

    // A strip along the edge the raid comes from: cold grey-blue, fading towards the middle (a haze on the horizon).
    private void PlaceHaze(Vector2 dir, Vector2 size)
    {
        bool sideways = Math.Abs(dir.X) >= Math.Abs(dir.Y);
        _haze.Visible = true;
        _haze.PivotOffset = Vector2.Zero;
        if (sideways)
        {
            _haze.Size = new Vector2(size.Y, HazeDepth);
            _haze.Rotation = dir.X > 0 ? MathF.PI / 2 : -MathF.PI / 2;
            _haze.Position = dir.X > 0 ? new Vector2(size.X, 0) : new Vector2(0, size.Y);
        }
        else
        {
            _haze.Size = new Vector2(size.X, HazeDepth);
            _haze.Rotation = dir.Y > 0 ? MathF.PI : 0;
            _haze.Position = dir.Y > 0 ? new Vector2(size.X, size.Y) : Vector2.Zero;
        }
    }

    // The haze texture: dense at the top row, gone at the bottom.
    private static GradientTexture2D Haze()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(0.62f, 0.68f, 0.8f, 0.42f));
        gradient.SetColor(1, new Color(0.62f, 0.68f, 0.8f, 0f));
        return new GradientTexture2D { Gradient = gradient, FillFrom = Vector2.Zero, FillTo = new Vector2(0, 1), Width = 4, Height = 64 };
    }
}
