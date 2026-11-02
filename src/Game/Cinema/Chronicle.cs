using System.Text.Json;
using System.Text.Json.Serialization;

namespace Game.Cinema;

/// <summary>One line of the chronicle (ADR 0019).</summary>
/// <param name="Tick">Tick it happened.</param>
/// <param name="Year">Game year, from 0.</param>
/// <param name="Season">Season, 0 spring … 3 winter.</param>
/// <param name="DayOfSeason">Day of the season, from 0.</param>
/// <param name="Line">What happened (translated when shown, so a change of language reaches old entries too).</param>
/// <param name="Mark">The margin mark (a piece of the interface atlas), or empty.</param>
/// <param name="X">Tile column of the place, or -1.</param>
/// <param name="Y">Tile row of the place, or -1.</param>
public sealed record ChronicleEntry(long Tick, long Year, int Season, int DayOfSeason, TextLine Line, string Mark, int X, int Y)
{
    /// <summary>True when the entry has a place on the map.</summary>
    [JsonIgnore]
    public bool HasPlace => X >= 0 && Y >= 0;
}

/// <summary>
/// The chronicle of one game («Летопись», key H; ADR 0019): what the ruler's reign went through, with dates. Core does not save
/// its events, so the chronicle is a small companion file next to the saves (<see cref="FileName"/>), keyed by the game's seed
/// and map size. It is not simulation state: it never enters a save or a hash. After a load the entries later than the loaded
/// tick are dropped (<see cref="TrimAfter"/>), so a reloaded past is not remembered twice. Godot-free (tested).
/// </summary>
public sealed class Chronicle
{
    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    private readonly List<ChronicleEntry> _entries = [];

    /// <summary>Creates an empty chronicle that keeps at most <paramref name="limit"/> entries.</summary>
    public Chronicle(int limit) => Limit = Math.Max(1, limit);

    /// <summary>Most entries kept; the oldest go first.</summary>
    public int Limit { get; }

    /// <summary>The entries, oldest first.</summary>
    public IReadOnlyList<ChronicleEntry> Entries => _entries;

    /// <summary>Raised after an entry was added.</summary>
    public event Action<ChronicleEntry>? Added;

    /// <summary>The companion file of a game: <c>chronicle_&lt;seed&gt;_&lt;size&gt;.json</c>.</summary>
    public static string FileName(ulong seed, int mapSize) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"chronicle_{seed}_{mapSize}.json");

    /// <summary>Adds an entry at the end, dropping the oldest beyond <see cref="Limit"/>.</summary>
    public void Add(ChronicleEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entries.Add(entry);
        if (_entries.Count > Limit)
        {
            _entries.RemoveRange(0, _entries.Count - Limit);
        }

        Added?.Invoke(entry);
    }

    /// <summary>Drops every entry later than <paramref name="tick"/> (a loaded save is earlier than what was written after it).</summary>
    public void TrimAfter(long tick) => _entries.RemoveAll(e => e.Tick > tick);

    /// <summary>Removes every entry.</summary>
    public void Clear() => _entries.Clear();

    /// <summary>The entries as JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(_entries, _json);

    /// <summary>Replaces the entries with the ones in <paramref name="json"/>; throws <see cref="JsonException"/> on a broken file.</summary>
    public void Load(string json)
    {
        List<ChronicleEntry> read = JsonSerializer.Deserialize<List<ChronicleEntry>>(json, _json) ?? [];
        _entries.Clear();
        foreach (ChronicleEntry entry in read.Where(e => e?.Line is not null).OrderBy(e => e.Tick).TakeLast(Limit))
        {
            _entries.Add(entry);
        }
    }

    /// <summary>The names of the fallen in the chronicle, oldest first (the residents whose death is written down).</summary>
    public IEnumerable<string> Fallen() =>
        _entries.Where(e => e.Line.Key == "chronicle.resident_killed" && e.Line.Args.Count > 0).Select(e => e.Line.Args[0].Value);
}
