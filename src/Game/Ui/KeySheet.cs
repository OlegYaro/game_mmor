using Game.Gameplay;

namespace Game.Ui;

/// <summary>One row of the key sheet: the key caps (several keys doing the same, «W» and «↑») and the action they do.</summary>
/// <param name="Keys">The labels of the key caps, in the order of the key table.</param>
/// <param name="Action">The action (snake_case, <c>data/ui/keys.json</c>); its words are <see cref="KeySheet.ActionPrefix"/> + action.</param>
public sealed record KeySheetRow(IReadOnlyList<string> Keys, string Action);

/// <summary>
/// Q13 (UX-05): the key sheet shown while F1 is held. Plain C# without Godot (the tests link it): from the key table
/// (<c>data/ui/keys.json</c>) it takes what every key of a context does right now — the selection's orders while fighters are selected,
/// the build keys while the build mode is on (<see cref="KeysFile.ActionOf"/>) — and merges the keys of one action into one row.
/// </summary>
public static class KeySheet
{
    /// <summary>The translation key prefix of the words of an action.</summary>
    public const string ActionPrefix = "ui.fx.keys.action.";

    /// <summary>The label of the space bar: the panel shows it in words (<c>ui.pause.space_key</c>).</summary>
    public const string SpaceLabel = "Space";

    /// <summary>The rows of the sheet for <paramref name="context"/> now, in the order of the bindings that win in the table.</summary>
    public static IReadOnlyList<KeySheetRow> Rows(KeysFile file, KeyContext context, bool selection, bool build)
    {
        ArgumentNullException.ThrowIfNull(file);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var won = new List<(int Index, string Key, string Action)>();
        for (int i = 0; i < file.Keys.Count; i++)
        {
            KeyBinding binding = file.Keys[i];
            if (binding.Context != context || !seen.Add(binding.Key) || file.ActionOf(context, binding.Key, selection, build) is not { } action)
            {
                continue;
            }

            // The row sits where the winning binding stands: the orders of a selection come first, as the file lists them.
            int index = i;
            for (int j = 0; j < file.Keys.Count; j++)
            {
                KeyBinding other = file.Keys[j];
                if (other.Context == context && other.Key == binding.Key && other.Action == action)
                {
                    index = j;
                    break;
                }
            }

            won.Add((index, binding.Key, action));
        }

        won.Sort((a, b) => a.Index.CompareTo(b.Index));
        var rows = new List<KeySheetRow>();
        var byAction = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((_, string key, string action) in won)
        {
            if (!byAction.TryGetValue(action, out List<string>? keys))
            {
                keys = [];
                byAction[action] = keys;
                rows.Add(new KeySheetRow(keys, action));
            }

            keys.Add(LabelOf(key));
        }

        return rows;
    }

    /// <summary>The label on the cap of a key of the table: «[» for <c>Bracketleft</c>, «1–9» for the digits, «↑» for <c>Up</c>.</summary>
    public static string LabelOf(string key) => key switch
    {
        KeysFile.DigitKey => "1–9",
        "Bracketleft" => "[",
        "Bracketright" => "]",
        "Equal" => "=",
        "Minus" => "-",
        "Quoteleft" => "`",
        "Escape" => "Esc",
        "Up" => "↑",
        "Down" => "↓",
        "Left" => "←",
        "Right" => "→",
        "Key0" => "0",
        _ => key,
    };
}
