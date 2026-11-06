using Godot;

namespace Game.Ui.Kit;

/// <summary>One picture and number of a tooltip row (a price, a source).</summary>
/// <param name="Icon">The icon, or null.</param>
/// <param name="Text">The number or the short word.</param>
public sealed record TipChip(Texture2D? Icon, string Text);

/// <summary>What a Kit tooltip says (04_ui_design.md §A6): a title, a paragraph of up to two lines, rows of chips, «Откуда / Куда», a key.</summary>
/// <param name="Title">The title (translated).</param>
/// <param name="Text">The paragraph, or null.</param>
/// <param name="Rows">Rows of chips (a price, what it gives), or null.</param>
/// <param name="From">Where it comes from, or null.</param>
/// <param name="To">What it is spent on, or null.</param>
/// <param name="Key">The key that does it, or null.</param>
public sealed record TipContent(
    string Title,
    string? Text = null,
    IReadOnlyList<IReadOnlyList<TipChip>>? Rows = null,
    string? From = null,
    string? To = null,
    string? Key = null);

/// <summary>
/// The tooltip of the Kit (iteration 2, В2): parchment (the theme's tooltip frame), at most <c>size.tooltip</c> wide, ink text.
/// A component returns <see cref="Build"/> from <see cref="Control._MakeCustomTooltip"/>, so the tooltip carries numbers and
/// icons and not one long line; where a panel has numbers a text-only tooltip is not allowed.
/// </summary>
public static class KitTooltip
{
    /// <summary>The tooltip control for <paramref name="content"/> (the caller's tooltip popup frames it).</summary>
    public static Control Build(TipContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var column = new VBoxContainer { Name = "KitTooltip", MouseFilter = Control.MouseFilterEnum.Ignore };
        Label title = UiTheme.Label(content.Title, UiTheme.PaperTitleText);
        title.Name = "Title";
        column.AddChild(title);
        if (content.Text is { Length: > 0 } text)
        {
            column.AddChild(Paragraph("Text", text));
        }

        if (content.Rows is { } rows)
        {
            for (int r = 0; r < rows.Count; r++)
            {
                var row = new HFlowContainer { Name = "Row" + r.ToString(System.Globalization.CultureInfo.InvariantCulture), MouseFilter = Control.MouseFilterEnum.Ignore };
                foreach (TipChip chip in rows[r])
                {
                    row.AddChild(Chip(chip));
                }

                column.AddChild(row);
            }
        }

        if (content.From is { Length: > 0 } from)
        {
            column.AddChild(Paragraph("From", from));
        }

        if (content.To is { Length: > 0 } to)
        {
            column.AddChild(Paragraph("To", to));
        }

        if (content.Key is { Length: > 0 } key)
        {
            Label keyLine = UiTheme.Label(key, UiTheme.PaperText, HorizontalAlignment.Right);
            keyLine.Name = "Key";
            column.AddChild(keyLine);
        }

        return column;
    }

    // A paragraph that wraps at the tooltip's width.
    private static Label Paragraph(string name, string text)
    {
        Label label = UiTheme.Label(text, UiTheme.PaperText);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Tok.TooltipWidth - (2 * Tok.SpaceXl), 0);
        return label;
    }

    private static HBoxContainer Chip(TipChip chip)
    {
        var box = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ThemeTypeVariation = UiTheme.TightRow };
        if (chip.Icon is { } icon)
        {
            box.AddChild(new TextureRect
            {
                Texture = icon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(Tok.IconS, Tok.IconS),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }

        box.AddChild(UiTheme.Label(chip.Text, UiTheme.PaperText));
        return box;
    }
}
