using Core.Combat;

namespace Game.World;

/// <summary>
/// VIS-04: how hard a blow on a building shakes the camera (the trauma of <see cref="WorldCamera.AddTrauma"/>). A catapult's stone shakes
/// most, a ram's blow and a ballista's bolt a little; fighters' blows, arrows and the rest do not. The breach of a wall or a tower and a
/// broken gate shake through the cinema already (<c>cinema.json shake</c>), so a breaking blow adds nothing here. Godot-free for the tests.
/// </summary>
public static class HitShake
{
    /// <summary>Trauma of a catapult stone striking a building.</summary>
    public const float Stone = 0.3f;

    /// <summary>Trauma of a ram's blow on a gate.</summary>
    public const float Ram = 0.12f;

    /// <summary>Trauma of a ballista's bolt striking a building.</summary>
    public const float Bolt = 0.1f;

    /// <summary>Pixels beyond the screen's edge a blow still shakes the camera from.</summary>
    public const float ScreenMargin = 64f;

    /// <summary>The trauma of one blow of <paramref name="kind"/> on a building that took <paramref name="damage"/>; 0 for a harmless one.</summary>
    public static float Of(HitKind kind, int damage) => damage <= 0 ? 0f : kind switch
    {
        HitKind.Stone => Stone,
        HitKind.Ram => Ram,
        HitKind.Bolt => Bolt,
        _ => 0f,
    };

    /// <summary>
    /// The trauma of the blows one read brings: the strongest of them, not their sum, so a ram beating a gate every second does not pile
    /// up into the shake of a stone.
    /// </summary>
    public static float Strongest(float sofar, HitKind kind, int damage) => Math.Max(sofar, Of(kind, damage));
}
