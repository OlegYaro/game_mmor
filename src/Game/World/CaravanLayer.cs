using Core.Geometry;
using Core.Sim;
using Core.Trade;
using Godot;

namespace Game.World;

/// <summary>
/// The caravan standing at the storage (M5 slice C2, FR-ECO-07): an ox pulling a covered cart with a driver and the coin of the
/// trade on the canopy (ADR 0018, creature atlas cells <see cref="WalkArtId"/> and <see cref="StandArtId"/>), on the caravan's
/// tile (<see cref="CaravanRecord.Tile"/>) and y-sorted with the creatures. A coming caravan is on the strategic layer and is
/// not drawn by Core; the view makes its coming and going an event: when it appears it drives in over the last
/// <see cref="RoadTiles"/> tiles from outside the settlement in <see cref="DriveSeconds"/>, and when it leaves it drives off
/// the same way and fades. Standing, the ox nods and swishes its tail. Reads Core state only; nothing is allocated per frame.
/// </summary>
public partial class CaravanLayer : Node2D
{
    /// <summary>Art id of the walking caravan (ox steps, wheel turns).</summary>
    public const string WalkArtId = "caravan_walk";

    /// <summary>Art id of the standing caravan.</summary>
    public const string StandArtId = "caravan_stand";

    /// <summary>Tiles the caravan is seen driving in and away.</summary>
    public const int RoadTiles = 7;

    /// <summary>Seconds the drive in or away takes.</summary>
    public const double DriveSeconds = 3.0;

    private Simulation? _sim;
    private WorldArt? _art;
    private Sprite2D? _sprite;
    private CellPlayer? _player;
    private AtlasCell? _walk;
    private AtlasCell? _stand;
    private int _tile = -1;
    private Vector2 _spot;
    private Vector2 _away;
    private double _drive;
    private bool _leaving;

    /// <summary>True while a caravan is drawn standing (smoke tests read it).</summary>
    public bool Shown => Visible && _tile >= 0;

    /// <summary>The tile index the caravan is drawn on, or -1.</summary>
    public int Tile => _tile;

    /// <summary>True while it drives in or away (the review shots read it).</summary>
    public bool Driving => _drive < DriveSeconds && Visible;

    /// <summary>The cell played now, or null.</summary>
    public AtlasCell? Cell => _player?.Cell;

    /// <summary>Shows the caravan of <paramref name="sim"/>.</summary>
    public void Bind(Simulation sim, WorldArt art)
    {
        _sim = sim;
        _art = art;
        _tile = -1;
        _drive = DriveSeconds;
        _leaving = false;
        Visible = false;
        if (_sprite is null && art.Table.TryGet(WalkArtId, out AtlasCell walk) && art.Table.TryGet(StandArtId, out AtlasCell stand)
            && CellAnimation.LoadAtlas(art.Table, walk.Atlas) is { } atlas)
        {
            _walk = walk;
            _stand = stand;
            _player = new CellPlayer(atlas);
            _sprite = new Sprite2D { Name = "Wagon", Texture = _player.Texture, Centered = false };
            AddChild(_sprite);
        }
        else if (_sprite is null)
        {
            GD.PushError($"CaravanLayer: the '{WalkArtId}' or '{StandArtId}' cell is missing; the caravan is not drawn.");
        }
    }

    /// <summary>Shows nothing.</summary>
    public void Unbind()
    {
        _sim = null;
        _art = null;
        _tile = -1;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Sync();
        Drive(delta);
    }

    /// <summary>Follows the standing caravan (every frame; smoke tests call it directly).</summary>
    public void Sync()
    {
        int tile = _sim?.World is { } world && CaravanRules.Standing(world) is { } caravan ? caravan.Tile : -1;
        if (tile == _tile)
        {
            return;
        }

        if (tile >= 0 && _sim?.World is { } w && _art is not null)
        {
            int x = tile % w.Size;
            int y = tile / w.Size;
            (int px, int py) = IsoProjection.TileCenter(x, y, EntityMotion.HeightAt(w, _art, x, y));
            _spot = new Vector2(px, py);

            // It comes from outside: away from the settlement's start, along the screen line from it to the storage.
            (int sx, int sy) = IsoProjection.TileCenter(w.Map.Start.X, w.Map.Start.Y, 0);
            Vector2 outward = _spot - new Vector2(sx, sy);
            _away = outward.LengthSquared() > 1f ? outward.Normalized() : new Vector2(-2, 1).Normalized();
            _drive = 0;
            _leaving = false;
            Visible = true;
        }
        else if (tile < 0 && _tile >= 0)
        {
            // Drives off the way it came.
            _drive = 0;
            _leaving = true;
        }

        _tile = tile;
        Place();
    }

    // Moves the wagon along its drive in or away, or keeps it standing at the storage.
    private void Drive(double delta)
    {
        if (_player is null || !Visible)
        {
            return;
        }

        _drive = Math.Min(DriveSeconds, _drive + delta);
        Place();
        _player.Advance(delta);
        if (_leaving && _drive >= DriveSeconds)
        {
            _leaving = false;
            Visible = false;
        }
    }

    private void Place()
    {
        if (_sprite is null || _player is null || _walk is null || _stand is null)
        {
            return;
        }

        float road = RoadTiles * IsoProjection.HalfWidth;
        float t = (float)(_drive / DriveSeconds);
        float far = _leaving ? t : 1f - t;
        bool moving = _drive < DriveSeconds;
        Position = (_spot + (_away * road * far)).Round();

        // Facing the way it drives: towards the storage coming in, away from it leaving (the art faces right).
        float heading = _leaving ? _away.X : -_away.X;
        _sprite.FlipH = moving ? heading < 0 : _away.X > 0;
        AtlasCell cell = moving ? _walk : _stand;
        _player.Play(cell, animate: true);
        _sprite.Offset = _sprite.FlipH
            ? -new Vector2(cell.Region.Size.X - 1 - cell.Origin.X, cell.Origin.Y)
            : -new Vector2(cell.Origin.X, cell.Origin.Y);
        _sprite.Modulate = _leaving ? new Color(1f, 1f, 1f, Mathf.Clamp(1f - ((t - 0.7f) / 0.3f), 0f, 1f)) : Colors.White;
    }
}
