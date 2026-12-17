using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Gameplay;

// The key table by input context (iteration 2, Б22, 04_ui_design §B13 and «Горячие клавиши», 03_combat_design §17.6, 06_plan К3):
// data/ui/keys.json, schema data/schema/ui_keys.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to
// write the schema and the tests read the data through it. Presentation, not content: keys never change the simulation, so the file is
// not in the content hash (like data/ui/camera.json).

/// <summary>The input context a key belongs to: one key may mean different things in different contexts, never twice in one.</summary>
public enum KeyContext
{
    /// <summary>The city (the hero mode, peace and the alarm alike).</summary>
    City = 0,

    /// <summary>The battle mode (<c>InputMode.Battle</c>): the keys of the city are free.</summary>
    Battle = 1,

    /// <summary>The world map is open.</summary>
    Map = 2,
}

/// <summary>When a binding applies within its context.</summary>
public enum KeyWhen
{
    /// <summary>Always (when no narrower binding of the same key applies).</summary>
    Always = 0,

    /// <summary>Only while fighters are selected; it takes the key before an <see cref="Always"/> binding (06_plan К3).</summary>
    Selection = 1,

    /// <summary>Only while the build mode is on.</summary>
    Build = 2,
}

/// <summary>One key of the table.</summary>
/// <param name="Context">The context it belongs to.</param>
/// <param name="Key">The Godot key name (<c>H</c>, <c>Escape</c>, <c>Tab</c>, <c>Bracketleft</c>), or <c>Digit</c> for the digits 1–9.</param>
/// <param name="When">When it applies.</param>
/// <param name="Action">What it does (snake_case); the handler named by <paramref name="Owner"/> knows the action.</param>
/// <param name="Owner">The class that handles the key (for the reader; the command contexts look their keys up here).</param>
public sealed record KeyBinding(
    KeyContext Context,
    [property: RegularExpression("^[A-Z][A-Za-z0-9]*$")] string Key,
    KeyWhen When,
    [property: RegularExpression(AudioJson.IdPattern)] string Action,
    [property: RegularExpression("^[A-Z][A-Za-z]*$")] string Owner);

/// <summary>The file <c>data/ui/keys.json</c>.</summary>
/// <param name="Keys">Every key of the game by context.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record KeysFile(
    [property: MinLength(1)] IReadOnlyList<KeyBinding> Keys,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "keys.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_keys.schema.json";

    /// <summary>The key name that stands for the digits 1–9 (squads).</summary>
    public const string DigitKey = "Digit";

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid or a key is bound twice.</summary>
    public static KeysFile Parse(string json)
    {
        KeysFile file = AudioJson.Read<KeysFile>(json, FileName);
        IReadOnlyList<string> twice = file.Duplicates();
        AudioJson.Require(twice.Count == 0, "keys: bound twice in one context: " + string.Join(", ", twice));
        return file;
    }

    /// <summary>
    /// The keys bound twice within one context and condition («battle H selection»), in file order; empty for a sound table. One key in
    /// two contexts is the point of the contexts (04_ui_design «Горячие клавиши»), and a <see cref="KeyWhen.Selection"/> binding over an
    /// <see cref="KeyWhen.Always"/> one of the same key is the rule of К3 (orders only with a selection).
    /// </summary>
    public IReadOnlyList<string> Duplicates()
    {
        var seen = new HashSet<(KeyContext, string, KeyWhen)>();
        var twice = new List<string>();
        foreach (KeyBinding binding in Keys)
        {
            if (!seen.Add((binding.Context, binding.Key, binding.When)))
            {
                twice.Add($"{binding.Context} {binding.Key} {binding.When}");
            }
        }

        return twice;
    }

    /// <summary>
    /// What <paramref name="key"/> does in <paramref name="context"/> now: the <see cref="KeyWhen.Selection"/> binding while
    /// <paramref name="selection"/>, the <see cref="KeyWhen.Build"/> one while <paramref name="build"/>, else the
    /// <see cref="KeyWhen.Always"/> one; null when the key means nothing there.
    /// </summary>
    public string? ActionOf(KeyContext context, string key, bool selection, bool build = false)
    {
        string? always = null;
        foreach (KeyBinding binding in Keys)
        {
            if (binding.Context != context || binding.Key != key)
            {
                continue;
            }

            if ((binding.When == KeyWhen.Selection && selection) || (binding.When == KeyWhen.Build && build))
            {
                return binding.Action;
            }

            if (binding.When == KeyWhen.Always)
            {
                always = binding.Action;
            }
        }

        return always;
    }

    /// <summary>The actions bound in <paramref name="context"/>, whatever the condition.</summary>
    public IReadOnlySet<string> ActionsOf(KeyContext context) =>
        Keys.Where(k => k.Context == context).Select(k => k.Action).ToHashSet(StringComparer.Ordinal);
}
