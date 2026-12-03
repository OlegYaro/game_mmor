using Core.Economy;
using Godot;

namespace Game.Ui;

/// <summary>
/// The picture of a top bar slot: the group's icon from the icon atlas (apple, log, rock, anvil, spear, coins, person...; ArtGen,
/// <c>data/ui/icons.json</c>), so groups differ by shape and not only by colour. A slot that runs low gets an amber triangle with
/// "!", an empty one a red circle with "!" in the corner (drawn in code). A group the settlement never had is drawn faded. The
/// picture is drawn for 24 pixels and scaled to the box.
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

        // The group's picture from the icon atlas (a group the data does not know shows the residents' icon).
        string? icon = IconAtlas.GroupIcon(_group) ?? IconAtlas.GroupIcon("residents");
        IconAtlas.Draw(this, icon, new Rect2(-Unit / 2, -Unit / 2, Unit, Unit), _faded ? Colors.White with { A = 0.4f } : Colors.White);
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
