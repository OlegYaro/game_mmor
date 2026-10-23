using Core.Combat;
using Game.Gameplay;
using Godot;

namespace Game.Ui;

/// <summary>
/// What command mode draws over the map (FR-UI-11): a ring under every selected fighter (a thin one under the others), the
/// selection box, and the "ghosts" of orders, a line and a marker from each fighter to its goal; an order still waiting in
/// the queue (given on pause) is dimmer. It sits in the UI layer, ignores the mouse and redraws every frame while command
/// mode is on.
/// </summary>
public partial class CommandOverlay : Control
{
    private static readonly Color _selectedColor = new(0.35f, 1f, 0.45f);
    private static readonly Color _squadColor = new(0.35f, 1f, 0.45f, 0.35f);
    private static readonly Color _moveColor = new(0.45f, 0.8f, 1f);
    private static readonly Color _attackColor = new(1f, 0.4f, 0.35f);
    private static readonly Color _holdColor = new(1f, 0.85f, 0.4f);

    private readonly List<OrderGhost> _ghosts = [];
    private CommandMode? _mode;

    /// <summary>Number of order markers drawn last frame (smoke tests read it).</summary>
    public int GhostCount => _ghosts.Count;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Connects the overlay to the mode it shows.</summary>
    public void Bind(CommandMode mode) => _mode = mode;

    public override void _Process(double delta)
    {
        bool on = _mode is { Mode: InputMode.Command };
        if (on || _ghosts.Count > 0)
        {
            if (!on)
            {
                _ghosts.Clear();
            }

            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_mode is not { Mode: InputMode.Command } mode)
        {
            return;
        }

        mode.CollectGhosts(_ghosts);
        foreach (SquadMember m in mode.Squad)
        {
            Vector2 foot = mode.WorldToScreen(mode.BodyOf(m.Position) + new Vector2(0, CommandMode.BodyRise));
            bool selected = mode.Selected.Contains(m.Entity);
            DrawRing(foot, selected ? 9f : 6f, selected ? _selectedColor : _squadColor, selected ? 2f : 1f);
        }

        foreach (OrderGhost g in _ghosts)
        {
            Color color = g.Kind switch
            {
                CombatOrderKind.Attack => _attackColor,
                CombatOrderKind.Hold => _holdColor,
                _ => _moveColor,
            };
            color.A = g.Pending ? 0.55f : (g.Selected ? 0.95f : 0.5f);
            Vector2 from = mode.WorldToScreen(g.From);
            Vector2 to = mode.WorldToScreen(g.To);
            if (g.Kind == CombatOrderKind.Hold)
            {
                DrawRect(new Rect2(from + new Vector2(-4, 6), new Vector2(8, 8)), color, filled: false, width: 2f);
                continue;
            }

            if (g.Pending)
            {
                DrawDashedLine(from, to, color, 1.5f, 6f);
            }
            else
            {
                DrawLine(from, to, color, 1.5f);
            }

            if (g.Kind == CombatOrderKind.Attack)
            {
                DrawLine(to + new Vector2(-5, -5), to + new Vector2(5, 5), color, 2f);
                DrawLine(to + new Vector2(-5, 5), to + new Vector2(5, -5), color, 2f);
            }
            else
            {
                DrawRing(to, 5f, color, 2f);
            }
        }

        if (mode.DragRect is { } box)
        {
            DrawRect(box, new Color(0.35f, 1f, 0.45f, 0.12f), filled: true);
            DrawRect(box, _selectedColor, filled: false, width: 1.5f);
        }
    }

    // A flattened circle (the ground is seen at an angle: 2:1).
    private void DrawRing(Vector2 center, float radius, Color color, float width)
    {
        const int Segments = 20;
        var points = new Vector2[Segments + 1];
        for (int i = 0; i <= Segments; i++)
        {
            float a = Mathf.Tau * i / Segments;
            points[i] = center + new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius * 0.5f);
        }

        DrawPolyline(points, color, width);
    }
}
