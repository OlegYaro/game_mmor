using System.Globalization;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>One row of a card's column: an icon, a name and a number in a colour.</summary>
/// <param name="Icon">Icon atlas id, or null.</param>
/// <param name="Name">The name (translated).</param>
/// <param name="Value">The number as shown.</param>
/// <param name="Tint">Its colour: rising, falling or plain.</param>
public sealed record CardRow(string? Icon, string Name, string Value, SlotTrend Tint);

/// <summary>A column of a card: «Запас», «Приход», «Расход».</summary>
/// <param name="Title">The column's head (translated).</param>
/// <param name="Total">The sum shown in the head, or empty.</param>
/// <param name="Tint">The colour of the sum.</param>
/// <param name="Rows">The rows.</param>
public sealed record CardColumn(string Title, string Total, SlotTrend Tint, IReadOnlyList<CardRow> Rows);

/// <summary>What the card of a top bar slot says (built by <see cref="ResourceBar"/>).</summary>
/// <param name="Id">The slot.</param>
/// <param name="Title">«Еда».</param>
/// <param name="Subtitle">«хватит на 9 дн. · +18 в день».</param>
/// <param name="Icon">The group's icon id.</param>
/// <param name="Week">The values of the last days, oldest first, the last one now (at least one).</param>
/// <param name="FirstDay">The game day (from 1) of <paramref name="Week"/>'s first value.</param>
/// <param name="Columns">The columns (empty: <paramref name="Body"/> instead).</param>
/// <param name="Total">The summary's number («+18 в день · 9 дн.»), or empty.</param>
/// <param name="TotalTint">The summary's colour.</param>
/// <param name="Body">A paragraph instead of the columns (residents, storages), or empty.</param>
/// <param name="Hint">«Клик: открыть склад на группе «Еда»».</param>
/// <param name="Key">The key of what the click opens.</param>
public sealed record ResourceCardData(
    string Id,
    string Title,
    string Subtitle,
    string? Icon,
    IReadOnlyList<long> Week,
    long FirstDay,
    IReadOnlyList<CardColumn> Columns,
    string Total,
    SlotTrend TotalTint,
    string Body,
    string Hint,
    string Key);

/// <summary>
/// The card of a top bar slot (UI v2 wave 3, CONTROLS §4.4, FINAL-SPEC §5.1, mockups 05_info): the one card skeleton of the
/// interface — the group's icon and its name centred, «хватит на 9 дн.» under it, the scene: the week's line drawn growing from the
/// left (the number now and a week ago over it, the days under it), then «Запас / Приход / Расход» in three columns with icons, the
/// summary and, at the foot, what a click on the slot opens with its key. It carries the windows' theme (glass or paper) over the
/// HUD's, hangs under its slot and is shown by <see cref="Hud"/>; it never takes the pointer.
/// </summary>
public partial class ResourceCard : PanelContainer
{
    /// <summary>Node name of the card.</summary>
    public const string NodeName = "ResourceCard";

    private const float GrowSeconds = 0.6f;

    private TextureRect _icon = null!;
    private Label _title = null!;
    private Label _subtitle = null!;
    private Sparkline _line = null!;
    private HBoxContainer _columns = null!;
    private Label _body = null!;
    private Label _totalName = null!;
    private Label _total = null!;
    private Label _hint = null!;
    private KeyCap _key = null!;
    private Control _totalRow = null!;

    /// <summary>The slot the card shows, or null while hidden.</summary>
    public string? SlotId { get; private set; }

    /// <summary>The card's data as shown (smoke tests read it).</summary>
    public ResourceCardData? Data { get; private set; }

    public override void _Ready()
    {
        Name = NodeName;
        Theme = UiTheme.Shared;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        CustomMinimumSize = new Vector2(Tok.BuildingCardWidth, 0);
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(column);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _icon = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            CustomMinimumSize = new Vector2(Tok.IconL, Tok.IconL),
        };
        head.AddChild(_icon);
        var names = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _title = UiTheme.Label(string.Empty, UiTheme.WindowTitle, HorizontalAlignment.Center);
        _subtitle = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Center);
        _title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _subtitle.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        names.AddChild(_title);
        names.AddChild(_subtitle);
        head.AddChild(names);

        // The icon's width again on the right, so the title is centred on the card.
        head.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(Tok.IconL, 0) });
        column.AddChild(head);
        column.AddChild(new HSeparator());

        _line = new Sparkline { Name = "Week", CustomMinimumSize = new Vector2(0, Tok.IconXl * 2) };
        column.AddChild(_line);
        column.AddChild(new HSeparator());

        _columns = new HBoxContainer { Name = "Columns", MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(_columns);
        _body = UiTheme.Label(string.Empty, UiTheme.Muted);
        _body.Name = "Body";
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        column.AddChild(_body);

        var total = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _totalName = UiTheme.Label("ui.res.card.total", UiTheme.Strong);
        _totalName.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _total = UiTheme.Label(string.Empty, UiTheme.Strong, HorizontalAlignment.Right);
        _total.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        total.AddChild(_totalName);
        total.AddChild(_total);
        _totalRow = total;
        column.AddChild(total);

        var foot = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _hint = UiTheme.Label(string.Empty, UiTheme.Muted);
        _hint.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        _hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foot.AddChild(_hint);
        _key = new KeyCap("CardKey", string.Empty) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        foot.AddChild(_key);
        column.AddChild(foot);
    }

    /// <summary>Shows <paramref name="data"/>; the week's line grows again when the slot changed.</summary>
    public void Present(ResourceCardData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        bool fresh = !string.Equals(SlotId, data.Id, StringComparison.Ordinal) || !Visible;
        SlotId = data.Id;
        Data = data;
        _icon.Texture = IconTextures.Of(data.Icon);
        _title.Text = data.Title;
        _subtitle.Text = data.Subtitle;
        _line.Set(data.Week, data.FirstDay, fresh);
        FillColumns(data.Columns);
        _body.Text = data.Body;
        _body.Visible = data.Body.Length > 0;
        _columns.Visible = data.Columns.Count > 0;
        _totalRow.Visible = data.Total.Length > 0;
        _total.Text = data.Total;
        _total.ThemeTypeVariation = data.TotalTint switch
        {
            SlotTrend.Up => UiTheme.GoodText,
            SlotTrend.Down => UiTheme.BadText,
            _ => UiTheme.Strong,
        };
        _hint.Text = data.Hint;
        _key.Key = data.Key;
        _key.Visible = data.Key.Length > 0;
        Visible = true;
        Size = new Vector2(Size.X, 0);
    }

    /// <summary>Hides the card.</summary>
    public void Dismiss()
    {
        Visible = false;
        SlotId = null;
    }

    // The columns are made again only when their shape changed; the texts are set every time.
    private void FillColumns(IReadOnlyList<CardColumn> columns)
    {
        while (_columns.GetChildCount() > 0)
        {
            Node child = _columns.GetChild(0);
            _columns.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < columns.Count; i++)
        {
            if (i > 0)
            {
                _columns.AddChild(new VSeparator());
            }

            _columns.AddChild(Column(columns[i]));
        }
    }

    private static VBoxContainer Column(CardColumn data)
    {
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightColumn, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label title = UiTheme.Label(data.Title, UiTheme.ListHeader);
        title.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        if (data.Total.Length > 0)
        {
            Label total = UiTheme.Label(data.Total, Tinted(data.Tint));
            total.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            head.AddChild(total);
        }

        column.AddChild(head);
        foreach (CardRow row in data.Rows)
        {
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
            if (row.Icon is not null)
            {
                line.AddChild(new TextureRect
                {
                    Texture = IconTextures.Of(row.Icon),
                    MouseFilter = MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = TextureFilterEnum.Nearest,
                    CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                });
            }

            Label name = UiTheme.Label(row.Name, UiTheme.Small);
            name.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.ClipText = true;
            line.AddChild(name);
            Label value = UiTheme.Label(row.Value, Tinted(row.Tint), HorizontalAlignment.Right);
            value.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            line.AddChild(value);
            column.AddChild(line);
        }

        return column;
    }

    private static string Tinted(SlotTrend tint) => tint switch
    {
        SlotTrend.Up => UiTheme.GoodText,
        SlotTrend.Down => UiTheme.BadText,
        _ => UiTheme.Small,
    };

    /// <summary>
    /// The scene of the card: the week's values as a line over a soft fill, growing from the left when the card opens, the number now
    /// and a week ago over it and the days under it (FINAL-SPEC §7: the growth is the card's only motion).
    /// </summary>
    private sealed partial class Sparkline : Control
    {
        private long[] _values = [];
        private long _firstDay;
        private float _grown = 1f;

        public Sparkline() => MouseFilter = MouseFilterEnum.Ignore;

        public void Set(IReadOnlyList<long> values, long firstDay, bool grow)
        {
            _values = [.. values];
            _firstDay = firstDay;
            if (grow)
            {
                _grown = 0f;
                SetProcess(true);
            }

            QueueRedraw();
        }

        public override void _Ready() => SetProcess(false);

        public override void _Process(double delta)
        {
            _grown = Math.Min(1f, _grown + ((float)delta / GrowSeconds));
            QueueRedraw();
            if (_grown >= 1f)
            {
                SetProcess(false);
            }
        }

        public override void _Draw()
        {
            if (_values.Length == 0)
            {
                return;
            }

            bool parchment = UiTheme.Style == UiStyleId.Parchment;
            Color ink = parchment ? Tok.TextMain : Tok.AccentGold;
            Color end = parchment ? Tok.StateGood : Tok.AccentGoldLight;
            Font? big = UiTheme.FontOf(Tok.Accent);
            Font? small = UiTheme.FontOf(Tok.Caption);
            int caption = Tok.Caption.Size;
            long now = _values[^1];
            float x0 = Tok.SpaceS;
            HudDraw.Text(this, big, Tok.Accent.Size, now.ToString(CultureInfo.InvariantCulture), x0, Tok.SpaceL, Tok.TextMain);
            if (_values.Length > 1)
            {
                string ago = string.Format(CultureInfo.InvariantCulture, Tr("ui.res.card.ago"), _values.Length - 1, _values[0]);
                HudDraw.Text(this, small, caption, ago, x0, Tok.SpaceL + Tok.SpaceXl - 2, Tok.TextMuted);
            }

            // The chart: under the numbers, above the day labels.
            float top = Tok.SpaceXxl + Tok.SpaceL;
            float bottom = Size.Y - Tok.SpaceL - Tok.SpaceXs;
            float left = Tok.SpaceL;
            float right = Size.X - Tok.SpaceL;
            long min = _values.Min();
            long max = _values.Max();
            if (max == min)
            {
                max = min + 1;
            }

            int n = _values.Length;
            var points = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float x = n == 1 ? right : left + ((right - left) * i / (n - 1));
                float y = bottom - ((bottom - top) * (_values[i] - min) / (max - min));
                points[i] = new Vector2(x, y);
            }

            // Only the grown part: the line up to the moving end, the fill under it.
            float reach = left + ((right - left) * _grown);
            var shown = new List<Vector2>(n + 1);
            for (int i = 0; i < n; i++)
            {
                if (points[i].X <= reach)
                {
                    shown.Add(points[i]);
                }
                else if (i == 0)
                {
                    // A single value (or a week that has just begun): there is no segment to grow along yet.
                    shown.Add(points[0]);
                    break;
                }
                else
                {
                    Vector2 a = points[i - 1];
                    Vector2 b = points[i];
                    shown.Add(a.Lerp(b, (reach - a.X) / Math.Max(1, b.X - a.X)));
                    break;
                }
            }

            DrawLine(new Vector2(left, bottom + 0.5f), new Vector2(right, bottom + 0.5f), Tok.LineHair, 1f);
            if (shown.Count >= 2 && shown[^1].X - shown[0].X > 1 && shown.Any(p => bottom - p.Y > 1))
            {
                var fill = new List<Vector2>(shown) { new(shown[^1].X, bottom), new(shown[0].X, bottom) };
                var colors = fill.Select(p => ink with { A = 0.22f * (1 - ((p.Y - top) / Math.Max(1, bottom - top))) }).ToArray();
                DrawPolygon([.. fill], colors);
                DrawPolyline([.. shown], ink, 2f, antialiased: true);
            }

            for (int i = 0; i < n; i++)
            {
                if (points[i].X <= reach + 0.5f)
                {
                    bool last = i == n - 1;
                    DrawCircle(points[i], last ? 5f : 3f, last ? end : ink);
                }
            }

            // The days: the first, the middle and «сегодня».
            if (n > 1)
            {
                HudDraw.Text(this, small, caption, string.Format(CultureInfo.InvariantCulture, Tr("ui.res.card.day"), _firstDay), left - Tok.SpaceXs, Size.Y - Tok.SpaceS, Tok.TextMuted);
                if (n > 2)
                {
                    string middle = string.Format(CultureInfo.InvariantCulture, Tr("ui.res.card.day"), _firstDay + ((n - 1) / 2));
                    float mx = points[(n - 1) / 2].X - (HudDraw.Width(small, caption, middle) / 2);
                    HudDraw.Text(this, small, caption, middle, mx, Size.Y - Tok.SpaceS, Tok.TextMuted);
                }
            }

            string today = Tr("ui.res.card.today");
            HudDraw.Text(this, small, caption, today, right - HudDraw.Width(small, caption, today) + Tok.SpaceXs, Size.Y - Tok.SpaceS, Tok.TextMuted);
        }
    }
}
