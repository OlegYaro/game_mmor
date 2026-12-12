using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>Source-generated strict JSON metadata for content files: unknown members and missing required members are errors.</summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Strict,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    AllowTrailingCommas = false,
    ReadCommentHandling = JsonCommentHandling.Disallow)]
[JsonSerializable(typeof(TimeBalanceFile))]
[JsonSerializable(typeof(FogBalanceFile))]
[JsonSerializable(typeof(SaveBalanceFile))]
[JsonSerializable(typeof(HeroBalanceFile))]
[JsonSerializable(typeof(ConstructionBalanceFile))]
[JsonSerializable(typeof(RelationModifierFile))]
[JsonSerializable(typeof(BuildingFile))]
[JsonSerializable(typeof(EraFile))]
[JsonSerializable(typeof(ProfessionFile))]
[JsonSerializable(typeof(RaceFile))]
[JsonSerializable(typeof(ItemFile))]
[JsonSerializable(typeof(WorldGenFile))]
[JsonSerializable(typeof(EconomyBalanceFile))]
[JsonSerializable(typeof(RoadsBalanceFile))]
[JsonSerializable(typeof(RegrowthBalanceFile))]
[JsonSerializable(typeof(LootBalanceFile))]
[JsonSerializable(typeof(NameListFile))]
[JsonSerializable(typeof(RecipeFile))]
[JsonSerializable(typeof(UnitFile))]
[JsonSerializable(typeof(WeaponFile))]
[JsonSerializable(typeof(CombatBalanceFile))]
[JsonSerializable(typeof(SiegeBalanceFile))]
[JsonSerializable(typeof(FactionBalanceFile))]
[JsonSerializable(typeof(RaidBalanceFile))]
[JsonSerializable(typeof(SettlementTemplateFile))]
[JsonSerializable(typeof(TradeBalanceFile))]
[JsonSerializable(typeof(TravelBalanceFile))]
[JsonSerializable(typeof(LaborBalanceFile))]
[JsonSerializable(typeof(CampaignBalanceFile))]
[JsonSerializable(typeof(ChiefBalanceFile))]
[JsonSerializable(typeof(CaptivesBalanceFile))]
[JsonSerializable(typeof(TalentFile))]
[JsonSerializable(typeof(GearFile))]
[JsonSerializable(typeof(AssaultBalanceFile))]
[JsonSerializable(typeof(BattleBalanceFile))]
[JsonSerializable(typeof(ProsperityBalanceFile))]
[JsonSerializable(typeof(CityRequestsBalanceFile))]
[JsonSerializable(typeof(StewardBalanceFile))]
[JsonSerializable(typeof(RegimentTitlesFile))]
[JsonSerializable(typeof(WarTrophiesFile))]
public sealed partial class ContentJsonContext : JsonSerializerContext
{
}
