using Core.Raids;

namespace Game.Cinema;

/// <summary>The frames of the clues scene.</summary>
public enum ClueFrame
{
    /// <summary>The footprints at the gate: «Они ушли на северо-восток».</summary>
    Gate = 0,

    /// <summary>The dropped shield of the clan.</summary>
    Shield = 1,

    /// <summary>The crows flying off the way the raid went.</summary>
    Crows = 2,
}

/// <summary>One shot of the clues scene: the camera starts gliding at <see cref="At"/> and stays <see cref="Stay"/> seconds when it is there.</summary>
public readonly record struct ClueShot(ClueFrame Frame, float At, float Glide, float Stay);

/// <summary>
/// Step 3b wave 3б.17 (VIS-27): the clues scene of a raid that went away along the town trail Core kept, as a plain timeline for the director — gate,
/// the dropped shield (only when one lies there), the crows — and where the third frame looks. Godot-free (tested); the lengths come from
/// <c>cinema.json scenes</c>, and the whole scene stays under <see cref="CinemaScenes.ClueSeconds"/>.
/// </summary>
public static class ClueSceneRules
{
    /// <summary>The shots of the scene: the frame of the shield is left out when no shield lies there.</summary>
    public static IReadOnlyList<ClueShot> Shots(CinemaScenes scenes, bool shield)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        var shots = new List<ClueShot>(3);
        float at = 0f;
        foreach ((ClueFrame frame, float stay) in new[] { (ClueFrame.Gate, scenes.ClueGateSeconds), (ClueFrame.Shield, scenes.ClueShieldSeconds), (ClueFrame.Crows, scenes.ClueCrowsSeconds) })
        {
            if (frame == ClueFrame.Shield && !shield)
            {
                continue;
            }

            shots.Add(new ClueShot(frame, at, scenes.ClueGlideSeconds, stay));
            at += scenes.ClueGlideSeconds + stay;
        }

        return shots;
    }

    /// <summary>The seconds from the start to the moment the camera starts back (the end of the last shot).</summary>
    public static float EndOfShots(IReadOnlyList<ClueShot> shots) => shots.Count == 0 ? 0f : shots[^1].At + shots[^1].Glide + shots[^1].Stay;

    /// <summary>The compass side the trail leads to from the gate (a unit vector in tile units, y down: south is positive y).</summary>
    public static CompassDirection Heading(in RaidClueSite site) => RaidParty.DirectionOf((long)MathF.Round(site.DirX * 1000f), (long)MathF.Round(site.DirY * 1000f));

    /// <summary>The place the crows are followed to: <paramref name="tiles"/> tiles along the trail from the gate (tile units).</summary>
    public static (float X, float Y) FlightPoint(in RaidClueSite site, int tiles) => (site.GateX + (site.DirX * tiles), site.GateY + (site.DirY * tiles));
}
