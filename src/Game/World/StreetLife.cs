using Core.Buildings;
using Core.Content;
using Core.Fog;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Core.Tiles;
using Godot;

namespace Game.World;

/// <summary>
/// Q21 (VIS-16, «улица живёт»): the street life of the towns. Children chase each other in front of some houses and stop to hop and
/// wave; the dog of a storage wanders, sits, trots up to a passer-by and barks; sheep or pigs graze in a pen beside some fields; a
/// resident pushes a barrow along the trails and a horse cart rolls along the roads. Only the view, like <see cref="AmbientLife"/>:
/// none of it is in Core or a save, the places come from <see cref="StreetRules"/> (hashes of the tiles in sight) and the motion
/// from a seeded <see cref="LifeMath.Dice"/>. In the alarm the children, the dog and the vehicles go away (the pens stay). The
/// sprites are y-sorted children of the objects root, pooled, cut from their own atlas (<see cref="StreetAtlasLayout"/>).
/// </summary>
/// <remarks>A plain <see cref="Node"/> like <see cref="AmbientLife"/>: a <see cref="Node2D"/> parent would hide its sprites from the shared y-sort.</remarks>
public partial class StreetLife : Node
{
    // Seconds between two looks for places in sight; between two tries to start a barrow or a cart.
    private const double PopulateSeconds = 1.0;
    private const double LaneSpawnSeconds = 3.0;

    // Seconds a sprite takes to come in or to go.
    private const float FadeSeconds = 0.6f;

    // The frame is grown by this many pixels; the zone of wanted places reaches half a screen beyond the frame (as for the animals).
    private const float FrameMarginPixels = 48f;
    private const float ZoneMarginScreens = 0.5f;

    // [на глаз] The children's ring (half axes in pixels) and their pace (radians per second); seconds of a run and of a pause.
    private const float ChildRadiusX = 11f;
    private const float ChildRadiusY = 5.5f;
    private const float ChildPace = 1.8f;
    private const float ChildRunMin = 4f;
    private const float ChildRunMax = 9f;
    private const float ChildRestMin = 1.2f;
    private const float ChildRestMax = 2.6f;

    // [на глаз] The dog: pace, how far it roams from home, from how far it trots up to a passer-by, how far it goes from home at most,
    // how close it stops, seconds of a sit, of a bark and before it follows anyone again.
    private const float DogPace = 26f;
    private const float DogRoamX = 26f;
    private const float DogRoamY = 13f;
    private const float DogFollowPixels = 80f;
    private const float DogLeashPixels = 110f;
    private const float DogStopPixels = 14f;
    private const float DogSitMin = 2.5f;
    private const float DogSitMax = 6f;
    private const float DogBarkSeconds = 1.2f;
    private const float DogRestSeconds = 10f;

    // [на глаз] The pen animals: pace and how far from the pen's middle they roam (inside the fence), seconds of grazing.
    private const float PenPace = 5f;
    private const float PenRoamX = 17f;
    private const float PenRoamY = 7f;
    private const float PenGrazeMin = 2f;
    private const float PenGrazeMax = 6f;

    // [на глаз] Pixels per second of a barrow and of a cart; tiles a vehicle goes before it turns off out of sight.
    private const float BarrowPace = 14f;
    private const float CartPace = 20f;
    private const int MinLaneTiles = 10;
    private const int MaxLaneTiles = 26;

    private readonly Dictionary<ulong, Group> _groups = [];
    private readonly Stack<Actor> _free = new();
    private readonly List<Vector2> _feet = [];
    private readonly List<ulong> _gone = [];
    private readonly List<Want> _wants = [];
    private readonly HashSet<ulong> _wanted = [];
    private readonly List<(int X, int Y, bool Road)> _starts = [];
    private readonly Dictionary<string, AtlasCell> _cells = [];
    private WorldView? _view;
    private Simulation? _sim;
    private Texture2D? _atlas;
    private bool _artFailed;
    private double _sincePopulate = double.MaxValue;
    private double _sinceLane;
    private ulong _nextVehicle;
    private LifeMath.Dice _dice = new(0x57EE7u);

    /// <summary>Kinds of street sprite.</summary>
    public enum Kind
    {
        /// <summary>A child at play.</summary>
        Child,

        /// <summary>The dog of a storage.</summary>
        Dog,

        /// <summary>The back half of a pen's fence.</summary>
        PenBack,

        /// <summary>The front half of a pen's fence.</summary>
        PenFront,

        /// <summary>A sheep or a pig in a pen.</summary>
        PenAnimal,

        /// <summary>A resident pushing a barrow along a trail or a road.</summary>
        Barrow,

        /// <summary>A horse cart on a road.</summary>
        Cart,
    }

    private enum Mood
    {
        Moving,
        Resting,
        Following,
        Barking,
    }

    // A place that wants street life now: its key, kind (Child, Dog or PenBack for a pen), tile, what a pen holds, whether it is in the frame.
    private readonly record struct Want(ulong Key, Kind Kind, int X, int Y, PenKind Pen, bool InFrame);

    /// <summary>Where the feet of the hero and the residents are drawn (the dog trots up to them).</summary>
    public Action<List<Vector2>>? CollectFeet { get; set; }

    /// <summary>Plays a positional sound at a place of the world (Q23: the creak of a cart, the snort of its horse); null is silent.</summary>
    public Func<string, Vector2, bool>? PlaySound { get; set; }

    /// <summary>Sounds the carts have started (tests and the smoke log).</summary>
    public int CartSounds { get; private set; }

    /// <summary>Street sprites shown now, the fences included.</summary>
    public int Count => _groups.Values.Sum(g => g.Actors.Count);

    /// <summary>What is shown now and not going away (tests and the smoke log).</summary>
    public (int Children, int Dogs, int Pens, int PenAnimals, int Barrows, int Carts) Census()
    {
        int children = 0, dogs = 0, pens = 0, animals = 0, barrows = 0, carts = 0;
        foreach (Group group in _groups.Values)
        {
            foreach (Actor a in group.Actors)
            {
                if (a.Leaving)
                {
                    continue;
                }

                switch (a.Kind)
                {
                    case Kind.Child: children++; break;
                    case Kind.Dog: dogs++; break;
                    case Kind.PenBack: pens++; break;
                    case Kind.PenAnimal: animals++; break;
                    case Kind.Barrow: barrows++; break;
                    case Kind.Cart: carts++; break;
                }
            }
        }

        return (children, dogs, pens, animals, barrows, carts);
    }

    /// <summary>Dogs trotting up to someone or barking now.</summary>
    public int DogsGreeting => _groups.Values.Sum(g => g.Actors.Count(a => a.Kind == Kind.Dog && a.Mood is Mood.Following or Mood.Barking));

    /// <summary>Starts following <paramref name="view"/>.</summary>
    public void Attach(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        Clear();
        _view = view;
    }

    /// <summary>Looks for places at once on the next refresh (after the camera jumped; the smoke).</summary>
    public void Repopulate() => _sincePopulate = double.MaxValue;

    public override void _Process(double delta) => Refresh(delta);

    public override void _ExitTree() => Clear();

    /// <summary>Places, moves and retires the street life; public for the smoke.</summary>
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

        bool alarm = AlarmRules.IsOn(sim);
        _sincePopulate += delta;
        if (_sincePopulate >= PopulateSeconds)
        {
            _sincePopulate = 0;
            Populate(sim, world, art, alarm);
        }

        _sinceLane += delta;
        if (_sinceLane >= LaneSpawnSeconds)
        {
            _sinceLane = 0;
            if (!alarm)
            {
                SpawnVehicles(world, art);
            }
        }

        _feet.Clear();
        CollectFeet?.Invoke(_feet);
        _gone.Clear();
        foreach ((ulong key, Group group) in _groups)
        {
            if (alarm && !group.Leaving && group.Actors.Any(a => a.Kind is Kind.Barrow or Kind.Cart))
            {
                Leave(group);
            }

            group.Actors.RemoveAll(a => !Step(world, art, a, (float)delta) && Retire(a));
            if (group.Actors.Count == 0)
            {
                _gone.Add(key);
            }
        }

        foreach (ulong key in _gone)
        {
            _groups.Remove(key);
        }
    }

    // Collects the play spots, dog homes and pens of the buildings in the zone (those in the frame first, up to the limits), puts
    // what is new (coming in when in the frame) and lets what is no longer wanted go.
    private void Populate(Simulation sim, GameWorld world, WorldArt art, bool alarm)
    {
        Rect2 visible = _view!.Camera.VisibleWorldRect;
        Rect2 frame = visible.Grow(FrameMarginPixels);
        Rect2 zone = visible.Grow(Math.Max(visible.Size.X, visible.Size.Y) * ZoneMarginScreens);
        _wants.Clear();
        ReadOnlySpan<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = buildings[i];
            if (b.State != BuildingState.Active)
            {
                continue;
            }

            (int px, int py) = IsoProjection.TileCenter(b.X, b.Y);
            if (!zone.HasPoint(new Vector2(px, py)))
            {
                continue;
            }

            BuildingDef def = Construction.DefOf(sim.Content, b);
            (int w, int h) = Construction.FootprintOf(def, b.Rotation);
            switch (def.Id)
            {
                case "house" when !alarm:
                    if (StreetRules.PlaySpot(b.X, b.Y, w, h, (x, y) => Ground(world, x, y, pen: false)) is (int cx, int cy))
                    {
                        Offer(Kind.Child, cx, cy, PenKind.Sheep, frame);
                    }

                    break;
                case "storage" when !alarm:
                    if (StreetRules.DogSpot(b.X, b.Y, w, h, (x, y) => Ground(world, x, y, pen: false)) is (int dx, int dy))
                    {
                        Offer(Kind.Dog, dx, dy, PenKind.Sheep, frame);
                    }

                    break;
                case "field" or "wheat_field":
                    if (StreetRules.PenSite(b.X, b.Y, w, h, (x, y) => Ground(world, x, y, pen: true)) is (int sx, int sy, PenKind kind))
                    {
                        Offer(Kind.PenBack, sx, sy, kind, frame);
                    }

                    break;
            }
        }

        // The limits count the wanted places, those in the frame first.
        _wanted.Clear();
        int children = 0, dogs = 0, pens = 0;
        foreach (bool inFrame in new[] { true, false })
        {
            foreach (Want want in _wants)
            {
                if (want.InFrame != inFrame)
                {
                    continue;
                }

                ref int count = ref want.Kind == Kind.Child ? ref children : ref want.Kind == Kind.Dog ? ref dogs : ref pens;
                int limit = want.Kind == Kind.Child ? StreetRules.MaxPlaySpots : want.Kind == Kind.Dog ? StreetRules.MaxDogs : StreetRules.MaxPens;
                if (count >= limit)
                {
                    continue;
                }

                count++;
                _wanted.Add(want.Key);
                if (!_groups.ContainsKey(want.Key))
                {
                    Put(world, art, want);
                }
            }
        }

        foreach ((ulong key, Group group) in _groups)
        {
            if (!group.Vehicle && !group.Leaving && !_wanted.Contains(key))
            {
                Leave(group);
            }
        }
    }

    private void Offer(Kind kind, int x, int y, PenKind pen, Rect2 frame)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y);
        _wants.Add(new Want(Key(kind, x, y), kind, x, y, pen, frame.HasPoint(new Vector2(px, py))));
    }

    /// <summary>A tile where the street may stand: on the map, known, walkable, not built on, not a road (a pen also not a trail).</summary>
    public static bool Ground(GameWorld world, int x, int y, bool pen) =>
        BuildingGeometry.InMap(world, x, y) && world.Fog.GetState(x, y) != FogState.Unknown && world.Pathfinder.Grid.IsPassable(x, y)
        && !world.Tiles.IsOccupied(x, y) && (pen ? world.Tiles.GetRoadClass(x, y) == RoadClass.None : world.Tiles.GetRoadClass(x, y) < RoadClass.Road);

    // A tile a barrow (any trail or road) or a cart (roads only) may roll on: on the map, in sight now, walkable.
    private static bool Lane(GameWorld world, int x, int y, bool roadOnly)
    {
        if (!BuildingGeometry.InMap(world, x, y) || world.Fog.GetState(x, y) != FogState.Visible || !world.Pathfinder.Grid.IsPassable(x, y))
        {
            return false;
        }

        RoadClass road = world.Tiles.GetRoadClass(x, y);
        return roadOnly ? road >= RoadClass.Road : road != RoadClass.None; // a paved road (step 3a) is a road too
    }

    // Puts the children, the dog or the pen of a wanted place.
    private void Put(GameWorld world, WorldArt art, Want want)
    {
        var group = new Group();
        _groups[want.Key] = group;
        (int px, int py) = IsoProjection.TileCenter(want.X, want.Y);
        float lift = EntityMotion.Lift(world, art, want.X, want.Y);
        uint hash = StreetRules.Hash(want.X, want.Y, 40);
        switch (want.Kind)
        {
            case Kind.Child:
                for (int i = 0; i < StreetRules.ChildrenPerSpot; i++)
                {
                    Actor child = Rent(Kind.Child, hash + (uint)i, want.InFrame);
                    child.Home = new Vector2(px, py);
                    child.Variant = (int)((hash + (uint)i) % StreetAtlasLayout.ChildVariants);
                    child.Angle = (i * MathF.PI) + ((hash % 628) / 100f);
                    child.Timer = child.Dice.Range(ChildRunMin, ChildRunMax);
                    child.Lift = lift;
                    ChildAt(child);
                    Play(child, StreetAtlasLayout.ChildRun + child.Variant, loop: true);
                    group.Actors.Add(child);
                }

                break;
            case Kind.Dog:
                Actor dog = Rent(Kind.Dog, hash, want.InFrame);
                dog.Home = dog.Position = dog.Target = new Vector2(px, py);
                dog.Mood = Mood.Resting;
                dog.Timer = dog.Dice.Range(1f, 3f);
                dog.Lift = lift;
                dog.Sprite.FlipH = hash % 2 == 0;
                Play(dog, StreetAtlasLayout.DogSit, loop: true);
                group.Actors.Add(dog);
                break;
            default:
                // The pen's middle is the shared corner of its four tiles; the halves of the fence stand on its top and bottom corners.
                var middle = new Vector2(px, py + IsoProjection.HalfHeight);
                Actor back = Rent(Kind.PenBack, hash, want.InFrame);
                back.Position = middle - new Vector2(0, IsoProjection.TileHeight);
                back.Lift = lift;
                Play(back, StreetAtlasLayout.PenBack, loop: false, animate: false);
                group.Actors.Add(back);
                int herd = StreetRules.HerdOf(want.X, want.Y);
                for (int i = 0; i < herd; i++)
                {
                    Actor animal = Rent(Kind.PenAnimal, hash + (uint)i + 1, want.InFrame);
                    animal.Home = middle;
                    animal.Position = animal.Target = middle + new Vector2(animal.Dice.Range(-PenRoamX, PenRoamX), animal.Dice.Range(-PenRoamY, PenRoamY));
                    animal.Timer = animal.Dice.Range(0.5f, PenGrazeMax);
                    animal.Lift = lift;
                    animal.Sprite.FlipH = animal.Dice.Below(2) == 0;
                    string cell = want.Pen == PenKind.Pig ? StreetAtlasLayout.Pig : StreetAtlasLayout.Sheep + animal.Dice.Below(StreetAtlasLayout.SheepVariants);
                    Play(animal, cell, loop: true);
                    group.Actors.Add(animal);
                }

                Actor front = Rent(Kind.PenFront, hash, want.InFrame);
                front.Position = middle + new Vector2(0, IsoProjection.TileHeight);
                front.Lift = lift;
                Play(front, StreetAtlasLayout.PenFront, loop: false, animate: false);
                group.Actors.Add(front);
                break;
        }

        foreach (Actor a in group.Actors)
        {
            Place(a);
        }
    }

    // Starts a barrow and a cart when there are fewer than the limits: on a lane tile in sight that may start one, coming in there.
    private void SpawnVehicles(GameWorld world, WorldArt art)
    {
        int barrows = 0, carts = 0;
        foreach (Group group in _groups.Values)
        {
            foreach (Actor a in group.Actors)
            {
                barrows += a.Kind == Kind.Barrow ? 1 : 0;
                carts += a.Kind == Kind.Cart ? 1 : 0;
            }
        }

        if (barrows >= StreetRules.MaxBarrows && carts >= StreetRules.MaxCarts)
        {
            return;
        }

        Rect2I tiles = _view!.Camera.VisibleTileRect;
        _starts.Clear();
        for (int y = tiles.Position.Y; y < tiles.End.Y; y++)
        {
            for (int x = tiles.Position.X; x < tiles.End.X; x++)
            {
                if (StreetRules.IsLaneStart(x, y) && Lane(world, x, y, roadOnly: false))
                {
                    _starts.Add((x, y, world.Tiles.GetRoadClass(x, y) >= RoadClass.Road));
                }
            }
        }

        if (barrows < StreetRules.MaxBarrows && _starts.Count > 0)
        {
            (int x, int y, _) = _starts[_dice.Below(_starts.Count)];
            StartVehicle(world, art, Kind.Barrow, x, y);
        }

        if (carts < StreetRules.MaxCarts && _starts.Count(s => s.Road) is int roads and > 0)
        {
            (int x, int y, _) = _starts.Where(s => s.Road).ElementAt(_dice.Below(roads));
            StartVehicle(world, art, Kind.Cart, x, y);
        }
    }

    private void StartVehicle(GameWorld world, WorldArt art, Kind kind, int x, int y)
    {
        bool roadOnly = kind == Kind.Cart;
        if (StreetRules.NextLane(x, y, x, y, (lx, ly) => Lane(world, lx, ly, roadOnly), _dice.Next()) is not (int nx, int ny))
        {
            return;
        }

        var group = new Group { Vehicle = true };
        _groups[((ulong)kind << 56) | _nextVehicle++] = group;
        Actor v = Rent(kind, _dice.Next(), entry: true);
        v.From = (x, y);
        v.To = (nx, ny);
        v.Progress = 0;
        v.TilesLeft = v.Dice.Below(MaxLaneTiles - MinLaneTiles + 1) + MinLaneTiles;
        v.LiftFrom = EntityMotion.Lift(world, art, x, y);
        v.LiftTo = EntityMotion.Lift(world, art, nx, ny);
        int variants = kind == Kind.Cart ? StreetAtlasLayout.CartVariants : StreetAtlasLayout.BarrowVariants;
        Play(v, (kind == Kind.Cart ? StreetAtlasLayout.Cart : StreetAtlasLayout.Barrow) + v.Dice.Below(variants), loop: true);
        group.Actors.Add(v);
        Roll(world, art, v, 0f);
    }

    // One step of a street sprite; false when it is gone (faded out).
    private bool Step(GameWorld world, WorldArt art, Actor a, float delta)
    {
        a.Player.Advance(delta);
        switch (a.Kind)
        {
            case Kind.Child:
                Chase(a, delta);
                break;
            case Kind.Dog:
                Roam(a, delta);
                break;
            case Kind.PenAnimal:
                Graze(a, delta);
                break;
            case Kind.Barrow or Kind.Cart:
                Roll(world, art, a, delta);
                break;
        }

        if (a.Leaving)
        {
            a.Fade += delta;
            if (a.Fade >= FadeSeconds)
            {
                return false;
            }

            a.Sprite.Modulate = new Color(1f, 1f, 1f, 1f - (a.Fade / FadeSeconds));
        }
        else if (a.Entering)
        {
            a.Fade += delta;
            a.Entering = a.Fade < FadeSeconds;
            a.Sprite.Modulate = new Color(1f, 1f, 1f, a.Entering ? a.Fade / FadeSeconds : 1f);
        }

        Place(a);
        return true;
    }

    // A child runs round its ring (the two of a game on opposite sides, so one chases the other) and stops now and then to hop.
    private void Chase(Actor a, float delta)
    {
        a.Timer -= delta;
        if (a.Mood == Mood.Moving)
        {
            a.Angle += ChildPace * delta;
            ChildAt(a);
            if (a.Timer <= 0)
            {
                a.Mood = Mood.Resting;
                a.Timer = a.Dice.Range(ChildRestMin, ChildRestMax);
                Play(a, StreetAtlasLayout.ChildIdle + a.Variant, loop: true);
            }
        }
        else if (a.Timer <= 0)
        {
            a.Mood = Mood.Moving;
            a.Timer = a.Dice.Range(ChildRunMin, ChildRunMax);
            Play(a, StreetAtlasLayout.ChildRun + a.Variant, loop: true);
        }
    }

    private static void ChildAt(Actor a)
    {
        a.Position = a.Home + new Vector2(MathF.Cos(a.Angle) * ChildRadiusX, MathF.Sin(a.Angle) * ChildRadiusY);

        // Going round with the angle growing, x falls while the sine is positive.
        a.Sprite.FlipH = MathF.Sin(a.Angle) > 0;
    }

    // The dog: sits, roams near home, trots up to the nearest passer-by within reach (not too far from home) and barks, then rests.
    private void Roam(Actor a, float delta)
    {
        a.Timer -= delta;
        a.Cooldown -= delta;
        Vector2? near = Nearest(a.Position, DogFollowPixels);
        switch (a.Mood)
        {
            case Mood.Resting:
                if (near is { } walker && a.Cooldown <= 0 && walker.DistanceTo(a.Home) < DogLeashPixels)
                {
                    a.Mood = Mood.Following;
                    Play(a, StreetAtlasLayout.DogTrot, loop: true);
                }
                else if (a.Timer <= 0)
                {
                    a.Mood = Mood.Moving;
                    a.Target = a.Home + new Vector2(a.Dice.Range(-DogRoamX, DogRoamX), a.Dice.Range(-DogRoamY, DogRoamY));
                    Play(a, StreetAtlasLayout.DogTrot, loop: true);
                }

                break;
            case Mood.Moving:
                if (Walk(a, a.Target, DogPace, delta))
                {
                    Sit(a);
                }

                break;
            case Mood.Following:
                if (near is not { } target || target.DistanceTo(a.Home) >= DogLeashPixels)
                {
                    a.Mood = Mood.Moving;
                    a.Target = a.Home;
                    break;
                }

                Vector2 stop = target + new Vector2(a.Position.X < target.X ? -DogStopPixels : DogStopPixels, 0);
                if (Walk(a, stop, DogPace, delta))
                {
                    a.Mood = Mood.Barking;
                    a.Timer = DogBarkSeconds;
                    a.Sprite.FlipH = target.X < a.Position.X;
                    Play(a, StreetAtlasLayout.DogBark, loop: true);
                }

                break;
            default:
                if (a.Timer <= 0)
                {
                    a.Cooldown = DogRestSeconds;
                    Sit(a);
                }

                break;
        }
    }

    private void Sit(Actor a)
    {
        a.Mood = Mood.Resting;
        a.Timer = a.Dice.Range(DogSitMin, DogSitMax);
        Play(a, StreetAtlasLayout.DogSit, loop: true);
    }

    // A pen animal walks to a new spot inside the fence now and then and grazes in between.
    private static void Graze(Actor a, float delta)
    {
        if (!Walk(a, a.Target, PenPace, delta))
        {
            return;
        }

        a.Timer -= delta;
        if (a.Timer <= 0)
        {
            a.Timer = a.Dice.Range(PenGrazeMin, PenGrazeMax);
            a.Target = a.Home + new Vector2(a.Dice.Range(-PenRoamX, PenRoamX), a.Dice.Range(-PenRoamY, PenRoamY));
        }
    }

    // Moves toward `to` at `pace` pixels a second, facing the way it goes; true once there.
    private static bool Walk(Actor a, Vector2 to, float pace, float delta)
    {
        Vector2 way = to - a.Position;
        float length = way.Length();
        if (length <= 0.5f)
        {
            return true;
        }

        Vector2 step = way / length * Math.Min(pace * delta, length);
        a.Position += step;
        if (Math.Abs(step.X) > 0.01f)
        {
            a.Sprite.FlipH = step.X < 0;
        }

        return false;
    }

    // A barrow or a cart rolls from tile to tile along its lane; at the end of its run (or of the lane, or when it is sent away) it
    // fades out where it stands.
    private void Roll(GameWorld world, WorldArt art, Actor a, float delta)
    {
        Vector2 from = Center(a.From);
        Vector2 to = Center(a.To);
        float length = Math.Max(1f, from.DistanceTo(to));
        float pace = a.Kind == Kind.Cart ? CartPace : BarrowPace;
        if (a.Progress < 1f)
        {
            a.Progress = Math.Min(1f, a.Progress + (pace * delta / length));
        }

        if (a.Progress >= 1f && !a.Leaving)
        {
            a.TilesLeft--;
            bool roadOnly = a.Kind == Kind.Cart;
            (int X, int Y)? next = a.TilesLeft > 0 ? StreetRules.NextLane(a.To.X, a.To.Y, a.From.X, a.From.Y, (x, y) => Lane(world, x, y, roadOnly), a.Dice.Next()) : null;
            if (next is (int nx, int ny))
            {
                a.From = a.To;
                a.To = (nx, ny);
                a.Progress = 0;
                a.LiftFrom = a.LiftTo;
                a.LiftTo = EntityMotion.Lift(world, art, nx, ny);
                from = to;
                to = Center(a.To);
                if (a.Kind == Kind.Cart && StreetRules.CartSound(a.Dice.Next()) is { } sound && PlaySound?.Invoke(sound, from) == true)
                {
                    CartSounds++;
                }
            }
            else
            {
                a.Leaving = true;
                a.Fade = 0;
            }
        }

        a.Position = from.Lerp(to, a.Progress);
        a.Lift = Mathf.Lerp(a.LiftFrom, a.LiftTo, a.Progress);
        if (Math.Abs(to.X - from.X) > 0.01f)
        {
            a.Sprite.FlipH = to.X < from.X;
        }
    }

    private static Vector2 Center((int X, int Y) tile)
    {
        (int px, int py) = IsoProjection.TileCenter(tile.X, tile.Y);
        return new Vector2(px, py);
    }

    private Vector2? Nearest(Vector2 point, float pixels)
    {
        Vector2? best = null;
        float limit = pixels * pixels;
        foreach (Vector2 feet in _feet)
        {
            float d = feet.DistanceSquaredTo(point);
            if (d < limit)
            {
                limit = d;
                best = feet;
            }
        }

        return best;
    }

    private static void Leave(Group group)
    {
        group.Leaving = true;
        foreach (Actor a in group.Actors)
        {
            if (!a.Leaving)
            {
                a.Leaving = true;
                a.Fade = a.Entering ? FadeSeconds - a.Fade : 0;
                a.Entering = false;
            }
        }
    }

    private void Play(Actor a, string cellId, bool loop, bool animate = true)
    {
        if (_cells.TryGetValue(cellId, out AtlasCell? cell))
        {
            a.Player.Play(cell, animate: animate, loop: loop, startSeconds: loop && animate ? a.Dice.Range(0f, (float)CellAnimation.LoopSeconds(cell)) : 0);
        }
    }

    private static void Place(Actor a)
    {
        AtlasCell cell = a.Player.Cell!;
        a.Sprite.Position = a.Position.Round();
        int originX = a.Sprite.FlipH ? cell.Region.Size.X - 1 - cell.Origin.X : cell.Origin.X;
        a.Sprite.Offset = new Vector2(-originX, -cell.Origin.Y - Mathf.Round(a.Lift));
    }

    private Actor Rent(Kind kind, uint seed, bool entry)
    {
        if (!_free.TryPop(out Actor? actor))
        {
            var player = new CellPlayer(_atlas!);
            var sprite = new Sprite2D { Name = "Street", Texture = player.Texture, Centered = false };
            _view!.ObjectsRoot.AddChild(sprite);
            actor = new Actor(sprite, player);
        }

        actor.Kind = kind;
        actor.Dice = new LifeMath.Dice(seed);
        actor.Mood = Mood.Moving;
        actor.Timer = 0;
        actor.Cooldown = 0;
        actor.Angle = 0;
        actor.Variant = 0;
        actor.Lift = 0;
        actor.Leaving = false;
        actor.Entering = entry;
        actor.Fade = 0;
        actor.Position = actor.Home = actor.Target = Vector2.Zero;
        actor.Sprite.FlipH = false;
        actor.Sprite.Modulate = entry ? new Color(1f, 1f, 1f, 0f) : Colors.White;
        actor.Sprite.Visible = true;
        return actor;
    }

    // Always true, so it can sit in a RemoveAll predicate.
    private bool Retire(Actor actor)
    {
        actor.Sprite.Visible = false;
        _free.Push(actor);
        return true;
    }

    private static ulong Key(Kind kind, int x, int y) => ((ulong)kind << 56) | ((ulong)(uint)y << 24) | (uint)x;

    private bool EnsureArt()
    {
        if (_atlas is not null)
        {
            return true;
        }

        if (_artFailed)
        {
            return false;
        }

        string path = "res://" + StreetAtlasLayout.ResourcePath;
        _atlas = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        if (_atlas is null)
        {
            _artFailed = true;
            GD.PushError($"StreetLife: the street atlas '{path}' cannot be loaded; there is no street life.");
            return false;
        }

        foreach (StreetCell c in StreetAtlasLayout.Cells)
        {
            _cells[c.Id] = new AtlasCell(c.Id, StreetAtlasLayout.AtlasId, "object", new Rect2I(c.X, c.Y, c.Width, c.Height), new Vector2I(c.OriginX, c.OriginY), 0, 0, c.Frames, c.FrameMs);
        }

        return true;
    }

    private void Clear()
    {
        foreach (Actor actor in _groups.Values.SelectMany(g => g.Actors).Concat(_free))
        {
            if (GodotObject.IsInstanceValid(actor.Sprite))
            {
                actor.Sprite.QueueFree();
            }
        }

        _groups.Clear();
        _free.Clear();
        _sincePopulate = double.MaxValue;
        _sinceLane = 0;
    }

    private sealed class Group
    {
        public List<Actor> Actors { get; } = [];

        public bool Leaving { get; set; }

        public bool Vehicle { get; init; }
    }

    private sealed class Actor(Sprite2D sprite, CellPlayer player)
    {
        public Sprite2D Sprite { get; } = sprite;

        public CellPlayer Player { get; } = player;

        public Kind Kind { get; set; }

        public Mood Mood { get; set; }

        public Vector2 Home { get; set; }

        public Vector2 Position { get; set; }

        public Vector2 Target { get; set; }

        public float Lift { get; set; }

        public float Timer { get; set; }

        public float Cooldown { get; set; }

        public float Angle { get; set; }

        public int Variant { get; set; }

        public float Fade { get; set; }

        public bool Entering { get; set; }

        public bool Leaving { get; set; }

        public (int X, int Y) From { get; set; }

        public (int X, int Y) To { get; set; }

        public float Progress { get; set; }

        public int TilesLeft { get; set; }

        public float LiftFrom { get; set; }

        public float LiftTo { get; set; }

        public LifeMath.Dice Dice;
    }
}
