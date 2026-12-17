using System.Text.Json.Serialization;
using Game.Sound;

namespace Game.Ui;

// Which game id shows which icon of the icon atlas (iteration 2, wave 2): data/ui/icons.json, schema
// data/schema/ui_icons.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the
// schema and the tests read the data through it. Presentation, not content, so the file is not in the content hash (like
// data/ui/cinema.json, ADR 0019). A painter can redraw the PNG or point an id at another icon without touching code (ADR 0010).

/// <summary>The file <c>data/ui/icons.json</c>: for each kind of game id, the map from the id to an icon id of <c>IconAtlasLayout</c>.</summary>
/// <param name="Items">Item id (<c>data/items</c>) to icon.</param>
/// <param name="Groups">Top bar group (<c>uiGroup</c> of an item, <c>residents</c>) to icon.</param>
/// <param name="Professions">Profession id to icon.</param>
/// <param name="Jobs">Job name (<c>JobKinds.Names</c>, the work ones) to icon.</param>
/// <param name="BuildCategories">Tab of the build menu to icon.</param>
/// <param name="Windows">Window to icon.</param>
/// <param name="Orders">Order of the selection bar and of the army to icon.</param>
/// <param name="States">State of a resident or a building (lock, alert, tick, clock...) to icon.</param>
/// <param name="Relations">Relation of a faction (ally, neutral, hostile) to icon.</param>
/// <param name="Layers">Layer of the travel map to icon.</param>
/// <param name="Buildings">Building id (<c>data/buildings</c>) to its symbol.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record IconsFile(
    IReadOnlyDictionary<string, string> Items,
    IReadOnlyDictionary<string, string> Groups,
    IReadOnlyDictionary<string, string> Professions,
    IReadOnlyDictionary<string, string> Jobs,
    IReadOnlyDictionary<string, string> BuildCategories,
    IReadOnlyDictionary<string, string> Windows,
    IReadOnlyDictionary<string, string> Orders,
    IReadOnlyDictionary<string, string> States,
    IReadOnlyDictionary<string, string> Relations,
    IReadOnlyDictionary<string, string> Layers,
    IReadOnlyDictionary<string, string> Buildings,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "icons.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_icons.schema.json";

    /// <summary>Every section by name, for loops that treat them alike (tests, the atlas check).</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Sections =>
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["items"] = Items,
            ["groups"] = Groups,
            ["professions"] = Professions,
            ["jobs"] = Jobs,
            ["buildCategories"] = BuildCategories,
            ["windows"] = Windows,
            ["orders"] = Orders,
            ["states"] = States,
            ["relations"] = Relations,
            ["layers"] = Layers,
            ["buildings"] = Buildings,
        };

    /// <summary>Reads the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static IconsFile Parse(string json) => AudioJson.Read<IconsFile>(json, FileName);

    /// <summary>The icon id of <paramref name="id"/> in <paramref name="section"/>; null when the section has none.</summary>
    public static string? Lookup(IReadOnlyDictionary<string, string> section, string? id) =>
        id is not null && section.TryGetValue(id, out string? icon) ? icon : null;
}
