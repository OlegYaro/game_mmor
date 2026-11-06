using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Core.Buildings;
using Core.Content;
using Game.Sound;

namespace Game.Ui;

// The layout of the build menu (iteration 2, В4, docs/iteration2/04_ui_design.md B1): data/ui/build_menu.json, schema
// data/schema/ui_build_menu.schema.json (tools/schemagen.sh). Plain C# without Godot: SchemaGen compiles this file to write the
// schema and the tests read the data through it. Presentation, not content: the file groups buildings by what they are built
// for and never changes the simulation, so it is not in the content hash (the `category` of buildings.json stays as it is:
// Construction.CenterCategory relies on it). The texts are in locale/strings.csv: ui.build.tab.<id>.

/// <summary>One tab of the build menu.</summary>
/// <param name="Id">Id of the tab (also the key <c>ui.build.tab.&lt;id&gt;</c> and the key of <c>buildCategories</c> in icons.json).</param>
/// <param name="Icon">Icon id of the icon atlas shown on the tab.</param>
/// <param name="Buildings">The buildings of the tab in the order they are shown (inside a state group).</param>
public sealed record BuildTabDef(
    [property: RegularExpression(AudioJson.IdPattern)] string Id,
    [property: RegularExpression(AudioJson.IdPattern)] string Icon,
    [property: MinLength(1)] [property: ItemPattern(AudioJson.IdPattern)] IReadOnlyList<string> Buildings);

/// <summary>The file <c>data/ui/build_menu.json</c>.</summary>
/// <param name="CenterTab">The tab the menu opens on while the settlement has no center (the campfire is on it).</param>
/// <param name="Tabs">The tabs in order; keys 1 to 9 choose them.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record BuildMenuFile(
    [property: RegularExpression(AudioJson.IdPattern)] string CenterTab,
    [property: MinLength(1)] IReadOnlyList<BuildTabDef> Tabs,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    /// <summary>Folder of the file under <c>data/</c>: not content.</summary>
    public const string Folder = "ui";

    /// <summary>File name under <c>data/ui/</c>.</summary>
    public const string FileName = "build_menu.json";

    /// <summary>File name of the schema under <c>data/schema/</c>.</summary>
    public const string SchemaFileName = "ui_build_menu.schema.json";

    /// <summary>Most tabs: keys 1 to 9.</summary>
    public const int MaxTabs = 9;

    /// <summary>The id of the tab that lists <paramref name="buildingId"/>, or null when none does.</summary>
    public string? TabOf(string buildingId) => Tabs.FirstOrDefault(t => t.Buildings.Contains(buildingId, StringComparer.Ordinal))?.Id;

    /// <summary>Reads and checks the file; throws <see cref="InvalidDataException"/> or a JSON exception when it is invalid.</summary>
    public static BuildMenuFile Parse(string json)
    {
        BuildMenuFile file = AudioJson.Read<BuildMenuFile>(json, FileName);
        AudioJson.Require(file.Tabs.Count <= MaxTabs, $"build menu: more than {MaxTabs} tabs.");
        AudioJson.Require(file.Tabs.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() == file.Tabs.Count, "build menu: a tab is listed twice.");
        AudioJson.Require(file.Tabs.Any(t => t.Id == file.CenterTab), $"build menu: the center tab '{file.CenterTab}' is no tab.");
        string[] listed = [.. file.Tabs.SelectMany(t => t.Buildings)];
        AudioJson.Require(listed.Distinct(StringComparer.Ordinal).Count() == listed.Length, "build menu: a building is listed on two tabs or twice.");
        return file;
    }
}

/// <summary>The Godot-free rules of the build menu: which town hall level opens an era, and the order of the cards.</summary>
public static class BuildMenuRules
{
    /// <summary>Group of a card that can be built now.</summary>
    public const int Open = 0;

    /// <summary>Group of a card that is open but the stores hold too little.</summary>
    public const int ShortOfMaterials = 1;

    /// <summary>Group of a card that is not open yet (under «Откроется позже»).</summary>
    public const int Locked = 2;

    /// <summary>
    /// The level of the settlement center that opens era <paramref name="eraId"/>: the first level of the center with the most
    /// levels (the town hall) whose era is at least that one, counted from 1 («Нужна ратуша ур. 2»). Without such a level the
    /// order of the era less the camp.
    /// </summary>
    public static int HallLevelFor(ContentCatalog content, string eraId)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!content.TryGet(eraId, out EraDef wanted))
        {
            return 1;
        }

        BuildingDef? hall = null;
        foreach (BuildingDef def in content.Buildings)
        {
            if (Construction.IsCenter(def) && (hall is null || def.Levels.Count > hall.Levels.Count))
            {
                hall = def;
            }
        }

        if (hall is not null)
        {
            for (int i = 0; i < hall.Levels.Count; i++)
            {
                if (hall.Levels[i].Era is { } id && content.TryGet(id, out EraDef era) && era.Order >= wanted.Order)
                {
                    return i + 1;
                }
            }
        }

        return Math.Max(1, wanted.Order - 1);
    }

    /// <summary>The group of a card: open, short of materials, or locked.</summary>
    public static int GroupOf(bool locked, bool shortOfMaterials) => locked ? Locked : shortOfMaterials ? ShortOfMaterials : Open;

    /// <summary>
    /// The cards in the order they are shown: «можно», then «не хватает ресурсов», then the locked ones; inside a group the
    /// order of <paramref name="ids"/> (the file's order) stays.
    /// </summary>
    public static IReadOnlyList<string> Arrange(IReadOnlyList<string> ids, Func<string, int> groupOf)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(groupOf);
        return [.. ids.Select((id, index) => (id, index, group: groupOf(id))).OrderBy(c => c.group).ThenBy(c => c.index).Select(c => c.id)];
    }
}
