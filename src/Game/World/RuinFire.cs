namespace Game.World;

/// <summary>What the rubble of a burnt hut shows (VIS-06): flames with thick smoke, then a thin smoke, then nothing but the rubble.</summary>
public enum RuinStage
{
    /// <summary>Just burnt down: the fire burns and smokes thickly.</summary>
    Burning = 0,

    /// <summary>The fire is out; the rubble smoulders with a thin smoke.</summary>
    Smouldering = 1,

    /// <summary>Cold rubble.</summary>
    Cold = 2,
}

/// <summary>
/// VIS-06: how long a hut of a camp the player burnt down burns and smoulders, in game hours from its <c>HutBurned</c> event. Counted in the
/// simulation's ticks, so the fire waits with the pause and runs with the speed. Godot-free for the tests.
/// </summary>
public static class RuinFire
{
    /// <summary>Game hours the fire burns.</summary>
    public const int BurnHours = 4;

    /// <summary>Game hours the rubble smoulders after the fire.</summary>
    public const int SmoulderHours = 24;

    /// <summary>The stage of rubble burnt at <paramref name="burntTick"/> at <paramref name="now"/>, with <paramref name="ticksPerDay"/> ticks a day.</summary>
    public static RuinStage StageAt(long burntTick, long now, int ticksPerDay)
    {
        long hour = Math.Max(1, ticksPerDay / 24);
        long age = Math.Max(0, now - burntTick);
        return age < BurnHours * hour ? RuinStage.Burning
            : age < (BurnHours + SmoulderHours) * hour ? RuinStage.Smouldering
            : RuinStage.Cold;
    }
}
