using Core.Geometry;
using Core.Sim;
using Core.Trade;
using Godot;

namespace Game.World;

/// <summary>
/// The caravan standing at the storage (M5 slice C2, FR-ECO-07): a wagon with a canopy and a gold coin, drawn procedurally on
/// the caravan's tile (<see cref="CaravanRecord.Tile"/>) and y-sorted with the creatures. A coming caravan is on the strategic
/// layer and is not drawn. Reads Core state only; nothing is allocated per frame.
/// </summary>
public partial class CaravanLayer : Node2D
{
    private static readonly Color _wood = new(0.45f, 0.3f, 0.17f);
    private static readonly Color _canopy = new(0.9f, 0.84f, 0.68f);
    private static readonly Color _wheel = new(0.2f, 0.15f, 0.1f);
    private static readonly Color _coin = new(0.95f, 0.78f, 0.25f);

    private Simulation? _sim;
    private WorldArt? _art;
    private int _tile = -1;

    /// <summary>True while a caravan is drawn (smoke tests read it).</summary>
    public bool Shown => Visible && _tile >= 0;

    /// <summary>The tile index the caravan is drawn on, or -1.</summary>
    public int Tile => _tile;

    /// <summary>Shows the caravan of <paramref name="sim"/>.</summary>
    public void Bind(Simulation sim, WorldArt art)
    {
        _sim = sim;
        _art = art;
        _tile = -1;
        Visible = false;
    }

    /// <summary>Shows nothing.</summary>
    public void Unbind()
    {
        _sim = null;
        _art = null;
        _tile = -1;
        Visible = false;
    }

    public override void _Process(double delta) => Sync();

    /// <summary>Follows the standing caravan (every frame; smoke tests call it directly).</summary>
    public void Sync()
    {
        int tile = _sim?.World is { } world && CaravanRules.Standing(world) is { } caravan ? caravan.Tile : -1;
        if (tile == _tile)
        {
            return;
        }

        _tile = tile;
        Visible = tile >= 0;
        if (tile >= 0 && _sim?.World is { } w && _art is not null)
        {
            int x = tile % w.Size;
            int y = tile / w.Size;
            (int px, int py) = IsoProjection.TileCenter(x, y, EntityMotion.HeightAt(w, _art, x, y));
            Position = new Vector2(px, py);
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_tile < 0)
        {
            return;
        }

        // The wagon's box, its canopy, two wheels and a coin above it; the origin is the tile's centre (the feet).
        DrawRect(new Rect2(-12, -12, 24, 8), _wood);
        DrawColoredPolygon([new Vector2(-11, -12), new Vector2(-8, -22), new Vector2(8, -22), new Vector2(11, -12)], _canopy);
        DrawPolyline([new Vector2(-11, -12), new Vector2(-8, -22), new Vector2(8, -22), new Vector2(11, -12)], _wood, 1f);
        DrawCircle(new Vector2(-7, -3), 3.5f, _wheel);
        DrawCircle(new Vector2(7, -3), 3.5f, _wheel);
        DrawCircle(new Vector2(0, -30), 4.5f, Colors.Black);
        DrawCircle(new Vector2(0, -30), 3.5f, _coin);
    }
}
