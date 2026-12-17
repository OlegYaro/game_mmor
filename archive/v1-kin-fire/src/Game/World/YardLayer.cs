using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Fog;
using Core.Sim;
using Core.Tiles;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>
/// Q17 (VIS-12), step 3a (A1-20): draws the yards of the player's houses — fences, garden beds, woodpiles and the rest on the free tiles along their
/// sides, planned by <see cref="YardRules"/> from the tile and the town's prosperity (<see cref="Prosperity"/>, read only). Only a look: nothing
/// is stored or saved, nothing is blocked, Core does not know it.
/// The plan is recomputed once a second of game time and the sprites are replaced only when it changed. Sprites live under
/// <see cref="WorldView.ObjectsRoot"/>, so the y-sort interleaves them with trees and creatures.
/// </summary>
public partial class YardLayer : Node
{
    /// <summary>Game ticks between two plans (the simulation runs 10 ticks a second).</summary>
    public const int PlanTicks = 10;

    /// <summary>Category of the buildings that get a yard.</summary>
    public const string HouseCategory = "housing";

    private readonly Dictionary<string, AtlasCell> _cells = [];
    private readonly List<(int X, int Y, YardItem Item)> _plan = [];
    private readonly List<(int X, int Y, YardItem Item)> _shown = [];
    private readonly List<Sprite2D> _sprites = [];
    private readonly List<(int X, int Y, int Width, int Height, YardKind Kind)> _houses = [];
    private WorldView? _view;
    private Simulation? _sim;
    private Texture2D? _atlas;
    private long _step = -1;

    // Step 3a (A1-20): the prosperity (thousandths) the plan was made with; it moves only past the hysteresis (-1: no plan yet).
    private int _prosperity = -1;

    /// <summary>The prosperity (thousandths of its highest) the yards are planned with now, or -1 before the first plan (smoke tests read it).</summary>
    public int ProsperityPermille => _prosperity;

    /// <summary>A prosperity (thousandths) to plan the yards with whatever the town's is, or null for the town's own (screenshots and smoke tests; nothing reads it in the game).</summary>
    public int? ProsperityOverride { get; set; }

    /// <summary>Number of yard items on the map now (smoke tests read it).</summary>
    public int ItemCount => _sprites.Count;

    /// <summary>The items shown now, in plan order (tests and smoke read it).</summary>
    public IReadOnlyList<(int X, int Y, YardItem Item)> Items => _shown;

    /// <summary>Starts following <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Clear();
        _view = view;
    }

    public override void _Process(double delta) => Refresh();

    public override void _ExitTree() => Clear();

    /// <summary>Brings the yards in line with the simulation (once per <see cref="PlanTicks"/>); public for tests.</summary>
    public void Refresh()
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            Clear();
            _sim = sim;
        }

        if (_view is null || sim?.World is not { } world || !WorldArt.TryGetShared(out WorldArt art, out _) || !EnsureArt(art))
        {
            return;
        }

        long step = sim.Tick / PlanTicks;
        if (step == _step)
        {
            return;
        }

        _step = step;
        CollectHouses(sim, world);
        _prosperity = YardRules.Settle(_prosperity, ProsperityOverride ?? Prosperity.Of(sim) * 1000 / Prosperity.Max);
        YardRules.Plan(_houses, (x, y) => IsFree(world, x, y), _prosperity, _plan);
        if (_plan.SequenceEqual(_shown))
        {
            return;
        }

        FreeSprites();
        _shown.AddRange(_plan);
        foreach ((int x, int y, YardItem item) in _plan)
        {
            if (!_cells.TryGetValue(YardRules.ArtIdOf(item), out AtlasCell? cell))
            {
                continue;
            }

            var sprite = new Sprite2D
            {
                Name = "Yard",
                Texture = _atlas,
                Centered = false,
                RegionEnabled = true,
                RegionRect = new Rect2(cell.Region.Position, cell.Region.Size),
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Position = BuildingGeometry.TileTop(art, world, x, y),
                Offset = -new Vector2(cell.Origin.X, cell.Origin.Y),
            };
            _view.ObjectsRoot.AddChild(sprite);
            _sprites.Add(sprite);
        }
    }

    // The footprints of the player's finished buildings that have a yard (houses, and since A1-20's second half the workshops, the fields
    // and the storages: YardRules.KindOf), in the order of the building store (stable).
    private void CollectHouses(Simulation sim, GameWorld world)
    {
        _houses.Clear();
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement || building.State != BuildingState.Active)
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, building);
            if (YardRules.KindOf(def.Id, def.Category) is not { } kind)
            {
                continue;
            }

            (int width, int height) = Construction.FootprintOf(def, building.Rotation);
            _houses.Add((building.X, building.Y, width, height, kind));
        }
    }

    // A yard tile: explored dry land with no building, road, vein, node, stump, sapling or decor on it (the same tests the chunk
    // manager makes before it draws its decor).
    private static bool IsFree(GameWorld world, int x, int y)
    {
        int size = world.Size;
        if ((uint)x >= (uint)size || (uint)y >= (uint)size || world.Fog.GetState(x, y) == FogState.Unknown)
        {
            return false;
        }

        TerrainMap terrain = world.Map.Terrain;
        TileChanges tiles = world.Tiles;
        return (terrain.GetFeatures(x, y) & (TileFeatures.Water | TileFeatures.River)) == 0
            && !tiles.IsOccupied(x, y)
            && tiles.GetRoadClass(x, y) == RoadClass.None
            && tiles.GetFlora(x, y) == FloraState.None
            && WorldArt.ObjectOf(tiles.GetEffectiveResource(x, y)) is null
            && DecorRules.DecorAt(terrain.GetBiome(x, y), x, y) is null;
    }

    private bool EnsureArt(WorldArt art)
    {
        if (_atlas is not null)
        {
            return true;
        }

        if (!art.Table.TryGet(YardRules.ArtIdOf(YardItem.Bed), out AtlasCell any) || CellAnimation.LoadAtlas(art.Table, any.Atlas) is not { } atlas)
        {
            return false;
        }

        foreach (string id in YardRules.ArtIds)
        {
            if (art.Table.TryGet(id, out AtlasCell cell))
            {
                _cells[id] = cell;
            }
        }

        _atlas = atlas;
        return true;
    }

    private void FreeSprites()
    {
        foreach (Sprite2D sprite in _sprites)
        {
            if (GodotObject.IsInstanceValid(sprite))
            {
                sprite.QueueFree();
            }
        }

        _sprites.Clear();
        _shown.Clear();
    }

    private void Clear()
    {
        FreeSprites();
        _plan.Clear();
        _cells.Clear();
        _atlas = null;
        _step = -1;
        _prosperity = -1;
    }
}
