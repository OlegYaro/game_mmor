using Core.Raids;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Step 4, wave 4.12 (A3-09) sights of the siege layer: the sites of the campaign's siege platform by its field camp, drawn by their stage s0..s3
/// (ArtGen's <c>EngineArt.PlatformSite</c>: stakes and logs, the base frame, the posts in their scaffold, the frame nearly whole). A finished
/// engine is a fighter and the combat layer draws it. Decoration over Core's state (<see cref="SiegePlatformRules.Sites"/>).
/// </summary>
public partial class SiegeLayer
{
    /// <summary>Art ids of a platform's site by its stage.</summary>
    public static readonly IReadOnlyList<string> PlatformSiteArtIds = ["platform_site_0", "platform_site_1", "platform_site_2", "platform_site_3"];

    private readonly List<(Sprite2D Sprite, int Stage)> _sites = [];

    /// <summary>Sites of the platform drawn now (unfinished works).</summary>
    public int PlatformSiteCount => _sites.Count(s => s.Sprite.Visible);

    /// <summary>The stage drawn for the <paramref name="index"/>-th site shown, or -1.</summary>
    public int PlatformStageOf(int index) => index >= 0 && index < _sites.Count && _sites[index].Sprite.Visible ? _sites[index].Stage : -1;

    // The unfinished works of the platform, one sprite each, by their stage.
    private void UpdatePlatform(GameWorld world, Node2D root)
    {
        IReadOnlyList<PlatformSiteView> views = SiegePlatformRules.Sites(_sim!);
        int shown = 0;
        foreach (PlatformSiteView view in views)
        {
            if (view.Built)
            {
                continue;
            }

            string id = PlatformSiteArtIds[Math.Clamp(view.Stage, 0, PlatformSiteArtIds.Count - 1)];
            if (!_art!.Table.TryGet(id, out AtlasCell cell) || CellAnimation.LoadAtlas(_art.Table, cell.Atlas) is not { } atlas)
            {
                continue;
            }

            if (shown >= _sites.Count)
            {
                _sites.Add((NewWorksSprite(root, "PlatformSite", atlas), view.Stage));
            }

            Sprite2D sprite = _sites[shown].Sprite;
            _sites[shown] = (sprite, view.Stage);
            int size = world.Size;
            Vector2 at = BuildingGeometry.TileTop(_art, world, view.Tile % size, view.Tile / size) + new Vector2(0, Core.Geometry.IsoProjection.HalfHeight - 1);
            sprite.Texture = atlas;
            sprite.RegionRect = CellAnimation.FrameRegion(cell, 0);
            sprite.Position = at;
            sprite.Offset = -new Vector2(cell.Origin.X, cell.Origin.Y);
            sprite.Visible = true;
            shown++;
        }

        for (int k = shown; k < _sites.Count; k++)
        {
            _sites[k].Sprite.Visible = false;
        }
    }

    private void FreePlatform()
    {
        foreach ((Sprite2D sprite, _) in _sites)
        {
            if (IsInstanceValid(sprite))
            {
                sprite.QueueFree();
            }
        }

        _sites.Clear();
    }
}
