using System.Globalization;
using Godot;

namespace Game.Ui.Kit;

/// <summary>The three levels of news (04_ui_design.md §B9).</summary>
public enum NoticeLevel
{
    /// <summary>A newcomer, a squad formed, the storage nearly full: the feed on the right, gone in seconds.</summary>
    News = 0,

    /// <summary>A caravan, a captive, a workshop standing long: the herald's strip with an action.</summary>
    Important = 1,

    /// <summary>A raid, an era, a defeat: a letter and the pause.</summary>
    Critical = 2,
}

/// <summary>
/// One piece of news of the Kit (iteration 2, В2): an icon, the fact in up to 60 characters, «×N» when the same news repeats. The
/// frame says the level, so «Тревога!» and «Пришёл житель» no longer look the same. The feed that holds, fades and folds them is
/// the panel's (ToastHost, wave 2-F); the explanation goes in the tooltip, not in the line.
/// </summary>
public partial class Notice : PanelContainer
{
    /// <summary>The longest fact a notice shows in its line; a longer one is cut with an ellipsis and kept whole in the tooltip.</summary>
    public const int MaxChars = 60;

    private readonly TextureRect _icon;
    private readonly Label _text;
    private readonly Label _repeat;

    /// <summary>A notice with the id <paramref name="id"/>.</summary>
    public Notice(string id, NoticeLevel level, string text, Texture2D? icon = null)
    {
        KitIds.Set(this, id);
        Level = level;
        MouseFilter = MouseFilterEnum.Pass;
        ThemeTypeVariation = level switch
        {
            NoticeLevel.Critical => UiTheme.AlarmPanel,
            NoticeLevel.Important => UiTheme.AlertPanel,
            _ => UiTheme.ToastPanel,
        };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _icon = new TextureRect
        {
            Name = "Icon",
            Texture = icon,
            Visible = icon is not null,
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(Tok.IconM, Tok.IconM),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _text = UiTheme.Label(string.Empty);
        _text.Name = "Text";
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _repeat = UiTheme.Label(string.Empty, UiTheme.Strong);
        _repeat.Name = "Repeat";
        _repeat.Visible = false;
        row.AddChild(_icon);
        row.AddChild(_text);
        row.AddChild(_repeat);
        AddChild(row);
        Fact = text;
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public Notice()
        : this("Notice", NoticeLevel.News, string.Empty)
    {
    }

    /// <summary>The level.</summary>
    public NoticeLevel Level { get; }

    /// <summary>How many times the same news came (1 at first).</summary>
    public int Times { get; private set; } = 1;

    /// <summary>The fact (translated); the line keeps <see cref="MaxChars"/> of it, the tooltip all of it.</summary>
    public string Fact
    {
        get => _fact;
        set
        {
            _fact = value;
            _text.Text = value.Length > MaxChars ? value[..(MaxChars - 1)] + "…" : value;
            TooltipText = value.Length > MaxChars ? value : TooltipText;
        }
    }

    private string _fact = string.Empty;

    /// <summary>The same news came again: «×N».</summary>
    public void Repeat()
    {
        Times++;
        _repeat.Text = "×" + Times.ToString(CultureInfo.InvariantCulture);
        _repeat.Visible = true;
    }
}
