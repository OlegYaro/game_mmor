using Godot;

namespace Game.Ui.Kit;

/// <summary>
/// The header of a section of a window (iteration 2, В2): an icon (size.iconM), the title in type.subtitle, a counter on the right
/// and the brass rule under them.
/// </summary>
public partial class KitHeader : VBoxContainer
{
    private readonly TextureRect _icon;
    private readonly Label _title;
    private readonly Label _count;

    /// <summary>A header with the id <paramref name="id"/> and the translation key or text <paramref name="title"/>.</summary>
    public KitHeader(string id, string title, Texture2D? icon = null)
    {
        KitIds.Set(this, id);
        ThemeTypeVariation = UiTheme.TightColumn;
        MouseFilter = MouseFilterEnum.Ignore;
        var row = new HBoxContainer { Name = "Row", MouseFilter = MouseFilterEnum.Ignore };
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
        _title = UiTheme.Label(title, UiTheme.Title);
        _title.Name = "Title";
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _count = UiTheme.Label(string.Empty, UiTheme.Muted, HorizontalAlignment.Right);
        _count.Name = "Count";
        _count.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_icon);
        row.AddChild(_title);
        row.AddChild(_count);
        AddChild(row);
        AddChild(new HSeparator { Name = "Rule", MouseFilter = MouseFilterEnum.Ignore });
    }

    /// <summary>Godot needs a parameterless constructor for scene instancing.</summary>
    public KitHeader()
        : this("KitHeader", string.Empty)
    {
    }

    /// <summary>The title.</summary>
    public string Title
    {
        get => _title.Text;
        set => _title.Text = value;
    }

    /// <summary>The counter on the right («3», «9/20»); empty hides it.</summary>
    public string Count
    {
        get => _count.Text;
        set
        {
            _count.Text = value;
            _count.Visible = value.Length > 0;
        }
    }

    /// <summary>The icon, or none.</summary>
    public void SetIcon(Texture2D? icon)
    {
        _icon.Texture = icon;
        _icon.Visible = icon is not null;
    }
}
