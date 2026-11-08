using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Ui.Hints;

// The newcomer's hints of the first raid (iteration 2, В16, 04_ui_design.md, 06_plan.md §2.5): data/ui/hints.json, schema
// data/schema/ui_hints.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the schema and
// the tests read the data through it. Presentation, not content, so the file is not in the content hash (like data/ui/news.json).

/// <summary>The phase of the battle mode a hint belongs to.</summary>
public enum HintPhase
{
    /// <summary>The intro: who comes and from where.</summary>
    Threat = 0,

    /// <summary>The deployment: where to put the squads.</summary>
    Deploy = 1,

    /// <summary>The fight itself: orders and the commander.</summary>
    Battle = 2,

    /// <summary>The result card.</summary>
    Result = 3,
}

/// <summary>The file <c>data/ui/hints.json</c>.</summary>
/// <param name="Seconds">How long a hint stays before it fades by itself.</param>
/// <param name="Hints">The hints, in the order they are shown; at most one is picked for a phase at a time.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record HintsFile(
    [property: Range(3, 60)] int Seconds,
    IReadOnlyList<HintEntry> Hints,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "hints.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_hints.schema.json";

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static HintsFile Parse(string json)
    {
        HintsFile file = AudioJson.Read<HintsFile>(json, FileName);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (HintEntry hint in file.Hints)
        {
            if (!ids.Add(hint.Id))
            {
                throw new InvalidDataException($"{FileName}: the hint id '{hint.Id}' is used twice.");
            }
        }

        return file;
    }
}

/// <summary>One hint.</summary>
/// <param name="Id">Stable id kept in the player's file once the hint was shown.</param>
/// <param name="Phase">The phase of the battle mode where it appears.</param>
/// <param name="Key">The translation key of the text (up to 60 characters shown in the line, the rest in the tooltip).</param>
/// <param name="Last">True for the hint that ends the introduction: once it was shown, no hint appears again.</param>
public sealed record HintEntry(
    [property: RegularExpression("^[a-z][a-z0-9_]*$")] string Id,
    HintPhase Phase,
    [property: RegularExpression("^[a-z][a-z0-9_.]*$")] string Key,
    bool Last = false);

/// <summary>What the player has already seen: the ids of shown hints and the switch «подсказки» (on by default).</summary>
/// <param name="Enabled">False when the player turned the hints off.</param>
/// <param name="Shown">The ids of the hints shown so far.</param>
public sealed record HintState(bool Enabled, IReadOnlySet<string> Shown)
{
    /// <summary>A new player: hints on, nothing shown.</summary>
    public static HintState Fresh { get; } = new(true, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>The state after <paramref name="id"/> was shown.</summary>
    public HintState With(string id) => this with { Shown = new HashSet<string>(Shown, StringComparer.Ordinal) { id } };
}

/// <summary>Chooses the hint to show; a pure function of the data, the phase and what was shown.</summary>
public static class HintPicker
{
    /// <summary>
    /// The first hint of <paramref name="phase"/> not shown yet, or null: the hints are off, the introduction is over (the «Last» hint
    /// was shown, so the second raid stays quiet), or the phase has nothing left.
    /// </summary>
    public static HintEntry? Pick(HintsFile file, HintPhase phase, HintState state)
    {
        if (!state.Enabled)
        {
            return null;
        }

        foreach (HintEntry hint in file.Hints)
        {
            if (hint.Last && state.Shown.Contains(hint.Id))
            {
                return null;
            }
        }

        foreach (HintEntry hint in file.Hints)
        {
            if (hint.Phase == phase && !state.Shown.Contains(hint.Id))
            {
                return hint;
            }
        }

        return null;
    }
}
