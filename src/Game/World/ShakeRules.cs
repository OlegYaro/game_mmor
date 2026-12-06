namespace Game.World;

/// <summary>The setting «Тряска и вспышки» (Q25, UX-30): everything, softened, or none.</summary>
public enum ShakeLevel
{
    /// <summary>The camera shakes, a blow holds the fighters a moment and flashes white, lightning lights the sky.</summary>
    Full = 0,

    /// <summary>All of it, but weaker: a smaller shake, a shorter hold, a dimmer lightning.</summary>
    Soft = 1,

    /// <summary>No shake, no hold, no white flash of a blow, no lightning flash.</summary>
    Off = 2,
}

/// <summary>
/// Q25 (UX-30, accessibility): how much of the shake and the flashes the player wants. One factor per kind, read where the effect is
/// made: the camera's trauma (every shake goes through <c>WorldCamera.AddTrauma</c>, the cinema's and the siege's alike), the hit-stop
/// and the white flash of a blow (<c>CombatLayer</c>) and the lightning (<c>WeatherFx</c>). Godot-free for the tests.
/// </summary>
public static class ShakeRules
{
    /// <summary>[на глаз] The share of the camera's trauma left at «мягко».</summary>
    public const float SoftTrauma = 0.4f;

    /// <summary>[на глаз] The share of the hit-stop and of the lightning's brightness left at «мягко».</summary>
    public const float SoftFlash = 0.5f;

    /// <summary>The setting's value in the settings file (0, 1, 2), or <see cref="ShakeLevel.Full"/> for anything else.</summary>
    public static ShakeLevel FromInt(int value) => value is >= 0 and <= 2 ? (ShakeLevel)value : ShakeLevel.Full;

    /// <summary>The factor of the camera's trauma.</summary>
    public static float Trauma(ShakeLevel level) => level switch
    {
        ShakeLevel.Soft => SoftTrauma,
        ShakeLevel.Off => 0f,
        _ => 1f,
    };

    /// <summary>The factor of the hit-stop (the moment a blow holds both fighters).</summary>
    public static float HitStop(ShakeLevel level) => level switch
    {
        ShakeLevel.Soft => SoftFlash,
        ShakeLevel.Off => 0f,
        _ => 1f,
    };

    /// <summary>True when a blow may flash the struck fighter white for a frame (off only at «нет»: one frame is a flicker).</summary>
    public static bool WhiteFlash(ShakeLevel level) => level != ShakeLevel.Off;

    /// <summary>The factor of the lightning's flash of the sky; 0 also leaves out the bolt.</summary>
    public static float Lightning(ShakeLevel level) => level switch
    {
        ShakeLevel.Soft => SoftFlash,
        ShakeLevel.Off => 0f,
        _ => 1f,
    };
}
