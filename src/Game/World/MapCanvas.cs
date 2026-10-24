using Godot;

namespace Game.World;

/// <summary>The clipped area of <see cref="MapWindow"/> the map is drawn in; it handles zoom, pan and the click.</summary>
public partial class MapCanvas : Control
{
    private const float DragThreshold = 4f;

    private Vector2 _pressAt;
    private bool _pressed;
    private bool _dragging;

    /// <summary>The window the area belongs to.</summary>
    public MapWindow? Window { get; set; }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.04f, 0.06f, 1f));
        Window?.DrawInto(this);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (Window is not { } window)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } up:
                window.ZoomAt(up.Position, 1);
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } down:
                window.ZoomAt(down.Position, -1);
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                _pressAt = press.Position;
                _pressed = true;
                _dragging = false;
                AcceptEvent();
                break;
            case InputEventMouseMotion pan when (pan.ButtonMask & (MouseButtonMask.Middle | MouseButtonMask.Right)) != 0:
                // Middle or right button drags the map without any click behaviour.
                window.PanBy(pan.Relative);
                AcceptEvent();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle or MouseButton.Right }:
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Middle or MouseButton.Right }:
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _pressed && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                if (!_dragging && motion.Position.DistanceTo(_pressAt) > DragThreshold)
                {
                    _dragging = true;
                }

                if (_dragging)
                {
                    window.PanBy(motion.Relative);
                }

                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } release:
                bool click = _pressed && !_dragging;
                _pressed = false;
                _dragging = false;
                AcceptEvent();
                if (click)
                {
                    window.ClickAt(release.Position);
                }

                break;
        }
    }
}
