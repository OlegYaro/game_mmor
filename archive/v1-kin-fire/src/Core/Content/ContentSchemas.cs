using System.Text.Json.Serialization.Metadata;

namespace Core.Content;

/// <summary>One content category: a data folder (optionally one file in it), its file type and the schema file generated for it.</summary>
/// <param name="Folder">Folder under <c>data/</c>.</param>
/// <param name="SchemaFileName">File name under <c>data/schema/</c>.</param>
/// <param name="TypeInfo">Source-generated metadata of the file envelope.</param>
/// <param name="FileName">
/// When set, the category covers only this file name in <paramref name="Folder"/> (e.g. <c>balance/fog.json</c>);
/// otherwise it covers every other <c>.json</c> file of the folder.
/// </param>
public sealed record ContentCategory(string Folder, string SchemaFileName, JsonTypeInfo TypeInfo, string? FileName = null);

/// <summary>Registry of content categories shared by the loader, SchemaGen and tests.</summary>
public static class ContentCategories
{
    /// <summary>
    /// Folders under <c>data/</c> that hold data files which are not content definitions (the art atlas table, ADR 0010).
    /// The loader skips them (they still count toward the content hash); each has its own schema next to the data.
    /// </summary>
    public static IReadOnlyList<string> NonDefinitionFolders { get; } = ["art"];

    /// <summary>All categories, ordered by folder (a file-specific category before the folder's general one).</summary>
    public static IReadOnlyList<ContentCategory> All { get; } =
    [
        new("balance", "fog.schema.json", ContentJsonContext.Default.FogBalanceFile, "fog.json"),
        new("balance", "saves.schema.json", ContentJsonContext.Default.SaveBalanceFile, "saves.json"),
        new("balance", "hero.schema.json", ContentJsonContext.Default.HeroBalanceFile, "hero.json"),
        new("balance", "construction.schema.json", ContentJsonContext.Default.ConstructionBalanceFile, "construction.json"),
        new("balance", "relations.schema.json", ContentJsonContext.Default.RelationModifierFile, "relations.json"),
        new("balance", "economy.schema.json", ContentJsonContext.Default.EconomyBalanceFile, "economy.json"),
        new("balance", "roads.schema.json", ContentJsonContext.Default.RoadsBalanceFile, "roads.json"),
        new("balance", "regrowth.schema.json", ContentJsonContext.Default.RegrowthBalanceFile, "regrowth.json"),
        new("balance", "loot.schema.json", ContentJsonContext.Default.LootBalanceFile, "loot.json"),
        new("balance", "combat.schema.json", ContentJsonContext.Default.CombatBalanceFile, "combat.json"),
        new("balance", "factions.schema.json", ContentJsonContext.Default.FactionBalanceFile, "factions.json"),
        new("balance", "raids.schema.json", ContentJsonContext.Default.RaidBalanceFile, "raids.json"),
        new("balance", "siege.schema.json", ContentJsonContext.Default.SiegeBalanceFile, "siege.json"),
        new("balance", "trade.schema.json", ContentJsonContext.Default.TradeBalanceFile, "trade.json"),
        new("balance", "travel.schema.json", ContentJsonContext.Default.TravelBalanceFile, "travel.json"),
        new("balance", "labor.schema.json", ContentJsonContext.Default.LaborBalanceFile, "labor.json"),
        new("balance", "campaign.schema.json", ContentJsonContext.Default.CampaignBalanceFile, "campaign.json"),
        new("balance", "chief.schema.json", ContentJsonContext.Default.ChiefBalanceFile, "chief.json"),
        new("balance", "captives.schema.json", ContentJsonContext.Default.CaptivesBalanceFile, "captives.json"),
        new("balance", "assault.schema.json", ContentJsonContext.Default.AssaultBalanceFile, "assault.json"),
        new("balance", "battle.schema.json", ContentJsonContext.Default.BattleBalanceFile, "battle.json"),
        new("balance", "prosperity.schema.json", ContentJsonContext.Default.ProsperityBalanceFile, "prosperity.json"), // step 3a (A1-09)
        new("balance", "city_requests.schema.json", ContentJsonContext.Default.CityRequestsBalanceFile, "city_requests.json"), // step 3a (A1-10)
        new("balance", "steward.schema.json", ContentJsonContext.Default.StewardBalanceFile, "steward.json"), // step 3a, wave 3а.6 (UX-09)
        new("balance", "balance.schema.json", ContentJsonContext.Default.TimeBalanceFile),
        new("buildings", "buildings.schema.json", ContentJsonContext.Default.BuildingFile),
        new("combat", "units.schema.json", ContentJsonContext.Default.UnitFile, "units.json"),
        new("combat", "weapons.schema.json", ContentJsonContext.Default.WeaponFile, "weapons.json"),
        new("eras", "eras.schema.json", ContentJsonContext.Default.EraFile),
        new("heroes", "gear.schema.json", ContentJsonContext.Default.GearFile, "gear.json"),
        new("heroes", "talents.schema.json", ContentJsonContext.Default.TalentFile, "talents.json"),
        new("items", "items.schema.json", ContentJsonContext.Default.ItemFile),
        new("names", "names.schema.json", ContentJsonContext.Default.NameListFile),
        new("professions", "professions.schema.json", ContentJsonContext.Default.ProfessionFile),
        new("races", "races.schema.json", ContentJsonContext.Default.RaceFile),
        new("recipes", "recipes.schema.json", ContentJsonContext.Default.RecipeFile),
        new("settlements", "templates.schema.json", ContentJsonContext.Default.SettlementTemplateFile, "templates.json"),
        new("war", "regiment_titles.schema.json", ContentJsonContext.Default.RegimentTitlesFile, "regiment_titles.json"), // step 4, wave 4.18 (A3-28)
        new("war", "trophies.schema.json", ContentJsonContext.Default.WarTrophiesFile, "trophies.json"), // step 4, wave 4.18 (A3-30)
        new("worldgen", "worldgen.schema.json", ContentJsonContext.Default.WorldGenFile),
    ];

    /// <summary>
    /// The category of a data file path relative to <c>data/</c> (forward slashes): the file-specific category of its
    /// folder when the file name matches, otherwise the folder's general category; null when there is none.
    /// </summary>
    public static ContentCategory? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int slash = path.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return null;
        }

        string folder = path[..slash];
        string fileName = path[(slash + 1)..];
        return All.FirstOrDefault(c => c.Folder == folder && c.FileName == fileName)
            ?? All.FirstOrDefault(c => c.Folder == folder && c.FileName is null);
    }
}
