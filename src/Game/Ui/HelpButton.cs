using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>The «?» next to a reason (UX-15): a small text button that opens the page of the guide about it in the chronicle.</summary>
public static class HelpButton
{
    /// <summary>A «?» for <paramref name="topic"/>; its tooltip says «Как это устроено».</summary>
    public static KitButton For(HelpTopic topic)
    {
        var button = new KitButton("Help" + char.ToUpperInvariant(HelpTopics.Id(topic)[0]) + HelpTopics.Id(topic)[1..], ButtonKind.Ghost, "?")
        {
            TooltipText = HelpTopics.Prefix + "open",
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
        };
        button.Pressed += () => HelpTopics.Open(topic);
        return button;
    }

    /// <summary>A row of <paramref name="line"/> (stretched) and the «?» of <paramref name="topic"/> after it.</summary>
    public static HBoxContainer Row(Control line, HelpTopic topic)
    {
        ArgumentNullException.ThrowIfNull(line);
        var row = new HBoxContainer { Name = line.Name + "Row", MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        line.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(line);
        row.AddChild(For(topic));
        return row;
    }
}
