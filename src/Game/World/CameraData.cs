using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.World;

// The world camera's zoom (iteration 2, И8, ADR 0031): data/ui/camera.json, schema data/schema/ui_camera.schema.json
// (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the schema and the tests read the data
// through it. Presentation, not content: the camera never changes the simulation, so the file is not in the content hash
// (like data/ui/cinema.json, ADR 0019).

/// <summary>The file <c>data/ui/camera.json</c>.</summary>
/// <param name="Steps">The zoom steps, widest first: screen pixels per world pixel; the camera rests only on these.</param>
/// <param name="DefaultStep">The step a new camera starts on (one of <paramref name="Steps"/>).</param>
/// <param name="EaseSeconds">Seconds a change of step takes (eased in the logarithm of the zoom, so every step feels the same).</param>
/// <param name="WheelResetSeconds">A part step the wheel gathered (high-resolution wheels) is dropped after this pause.</param>
/// <param name="PinchSettleSeconds">A pinch counts as ended after this pause without gesture events; the zoom then glides to a step.</param>
/// <param name="PinchCommitShare">
/// A pinch that moved this share of the way (in the logarithm) from the step it began on towards the next one settles on that next
/// step; a smaller one goes back.
/// </param>
/// <param name="PanGesturePixels">Screen pixels a two-finger trackpad scroll moves the map per unit of the gesture's delta.</param>
/// <param name="PanZoomPerUnit">Logarithm of the zoom one unit of a zooming two-finger scroll (Ctrl or Cmd held, or the setting) changes it by.</param>
/// <param name="LodBelow">At this zoom and wider the world drops its small details (decor tufts, life, shadows of creatures).</param>
/// <param name="EdgeVoidShare">
/// Below zoom 1 the camera stops where the void beyond the map edge would take more than this share of the screen (at zoom 1 and
/// closer the centre only stays inside the map).
/// </param>
/// <param name="MapFadeSeconds">
/// Step 4, wave 4.9 (UX-28): seconds the window «Мир» takes to come up when the camera zooms out past its widest step (the world dissolves into
/// the paper); 0 for no fade.
/// </param>
/// <param name="TravelSpeed">
/// Step 4, wave 4.9 (A3-17): the speed (1, 2, 4 or 8) the time takes when the hero's travel sets out; the player may change it, and every
/// message of the town stops it (the fast time's brakes).
/// </param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CameraFile(
    [property: MinLength(1)] IReadOnlyList<float> Steps,
    [property: Range(0.05, 16.0)] float DefaultStep,
    [property: Range(0.05, 2.0)] float EaseSeconds,
    [property: Range(0.05, 2.0)] float WheelResetSeconds,
    [property: Range(0.05, 1.0)] float PinchSettleSeconds,
    [property: Range(0.0, 1.0)] float PinchCommitShare,
    [property: Range(1.0, 200.0)] float PanGesturePixels,
    [property: Range(0.001, 1.0)] float PanZoomPerUnit,
    [property: Range(0.0, 16.0)] float LodBelow,
    [property: Range(0.0, 0.5)] float EdgeVoidShare,
    [property: Range(0.0, 2.0)] float MapFadeSeconds,
    [property: Range(1, 8)] int TravelSpeed,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "camera.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_camera.schema.json";

    /// <summary>Index of <see cref="DefaultStep"/> in <see cref="Steps"/>.</summary>
    [JsonIgnore]
    public int DefaultIndex => CameraZoomMath.NearestStep(Steps, DefaultStep);

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static CameraFile Parse(string json)
    {
        CameraFile file = AudioJson.Read<CameraFile>(json, FileName);
        for (int i = 0; i < file.Steps.Count; i++)
        {
            AudioJson.Require(file.Steps[i] is >= 0.05f and <= 16f, $"camera: step {file.Steps[i]} is outside 0.05..16.");
            AudioJson.Require(i == 0 || file.Steps[i] > file.Steps[i - 1], "camera: the steps must rise, widest first.");
        }

        AudioJson.Require(file.Steps.Contains(file.DefaultStep), $"camera: the default step {file.DefaultStep} is not one of the steps.");
        AudioJson.Require(file.TravelSpeed is 1 or 2 or 4 or 8, $"camera: the travel speed {file.TravelSpeed} is not 1, 2, 4 or 8.");
        return file;
    }
}
