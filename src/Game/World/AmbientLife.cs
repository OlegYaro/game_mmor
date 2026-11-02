using Core.Buildings;
using Core.Fog;
using Core.Geometry;
using Core.Sim;
using Core.WorldGen;
using Godot;

namespace Game.World;

/// <summary>
/// The small animals of the world (ADR 0018, «живое, как Terraria»): hens round the houses and the storage, crows on the fields
/// that fly off when someone comes near, red deer grazing at the forest's edge that run from the hero, and a fish jumping in
/// a lake now and then. Only the view: none of them is in Core or in a save; they are placed from hashes of the tiles in
/// sight and moved with a seeded <see cref="LifeMath.Dice"/>, at most <see cref="MaxAnimals"/> at a time. Sprites are y-sorted
/// children of the objects root and pooled.
/// </summary>
/// <remarks>A plain <see cref="Node"/> like <see cref="TreeEffects"/>: a <see cref="Node2D"/> parent would hide its sprites from the shared y-sort.</remarks>
public partial class AmbientLife : Node
{
    /// <summary>Most animals in sight at a time.</summary>
    public const int MaxAnimals = 40;

    /// <summary>Hens round a house or a storage.</summary>
    public const int HensPerYard = 2;

    /// <summary>Crows on a field.</summary>
    public const int CrowsPerField = 2;

    /// <summary>Most deer in sight.</summary>
    public const int MaxDeer = 4;

    /// <summary>One forest-edge tile in this many has a deer.</summary>
    public const int DeerRarity = 29;

    /// <summary>Pixels within which a walker scares a crow off.</summary>
    public const float CrowScarePixels = 56f;

    /// <summary>Pixels within which a walker scares a deer off.</summary>
    public const float DeerScarePixels = 120f;

    // Seconds between two looks for places in sight; between two jumping fish (random in the range).
    private const double PopulateSeconds = 1.0;
    private const float SplashMinSeconds = 2.5f;
    private const float SplashMaxSeconds = 6f;

    // Seconds a scared crow or deer stays away from its place.
    private const double CrowAwaySeconds = 25.0;
    private const double DeerAwaySeconds = 90.0;

    // Most tiles looked at for deer in one pass (a far zoom shows many more: every other one is looked at then).
    private const int DeerScanTiles = 6000;

    private readonly Dictionary<ulong, Animal> _animals = [];
    private readonly Stack<Animal> _free = new();
    private readonly Dictionary<ulong, double> _away = [];
    private readonly List<Vector2> _feet = [];
    private readonly List<ulong> _gone = [];
    private readonly Dictionary<string, AtlasCell> _cells = [];
    private WorldView? _view;
    private Simulation? _sim;
    private Texture2D? _atlas;
    private bool _artFailed;
    private double _clock;
    private double _sincePopulate = double.MaxValue;
    private float _nextSplash = 3f;
    private int _pass;
    private LifeMath.Dice _dice = new(0x51D3u);

    /// <summary>Kinds of animal.</summary>
    public enum Kind
    {
        /// <summary>A hen by a house or the storage.</summary>
        Hen,

        /// <summary>A crow on a field.</summary>
        Crow,

        /// <summary>A deer at the forest's edge.</summary>
        Deer,

        /// <summary>A fish jumping in a lake.</summary>
        Splash,
    }

    /// <summary>Where the feet of the hero and the residents are drawn (the crows and the deer flee from them).</summary>
    public Action<List<Vector2>>? CollectFeet { get; set; }

    /// <summary>Animals shown now.</summary>
    public int Count => _animals.Count;

    /// <summary>Animals of each kind shown now (tests and the review log).</summary>
    public (int Hens, int Crows, int Deer, int Splashes) Census()
    {
        int hens = 0, crows = 0, deer = 0, splashes = 0;
        foreach (Animal a in _animals.Values)
        {
            switch (a.Kind)
            {
                case Kind.Hen: hens++; break;
                case Kind.Crow: crows++; break;
                case Kind.Deer: deer++; break;
                default: splashes++; break;
            }
        }

        return (hens, crows, deer, splashes);
    }

    /// <summary>Animals fleeing now (crows in the air, deer running).</summary>
    public int Fleeing => _animals.Values.Count(a => a.Fleeing);

    /// <summary>Starts following <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Clear();
        _view = view;
    }

    /// <summary>Looks for places at once on the next refresh (after the camera jumped; the review shots).</summary>
    public void Repopulate() => _sincePopulate = double.MaxValue;

    public override void _Process(double delta) => Refresh(delta);

    public override void _ExitTree() => Clear();

    /// <summary>Places, moves and retires the animals; public for tests.</summary>
    public void Refresh(double delta)
    {
        Simulation? sim = _view?.Simulation;
        if (!ReferenceEquals(sim, _sim))
        {
            Clear();
            _sim = sim;
        }

        if (_view is null || sim?.World is not { } world || !EnsureArt() || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return;
        }

        _clock += delta;
        _sincePopulate += delta;
        if (_sincePopulate >= PopulateSeconds)
        {
            _sincePopulate = 0;
            Populate(sim, world, art);
        }

        _nextSplash -= (float)delta;
        if (_nextSplash <= 0)
        {
            _nextSplash = _dice.Range(SplashMinSeconds, SplashMaxSeconds);
            TrySplash(world, art);
        }

        _feet.Clear();
        CollectFeet?.Invoke(_feet);
        _gone.Clear();
        foreach ((ulong key, Animal animal) in _animals)
        {
            if (!Move(animal, (float)delta))
            {
                _gone.Add(key);
            }
        }

        foreach (ulong key in _gone)
        {
            Retire(key);
        }
    }

    // Finds the yards, fields and forest edges in sight and puts the missing animals there; forgets those out of sight.
    private void Populate(Simulation sim, GameWorld world, WorldArt art)
    {
        _pass++;
        Rect2 view = _view!.Camera.VisibleWorldRect.Grow(48);
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length && _animals.Count < MaxAnimals; i++)
        {
            Building b = buildings[i];
            if (b.State != BuildingState.Active)
            {
                continue;
            }

            string id = Construction.DefOf(sim.Content, b).Id;
            bool yard = id is "house" or "storage";
            bool field = id is "field" or "wheat_field";
            if (!yard && !field)
            {
                continue;
            }

            (int w, int h) = Construction.FootprintOf(Construction.DefOf(sim.Content, b), b.Rotation);
            for (int k = 0; k < (yard ? HensPerYard : CrowsPerField); k++)
            {
                uint hash = LifeMath.Hash((b.X * 7919) + b.Y, (uint)(10 + k));

                // Hens peck round the front of the yard; crows sit inside the field.
                (int tx, int ty) = yard
                    ? (b.X + (int)(hash % (uint)(w + 1)), b.Y + h)
                    : (b.X + (int)(hash % (uint)w), b.Y + (int)((hash >> 8) % (uint)h));
                if (yard && hash % 2 == 1)
                {
                    (tx, ty) = (b.X + w, b.Y + (int)((hash >> 4) % (uint)(h + 1)));
                }

                ulong key = Key(yard ? Kind.Hen : Kind.Crow, tx, ty, k);
                Keep(world, art, key, yard ? Kind.Hen : Kind.Crow, tx, ty, hash, view, needsGround: yard);
            }
        }

        PopulateDeer(world, art, view);
        _gone.Clear();
        foreach ((ulong key, Animal animal) in _animals)
        {
            if (animal.Seen != _pass && animal.Kind != Kind.Splash && !animal.Fleeing)
            {
                _gone.Add(key);
            }
        }

        foreach (ulong key in _gone)
        {
            Retire(key);
        }
    }

    // Deer on free tiles of the meadow or forest next to the trees, one tile in DeerRarity of them.
    private void PopulateDeer(GameWorld world, WorldArt art, Rect2 view)
    {
        Rect2I tiles = _view!.Camera.VisibleTileRect;
        int step = tiles.Size.X * tiles.Size.Y > DeerScanTiles ? 2 : 1;
        int deer = _animals.Values.Count(a => a.Kind == Kind.Deer);
        TerrainMap terrain = world.Map.Terrain;
        for (int y = tiles.Position.Y; y < tiles.End.Y && deer < MaxDeer && _animals.Count < MaxAnimals; y += step)
        {
            for (int x = tiles.Position.X; x < tiles.End.X && deer < MaxDeer && _animals.Count < MaxAnimals; x += step)
            {
                if (LifeMath.Hash((x * 7919) + y, 20) % DeerRarity != 0 || terrain.GetBiome(x, y) is not (Biome.Meadow or Biome.Forest)
                    || world.Tiles.GetEffectiveResource(x, y) != ResourceKind.None || !NextToTrees(world, x, y))
                {
                    continue;
                }

                ulong key = Key(Kind.Deer, x, y, 0);
                bool had = _animals.ContainsKey(key);
                if (Keep(world, art, key, Kind.Deer, x, y, LifeMath.Hash((x * 7919) + y, 21), view, needsGround: true) && !had)
                {
                    deer++;
                }
            }
        }
    }

    private static bool NextToTrees(GameWorld world, int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if ((dx != 0 || dy != 0) && BuildingGeometry.InMap(world, x + dx, y + dy) && world.Tiles.GetEffectiveResource(x + dx, y + dy) == ResourceKind.Tree)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Keeps (or puts) the animal of `key` on tile (x, y) when the tile is in sight, known and (for the ground animals) free; true when it is there.
    private bool Keep(GameWorld world, WorldArt art, ulong key, Kind kind, int x, int y, uint hash, Rect2 view, bool needsGround)
    {
        if (!BuildingGeometry.InMap(world, x, y) || world.Fog.GetState(x, y) == FogState.Unknown
            || (needsGround && (!world.Pathfinder.Grid.IsPassable(x, y) || world.Tiles.IsOccupied(x, y)))
            || (_away.TryGetValue(key, out double until) && _clock < until))
        {
            return false;
        }

        if (_animals.TryGetValue(key, out Animal? kept))
        {
            kept.Seen = _pass;
            return true;
        }

        (int px, int py) = IsoProjection.TileCenter(x, y);
        var ground = new Vector2(px + ((int)(hash % 13) - 6), py + ((int)((hash >> 5) % 7) - 3));
        if (!view.HasPoint(ground) || _animals.Count >= MaxAnimals)
        {
            return false;
        }

        Animal animal = Rent(kind, key, hash);
        animal.Home = animal.Position = animal.Target = ground;
        animal.Lift = EntityMotion.Lift(world, art, x, y);
        animal.Seen = _pass;
        Play(animal, kind switch
        {
            Kind.Hen => hash % 3 == 0 ? "animal_hen_v1" : "animal_hen_v0",
            Kind.Crow => "animal_crow",
            _ => "animal_deer",
        }, loop: true);
        animal.Sprite.FlipH = hash % 2 == 0;
        Place(animal);
        return true;
    }

    // A fish jumps in a lake tile in sight (a few tries at random tiles).
    private void TrySplash(GameWorld world, WorldArt art)
    {
        Rect2I tiles = _view!.Camera.VisibleTileRect;
        if (tiles.Size.X <= 0 || _animals.Count >= MaxAnimals)
        {
            return;
        }

        for (int attempt = 0; attempt < 24; attempt++)
        {
            int x = tiles.Position.X + _dice.Below(tiles.Size.X);
            int y = tiles.Position.Y + _dice.Below(tiles.Size.Y);
            if (world.Map.Terrain.GetBiome(x, y) != Biome.Water || world.Fog.GetState(x, y) == FogState.Unknown)
            {
                continue;
            }

            ulong key = Key(Kind.Splash, x, y, 0);
            if (_animals.ContainsKey(key))
            {
                return;
            }

            (int px, int py) = IsoProjection.TileCenter(x, y);
            Animal splash = Rent(Kind.Splash, key, _dice.Next());
            splash.Home = splash.Position = new Vector2(px, py);
            splash.Lift = EntityMotion.Lift(world, art, x, y);
            Play(splash, "animal_splash", loop: false);
            splash.Sprite.FlipH = _dice.Below(2) == 0;
            Place(splash);
            return;
        }
    }

    // One step of an animal; false when it is done (a splash over, a scared one gone).
    private bool Move(Animal a, float delta)
    {
        a.Player.Advance(delta);
        switch (a.Kind)
        {
            case Kind.Splash:
                return !a.Player.Finished;
            case Kind.Hen:
                Wander(a, delta, 9f, 4f, 12f);
                break;
            case Kind.Crow:
                if (!a.Fleeing && Near(a.Position, CrowScarePixels))
                {
                    Flee(a, "animal_crow_fly", 55f, CrowAwaySeconds);
                    a.Velocity.Y = -24f;
                }

                break;
            case Kind.Deer:
                if (!a.Fleeing && Near(a.Position, DeerScarePixels))
                {
                    Flee(a, "animal_deer_run", 80f, DeerAwaySeconds);
                }

                break;
        }

        if (a.Fleeing)
        {
            a.Timer += delta;
            a.Position += new Vector2(a.Velocity.X, a.Kind == Kind.Deer ? a.Velocity.Y : 0) * delta;
            if (a.Kind == Kind.Crow)
            {
                a.Air += -a.Velocity.Y * delta;
            }

            float left = 1f - Mathf.Clamp((a.Timer - 1.2f) / 0.8f, 0f, 1f);
            a.Sprite.Modulate = new Color(1f, 1f, 1f, left);
            if (left <= 0f)
            {
                return false;
            }
        }

        Place(a);
        return true;
    }

    // A hen trots to a new point near its home now and then and pecks in between.
    private void Wander(Animal a, float delta, float rangeX, float rangeY, float speed)
    {
        Vector2 to = a.Target - a.Position;
        if (to.Length() > 0.5f)
        {
            Vector2 step = to.Normalized() * Math.Min(speed * delta, to.Length());
            a.Position += step;
            if (Math.Abs(step.X) > 0.01f)
            {
                a.Sprite.FlipH = step.X < 0;
            }

            return;
        }

        a.Timer -= delta;
        if (a.Timer <= 0)
        {
            a.Timer = a.Dice.Range(1.5f, 4.5f);
            a.Target = a.Home + new Vector2(a.Dice.Range(-rangeX, rangeX), a.Dice.Range(-rangeY, rangeY));
        }
    }

    // Starts the flight of a crow or a deer away from the nearest walker; its place stays empty for `away` seconds.
    private void Flee(Animal a, string cell, float speed, double away)
    {
        Vector2 from = _feet.OrderBy(f => f.DistanceSquaredTo(a.Position)).First();
        Vector2 dir = a.Position - from;
        dir = dir.LengthSquared() < 0.01f ? new Vector2(1, -0.5f) : dir.Normalized();
        a.Fleeing = true;
        a.Timer = 0;
        a.Velocity = dir * speed;
        a.Sprite.FlipH = dir.X < 0;
        Play(a, cell, loop: true);
        _away[a.Key] = _clock + away;
    }

    private bool Near(Vector2 point, float pixels)
    {
        float limit = pixels * pixels;
        foreach (Vector2 feet in _feet)
        {
            if (feet.DistanceSquaredTo(point) < limit)
            {
                return true;
            }
        }

        return false;
    }

    private void Play(Animal a, string cellId, bool loop)
    {
        if (_cells.TryGetValue(cellId, out AtlasCell? cell))
        {
            a.Player.Play(cell, animate: true, loop: loop, startSeconds: loop ? a.Dice.Range(0f, (float)CellAnimation.LoopSeconds(cell)) : 0);
        }
    }

    private static void Place(Animal a)
    {
        AtlasCell cell = a.Player.Cell!;
        a.Sprite.Position = a.Position.Round();
        int originX = a.Sprite.FlipH ? cell.Region.Size.X - 1 - cell.Origin.X : cell.Origin.X;
        a.Sprite.Offset = new Vector2(-originX, -cell.Origin.Y - Mathf.Round(a.Lift + a.Air));
    }

    private Animal Rent(Kind kind, ulong key, uint seed)
    {
        if (!_free.TryPop(out Animal? animal))
        {
            var player = new CellPlayer(_atlas!);
            var sprite = new Sprite2D { Name = "Animal", Texture = player.Texture, Centered = false };
            _view!.ObjectsRoot.AddChild(sprite);
            animal = new Animal(sprite, player);
        }

        animal.Kind = kind;
        animal.Key = key;
        animal.Dice = new LifeMath.Dice(seed);
        animal.Timer = animal.Dice.Range(0.5f, 3f);
        animal.Fleeing = false;
        animal.Velocity = Vector2.Zero;
        animal.Air = 0;
        animal.Sprite.Modulate = Colors.White;
        animal.Sprite.Visible = true;
        _animals[key] = animal;
        return animal;
    }

    private void Retire(ulong key)
    {
        if (_animals.Remove(key, out Animal? animal))
        {
            animal.Sprite.Visible = false;
            _free.Push(animal);
        }
    }

    private static ulong Key(Kind kind, int x, int y, int k) => ((ulong)kind << 56) | ((ulong)(uint)k << 48) | ((ulong)(uint)y << 24) | (uint)x;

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

        foreach (string id in new[] { "animal_hen_v0", "animal_hen_v1", "animal_crow", "animal_crow_fly", "animal_deer", "animal_deer_run", "animal_splash" })
        {
            if (!art.Table.TryGet(id, out AtlasCell cell))
            {
                _artFailed = true;
                GD.PushError($"AmbientLife: the '{id}' cell is missing; there are no animals.");
                return false;
            }

            _cells[id] = cell;
        }

        _atlas = CellAnimation.LoadAtlas(art.Table, _cells["animal_hen_v0"].Atlas);
        _artFailed = _atlas is null;
        return _atlas is not null;
    }

    private void Clear()
    {
        foreach (Animal animal in _animals.Values.Concat(_free))
        {
            if (GodotObject.IsInstanceValid(animal.Sprite))
            {
                animal.Sprite.QueueFree();
            }
        }

        _animals.Clear();
        _free.Clear();
        _away.Clear();
        _sincePopulate = double.MaxValue;
    }

    private sealed class Animal(Sprite2D sprite, CellPlayer player)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public Kind Kind { get; set; }

        public ulong Key { get; set; }

        public Vector2 Home { get; set; }

        public Vector2 Position { get; set; }

        public Vector2 Target { get; set; }

        public Vector2 Velocity;

        public float Lift { get; set; }

        public float Air { get; set; }

        public float Timer { get; set; }

        public bool Fleeing { get; set; }

        public int Seen { get; set; }

        public LifeMath.Dice Dice;
    }
}
