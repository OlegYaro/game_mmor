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
    public const int MaxAnimals = AnimalRoster.MaxAnimals;

    /// <summary>Hens round a house or a storage.</summary>
    public const int HensPerYard = 2;

    /// <summary>Crows on a field.</summary>
    public const int CrowsPerField = 2;

    /// <summary>Most deer in sight.</summary>
    public const int MaxDeer = AnimalRoster.MaxDeer;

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

    // Pixels the camera frame is grown by (a sprite is not in sight until it is out of it altogether), and how many screens
    // the zone of wanted places reaches beyond the frame on every side (a half screen: the frame plus one screen in all).
    private const float FrameMarginPixels = 48f;
    private const float ZoneMarginScreens = 0.5f;

    private readonly Dictionary<ulong, Animal> _animals = [];
    private readonly Stack<Animal> _free = new();
    private readonly Dictionary<ulong, double> _away = [];
    private readonly List<Vector2> _feet = [];
    private readonly List<ulong> _gone = [];
    private readonly Dictionary<string, AtlasCell> _cells = [];
    private readonly AnimalRoster _roster = new();
    private readonly List<AnimalRoster.Candidate> _candidates = [];
    private readonly Dictionary<ulong, Site> _places = [];
    private WorldView? _view;
    private Simulation? _sim;
    private Texture2D? _atlas;
    private bool _artFailed;
    private double _clock;
    private double _sincePopulate = double.MaxValue;
    private float _nextSplash = 3f;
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

    // Where an animal of a place would stand: its kind, tile, hash and home point.
    private readonly record struct Site(Kind Kind, int X, int Y, uint Hash, Vector2 Ground);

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

    // Collects the yards, fields and forest edges in the zone (the frame plus a margin round it), lets the roster decide who is
    // wanted (the limit counts the wanted, not the shown) and puts or takes away only what changed: nobody blinks.
    private void Populate(Simulation sim, GameWorld world, WorldArt art)
    {
        Rect2 visible = _view!.Camera.VisibleWorldRect;
        Rect2 frameRect = visible.Grow(FrameMarginPixels);
        Rect2 zoneRect = visible.Grow(Math.Max(visible.Size.X, visible.Size.Y) * ZoneMarginScreens);
        var frame = new AnimalRoster.Box(frameRect.Position.X, frameRect.Position.Y, frameRect.Size.X, frameRect.Size.Y);
        var zone = new AnimalRoster.Box(zoneRect.Position.X, zoneRect.Position.Y, zoneRect.Size.X, zoneRect.Size.Y);
        _places.Clear();
        _candidates.Clear();
        Rect2I tiles = ZoneTiles(world, zoneRect);
        CollectYards(sim, world, tiles);
        CollectDeer(world, tiles);
        _roster.Update(_candidates, frame, zone, _animals.Count - _roster.Count);
        foreach (AnimalRoster.Removal removal in _roster.Removed)
        {
            if (removal.Fade && _animals.TryGetValue(removal.Key, out Animal? leaving))
            {
                leaving.Leaving = true;
                leaving.Fade = 0;
            }
            else
            {
                Retire(removal.Key);
            }
        }

        foreach (AnimalRoster.Spawn spawn in _roster.Spawned)
        {
            Put(world, art, spawn.Place, _places[spawn.Place.Key], spawn.Entry);
        }
    }

    // The tiles under the zone, clipped to the map.
    private static Rect2I ZoneTiles(GameWorld world, Rect2 zone)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        foreach (Vector2 c in new[] { zone.Position, new Vector2(zone.End.X, zone.Position.Y), zone.End, new Vector2(zone.Position.X, zone.End.Y) })
        {
            (int x, int y) = IsoProjection.TileAtPixel((int)Math.Floor(c.X), (int)Math.Floor(c.Y));
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        minX = Math.Max(minX, 0);
        minY = Math.Max(minY, 0);
        maxX = Math.Min(maxX, world.Size - 1);
        maxY = Math.Min(maxY, world.Size - 1);
        return maxX < minX || maxY < minY ? default : new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private void CollectYards(Simulation sim, GameWorld world, Rect2I tiles)
    {
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = buildings[i];

            // Cheap test first: the footprint is at most a few tiles; only buildings near the zone are looked at.
            if (b.State != BuildingState.Active || b.X < tiles.Position.X - 8 || b.X > tiles.End.X + 8 || b.Y < tiles.Position.Y - 8 || b.Y > tiles.End.Y + 8)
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

                Offer(world, Key(yard ? Kind.Hen : Kind.Crow, tx, ty, k), yard ? Kind.Hen : Kind.Crow, tx, ty, hash, needsGround: yard);
            }
        }
    }

    // Deer on free tiles of the meadow or forest next to the trees, one tile in DeerRarity of them. Every tile of the zone is
    // looked at, so the places do not depend on the zoom; the roster keeps at most MaxDeer of them.
    private void CollectDeer(GameWorld world, Rect2I tiles)
    {
        TerrainMap terrain = world.Map.Terrain;
        for (int y = tiles.Position.Y; y < tiles.End.Y; y++)
        {
            for (int x = tiles.Position.X; x < tiles.End.X; x++)
            {
                if (LifeMath.Hash((x * 7919) + y, 20) % DeerRarity != 0 || terrain.GetBiome(x, y) is not (Biome.Meadow or Biome.Forest)
                    || world.Tiles.GetEffectiveResource(x, y) != ResourceKind.None || !NextToTrees(world, x, y))
                {
                    continue;
                }

                Offer(world, Key(Kind.Deer, x, y, 0), Kind.Deer, x, y, LifeMath.Hash((x * 7919) + y, 21), needsGround: true);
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

    // Offers the place of `key` on tile (x, y) to the roster when the tile is known, (for the ground animals) free and the
    // animal is not away after a scare. Where it would stand is its home point.
    private void Offer(GameWorld world, ulong key, Kind kind, int x, int y, uint hash, bool needsGround)
    {
        if (!BuildingGeometry.InMap(world, x, y) || world.Fog.GetState(x, y) == FogState.Unknown
            || (needsGround && (!world.Pathfinder.Grid.IsPassable(x, y) || world.Tiles.IsOccupied(x, y)))
            || (_away.TryGetValue(key, out double until) && _clock < until))
        {
            return;
        }

        (int px, int py) = IsoProjection.TileCenter(x, y);
        float gx = px + ((int)(hash % 13) - 6);
        float gy = py + ((int)((hash >> 5) % 7) - 3);
        AnimalRoster.AnimalKind roster = kind switch
        {
            Kind.Hen => AnimalRoster.AnimalKind.Hen,
            Kind.Crow => AnimalRoster.AnimalKind.Crow,
            _ => AnimalRoster.AnimalKind.Deer,
        };
        _candidates.Add(new AnimalRoster.Candidate(key, roster, gx, gy, hash));
        _places[key] = new Site(kind, x, y, hash, new Vector2(gx, gy));
    }

    // Puts the animal of a place the roster wants; with an entry (it fades in) when the place is in the frame.
    private void Put(GameWorld world, WorldArt art, AnimalRoster.Candidate candidate, Site place, bool entry)
    {
        Retire(candidate.Key);
        Kind kind = place.Kind;
        uint hash = place.Hash;
        Animal animal = Rent(kind, candidate.Key, hash);
        animal.Home = animal.Position = animal.Target = place.Ground;
        animal.Lift = EntityMotion.Lift(world, art, place.X, place.Y);
        if (entry)
        {
            animal.Fade = 0;
            animal.Entering = true;
            animal.Sprite.Modulate = new Color(1f, 1f, 1f, 0f);
        }

        Play(animal, kind switch
        {
            Kind.Hen => hash % 3 == 0 ? "animal_hen_v1" : "animal_hen_v0",
            Kind.Crow => "animal_crow",
            _ => "animal_deer",
        }, loop: true);
        animal.Sprite.FlipH = hash % 2 == 0;
        Place(animal);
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
                if (!a.Fleeing && !a.Leaving && Near(a.Position, CrowScarePixels))
                {
                    Flee(a, "animal_crow_fly", 55f, CrowAwaySeconds);
                    a.Velocity.Y = -24f;
                }

                break;
            case Kind.Deer:
                if (!a.Fleeing && !a.Leaving && Near(a.Position, DeerScarePixels))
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
        else if (a.Leaving)
        {
            // The place is gone (a building site, a felled tree): fade out where it stands.
            a.Fade += delta;
            if (a.Fade >= AnimalRoster.LeaveSeconds)
            {
                return false;
            }

            a.Sprite.Modulate = new Color(1f, 1f, 1f, 1f - (a.Fade / AnimalRoster.LeaveSeconds));
        }
        else if (a.Entering)
        {
            // A new animal in the frame comes in out of nothing, not at once.
            a.Fade += delta;
            a.Entering = a.Fade < AnimalRoster.EnterSeconds;
            a.Sprite.Modulate = new Color(1f, 1f, 1f, a.Entering ? a.Fade / AnimalRoster.EnterSeconds : 1f);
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

        // It is no longer an animal of its place; the place counts as empty until the animal may come back.
        _roster.Release(a.Key);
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
        animal.Leaving = false;
        animal.Entering = false;
        animal.Fade = 0;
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
        _roster.Clear();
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

        public bool Leaving { get; set; }

        public bool Entering { get; set; }

        public float Fade { get; set; }

        public LifeMath.Dice Dice;
    }
}
