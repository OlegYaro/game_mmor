using System.Text.Json;

namespace Game.Cinema;

/// <summary>
/// The names the player gave the regiments (concept rework step 4, wave 4.18, A3-28 [предложение]): a small companion file next to the saves
/// (<see cref="FileName"/>, keyed like the chronicle by the game's seed and map size), with no command and outside the simulation — it never enters a
/// save or a hash. A name is trimmed to <see cref="MaxLength"/> letters; an empty one gives the regiment back its title's name. Godot-free (tested).
/// </summary>
public sealed class RegimentNames
{
    /// <summary>Most letters of a name.</summary>
    public const int MaxLength = 32;

    private readonly SortedDictionary<int, string> _names = [];

    /// <summary>The file this game's names live in, or empty (a game that is not saved keeps them for the session).</summary>
    public string Path { get; private set; } = string.Empty;

    /// <summary>The companion file of a game: <c>regiments_&lt;seed&gt;_&lt;size&gt;.json</c>.</summary>
    public static string FileName(ulong seed, int mapSize) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"regiments_{seed}_{mapSize}.json");

    /// <summary>The names given, by the regiment's number.</summary>
    public IReadOnlyDictionary<int, string> All => _names;

    /// <summary>Raised after a name changed.</summary>
    public event Action? Changed;

    /// <summary>Opens the names of the file <paramref name="path"/> (none when it is missing or broken; empty: none and no file).</summary>
    public void Open(string path)
    {
        Path = path ?? string.Empty;
        _names.Clear();
        if (Path.Length == 0 || !File.Exists(Path))
        {
            return;
        }

        try
        {
            Load(File.ReadAllText(Path));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _names.Clear();
        }
    }

    /// <summary>Replaces the names with those of <paramref name="json"/> (an object of numbers to names); throws <see cref="JsonException"/> on a broken one.</summary>
    public void Load(string json)
    {
        Dictionary<string, string>? read = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        _names.Clear();
        foreach ((string key, string value) in read ?? [])
        {
            if (int.TryParse(key, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int id) && id > 0
                && Clean(value) is { Length: > 0 } name)
            {
                _names[id] = name;
            }
        }
    }

    /// <summary>The names as JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(_names.ToDictionary(p => p.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), p => p.Value));

    /// <summary>The name of regiment <paramref name="regiment"/>, or null when the player gave none.</summary>
    public string? NameOf(int regiment) => _names.TryGetValue(regiment, out string? name) ? name : null;

    /// <summary>Gives regiment <paramref name="regiment"/> the name <paramref name="name"/> (empty: takes it back) and writes the file.</summary>
    public void Rename(int regiment, string? name)
    {
        string clean = Clean(name);
        if (clean.Length == 0)
        {
            _names.Remove(regiment);
        }
        else
        {
            _names[regiment] = clean;
        }

        Write();
        Changed?.Invoke();
    }

    private static string Clean(string? name)
    {
        string trimmed = (name ?? string.Empty).Trim().ReplaceLineEndings(" ");
        return trimmed.Length > MaxLength ? trimmed[..MaxLength].TrimEnd() : trimmed;
    }

    private void Write()
    {
        if (Path.Length == 0)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The names stay for the session; the file is not the game's state.
        }
    }
}
