using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.World;

/// <summary>The sign a <see cref="MapLayerToggle"/> draws.</summary>
public enum MapGlyph
{
    /// <summary>A filled dot: a place on the map.</summary>
    Dot = 0,

    /// <summary>A ring round a dot: raids.</summary>
    Ring = 1,

    /// <summary>A frame: the camera's view (a sign only, not a switch).</summary>
    Frame = 2,

    /// <summary>A tent: a raid's stand (step 3b, wave 3б.10).</summary>
    Tent = 3,
}

/// <summary>
/// A filter of the big map as an icon (iteration 2, В11, 04_ui_design §B8): the sign of a layer in the colour of its markers on the
/// map, pressed while the layer is shown, grey with a strike while it is hidden; the name stands in the tooltip. The colour lives in the icon,
/// not in a dot beside a check box. Its state is the player's map setting (<see cref="UserSettings.IsMapLayerShown"/>).
/// </summary>
public partial class MapLayerToggle : Button
{
    private readonly string _nameKey;
    private readonly Color _color;
    private readonly MapGlyph _glyph;

    /// <summary>A toggle for <paramref name="layer"/> drawn with <paramref name="color"/>; <paramref name="nameKey"/> is the layer's name.</summary>
    public MapLayerToggle(MapLayer layer, Color color, string nameKey, MapGlyph glyph = MapGlyph.Dot)
    {
        Layer = layer;
        _color = color;
        _nameKey = nameKey;
        _glyph = glyph;
        Name = "Layer" + layer;
        FocusMode = FocusModeEnum.None;
        ToggleMode = true;
        ThemeTypeVariation = UiTheme.IconButton;
        CustomMinimumSize = new Vector2(Tok.ButtonHeight, Tok.ButtonHeight);
        ButtonPressed = UserSettings.IsMapLayerShown(layer);
        TooltipText = Tip();
        Toggled += on =>
        {
            UserSettings.SetMapLayerShown(Layer, on);
            QueueRedraw();
        };
    }

    /// <summary>A sign that is no switch: the camera's view in the legend.</summary>
    public MapLayerToggle(Color color, string nameKey)
        : this(MapLayer.Start, color, nameKey, MapGlyph.Frame)
    {
        ToggleMode = false;
        Disabled = false;
        MouseFilter = MouseFilterEnum.Pass;
        ButtonPressed = false;
        Name = "LayerView";
    }

    /// <summary>The map layer the toggle switches.</summary>
    public MapLayer Layer { get; }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged)
        {
            TooltipText = Tip();
        }
    }

    public override void _Draw()
    {
        Vector2 middle = Size / 2;
        float radius = Tok.IconS / 2f;
        bool shown = _glyph == MapGlyph.Frame || ButtonPressed;
        Color color = shown ? _color : Tok.TextDisabled;
        switch (_glyph)
        {
            case MapGlyph.Frame:
                var frame = new Rect2(middle - new Vector2(radius, radius * 0.7f), new Vector2(radius * 2, radius * 1.4f));
                DrawRect(frame, color, filled: false, width: 2f);
                break;
            case MapGlyph.Ring:
                DrawArc(middle, radius, 0, Mathf.Tau, 24, color, 2f);
                DrawCircle(middle, radius / 3f, color);
                break;
            case MapGlyph.Tent:
                Vector2[] outer = [middle + new Vector2(0, -radius - 2), middle + new Vector2(radius + 2, radius), middle + new Vector2(-radius - 2, radius)];
                DrawColoredPolygon(outer, Tok.LineDark);
                DrawColoredPolygon([middle + new Vector2(0, -radius), middle + new Vector2(radius, radius - 1), middle + new Vector2(-radius, radius - 1)], color);
                break;
            default:
                DrawCircle(middle, radius + 1f, Tok.LineDark);
                DrawCircle(middle, radius, color);
                break;
        }

        if (!shown)
        {
            DrawLine(middle - new Vector2(radius, radius), middle + new Vector2(radius, radius), Tok.StateBad, 2f);
        }
    }

    // «Сундук» and, for a switch, «Показать или скрыть на карте».
    private string Tip() => _glyph == MapGlyph.Frame ? Tr(_nameKey) : Tr(_nameKey) + "\n" + Tr("ui.map.layer_tip");
}
