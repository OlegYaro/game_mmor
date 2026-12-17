using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Sim;
using Godot;

namespace Game.World;

/// <summary>
/// Step 3b, wave 3б.18 (VIS-26, «Кланы в лицо») sights of the siege layer: the look of an orc camp's palisade by its character (<see cref="CampLook"/>:
/// skulls on stakes, brush and feathers, a second row of stakes) and the totem pole of the clan's sign at every camp and stand the player has seen.
/// Decoration over Core's state: nothing here changes the game. Like the wear marks the sprites are children of the objects root, so they sort among
/// the buildings and the creatures.
/// </summary>
public partial class SiegeLayer
{
    private readonly Dictionary<string, (AtlasCell Cell, Texture2D Atlas)> _clanArt = [];
    private readonly Dictionary<(int Settlement, int X, int Y), Sprite2D> _stakes = [];
    private readonly Dictionary<int, (Sprite2D Sprite, int X, int Y)> _totems = [];
    private readonly Dictionary<int, CampCharacter> _characters = [];
    private readonly HashSet<(int Settlement, int X, int Y)> _stakesWanted = [];
    private readonly HashSet<int> _totemsWanted = [];
    private readonly Dictionary<int, List<EntityId>> _campWalls = [];

    /// <summary>Palisade stakes drawn now.</summary>
    public int StakeCount => _stakes.Count;

    /// <summary>Palisade stakes of settlement <paramref name="settlement"/> drawn now.</summary>
    public int StakesOf(int settlement) => _stakes.Keys.Count(k => k.Settlement == settlement);

    /// <summary>The look the palisade of settlement <paramref name="settlement"/> is drawn with, or null when none is.</summary>
    public CampCharacter? StakeLookOf(int settlement) => _stakes.Keys.Any(k => k.Settlement == settlement) ? _characters.GetValueOrDefault(settlement) : null;

    /// <summary>Totem poles drawn now.</summary>
    public int TotemCount => _totems.Count;

    /// <summary>The tile the totem pole of settlement <paramref name="settlement"/> stands on, or null without one.</summary>
    public (int X, int Y)? TotemTileOf(int settlement) => _totems.TryGetValue(settlement, out (Sprite2D Sprite, int X, int Y) pole) ? (pole.X, pole.Y) : null;

    // Reads the art the clans need; a missing cell only means that sight is not drawn.
    private void BindClans(WorldArt art)
    {
        _clanArt.Clear();
        foreach (string id in CampLook.StakeArtIds.Concat(Enumerable.Range(0, ClanCrest.TotemCount).Select(t => CampLook.TotemArtId((ClanTotem)t))))
        {
            if (art.Table.TryGet(id, out AtlasCell cell) && CellAnimation.LoadAtlas(art.Table, cell.Atlas) is { } atlas)
            {
                _clanArt[id] = (cell, atlas);
            }
        }
    }

    private void UnbindClans()
    {
        foreach (Sprite2D sprite in _stakes.Values.Concat(_totems.Values.Select(t => t.Sprite)))
        {
            if (IsInstanceValid(sprite))
            {
                sprite.QueueFree();
            }
        }

        _stakes.Clear();
        _totems.Clear();
        _characters.Clear();
        _clanArt.Clear();
    }

    // The look of every orc camp the player has seen: its totem pole, and — once its walls stand on the map — the stakes of its character.
    private void RefreshClans(GameWorld world, Node2D root)
    {
        _stakesWanted.Clear();
        _totemsWanted.Clear();
        _campWalls.Clear();
        List<SettlementRecord> camps = [];
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (CampSigns.Stands(s) && !s.IsSubjugated && ClanCrest.IsRaidingCamp(_sim!, s.Faction) && CampSigns.Known(_sim!, world, s)
                && world.Fog.GetState(s.X, s.Y) != FogState.Unknown)
            {
                camps.Add(s);
                _campWalls[s.Id] = [];
            }
        }

        if (camps.Count > 0)
        {
            ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
            ReadOnlySpan<Building> buildings = world.Buildings.Values;
            for (int i = 0; i < buildings.Length; i++)
            {
                if (_campWalls.TryGetValue(buildings[i].Settlement, out List<EntityId>? list) && Construction.DefOf(_sim!.Content, buildings[i]).Levels[0].Defense?.Kind == "wall")
                {
                    list.Add(owners[i]);
                }
            }
        }

        foreach (SettlementRecord camp in camps)
        {
            WantTotem(world, root, camp);
            if (!camp.IsStand)
            {
                WantStakes(world, root, camp);
            }
        }

        DropStale(_stakes, _stakesWanted);
        foreach (int id in _totems.Keys.Where(id => !_totemsWanted.Contains(id)).ToArray())
        {
            _totems[id].Sprite.QueueFree();
            _totems.Remove(id);
        }
    }

    private static void DropStale(Dictionary<(int Settlement, int X, int Y), Sprite2D> sprites, HashSet<(int Settlement, int X, int Y)> wanted)
    {
        foreach ((int, int, int) key in sprites.Keys.Where(k => !wanted.Contains(k)).ToArray())
        {
            sprites[key].QueueFree();
            sprites.Remove(key);
        }
    }

    private bool FreeTile(GameWorld world, int x, int y) =>
        x >= 0 && y >= 0 && x < world.Size && y < world.Size && world.Tiles.GetOccupant(x, y) == EntityId.None;

    // The totem pole of the camp's clan, on the first free tile of the places near its centre; a stand's is smaller.
    private void WantTotem(GameWorld world, Node2D root, SettlementRecord camp)
    {
        ClanHeraldry arms = ClanCrest.Of(_sim!.Seed, camp.IsStand ? camp.Owner : camp.Id);
        if (!_clanArt.TryGetValue(CampLook.TotemArtId(arms.Totem), out (AtlasCell Cell, Texture2D Atlas) art))
        {
            return;
        }

        _totemsWanted.Add(camp.Id);
        (int x, int y) = CampLook.TotemTile(camp.X, camp.Y, (tx, ty) => FreeTile(world, tx, ty));
        Sprite2D sprite = _totems.TryGetValue(camp.Id, out (Sprite2D Sprite, int X, int Y) had) ? had.Sprite : NewWorksSprite(root, "Totem" + camp.Id, art.Atlas);
        _totems[camp.Id] = (sprite, x, y);
        PlaceClanSprite(sprite, art.Cell, world, x, y, TotemSortLift, camp.IsStand ? CampLook.StandScale : 1f);
    }

    // The stakes of the camp's palisade by its character, on the wall tiles (or just outside them) the look picks.
    private void WantStakes(GameWorld world, Node2D root, SettlementRecord camp)
    {
        if (!_campWalls.TryGetValue(camp.Id, out List<EntityId>? ids) || ids.Count == 0)
        {
            return;
        }

        CampCharacter character = CampLook.CharacterOf(_sim!, camp.Id);
        _characters[camp.Id] = character;
        if (!_clanArt.TryGetValue(CampLook.StakeArtId(character), out (AtlasCell Cell, Texture2D Atlas) art))
        {
            return;
        }

        Dictionary<(int X, int Y), EntityId> byTile = [];
        foreach (EntityId id in ids)
        {
            if (world.Buildings.TryGet(id, out Building wall) && world.Fog.GetState(wall.X, wall.Y) != FogState.Unknown)
            {
                byTile[(wall.X, wall.Y)] = id;
            }
        }

        foreach ((int x, int y) in CampLook.StakeTiles(character, byTile.Keys, camp.X, camp.Y, (tx, ty) => FreeTile(world, tx, ty) && world.Fog.GetState(tx, ty) != FogState.Unknown))
        {
            var key = (camp.Id, x, y);
            float sortY;
            if (byTile.TryGetValue((x, y), out EntityId wallId))
            {
                // On the wall itself: a hair in front of its body sprite, which must be on the map already.
                if (BuildingLayerNow()?.SpriteOf(wallId) is not { } body)
                {
                    continue;
                }

                sortY = body.Position.Y + SortNudge;
            }
            else
            {
                sortY = BuildingGeometry.TileTop(_art!, world, x, y).Y + StakeOutSortLift; // outside the wall: sorted by its own tile
            }

            _stakesWanted.Add(key);
            if (!_stakes.TryGetValue(key, out Sprite2D? sprite))
            {
                sprite = NewWorksSprite(root, "Stakes" + camp.Id, art.Atlas);
                _stakes[key] = sprite;
            }

            PlaceClanSprite(sprite, art.Cell, world, x, y, sortY - BuildingGeometry.TileTop(_art!, world, x, y).Y, 1f);
        }
    }

    // [на глаз] Pixels below a tile's centre that sort a totem pole and an outer row of stakes (in front of what stands on the same tile row).
    private const float TotemSortLift = 6f;
    private const float StakeOutSortLift = 4f;

    private void PlaceClanSprite(Sprite2D sprite, AtlasCell cell, GameWorld world, int x, int y, float sortLift, float scale)
    {
        Vector2 centre = BuildingGeometry.TileTop(_art!, world, x, y);
        float sortY = centre.Y + sortLift;
        sprite.RegionRect = CellAnimation.FrameRegion(cell, 0);
        sprite.Position = new Vector2(centre.X, sortY);
        sprite.Scale = new Vector2(scale, scale);
        sprite.Offset = new Vector2(-cell.Origin.X, ((centre.Y - sortY) / scale) - cell.Origin.Y);
        sprite.Visible = true;
    }
}
