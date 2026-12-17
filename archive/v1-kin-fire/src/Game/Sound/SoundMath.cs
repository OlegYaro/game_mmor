namespace Game.Sound;

/// <summary>
/// The arithmetic of the sound layer (ADR 0017), without Godot so the tests can check it: hearing by distance and zoom, the
/// weight of an ambience bed, the starting rules of a voice and the budget of work strikes. Presentation only.
/// </summary>
public static class SoundMath
{
    /// <summary>Level treated as silence, dB.</summary>
    public const float SilentDb = -80f;

    /// <summary>Half width and half height of a tile in world pixels (<c>Core.Geometry.IsoProjection</c>).</summary>
    public const float HalfTileWidth = 16f;

    /// <summary>Half height of a tile in world pixels.</summary>
    public const float HalfTileHeight = 8f;

    /// <summary>Distance in tiles of a world-pixel offset on the isometric map.</summary>
    public static float TileDistance(float dx, float dy)
    {
        float a = dx / HalfTileWidth;
        float b = dy / HalfTileHeight;
        return MathF.Sqrt(((a * a) + (b * b)) / 2);
    }

    /// <summary>
    /// The level of a world sound <paramref name="distanceTiles"/> from the screen centre, when half the screen spans
    /// <paramref name="viewHalfTiles"/> tiles at zoom step <paramref name="zoomIndex"/>: full inside
    /// <see cref="PoolSettings.FullFraction"/> of the hearing range, then falling smoothly to silence at its edge (null: not
    /// heard). The range follows the zoom (a close camera hears a smaller area), and <see cref="PoolSettings.ZoomGainsDb"/>
    /// makes close-ups louder and the overview quieter, as in Anno 1800.
    /// </summary>
    public static float? PointGainDb(float distanceTiles, float viewHalfTiles, PoolSettings pool, int zoomIndex)
    {
        float range = Math.Max(1f, viewHalfTiles * pool.HearScreens);
        if (distanceTiles >= range)
        {
            return null;
        }

        float full = range * pool.FullFraction;
        float linear = distanceTiles <= full ? 1f : 1f - ((distanceTiles - full) / Math.Max(0.001f, range - full));
        // Equal steps of distance sound like equal steps of loudness: square the fall.
        float gain = linear * linear;
        float db = gain <= 0.0001f ? SilentDb : 20f * MathF.Log10(gain);
        return db + ZoomGain(pool.ZoomGainsDb, zoomIndex);
    }

    /// <summary>The entry of a per-zoom list for <paramref name="zoomIndex"/> (clamped), 0 when the list is empty.</summary>
    public static float ZoomGain(IReadOnlyList<float> gains, int zoomIndex) =>
        gains.Count == 0 ? 0f : gains[Math.Clamp(zoomIndex, 0, gains.Count - 1)];

    /// <summary>
    /// The weight (0 to 1) of an ambience bed: its base plus its biomes' and water's shares of the view (or, for a bed with
    /// population steps, the residents in view), times its season and day or night factors.
    /// </summary>
    public static float LayerWeight(AmbienceLayer layer, IReadOnlyDictionary<string, float> biomeShares, float waterShare, int residents, int season, bool night)
    {
        float weight;
        if (layer.Population.Count > 0)
        {
            weight = PopulationWeight(layer.Population, residents);
        }
        else
        {
            weight = layer.Base + (layer.Water * waterShare);
            foreach (BiomeWeight biome in layer.Biomes)
            {
                weight += biome.Weight * (biomeShares.TryGetValue(biome.Biome, out float share) ? share : 0f);
            }
        }

        float seasonFactor = layer.Seasons.Count == 0 ? 1f : layer.Seasons[((season % layer.Seasons.Count) + layer.Seasons.Count) % layer.Seasons.Count];
        return Math.Clamp(weight * seasonFactor * (night ? layer.Night : layer.Day), 0f, 1f);
    }

    /// <summary>The target level of a bed of <paramref name="weight"/> at zoom step <paramref name="zoomIndex"/>, dB.</summary>
    public static float LayerTargetDb(AmbienceLayer layer, float weight, int zoomIndex) =>
        weight <= 0.001f ? SilentDb : layer.VolumeDb + (20f * MathF.Log10(weight)) + ZoomGain(layer.ZoomGainsDb, zoomIndex);

    /// <summary>The population weight at <paramref name="residents"/>: 0 below the first step, linear between steps, the last step's above.</summary>
    public static float PopulationWeight(IReadOnlyList<PopulationStep> steps, int residents)
    {
        if (steps.Count == 0 || residents < steps[0].Residents)
        {
            return 0f;
        }

        for (int i = 1; i < steps.Count; i++)
        {
            if (residents < steps[i].Residents)
            {
                PopulationStep a = steps[i - 1];
                PopulationStep b = steps[i];
                float t = (float)(residents - a.Residents) / (b.Residents - a.Residents);
                return a.Weight + ((b.Weight - a.Weight) * t);
            }
        }

        return steps[^1].Weight;
    }

    /// <summary>
    /// True when a sound may start now: its own cooldown (scaled, e.g. at high game speed) has passed since its last start and
    /// fewer than its <see cref="SoundDef.MaxVoices"/> copies play.
    /// </summary>
    public static bool CanStart(SoundDef sound, double now, double? lastStart, int playing, float cooldownScale = 1f) =>
        playing < sound.MaxVoices && (lastStart is not { } last || now - last >= sound.CooldownMs * cooldownScale / 1000.0);

    /// <summary>Moves <paramref name="current"/> towards <paramref name="target"/> by at most <paramref name="step"/>.</summary>
    public static float MoveToward(float current, float target, float step) =>
        Math.Abs(target - current) <= step ? target : current + (Math.Sign(target - current) * step);
}

/// <summary>
/// The budget of work strikes (ADR 0017): at most <see cref="SpeedLimit.MaxPerSecond"/> strikes start in any second, so ten
/// woodcutters at ×4 thin out instead of rattling like a machine gun.
/// </summary>
public sealed class StrikeBudget
{
    private readonly Queue<double> _starts = new();

    /// <summary>True when a strike may start at <paramref name="now"/> under <paramref name="limit"/> (and counts it).</summary>
    public bool TryTake(double now, SpeedLimit limit)
    {
        while (_starts.Count > 0 && now - _starts.Peek() >= 1.0)
        {
            _starts.Dequeue();
        }

        if (_starts.Count >= limit.MaxPerSecond)
        {
            return false;
        }

        _starts.Enqueue(now);
        return true;
    }
}
