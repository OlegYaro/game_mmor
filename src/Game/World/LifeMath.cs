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
