using System.Globalization;
using System.Text.RegularExpressions;

namespace Game.Gameplay;

/// <summary>Why a key cannot take a binding (<see cref="KeyRebind.WhyNot"/>).</summary>
public enum RebindRefusal
{
    /// <summary>It can.</summary>
    None = 0,

    /// <summary>The binding is handled by code that does not read the table (the hero, the camera, the windows): it stays as it is.</summary>
    Fixed = 1,

    /// <summary>The key is the game's own: the digits (squads), Esc (deselect and the menu), F1 (the key sheet), a modifier, or no key name.</summary>
    Reserved = 2,

    /// <summary>Another binding of the same context and condition has the key (<see cref="KeysFile.Duplicates"/>).</summary>
    Taken = 3,
}

/// <summary>
/// The tab «Управление» (third night list, Q20, UX-04): the player's own keys over <c>data/ui/keys.json</c>. The file stays as it
/// is; the player's choices are a map from a binding's id (<see cref="IdOf"/>: context, condition and default key) to its new key,
/// kept in the user's settings. Only the bindings the command contexts look up in the table at a key press can move
/// (<see cref="CanRebind"/>); the others are listed as the game's own. A choice that would bind one key twice in a context and
/// condition is refused (<see cref="KeysFile.Duplicates"/>), and a stored set of choices that does so is dropped as a whole.
/// Godot-free, so it is tested.
/// </summary>
public static partial class KeyRebind
{
    /// <summary>The handlers that look their keys up in the table at every press: their bindings can move.</summary>
    public static readonly IReadOnlySet<string> RebindableOwners = new HashSet<string>(StringComparer.Ordinal) { "CityCommandContext", "BattleCommandContext" };

    /// <summary>Keys no binding may take: the squads' digits, Esc, the key sheet's F1, the modifiers.</summary>
    public static readonly IReadOnlySet<string> ReservedKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        KeysFile.DigitKey, "Escape", "F1", "Shift", "Ctrl", "Alt", "Meta", "Capslock", "Unknown", "None",
    };

    /// <summary>The id of a binding of the file: «city.selection.H» (context, condition, default key; unique by the file's rule).</summary>
    public static string IdOf(KeyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return string.Create(CultureInfo.InvariantCulture, $"{Name(binding.Context)}.{Name(binding.When)}.{binding.Key}");
    }

    /// <summary>True when <paramref name="binding"/> can take another key (its handler reads the table; not the digits, not Esc).</summary>
    public static bool CanRebind(KeyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return RebindableOwners.Contains(binding.Owner) && !ReservedKeys.Contains(binding.Key);
    }

    /// <summary>True when <paramref name="key"/> is a key name a binding may take.</summary>
    public static bool IsFreeName(string key) => !string.IsNullOrEmpty(key) && KeyName().IsMatch(key) && !ReservedKeys.Contains(key);

    /// <summary>
    /// The table the game plays with: <paramref name="defaults"/> with the stored choices of <paramref name="overrides"/> applied.
    /// Choices for bindings that cannot move or with a key no binding may take are ignored; when the result binds a key twice,
    /// every choice is dropped and the defaults come back (<paramref name="dropped"/> true).
    /// </summary>
    public static KeysFile Apply(KeysFile defaults, IReadOnlyDictionary<string, string> overrides, out bool dropped)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(overrides);
        dropped = false;
        if (overrides.Count == 0)
        {
            return defaults;
        }

        KeysFile applied = Raw(defaults, overrides);
        if (applied.Duplicates().Count > 0)
        {
            dropped = true;
            return defaults;
        }

        return applied;
    }

    /// <summary>
    /// Why <paramref name="key"/> cannot take the binding <paramref name="id"/> of <paramref name="defaults"/> with the choices
    /// <paramref name="overrides"/> already made; <see cref="RebindRefusal.None"/> when it can. For <see cref="RebindRefusal.Taken"/>,
    /// <paramref name="holder"/> is the action that has the key now.
    /// </summary>
    public static RebindRefusal WhyNot(KeysFile defaults, IReadOnlyDictionary<string, string> overrides, string id, string key, out string? holder)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(overrides);
        holder = null;
        KeyBinding? target = defaults.Keys.FirstOrDefault(b => IdOf(b) == id);
        if (target is null || !CanRebind(target))
        {
            return RebindRefusal.Fixed;
        }

        if (!IsFreeName(key))
        {
            return RebindRefusal.Reserved;
        }

        KeysFile now = Raw(defaults, overrides);
        foreach ((KeyBinding original, KeyBinding current) in defaults.Keys.Zip(now.Keys))
        {
            if (IdOf(original) != id && current.Context == target.Context && current.When == target.When && current.Key == key)
            {
                holder = current.Action;
                return RebindRefusal.Taken;
            }
        }

        return RebindRefusal.None;
    }

    /// <summary>
    /// The choices after giving binding <paramref name="id"/> the key <paramref name="key"/>: a key equal to the default drops the
    /// choice (the stored set stays as small as the player's changes).
    /// </summary>
    public static Dictionary<string, string> With(KeysFile defaults, IReadOnlyDictionary<string, string> overrides, string id, string key)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(overrides);
        var next = new Dictionary<string, string>(overrides, StringComparer.Ordinal);
        KeyBinding? target = defaults.Keys.FirstOrDefault(b => IdOf(b) == id);
        if (target is not null && target.Key == key)
        {
            next.Remove(id);
        }
        else
        {
            next[id] = key;
        }

        return next;
    }

    // The defaults with every applicable choice, duplicates or not.
    private static KeysFile Raw(KeysFile defaults, IReadOnlyDictionary<string, string> overrides) =>
        defaults with
        {
            Keys = [.. defaults.Keys.Select(b => CanRebind(b) && overrides.TryGetValue(IdOf(b), out string? key) && IsFreeName(key) ? b with { Key = key } : b)],
        };

    private static string Name(KeyContext context) => context switch
    {
        KeyContext.Battle => "battle",
        KeyContext.Map => "map",
        _ => "city",
    };

    private static string Name(KeyWhen when) => when switch
    {
        KeyWhen.Selection => "selection",
        KeyWhen.Build => "build",
        _ => "always",
    };

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$")]
    private static partial Regex KeyName();
}
