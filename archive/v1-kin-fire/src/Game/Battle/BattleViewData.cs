using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Battle;

// The battle mode's view (iteration 2, Б22, owner's decision 05.11.2026 OD-E01, 03_combat_design §17.5–§17.6, ADR 0038):
// data/ui/battle.json, schema data/schema/ui_battle.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this
// file to write the schema and the tests read the data through it. Presentation, not content: the camera, the intro and the pauses
// never change the simulation (the pause and the slow-down only change how many ticks the host runs a second), so the file is not in
// the content hash (like data/ui/camera.json, ADR 0019). The Core side of the theatre is data/balance/battle.json.

/// <summary>The file <c>data/ui/battle.json</c>.</summary>
/// <param name="MarginTiles">The camera may go this many tiles beyond the theatre's bounds.</param>
/// <param name="MinBoundsTiles">The camera's bounds in the battle mode are at least this many tiles on each side.</param>
/// <param name="IntroSeconds">Seconds of the intro card when the mode opens («Набег! Орки с севера»).</param>
/// <param name="EnterCameraSeconds">Seconds the camera glides to the theatre's centre on entry (and back to the city on exit).</param>
/// <param name="AutoPauseDeploy">True (a setting, on by default): the deployment opens paused.</param>
/// <param name="EventCamera">True (a setting, off by default): the camera flies to a battle event (gate fell, breach) by itself.</param>
/// <param name="SlowStart">True (a setting, on by default): the battle starts at <paramref name="SlowStartScale"/> until the first order.</param>
/// <param name="SlowStartScale">The world's speed while the slow start lasts (0.5: half the ticks a second; the simulation never sees it).</param>
/// <param name="DelegateMaxSpeed">The highest speed of a battle handed to the commander («Доверить командиру»); without it ×2 is the top.</param>
/// <param name="ResultAutoCloseSeconds">The result card goes back to the city by itself after this many seconds.</param>
/// <param name="FastFrameBudgetMicroseconds">Budget of one frame of the fast run of a delegated battle without drawing (like the travel's).</param>
/// <param name="AimGreenAbovePermille">Step 4, wave 4.16 (VIS-23): the hit chance of an engine's shot above which the aim circle is green.</param>
/// <param name="AimYellowAbovePermille">The hit chance above which (and not above the green one) the aim circle is yellow; at most this it is red.</param>
/// <param name="WallBarMaxZoom">The widest-to-closest zoom (screen pixels per world pixel) up to which the strength bar of the wall under the cursor is shown.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record BattleViewFile(
    [property: Range(0, 64)] int MarginTiles,
    [property: Range(8, 512)] int MinBoundsTiles,
    [property: Range(0.0, 5.0)] float IntroSeconds,
    [property: Range(0.0, 5.0)] float EnterCameraSeconds,
    bool AutoPauseDeploy,
    bool EventCamera,
    bool SlowStart,
    [property: Range(0.1, 1.0)] float SlowStartScale,
    [property: Range(1, 16)] int DelegateMaxSpeed,
    [property: Range(0.0, 120.0)] float ResultAutoCloseSeconds,
    [property: Range(1000, 100000)] int FastFrameBudgetMicroseconds,
    [property: Range(1, 1000)] int AimGreenAbovePermille,
    [property: Range(0, 999)] int AimYellowAbovePermille,
    [property: Range(0.1, 16.0)] float WallBarMaxZoom,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "battle.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_battle.schema.json";

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static BattleViewFile Parse(string json)
    {
        BattleViewFile file = AudioJson.Read<BattleViewFile>(json, FileName);
        AudioJson.Require(file.AimYellowAbovePermille < file.AimGreenAbovePermille, "battle view: the yellow aim threshold must be below the green one.");
        return file;
    }
}
