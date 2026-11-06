namespace Game.World;

/// <summary>
/// Which animals of the decorative life are shown, decided without Godot so the tests can drive it (ADR 0018). Every pass the
/// caller hands over the places that could hold an animal (<see cref="Candidate"/>) and the rectangles of the camera frame and
/// of the zone round it (frame plus one screen). The roster picks the wanted set by a stable order, so the limit counts the
/// wanted animals and not the shown ones, and answers with the animals to put and to take away. The rules that keep the picture
/// quiet: a shown animal in the frame stays while its place exists; a new one appears out of the frame, or with an entry
/// (<see cref="EnterSeconds"/>) when its place is in the frame; one that has to go in the frame fades out
/// (<see cref="LeaveSeconds"/>), one out of the frame is dropped silently. With nothing changed a pass answers with nothing.
/// </summary>
public sealed class AnimalRoster
{
    /// <summary>Most animals shown at a time (the roster's and the ones outside it together).</summary>
    public const int MaxAnimals = 40;

    /// <summary>Most deer shown at a time.</summary>
    public const int MaxDeer = 4;

    /// <summary>Seconds a new animal takes to fade in when its place is in the frame.</summary>
    public const float EnterSeconds = 0.4f;

    /// <summary>Seconds an animal in the frame takes to fade out when it has to go.</summary>
    public const float LeaveSeconds = 0.5f;

    private readonly Dictionary<ulong, Candidate> _shown = [];
    private readonly List<Candidate> _pool = [];
    private readonly HashSet<ulong> _wanted = [];
    private readonly HashSet<ulong> _exists = [];
    private readonly List<ulong> _drop = [];

    /// <summary>Kinds of animal the roster tells apart (only the deer have a limit of their own).</summary>
    public enum AnimalKind
    {
        /// <summary>A hen.</summary>
        Hen,

        /// <summary>A crow.</summary>
        Crow,

        /// <summary>A deer.</summary>
        Deer,
    }

    /// <summary>An axis-aligned rectangle in world pixels.</summary>
    public readonly record struct Box(float X, float Y, float Width, float Height)
    {
        /// <summary>The centre of the box.</summary>
        public float CenterX => X + (Width / 2);

        /// <summary>The centre of the box.</summary>
        public float CenterY => Y + (Height / 2);

        /// <summary>True when the point lies inside.</summary>
        public bool Contains(float x, float y) => x >= X && x < X + Width && y >= Y && y < Y + Height;

        /// <summary>The box grown by <paramref name="pixels"/> on every side.</summary>
        public Box Grow(float pixels) => new(X - pixels, Y - pixels, Width + (2 * pixels), Height + (2 * pixels));
    }

    /// <summary>A place that could hold an animal: a stable key, its kind, where its home is (world pixels) and a stable priority.</summary>
    public readonly record struct Candidate(ulong Key, AnimalKind Kind, float X, float Y, uint Priority);

    /// <summary>An animal to put; <see cref="Entry"/> is set when its place is in the frame, so it must come in (fade in) and not pop up.</summary>
    public readonly record struct Spawn(Candidate Place, bool Entry);

    /// <summary>An animal to take away; <see cref="Fade"/> is set when it is in the frame and must fade out, else it goes at once.</summary>
    public readonly record struct Removal(ulong Key, bool Fade);

    /// <summary>The animals to put by the last <see cref="Update"/>.</summary>
    public List<Spawn> Spawned { get; } = [];

    /// <summary>The animals to take away by the last <see cref="Update"/>.</summary>
    public List<Removal> Removed { get; } = [];

    /// <summary>Animals the roster holds.</summary>
    public int Count => _shown.Count;

    /// <summary>Deer the roster holds.</summary>
    public int Deer { get; private set; }

    /// <summary>True when the roster holds the animal of <paramref name="key"/>.</summary>
    public bool Holds(ulong key) => _shown.ContainsKey(key);

    /// <summary>The keys the roster holds (a scared animal is let go with <see cref="Release"/>).</summary>
    public IEnumerable<ulong> Keys => _shown.Keys;

    /// <summary>Lets go of an animal that left on its own (scared off, faded): it no longer counts and its place is free again.</summary>
    public void Release(ulong key)
    {
        if (_shown.Remove(key, out Candidate c) && c.Kind == AnimalKind.Deer)
        {
            Deer--;
        }
    }

    /// <summary>Forgets everything (another world).</summary>
    public void Clear()
    {
        _shown.Clear();
        Deer = 0;
        Spawned.Clear();
        Removed.Clear();
    }

    /// <summary>
    /// One pass. <paramref name="candidates"/> are the places that exist now; <paramref name="frame"/> is what the camera
    /// shows (grown by the caller to the size of a sprite), <paramref name="zone"/> the frame plus one screen: only places in
    /// the zone are wanted; <paramref name="outside"/> counts the animals shown that the roster does not hold (fish, scared
    /// ones in flight). Fills <see cref="Spawned"/> and <see cref="Removed"/>.
    /// </summary>
    public void Update(IReadOnlyList<Candidate> candidates, Box frame, Box zone, int outside)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        Spawned.Clear();
        Removed.Clear();
        _exists.Clear();
        _pool.Clear();
        foreach (Candidate c in candidates)
        {
            _exists.Add(c.Key);
            if (zone.Contains(c.X, c.Y))
            {
                _pool.Add(c);
            }
        }

        // A stable order: a shown animal in the frame first, then places in the frame, then a shown one in the zone, then the
        // rest; inside a tier by the place's own priority, then the distance to the centre, then the key.
        float cx = frame.CenterX;
        float cy = frame.CenterY;
        _pool.Sort((a, b) =>
        {
            int byTier = Tier(a, frame).CompareTo(Tier(b, frame));
            if (byTier != 0)
            {
                return byTier;
            }

            int byPriority = a.Priority.CompareTo(b.Priority);
            if (byPriority != 0)
            {
                return byPriority;
            }

            int byDistance = DistanceSquared(a, cx, cy).CompareTo(DistanceSquared(b, cx, cy));
            return byDistance != 0 ? byDistance : a.Key.CompareTo(b.Key);
        });

        _wanted.Clear();
        int room = Math.Max(0, MaxAnimals - Math.Max(0, outside));
        int deer = 0;
        foreach (Candidate c in _pool)
        {
            if (_wanted.Count >= room)
            {
                break;
            }

            if (c.Kind == AnimalKind.Deer && deer >= MaxDeer)
            {
                continue;
            }

            deer += c.Kind == AnimalKind.Deer ? 1 : 0;
            _wanted.Add(c.Key);
        }

        // Take away: no place any more (fade in the frame), out of the frame and not wanted (at once). Not wanted but in the
        // frame stays until it leaves the frame (the hysteresis).
        _drop.Clear();
        foreach ((ulong key, Candidate held) in _shown)
        {
            bool inFrame = frame.Contains(held.X, held.Y);
            if (!_exists.Contains(key))
            {
                Removed.Add(new Removal(key, Fade: inFrame));
                _drop.Add(key);
            }
            else if (!_wanted.Contains(key) && !inFrame)
            {
                Removed.Add(new Removal(key, Fade: false));
                _drop.Add(key);
            }
        }

        foreach (ulong key in _drop)
        {
            Release(key);
        }

        // Put the wanted ones that are not shown yet.
        foreach (Candidate c in _pool)
        {
            if (_wanted.Contains(c.Key) && !_shown.ContainsKey(c.Key))
            {
                _shown[c.Key] = c;
                Deer += c.Kind == AnimalKind.Deer ? 1 : 0;
                Spawned.Add(new Spawn(c, Entry: frame.Contains(c.X, c.Y)));
            }
        }
    }

    private int Tier(Candidate c, Box frame)
    {
        bool shown = _shown.ContainsKey(c.Key);
        bool inFrame = frame.Contains(c.X, c.Y);
        return inFrame ? (shown ? 0 : 1) : (shown ? 2 : 3);
    }

    private static float DistanceSquared(Candidate c, float cx, float cy) => ((c.X - cx) * (c.X - cx)) + ((c.Y - cy) * (c.Y - cy));
}
