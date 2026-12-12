using System.Globalization;
using Core.Raids;
using Game.Cinema;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// The card of the raid's review (step 3b, wave 3б.16, A2-29): a window panel at the left of the screen under the diagram the overlay draws over the
/// town — what the raid did (from which side, how many fell and fled), the legend of the diagram and up to two tips of building, each with «Построить
/// здесь», and «Закрыть». A left click on the card's body closes it too. It only shows what <see cref="RaidReview"/> says.
/// </summary>
public partial class RaidReviewCard : PanelContainer
{
    /// <summary>Node name.</summary>
    public const string NodeName = "RaidReviewCard";

    private Label _summary = null!;
    private Label _legend = null!;
    private VBoxContainer _tips = null!;
    private readonly List<Button> _builds = [];
    private readonly List<Label> _tipLabels = [];

    /// <summary>A tip's «Построить здесь» was pressed.</summary>
    public event Action<ReviewTip>? BuildRequested;

    /// <summary>The player closed the card.</summary>
    public event Action? CloseRequested;

    /// <summary>The review shown, or null.</summary>
    public RaidReview? Review { get; private set; }

    /// <summary>The texts of the tips as shown (smoke tests and screenshots).</summary>
    public IReadOnlyList<string> TipTexts => [.. _tipLabels.Select(l => l.Text)];

    /// <summary>The «Построить здесь» buttons, one per tip (smoke tests press them as the player does).</summary>
    public IReadOnlyList<Button> BuildButtons => _builds;

    /// <summary>The summary line as shown (smoke tests).</summary>
    public string SummaryText => _summary.Text;

    public override void _Ready()
    {
        Name = NodeName;
        Visible = false;
        ThemeTypeVariation = UiTheme.WindowPanel;
        MouseFilter = MouseFilterEnum.Stop;
        GuiInput += OnGuiInput;
        float width = Tok.WindowWidth(WindowClass.S);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn, CustomMinimumSize = new Vector2(width, 0) };
        AddChild(column);
        Label title = UiTheme.Label("ui.review.title", UiTheme.Heading);
        column.AddChild(title);
        _summary = Wrapped(UiTheme.Label(string.Empty), width);
        _legend = Wrapped(UiTheme.Label(string.Empty, UiTheme.Muted), width);
        column.AddChild(_summary);
        column.AddChild(_legend);
        _tips = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.LooseColumn };
        column.AddChild(_tips);
        Button close = UiKit.Button("ui.review.close", () => CloseRequested?.Invoke());
        close.ThemeTypeVariation = UiTheme.AccentButton;
        column.AddChild(close);
    }

    /// <summary>Shows <paramref name="review"/>.</summary>
    public void Present(RaidReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        Review = review;
        _summary.Text = string.Format(CultureInfo.InvariantCulture, Tr("ui.review.summary"), Tr(MomentText.FromKey(review.Side)), review.Fallen, review.Fled);
        _legend.Text = Tr(review.Loot.Count > 0 ? "ui.review.legend.loot" : "ui.review.legend");
        foreach (Node child in _tips.GetChildren())
        {
            child.QueueFree();
        }

        _builds.Clear();
        _tipLabels.Clear();
        if (review.Tips.Count == 0)
        {
            Label none = Wrapped(UiTheme.Label(Tr("ui.review.nothing")), Tok.WindowWidth(WindowClass.S));
            none.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            _tips.AddChild(none);
        }

        for (int i = 0; i < review.Tips.Count; i++)
        {
            ReviewTip tip = review.Tips[i];
            var row = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn };
            Label text = Wrapped(UiTheme.Label((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + TextOf(tip)), Tok.WindowWidth(WindowClass.S));
            text.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            Button build = UiKit.Button("ui.review.build", () => BuildRequested?.Invoke(tip));
            row.AddChild(text);
            row.AddChild(build);
            _tips.AddChild(row);
            _tipLabels.Add(text);
            _builds.Add(build);
        }

        Visible = true;
        Position = new Vector2(Tok.SpaceXxl, Tok.WindowWidth(WindowClass.S) / 2f);
    }

    /// <summary>Hides the card.</summary>
    public void Dismiss()
    {
        Visible = false;
        Review = null;
    }

    /// <summary>The text of a tip: what to build and why there.</summary>
    private string TextOf(ReviewTip tip) => tip.Kind switch
    {
        ReviewAdvice.Tower => string.Format(CultureInfo.InvariantCulture, Tr("ui.review.tip.tower"), Tr(MomentText.FromKey(tip.Side))),
        _ => Tr("ui.review.tip.wall"),
    };

    private static Label Wrapped(Label label, float width)
    {
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    private void OnGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            CloseRequested?.Invoke();
            AcceptEvent();
        }
    }
}
