using Game.Sim;
using Godot;

namespace Game.Gameplay;

/// <summary>
/// The key table of the game (<c>data/ui/keys.json</c>, iteration 2, Б22), read once. A missing or invalid file is an error in the log,
/// and the table is then empty: no key of the command contexts works, which a smoke test sees at once.
/// </summary>
public static class KeyTable
{
    private static KeysFile? _defaults;
    private static KeysFile? _shared;
    private static bool _listening;

    /// <summary>The table the game plays with: the file's keys with the player's own (Q20, <see cref="UserSettings.KeyOverrides"/>).</summary>
    public static KeysFile Shared
    {
        get
        {
            if (!_listening)
            {
                _listening = true;
                UserSettings.KeysChanged += () => _shared = null;
            }

            if (_shared is null)
            {
                _shared = KeyRebind.Apply(Defaults, UserSettings.KeyOverrides, out bool dropped);
                if (dropped)
                {
                    GD.PushWarning("Keys: the player's own keys bind a key twice; the keys of the file are used.");
                }
            }

            return _shared;
        }
    }

    /// <summary>Q20: the keys of <c>data/ui/keys.json</c> as the file has them (the tab «Управление» shows them as the defaults).</summary>
    public static KeysFile Defaults => _defaults ??= Load();

    /// <summary>The table's name of a key: <see cref="KeysFile.DigitKey"/> for 1–9, else the Godot name (<c>H</c>, <c>Escape</c>, <c>Tab</c>).</summary>
    public static string NameOf(Key key) => key is >= Key.Key1 and <= Key.Key9 ? KeysFile.DigitKey : key.ToString();

    private static KeysFile Load()
    {
        string path = $"{GodotContentSource.ResolveDataRoot()}/{KeysFile.Folder}/{KeysFile.FileName}";
        string text = Godot.FileAccess.GetFileAsString(path);
        try
        {
            if (text.Length > 0)
            {
                return KeysFile.Parse(text);
            }

            GD.PushError($"Keys: cannot read {path}; the command keys do not work.");
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            GD.PushError($"Keys: {path} is invalid ({e.Message}); the command keys do not work.");
        }

        return new KeysFile([]);
    }
}
