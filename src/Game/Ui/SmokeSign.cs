using Game.Sim;
using Game.Ui.Kit;
using Game.World;
using Godot;

namespace Game.Ui;

/// <summary>
/// Step 3b wave 3б.15 (A2-39): the sign «Дым над туманом» over the column of a camp's smoke the view draws (<see cref="AmbientFx.SmokeColumns"/>), the
/// one nearest the middle of the screen. One left click shows it on the board of the clues (<see cref="OpenBoard"/>, the window «Мир»): the
/// investigation of that camp when one is open, else a toast says nobody seeks it now. Hidden while no smoke is in view, in a battle, on the world
/// map or travelling; it decides nothing (the bearing is Core's).
/// </summary>
public sealed partial class SmokeSign : KitButton
{
    /// <summary>Node name of the sign.</summary>
    public const string NodeName = "SmokeSign";

    /// <summary>Pixels between the column's foot and the bottom of the sign (over the smoke, which rises about a hundred).</summary>
    private const float LiftPixels = 96f;

    /// <summary>Pixels the sign keeps from the edge of the screen.</summary>
    private const float EdgeMargin = 8f;

    private SimulationHost? _host;
    private WorldView? _view;

    /// <summary>A sign with its id.</summary>
    public SmokeSign()
        : base(NodeName, ButtonKind.Secondary)
    {
        Name = NodeName;
        Visible = false;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ClipText = false;
        Pressed += () => Press();
    }

    /// <summary>The game is paused, in a battle, on the world map or travelling: the sign is hidden (set by the game root).</summary>
    public Func<bool>? HiddenWhen { get; set; }

    /// <summary>Opens the board on investigation N (the game root's <c>OpenSearch</c>); true when it opened.</summary>
    public Func<int, bool>? OpenBoard { get; set; }

    /// <summary>The column the sign stands over now, or null while it is hidden.</summary>
    public SmokeColumn? Column { get; private set; }

    /// <summary>Connects the sign to the game.</summary>
    public void Bind(SimulationHost host, WorldView view)
    {
        _host = host;
        _view = view;
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Puts the sign over the smoke nearest the middle of the screen, or hides it; public for the smoke test and the screenshots.</summary>
    public void Refresh()
    {
        Column = null;
        if (_host is not { IsRunning: true } || _view is not { IsBound: true, Visible: true } view || HiddenWhen?.Invoke() == true || view.Ambient.SmokeColumns.Count == 0)
        {
            Visible = false;
            return;
        }

        Rect2 screen = GetViewportRect();
        var seen = new List<SmokeColumn>();
        var points = new List<Vector2>();
        foreach ((SmokeColumn column, Vector2 world) in view.Ambient.SmokeColumns)
        {
            Vector2 at = view.Camera.WorldToScreen(world);
            // Step 4 wave 4.1 (P-324): only a smoke over the fog gets the sign, not every smoke on the screen.
            if (screen.HasPoint(at) && SmokeCrowRules.OverFog(_host.Simulation, column))
            {
                seen.Add(column);
                points.Add(at);
            }
        }

        // The columns are compared on the screen: the nearest to its middle.
        Vector2 middle = screen.GetCenter();
        var onScreen = seen.Select((c, i) => c with { X = (int)points[i].X, Y = (int)points[i].Y }).ToList();
        int pick = SmokeCrowRules.Nearest(onScreen, middle.X, middle.Y);
        if (pick < 0)
        {
            Visible = false;
            return;
        }

        string text = Tr("ui.smoke.sign");
        if (Text != text)
        {
            Text = text;
            ResetSize();
        }

        TooltipText = Tr("ui.smoke.sign.tip");
        Column = seen[pick];
        Vector2 size = GetCombinedMinimumSize();
        Vector2 corner = points[pick] - new Vector2(size.X / 2f, size.Y + LiftPixels);
        corner.X = Math.Clamp(corner.X, EdgeMargin, Math.Max(EdgeMargin, screen.Size.X - size.X - EdgeMargin));
        corner.Y = Math.Clamp(corner.Y, EdgeMargin, Math.Max(EdgeMargin, screen.Size.Y - size.Y - EdgeMargin));
        Position = corner;
        Size = size;
        Visible = true;
    }

    /// <summary>
    /// What a left click on the sign does: opens the board on the investigation of the camp under the smoke, or says nobody seeks it (a toast).
    /// False while the sign is hidden.
    /// </summary>
    public bool Press()
    {
        if (_host is not { IsRunning: true } host || !Visible || Column is not { } column)
        {
            return false;
        }

        if (column.Investigation > 0 && OpenBoard?.Invoke(column.Investigation) == true)
        {
            return true;
        }

        host.ShowToast(Tr("ui.smoke.none"));
        return true;
    }
}
