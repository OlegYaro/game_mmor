using Core.Economy;
using Godot;

namespace Game.Ui;

/// <summary>
/// The picture of a top bar slot, drawn in code like <see cref="CommandIcon"/> (there are no item icons in the atlas yet): a
/// filled shape per group with a dark outline (apple, log, rock, ingot, sword, coin, person), so groups differ by shape and
/// not only by colour. A slot that runs low gets an amber triangle with "!", an empty one a red circle with "!" in the
/// corner. A group the settlement never had is drawn faded. The lines are drawn for 24 pixels and scaled to the box.
/// </summary>
public partial class ResourceIcon : Control
{
    private const float Unit = 24f;
    private static readonly Color _outline = new(0.04f, 0.05f, 0.07f, 0.9f);

    private string _group;
    private StockLevel _level;
    private bool _faded;

    /// <summary>A picture of <paramref name="group"/> (an <c>ItemUiGroups</c> id or <c>residents</c>).</summary>
    public ResourceIcon(string group)
    {
        _group = group;
        CustomMinimumSize = new Vector2(UiTheme.ResourceIconSize, UiTheme.ResourceIconSize);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    /// <summary>Godot needs a parameterless constructor.</summary>
    public ResourceIcon()
        : this("food")
    {
    }

    /// <summary>The group drawn.</summary>
    public string Group => _group;

    /// <summary>The warning badge in the corner (none for <see cref="StockLevel.Normal"/>).</summary>
    public StockLevel Level
    {
        get => _level;
        set
        {
            if (_level != value)
            {
                _level = value;
                QueueRedraw();
            }
        }
    }

    /// <summary>True: drawn faded (the settlement never had anything of this group).</summary>
    public bool Faded
    {
        get => _faded;
        set
        {
            if (_faded != value)
            {
                _faded = value;
                QueueRedraw();
            }
        }
    }

    public override void _Draw()
    {
        float scale = Math.Min(Size.X, Size.Y) / Unit;
        DrawSetTransform(Size / 2, 0, new Vector2(scale, scale));
        Color fill = UiTheme.GroupColor(_group);
        Color line = _outline;
        if (_faded)
        {
            fill = new Color(fill, 0.4f);
            line = new Color(line, 0.4f);
        }

        switch (_group)
        {
            case "food":
                DrawCircle(new Vector2(0, 2), 7.5f, fill);
                DrawArc(new Vector2(0, 2), 7.5f, 0, Mathf.Tau, 24, line, 1.2f);
                DrawLine(new Vector2(0, -5), new Vector2(1.5f, -9.5f), line, 1.8f);
                Shape([new(1.5f, -6.5f), new(7, -9.5f), new(5.5f, -4.5f)], fill.Lightened(0.25f), line);
                break;
            case "wood":
                Shape([new(-10, -5), new(5, -5), new(5, 5), new(-10, 5)], fill, line);
                DrawCircle(new Vector2(5, 0), 5f, fill.Lightened(0.3f));
                DrawArc(new Vector2(5, 0), 5f, 0, Mathf.Tau, 20, line, 1.2f);
                DrawArc(new Vector2(5, 0), 2.2f, 0, Mathf.Tau, 12, line, 1f);
                break;
            case "stone":
                Shape([new(-9, 7), new(-8, -1), new(-3, -7), new(4, -7), new(9, -1), new(9, 7)], fill, line);
                DrawLine(new Vector2(-3, -7), new Vector2(-1, 0), line, 1f);
                break;
            case "metal":
                Shape([new(-10, 6), new(-6, -4), new(6, -4), new(10, 6)], fill, line);
                DrawLine(new Vector2(-5, -1), new Vector2(5, -1), fill.Lightened(0.4f), 1.4f);
                break;
            case "weapon":
                Shape([new(-4, 3), new(7, -8), new(9, -9), new(8, -7), new(-3, 4)], fill, line);
                DrawLine(new Vector2(-8, -1), new Vector2(1, 8), UiTheme.GroupColor("money"), 2.6f);
                DrawLine(new Vector2(-4.5f, 4.5f), new Vector2(-9, 9), UiTheme.GroupColor("wood"), 2.6f);
                break;
            case "money":
                DrawCircle(Vector2.Zero, 8.5f, fill);
                DrawArc(Vector2.Zero, 8.5f, 0, Mathf.Tau, 24, line, 1.2f);
                DrawArc(Vector2.Zero, 5.5f, 0, Mathf.Tau, 20, fill.Darkened(0.35f), 1.4f);
                DrawLine(new Vector2(0, -3), new Vector2(0, 3), fill.Darkened(0.35f), 1.6f);
                break;
            case "storage":
                // A crate: the box, its lid and two planks (wave 1a, the storage fill).
                Shape([new(-9, -3), new(9, -3), new(9, 9), new(-9, 9)], fill, line);
                Shape([new(-10, -7), new(10, -7), new(10, -3), new(-10, -3)], fill.Lightened(0.2f), line);
                DrawLine(new Vector2(-9, 3), new Vector2(9, 3), line, 1f);
                DrawLine(new Vector2(0, -3), new Vector2(0, 9), line, 1f);
                break;
            default:
                DrawCircle(new Vector2(0, -4.5f), 4.2f, fill);
                DrawArc(new Vector2(0, -4.5f), 4.2f, 0, Mathf.Tau, 16, line, 1.2f);
                Shape([new(-8.5f, 10), new(-7.5f, 3.5f), new(-3, 1), new(3, 1), new(7.5f, 3.5f), new(8.5f, 10)], fill, line);
                break;
        }

        DrawBadge();
    }

    private void Shape(Vector2[] points, Color fill, Color line)
    {
        DrawColoredPolygon(points, fill);
        Vector2[] closed = new Vector2[points.Length + 1];
        points.CopyTo(closed, 0);
        closed[^1] = points[0];
        DrawPolyline(closed, line, 1.2f);
    }

    // "Not only colour": a triangle for low, a circle for none, each with "!".
    private void DrawBadge()
    {
        if (_level == StockLevel.Normal)
        {
            return;
        }

        var centre = new Vector2(8, -7);
        Color mark = new(0.06f, 0.05f, 0.04f);
        if (_level == StockLevel.Low)
        {
            Shape([centre + new Vector2(0, -6), centre + new Vector2(6, 5), centre + new Vector2(-6, 5)], UiTheme.Warn, _outline);
        }
        else
        {
            DrawCircle(centre, 5.8f, UiTheme.Bad);
            DrawArc(centre, 5.8f, 0, Mathf.Tau, 16, _outline, 1.2f);
            mark = Colors.White;
        }

        DrawLine(centre + new Vector2(0, -2.8f), centre + new Vector2(0, 1.2f), mark, 1.8f);
        DrawCircle(centre + new Vector2(0, 3.2f), 1f, mark);
    }
}
