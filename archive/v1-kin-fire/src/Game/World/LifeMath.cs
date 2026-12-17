namespace Game.World;

/// <summary>
/// The arithmetic of the living world (ADR 0018), without Godot so the tests can drive it: every per-creature difference
/// (the phase and the tempo of an idle loop, the place inside its tile, the look variant) comes from a hash of the entity
/// index, never from a random generator, so two runs and the review shots look the same. View only: nothing here touches
/// the simulation.
/// </summary>
public static class LifeMath
{
    /// <summary>Slowest tempo of a creature's own loops (idle, work): 0.9 of the cell's frame time.</summary>
    public const double MinTempo = 0.9;

    /// <summary>Fastest tempo of a creature's own loops: 1.1.</summary>
    public const double MaxTempo = 1.1;

    /// <summary>Look variants of a resident or a townsperson (variant 0 is the drawn art, the others are recoloured by the creature shader).</summary>
    public const int Variants = 3;

    /// <summary>Above this many creatures on one tile they stand in a ring instead of at their own spots.</summary>
    public const int CrowdThreshold = 3;

    /// <summary>Radius in pixels of the ring a crowd on one tile stands in.</summary>
    public const float CrowdRadius = 6f;

    /// <summary>Seconds a resident waits before it bows to the hero again.</summary>
    public const double BowCooldownSeconds = 30.0;

    /// <summary>Tiles (Chebyshev) within which an idle resident bows to the walking hero.</summary>
    public const int BowRange = 2;

    /// <summary>Tiles (Chebyshev) from a campfire within which a resident waiting for work sits by it.</summary>
    public const int CampfireRange = 2;

    // The places a creature takes inside its tile: x and y in pixels, all inside the top face of the 32x16 diamond.
    private static readonly int[] _spotX = [-5, -2, 0, 2, 5];
    private static readonly int[] _spotY = [-2, 0, 2];

    /// <summary>A well-mixed 32-bit hash of an entity index and a salt (a different salt for each use).</summary>
    public static uint Hash(int index, uint salt)
    {
        uint h = ((uint)index * 0x9E3779B1u) ^ (salt * 0x85EBCA77u) ^ 0xC2B2AE3Du;
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return h;
    }

    /// <summary>The tempo of a creature's idle and work loops: <see cref="MinTempo"/> to <see cref="MaxTempo"/> in steps of 0.01.</summary>
    public static double Tempo(int index) => MinTempo + ((Hash(index, 1) % 21) / 100.0);

    /// <summary>Where in a loop of <paramref name="loopSeconds"/> a creature starts, so neighbours do not move in step (0 for a still loop).</summary>
    public static double Phase(int index, double loopSeconds) => loopSeconds <= 0 ? 0 : (Hash(index, 2) % 1000) / 1000.0 * loopSeconds;

    /// <summary>The creature's own spot inside its tile, in pixels from the tile centre (x −5..5, y −2..2).</summary>
    public static (int X, int Y) Spot(int index)
    {
        uint h = Hash(index, 3);
        return (_spotX[h % (uint)_spotX.Length], _spotY[(h / (uint)_spotX.Length) % (uint)_spotY.Length]);
    }

    /// <summary>
    /// The place of the <paramref name="rank"/>-th of <paramref name="count"/> creatures on one tile: its own <see cref="Spot"/>
    /// while they are few, a point of a ring of <see cref="CrowdRadius"/> (flattened 2:1 like the ground) when they crowd.
    /// </summary>
    public static (float X, float Y) Place(int index, int rank, int count)
    {
        if (count <= CrowdThreshold)
        {
            (int x, int y) = Spot(index);
            return (x, y);
        }

        double angle = 2 * Math.PI * rank / count;
        return ((float)(Math.Cos(angle) * CrowdRadius), (float)(Math.Sin(angle) * CrowdRadius / 2));
    }

    /// <summary>The look variant of a resident or a townsperson: 0 to <see cref="Variants"/> − 1.</summary>
    public static int Variant(int index) => (int)(Hash(index, 4) % Variants);

    /// <summary>True when an idle resident <paramref name="distance"/> tiles from the walking hero bows now (last bow at <paramref name="lastBow"/> seconds, never when negative).</summary>
    public static bool ShouldBow(double now, double lastBow, int distance) =>
        distance <= BowRange && (lastBow < 0 || now - lastBow >= BowCooldownSeconds);

    /// <summary>The larger of the two axis distances between two tiles.</summary>
    public static int Chebyshev(int ax, int ay, int bx, int by) => Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));

    /// <summary>
    /// Brightness of a flash at <paramref name="seconds"/> after a hit that lasts <paramref name="length"/> seconds: 1 at the
    /// hit, down to 0 at its end (0 outside).
    /// </summary>
    public static float Flash(double seconds, double length) => seconds < 0 || seconds >= length || length <= 0 ? 0f : (float)(1.0 - (seconds / length));

    /// <summary>
    /// The knock-back of a hit in pixels at <paramref name="seconds"/> after it (<paramref name="length"/> long): out to
    /// <paramref name="pixels"/> in the first third and back by the end.
    /// </summary>
    public static float Knock(double seconds, double length, float pixels)
    {
        if (seconds < 0 || seconds >= length || length <= 0)
        {
            return 0f;
        }

        double t = seconds / length;
        return (float)(pixels * (t < 1.0 / 3 ? t * 3 : (1 - t) * 1.5));
    }

    /// <summary>
    /// Opacity of a body <paramref name="seconds"/> after its fall ended: whole while it lies (<paramref name="lie"/> seconds),
    /// then fading out over <paramref name="fade"/> seconds.
    /// </summary>
    public static float BodyAlpha(double seconds, double lie, double fade) =>
        seconds <= lie ? 1f : fade <= 0 ? 0f : (float)Math.Clamp(1.0 - ((seconds - lie) / fade), 0.0, 1.0);

    /// <summary>Pixels a striker lunges towards its target on a blow (iteration 2, Б3, 03_combat_design §2.2).</summary>
    public const float LungePixels = 4f;

    /// <summary>Seconds of the lunge out to <see cref="LungePixels"/>.</summary>
    public const double LungeOutSeconds = 0.08;

    /// <summary>Seconds of the way back from the lunge.</summary>
    public const double LungeBackSeconds = 0.12;

    /// <summary>Pixels a light blow pushes the struck one back.</summary>
    public const float RecoilLightPixels = 3f;

    /// <summary>Pixels a heavy blow (at least <see cref="HeavyBlowPermille"/> of the maximum health) pushes the struck one back.</summary>
    public const float RecoilHeavyPixels = 6f;

    /// <summary>Share of the maximum health, in thousandths, from which a blow is heavy.</summary>
    public const int HeavyBlowPermille = 600;

    /// <summary>Seconds the recoil of a blow lasts, out and back.</summary>
    public const double RecoilSeconds = 0.18;

    /// <summary>Seconds of the white flash of a hit: one frame at 60 frames a second; the red tint follows it.</summary>
    public const double WhiteFlashSeconds = 1.0 / 60.0;

    /// <summary>Seconds the blow that kills holds the animation of the striker and the struck (a hit-stop of the two only).</summary>
    public const double HitStopSeconds = 0.06;

    /// <summary>Seconds an arrow that struck stays in its target.</summary>
    public const double StuckArrowSeconds = 2.0;

    /// <summary>Least height of an arrow's arc in pixels (a shot point-blank).</summary>
    public const float ArcBasePixels = 6f;

    /// <summary>Pixels the arc of an arrow rises by for every tile it flies.</summary>
    public const float ArcPixelsPerTile = 2f;

    /// <summary>Most height of an arrow's arc in pixels.</summary>
    public const float ArcMaxPixels = 28f;

    /// <summary>
    /// The lunge of a blow in pixels <paramref name="seconds"/> after it: out to <see cref="LungePixels"/> over
    /// <see cref="LungeOutSeconds"/>, back over <see cref="LungeBackSeconds"/>, 0 outside.
    /// </summary>
    public static float Lunge(double seconds)
    {
        if (seconds < 0 || seconds >= LungeOutSeconds + LungeBackSeconds)
        {
            return 0f;
        }

        return (float)(LungePixels * (seconds < LungeOutSeconds ? seconds / LungeOutSeconds : 1.0 - ((seconds - LungeOutSeconds) / LungeBackSeconds)));
    }

    /// <summary>
    /// How far a blow of <paramref name="damage"/> pushes back a creature of <paramref name="maxHp"/> health:
    /// <see cref="RecoilHeavyPixels"/> from <see cref="HeavyBlowPermille"/> of its health, <see cref="RecoilLightPixels"/> below, 0 for no damage.
    /// </summary>
    public static float RecoilPixels(int damage, int maxHp) =>
        damage <= 0 ? 0f : (long)damage * 1000 >= (long)Math.Max(1, maxHp) * HeavyBlowPermille ? RecoilHeavyPixels : RecoilLightPixels;

    /// <summary>
    /// True when a blow that dealt <paramref name="damage"/> of a roll between <paramref name="rollMin"/> and <paramref name="rollMax"/>
    /// was parried: it stayed in the lower quarter of the roll (03_combat_design §2.2: sparks and a clang instead of a thud).
    /// </summary>
    public static bool IsParry(int damage, int rollMin, int rollMax) =>
        4L * ((long)damage - rollMin) < Math.Max(0, rollMax - rollMin) || damage <= 0;

    /// <summary>The height in pixels of the arc of an arrow flying <paramref name="tiles"/> tiles: 6 + 2 per tile, at most 28.</summary>
    public static float ArcHeight(int tiles) => Math.Min(ArcMaxPixels, ArcBasePixels + (ArcPixelsPerTile * Math.Max(0, tiles)));

    /// <summary>The height of an arc of <paramref name="height"/> pixels at <paramref name="t"/> (0 to 1) of the flight: 4·H·t·(1−t).</summary>
    public static float ArcLift(double t, float height)
    {
        double s = Math.Clamp(t, 0.0, 1.0);
        return (float)(4.0 * height * s * (1.0 - s));
    }

    /// <summary>How fast the arc rises per whole flight at <paramref name="t"/> (the derivative of <see cref="ArcLift"/>): 4·H·(1−2t).</summary>
    public static float ArcSlope(double t, float height) => (float)(4.0 * height * (1.0 - (2.0 * Math.Clamp(t, 0.0, 1.0))));

    /// <summary>Standing creatures on one tile from which they stand in a ring (the ring also holds while this many less one stay).</summary>
    public const int RingOn = 4;

    /// <summary>Standing creatures on one tile at or below which a ring breaks up into own places again.</summary>
    public const int RingOff = 2;

    /// <summary>Places a creature standing on a tile can hold: eight points of the tile or of the ring.</summary>
    public const int HoldPoints = 8;

    // The eight places of a tile for a few standing creatures, apart from each other, all inside the top face of the diamond.
    private static readonly (int X, int Y)[] _holdSpots = [(-5, 0), (5, 0), (0, -2), (0, 2), (-3, -1), (3, -1), (-3, 1), (3, 1)];

    /// <summary>The <paramref name="point"/>-th of the <see cref="HoldPoints"/> places of a tile, in pixels from the tile centre.</summary>
    public static (float X, float Y) HoldSpot(int point) => _holdSpots[point];

    /// <summary>The <paramref name="point"/>-th of the <see cref="HoldPoints"/> points of the ring a crowd stands in (flattened 2:1 like the ground).</summary>
    public static (float X, float Y) RingPoint(int point)
    {
        double angle = 2 * Math.PI * point / HoldPoints;
        return ((float)(Math.Cos(angle) * CrowdRadius), (float)(Math.Sin(angle) * CrowdRadius / 2));
    }

    /// <summary>
    /// Gives the creatures standing on a tile their places so that nothing moves without a reason (ADR 0018). Only the creatures
    /// that stand and are shown take part (<see cref="Stand"/>); a walker keeps its own <see cref="Spot"/> and a passer-by changes
    /// nobody's place. A creature takes a free one of eight places when it comes to a halt and holds it until it leaves or the
    /// tile switches between own places and the ring (a ring from <see cref="RingOn"/> creatures, own places again at
    /// <see cref="RingOff"/>); a newcomer moves nobody else.
    /// </summary>
    public sealed class CrowdPlacer
    {
        private readonly List<(int Tile, int Key)> _standing = [];
        private HashSet<int> _rings = [];
        private HashSet<int> _nextRings = [];
        private Dictionary<int, (int Tile, bool Ring, int Point)> _held = [];
        private Dictionary<int, (int Tile, bool Ring, int Point)> _nextHeld = [];

        /// <summary>Starts a pass: nobody stands yet.</summary>
        public void Begin() => _standing.Clear();

        /// <summary>Registers a creature (<paramref name="key"/> is its entity index) standing and shown on <paramref name="tile"/>.</summary>
        public void Stand(int tile, int key) => _standing.Add((tile, key));

        /// <summary>Ends the pass: gives every registered creature its place.</summary>
        public void Resolve()
        {
            _nextHeld.Clear();
            _nextRings.Clear();
            _standing.Sort(static (a, b) => a.Tile != b.Tile ? a.Tile.CompareTo(b.Tile) : a.Key.CompareTo(b.Key));
            for (int start = 0; start < _standing.Count;)
            {
                int tile = _standing[start].Tile;
                int end = start;
                while (end < _standing.Count && _standing[end].Tile == tile)
                {
                    end++;
                }

                int count = end - start;
                bool ring = count >= RingOn || (_rings.Contains(tile) && count > RingOff);
                if (ring)
                {
                    _nextRings.Add(tile);
                }

                AssignTile(start, end, tile, ring);
                start = end;
            }

            (_held, _nextHeld) = (_nextHeld, _held);
            (_rings, _nextRings) = (_nextRings, _rings);
        }

        /// <summary>The place of a creature in pixels from its tile centre: its held place, else its own <see cref="Spot"/>.</summary>
        public (float X, float Y) PlaceOf(int key)
        {
            if (_held.TryGetValue(key, out (int Tile, bool Ring, int Point) h))
            {
                return h.Ring ? RingPoint(h.Point) : HoldSpot(h.Point);
            }

            (int x, int y) = Spot(key);
            return (x, y);
        }

        private void AssignTile(int start, int end, int tile, bool ring)
        {
            int taken = 0;
            for (int i = start; i < end; i++)
            {
                int key = _standing[i].Key;
                if (_held.TryGetValue(key, out (int Tile, bool Ring, int Point) h) && h.Tile == tile && h.Ring == ring && (taken & (1 << h.Point)) == 0)
                {
                    taken |= 1 << h.Point;
                    _nextHeld[key] = h;
                }
            }

            for (int i = start; i < end; i++)
            {
                int key = _standing[i].Key;
                if (_nextHeld.ContainsKey(key))
                {
                    continue;
                }

                int preferred = (int)(Hash(key, 5) % HoldPoints);
                int point = preferred;
                for (int step = 0; step < HoldPoints && (taken & (1 << point)) != 0; step++)
                {
                    point = (preferred + step + 1) % HoldPoints;
                }

                // More than eight on one tile share places; the free one is taken first.
                taken |= 1 << point;
                _nextHeld[key] = (tile, ring, point);
            }
        }
    }

    /// <summary>
    /// A small seeded generator for the decorative life (animals, dust), so its picture repeats from the same seed (xorshift32;
    /// the view must not use the simulation's streams and <c>System.Random</c> differs between .NET versions).
    /// </summary>
    public struct Dice
    {
        private uint _state;

        /// <summary>A generator started from <paramref name="seed"/> (0 is replaced by a fixed value).</summary>
        public Dice(uint seed) => _state = seed == 0 ? 0x6D2B79F5u : seed;

        /// <summary>The next 32 random bits.</summary>
        public uint Next()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state;
        }

        /// <summary>A value in [0, 1).</summary>
        public float Unit() => (Next() >> 8) / 16777216f;

        /// <summary>A value in [<paramref name="min"/>, <paramref name="max"/>).</summary>
        public float Range(float min, float max) => min + ((max - min) * Unit());

        /// <summary>An integer in [0, <paramref name="count"/>).</summary>
        public int Below(int count) => count <= 1 ? 0 : (int)(Next() % (uint)count);
    }
}
