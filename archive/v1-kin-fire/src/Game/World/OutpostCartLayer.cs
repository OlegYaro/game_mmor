using Core.Economy;
using Core.Geometry;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// The outposts' carts on the map (step 2 wave 2.4б, ADR 0041, <see cref="OutpostCarts"/>): the caravan's wagon art (ox, covered cart,
/// driver; atlas cells <see cref="CaravanLayer.WalkArtId"/> and <see cref="CaravanLayer.StandArtId"/>) drives along each cart's path
/// between the tile it last passed and the next (<see cref="OutpostCarts.PlaceOf"/>: the path's tiles spread evenly over the travel
/// time, eased between two ticks) and stands at the end of it while it waits for room. Reads Core state only; one sprite per cart out,
/// kept and reused.
/// </summary>
public partial class OutpostCartLayer : Node2D
{
    private readonly List<Wagon> _wagons = [];
    private Simulation? _sim;
    private WorldArt? _art;
    private Texture2D? _atlas;
    private AtlasCell? _walk;
    private AtlasCell? _stand;

    /// <summary>Wagons drawn now (smoke tests and the review shots read it).</summary>
    public int Shown => _wagons.Count(w => w.Sprite.Visible);

    /// <summary>Shows the carts of <paramref name="sim"/>.</summary>
    public void Bind(Simulation sim, WorldArt art)
    {
        _sim = sim;
        _art = art;
        if (_atlas is null && art.Table.TryGet(CaravanLayer.WalkArtId, out AtlasCell walk) && art.Table.TryGet(CaravanLayer.StandArtId, out AtlasCell stand)
            && CellAnimation.LoadAtlas(art.Table, walk.Atlas) is { } atlas)
        {
            (_atlas, _walk, _stand) = (atlas, walk, stand);
        }
        else if (_atlas is null)
        {
            GD.PushError($"OutpostCartLayer: the '{CaravanLayer.WalkArtId}' or '{CaravanLayer.StandArtId}' cell is missing; the carts are not drawn.");
        }

        HideAll();
    }

    /// <summary>Shows nothing.</summary>
    public void Unbind()
    {
        _sim = null;
        _art = null;
        HideAll();
    }

    public override void _Process(double delta) => Sync(delta);

    /// <summary>Follows the carts out (every frame; smoke tests call it directly).</summary>
    public void Sync(double delta = 0)
    {
        if (_sim?.World is not { } world || _art is null || _atlas is null || _walk is null || _stand is null)
        {
            return;
        }

        IReadOnlyList<OutpostCart> carts = world.Carts;
        while (_wagons.Count < carts.Count)
        {
            var player = new CellPlayer(_atlas);
            var sprite = new Sprite2D { Name = "Cart" + _wagons.Count, Texture = player.Texture, Centered = false, Visible = false };
            AddChild(sprite);
            _wagons.Add(new Wagon(sprite, player));
        }

        for (int i = 0; i < _wagons.Count; i++)
        {
            Wagon wagon = _wagons[i];
            wagon.Sprite.Visible = i < carts.Count;
            if (i < carts.Count)
            {
                Place(world, wagon, carts[i], delta);
            }
        }
    }

    // One wagon on its path: the iso point between the two tiles, facing the way it drives, walking or standing.
    private void Place(GameWorld world, Wagon wagon, OutpostCart cart, double delta)
    {
        (int from, int to, int permille) = OutpostCarts.PlaceOf(cart, _sim!.Tick);
        Vector2 a = Center(world, from);
        Vector2 b = Center(world, to);
        Vector2 target = a.Lerp(b, permille / 1000f);
        bool moving = from != to;

        // Between two ticks the wagon eases to the place of the latest one (10 Hz), so it does not jump tile by tile.
        wagon.At = wagon.Placed && moving ? wagon.At.Lerp(target, (float)Math.Min(1.0, delta * 10.0)) : target;
        wagon.Placed = true;
        if (moving && Math.Abs(b.X - a.X) > 0.5f)
        {
            wagon.FlipH = b.X < a.X; // the art faces right
        }

        AtlasCell cell = moving ? _walk! : _stand!;
        wagon.Player.Play(cell, animate: true);
        wagon.Player.Advance(delta);
        wagon.Sprite.Texture = wagon.Player.Texture;
        wagon.Sprite.FlipH = wagon.FlipH;
        wagon.Sprite.Position = wagon.At.Round();
        wagon.Sprite.Offset = wagon.FlipH
            ? -new Vector2(cell.Region.Size.X - 1 - cell.Origin.X, cell.Origin.Y)
            : -new Vector2(cell.Origin.X, cell.Origin.Y);
    }

    private Vector2 Center(GameWorld world, int tile)
    {
        int x = tile % world.Size;
        int y = tile / world.Size;
        (int px, int py) = IsoProjection.TileCenter(x, y, EntityMotion.HeightAt(world, _art!, x, y));
        return new Vector2(px, py);
    }

    private void HideAll()
    {
        foreach (Wagon wagon in _wagons)
        {
            wagon.Sprite.Visible = false;
            wagon.Placed = false;
        }
    }

    // A wagon's sprite, its animation and where it is drawn.
    private sealed class Wagon(Sprite2D sprite, CellPlayer player)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public Vector2 At { get; set; }

        public bool Placed { get; set; }

        public bool FlipH { get; set; }
    }
}
