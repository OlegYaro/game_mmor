using Godot;

namespace Game.World;

/// <summary>
/// The soft shadow under every creature (ADR 0018): one <see cref="CreatureArt"/> cell <c>creature_shadow</c> drawn under the
/// feet of the hero, the residents and the fighters, from one node in the world view's ground effects (under the objects, so a
/// tree or a wall in front covers it). The host says where the feet are drawn (<see cref="CollectFeet"/>); the shadow stays on
/// the ground when a leg or the whole body bobs, since the feet point does not. Nothing is allocated per frame.
/// </summary>
public sealed partial class CreatureShadows : Node2D
{
    /// <summary>Art id of the shadow cell.</summary>
    public const string ShadowArtId = "creature_shadow";

    private readonly List<Vector2> _feet = [];
    private Texture2D? _atlas;
    private Rect2 _region;
    private Vector2 _origin;
    private bool _artFailed;

    /// <summary>Fills the list with the drawn feet points of every creature shown (world coordinates of the objects root).</summary>
    public Action<List<Vector2>>? CollectFeet { get; set; }

    /// <summary>Number of shadows drawn at the last frame.</summary>
    public int Count => _feet.Count;

    public override void _Process(double delta)
    {
        _feet.Clear();
        if (!EnsureArt())
        {
            return;
        }

        CollectFeet?.Invoke(_feet);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_atlas is null)
        {
            return;
        }

        foreach (Vector2 feet in _feet)
        {
            DrawTextureRectRegion(_atlas, new Rect2((feet - _origin).Round(), _region.Size), _region);
        }
    }

    private bool EnsureArt()
    {
        if (_atlas is not null)
        {
            return true;
        }

        if (_artFailed || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return false;
        }

        if (!art.Table.TryGet(ShadowArtId, out AtlasCell cell) || CellAnimation.LoadAtlas(art.Table, cell.Atlas) is not { } atlas)
        {
            _artFailed = true;
            GD.PushError($"CreatureShadows: the '{ShadowArtId}' cell is missing; creatures have no shadow.");
            return false;
        }

        _atlas = atlas;
        _region = new Rect2(cell.Region.Position, cell.Region.Size);
        _origin = new Vector2(cell.Origin.X, cell.Origin.Y);
        return true;
    }
}
