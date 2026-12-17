namespace Game.World;

/// <summary>Q22 (VIS-19): the weather over the world, only as the picture shows it.</summary>
public enum WeatherKind
{
    /// <summary>No weather.</summary>
    Clear = 0,

    /// <summary>Rain.</summary>
    Rain = 1,

    /// <summary>A thunderstorm: heavy slanted rain, a darker sky and lightning.</summary>
    Storm = 2,

    /// <summary>A blizzard: snow driven sideways, the air whitened (winter only).</summary>
    Blizzard = 3,
}

/// <summary>The weather now: its kind and how strong it is (0 to 1, it rises and falls at the ends of a spell).</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Strength">0 to 1.</param>
public readonly record struct WeatherNow(WeatherKind Kind, float Strength)
{
    /// <summary>No weather.</summary>
    public static WeatherNow Clear => new(WeatherKind.Clear, 0f);
}

/// <summary>
/// Q22 (VIS-19): which weather a game day has and when, picked by a hash of the world's seed and the day: on a warm day rain or a
/// thunderstorm now and then, in winter a blizzard; one spell a day at most, a few hours long, rising and falling over
/// <see cref="RampHours"/>. Nothing is stored and nothing in Core knows it (no mechanics yet): the same world shows the same weather
/// on the same day, on every machine. Plain C# without Godot (the tests link it). Every number is [на глаз].
/// </summary>
public static class WeatherRules
{
    /// <summary>Warm days of 100 with rain.</summary>
    public const int RainPercent = 18;

    /// <summary>Warm days of 100 with a thunderstorm.</summary>
    public const int StormPercent = 7;

    /// <summary>Winter days of 100 with a blizzard.</summary>
    public const int BlizzardPercent = 22;

    /// <summary>Earliest hour a spell starts (hour 0 is dawn).</summary>
    public const int StartMin = 1;

    /// <summary>Latest hour a spell starts.</summary>
    public const int StartMax = 15;

    /// <summary>Shortest spell, in hours.</summary>
    public const int LengthMin = 3;

    /// <summary>Longest spell, in hours.</summary>
    public const int LengthMax = 8;

    /// <summary>Hours a spell takes to rise to full strength and to fall away.</summary>
    public const float RampHours = 1f;

    /// <summary>Hours in a game day.</summary>
    public const int HoursPerDay = 24;

    /// <summary>The kind of weather of <paramref name="day"/> in the world of <paramref name="seed"/>.</summary>
    public static WeatherKind KindOf(ulong seed, long day, bool winter)
    {
        uint roll = Hash(seed, day, 1) % 100;
        if (winter)
        {
            return roll < BlizzardPercent ? WeatherKind.Blizzard : WeatherKind.Clear;
        }

        return roll < StormPercent ? WeatherKind.Storm : roll < StormPercent + RainPercent ? WeatherKind.Rain : WeatherKind.Clear;
    }

    /// <summary>The hour the spell of <paramref name="day"/> starts and its length in hours (it ends at the end of the day at the latest).</summary>
    public static (int Start, int Length) SpellOf(ulong seed, long day)
    {
        uint h = Hash(seed, day, 2);
        int start = StartMin + (int)(h % (uint)(StartMax - StartMin + 1));
        int length = LengthMin + (int)((h >> 8) % (uint)(LengthMax - LengthMin + 1));
        return (start, Math.Min(length, HoursPerDay - start));
    }

    /// <summary>The weather at <paramref name="hour"/> (fractional) of <paramref name="day"/>.</summary>
    public static WeatherNow At(ulong seed, long day, float hour, bool winter)
    {
        WeatherKind kind = KindOf(seed, day, winter);
        if (kind == WeatherKind.Clear)
        {
            return WeatherNow.Clear;
        }

        (int start, int length) = SpellOf(seed, day);
        float into = hour - start;
        float left = start + length - hour;
        if (into <= 0f || left <= 0f)
        {
            return WeatherNow.Clear;
        }

        return new WeatherNow(kind, Math.Clamp(Math.Min(into, left) / RampHours, 0f, 1f));
    }

    // A small integer hash of the seed, the day and a salt, the same on every machine.
    private static uint Hash(ulong seed, long day, uint salt)
    {
        unchecked
        {
            ulong h = seed ^ ((ulong)day * 0x9E3779B97F4A7C15UL) ^ ((ulong)salt * 0xC2B2AE3D27D4EB4FUL);
            h ^= h >> 33;
            h *= 0xFF51AFD7ED558CCDUL;
            h ^= h >> 33;
            h *= 0xC4CEB9FE1A85EC53UL;
            h ^= h >> 33;
            return (uint)h;
        }
    }
}
