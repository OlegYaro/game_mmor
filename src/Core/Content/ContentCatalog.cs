using System.Collections.Frozen;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Core.Content;

/// <summary>Numeric id of a definition, assigned at load time by sorting string ids. 0 is never valid.</summary>
public readonly record struct DefId(int Value)
{
    /// <summary>True for ids that were assigned by a catalog.</summary>
    public bool IsValid => Value > 0;

    /// <inheritdoc />
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Outcome of loading content: a catalog when there are no errors, otherwise all collected errors.</summary>
/// <param name="Catalog">The catalog, or null when <paramref name="Errors"/> is not empty.</param>
/// <param name="Errors">Every problem found, in deterministic order.</param>
public sealed record ContentLoadResult(ContentCatalog? Catalog, IReadOnlyList<ContentError> Errors);

/// <summary>Immutable set of all definitions with deterministic numeric ids (FR-MOD-01).</summary>
public sealed class ContentCatalog
{
    private readonly IContentDef[] _defs; // index = DefId - 1, sorted by ordinal string id
    private readonly FrozenDictionary<string, DefId> _ids;

    private ContentCatalog(IContentDef[] defs, ulong contentHash)
    {
        _defs = defs;
        ContentHash = contentHash;
        _ids = defs.Select((d, i) => KeyValuePair.Create(d.Id, new DefId(i + 1))).ToFrozenDictionary(StringComparer.Ordinal);
        Time = defs.OfType<TimeBalanceDef>().Single();
        Fog = defs.OfType<FogBalanceDef>().Single();
        Saves = defs.OfType<SaveBalanceDef>().Single();
        Hero = defs.OfType<HeroBalanceDef>().Single();
        Construction = defs.OfType<ConstructionBalanceDef>().Single();
        WorldGen = defs.OfType<WorldGenParamsDef>().Single();
        Economy = defs.OfType<EconomyBalanceDef>().Single();
        Roads = defs.OfType<RoadsBalanceDef>().Single();
        Regrowth = defs.OfType<RegrowthBalanceDef>().Single();
        Loot = defs.OfType<LootBalanceDef>().Single();
        Combat = defs.OfType<CombatBalanceDef>().Single();
        Factions = defs.OfType<FactionBalanceDef>().Single();
        Raids = defs.OfType<RaidBalanceDef>().Single();
        Siege = defs.OfType<SiegeBalanceDef>().Single();
        Trade = defs.OfType<TradeBalanceDef>().Single();
        Travel = defs.OfType<TravelBalanceDef>().Single();
        Labor = defs.OfType<LaborBalanceDef>().Single();
        Campaign = defs.OfType<CampaignBalanceDef>().Single();
        Chief = defs.OfType<ChiefBalanceDef>().Single();
        Captives = defs.OfType<CaptivesBalanceDef>().Single();
        Orders = defs.OfType<OrdersBalanceDef>().Single();
        Assault = defs.OfType<AssaultBalanceDef>().Single();
        Battle = defs.OfType<BattleBalanceDef>().Single();
        Charters = defs.OfType<CharterBalanceDef>().Single();
        Talents = [.. defs.OfType<TalentDef>().OrderBy(t => t.Rank).ThenBy(t => t.Id, StringComparer.Ordinal)];
        Gear = defs.OfType<GearDef>().ToArray();
        Units = defs.OfType<UnitDef>().ToArray();
        Weapons = defs.OfType<WeaponDef>().ToArray();
        SettlementTemplates = defs.OfType<SettlementTemplateDef>().ToArray();
        Names = defs.OfType<NameListDef>().ToArray();
        Items = defs.OfType<ItemDef>().ToArray();
        Eras = defs.OfType<EraDef>().OrderBy(e => e.Order).ToArray();
        Races = defs.OfType<RaceDef>().ToArray();
        Buildings = defs.OfType<BuildingDef>().ToArray();
        Professions = defs.OfType<ProfessionDef>().ToArray();
        RelationModifiers = defs.OfType<RelationModifierDef>().ToArray();
        Recipes = defs.OfType<RecipeDef>().ToArray();
    }

    /// <summary>
    /// <see cref="Content.ContentHash"/> of the files this catalog was loaded from. Replays record it so a replay is
    /// never compared against different content.
    /// </summary>
    public ulong ContentHash { get; }

    /// <summary>Time constants (data/balance/time.json).</summary>
    public TimeBalanceDef Time { get; }

    /// <summary>Fog of war sight radii (data/balance/fog.json).</summary>
    public FogBalanceDef Fog { get; }

    /// <summary>Save slot numbers (data/balance/saves.json).</summary>
    public SaveBalanceDef Saves { get; }

    /// <summary>Hero balance (data/balance/hero.json).</summary>
    public HeroBalanceDef Hero { get; }

    /// <summary>Construction rules such as refunds (data/balance/construction.json).</summary>
    public ConstructionBalanceDef Construction { get; }

    /// <summary>Economy and resident numbers (data/balance/economy.json).</summary>
    public EconomyBalanceDef Economy { get; }

    /// <summary>Footpath and road numbers (data/balance/roads.json).</summary>
    public RoadsBalanceDef Roads { get; }

    /// <summary>Tree regrowth and planting numbers (data/balance/regrowth.json).</summary>
    public RegrowthBalanceDef Regrowth { get; }

    /// <summary>Loot of chests and ruins and the range the hero opens them from (data/balance/loot.json).</summary>
    public LootBalanceDef Loot { get; }

    /// <summary>Combat formula and fighter behaviour (data/balance/combat.json, M4).</summary>
    public CombatBalanceDef Combat { get; }

    /// <summary>Relations and the strategic layer of the factions (data/balance/factions.json, M4).</summary>
    public FactionBalanceDef Factions { get; }

    /// <summary>Raid decision, party, march, retreat and retaliation (data/balance/raids.json, M4).</summary>
    public RaidBalanceDef Raids { get; }

    /// <summary>Ladders, height, breach and gate repair (data/balance/siege.json, M4).</summary>
    public SiegeBalanceDef Siege { get; }

    /// <summary>Caravans, prices and hiring (data/balance/trade.json, M5 slice C2).</summary>
    public TradeBalanceDef Trade { get; }

    /// <summary>Travel across the world map (data/balance/travel.json, M5 slice C5).</summary>
    public TravelBalanceDef Travel { get; }

    /// <summary>The laborers' pool, the "want N" per trade and the stock limits (data/balance/labor.json, wave 1b).</summary>
    public LaborBalanceDef Labor { get; }

    /// <summary>The player's campaign (data/balance/campaign.json, frame K-2 of wave 2; switched off until wave 5b-2).</summary>
    public CampaignBalanceDef Campaign { get; }

    /// <summary>The chief: fame, levels, talents' rotation, gear's score (data/balance/chief.json, wave 5a, frame K-3).</summary>
    public ChiefBalanceDef Chief { get; }

    /// <summary>The captives of a repelled raid (data/balance/captives.json, wave 6).</summary>
    public CaptivesBalanceDef Captives { get; }

    /// <summary>The orders a friendly faction gives (data/balance/orders.json, wave 6).</summary>
    public OrdersBalanceDef Orders { get; }

    /// <summary>The assault commander and the camps' personalities (data/balance/assault.json, iteration 2, Б4).</summary>
    public AssaultBalanceDef Assault { get; }

    /// <summary>The battle theatre's Core numbers (data/balance/battle.json, iteration 2, Б21).</summary>
    public BattleBalanceDef Battle { get; }

    /// <summary>
    /// The pair of charters of the town hall (data/balance/charters.json, wave 4b, Г2; required since wave 4b-1, <see cref="Buildings.CharterRules"/>).
    /// </summary>
    public CharterBalanceDef Charters { get; }

    /// <summary>The chief's talents by rank, then id (data/heroes/talents.json, wave 5a).</summary>
    public IReadOnlyList<TalentDef> Talents { get; }

    /// <summary>The hero's gear, ordered by id (data/heroes/gear.json, wave 5a).</summary>
    public IReadOnlyList<GearDef> Gear { get; }

    /// <summary>All fighter types, ordered by id (data/combat/units.json, M4).</summary>
    public IReadOnlyList<UnitDef> Units { get; }

    /// <summary>All weapons, ordered by id (data/combat/weapons.json, M4).</summary>
    public IReadOnlyList<WeaponDef> Weapons { get; }

    /// <summary>All faction camp layouts, ordered by id (data/settlements/templates.json, M4).</summary>
    public IReadOnlyList<SettlementTemplateDef> SettlementTemplates { get; }

    /// <summary>The unit residents of <paramref name="professionId"/> fight as (the one naming it), or null.</summary>
    public UnitDef? UnitOfProfession(string professionId)
    {
        foreach (UnitDef unit in Units)
        {
            if (string.Equals(unit.Profession, professionId, StringComparison.Ordinal))
            {
                return unit;
            }
        }

        return null;
    }

    /// <summary>Resident name lists, ordered by id (data/names/*.json).</summary>
    public IReadOnlyList<NameListDef> Names { get; }

    /// <summary>World generator parameters (data/worldgen/*.json, ADR 0006).</summary>
    public WorldGenParamsDef WorldGen { get; }

    /// <summary>All item definitions, ordered by id.</summary>
    public IReadOnlyList<ItemDef> Items { get; }

    /// <summary>All eras, ordered by <see cref="EraDef.Order"/> (data/eras/*.json).</summary>
    public IReadOnlyList<EraDef> Eras { get; }

    /// <summary>All races, ordered by id (data/races/*.json).</summary>
    public IReadOnlyList<RaceDef> Races { get; }

    /// <summary>All building types, ordered by id (data/buildings/*.json).</summary>
    public IReadOnlyList<BuildingDef> Buildings { get; }

    /// <summary>All professions, ordered by id (data/professions/*.json).</summary>
    public IReadOnlyList<ProfessionDef> Professions { get; }

    /// <summary>All relation modifier reasons, ordered by id (data/balance/relations.json).</summary>
    public IReadOnlyList<RelationModifierDef> RelationModifiers { get; }

    /// <summary>All workshop recipes, ordered by id (data/recipes/*.json); loaded in M3a, run by workshops from M3b.</summary>
    public IReadOnlyList<RecipeDef> Recipes { get; }

    /// <summary>
    /// The main recipe of the workshop type <paramref name="buildingId"/> (exactly one per building with craft work: the one
    /// that is not an <see cref="RecipeDef.Alternative"/>; a new workshop starts with it), or null.
    /// </summary>
    public RecipeDef? RecipeOf(string buildingId)
    {
        foreach (RecipeDef recipe in Recipes)
        {
            if (!recipe.Alternative && string.Equals(recipe.Building, buildingId, StringComparison.Ordinal))
            {
                return recipe;
            }
        }

        return null;
    }

    /// <summary>
    /// Every recipe of the workshop type <paramref name="buildingId"/>: the main one first, then the alternatives by id
    /// (24.10.2026, P-76); empty for a building without craft work.
    /// </summary>
    public IReadOnlyList<RecipeDef> RecipesOf(string buildingId) =>
        Recipes.Where(r => string.Equals(r.Building, buildingId, StringComparison.Ordinal)).OrderBy(r => r.Alternative).ToArray();

    /// <summary>Number of definitions.</summary>
    public int Count => _defs.Length;

    /// <summary>All definitions ordered by <see cref="DefId"/>.</summary>
    public IReadOnlyList<IContentDef> All => _defs;

    /// <summary>Looks up the numeric id of a string id.</summary>
    public bool TryGetId(string id, out DefId defId) => _ids.TryGetValue(id, out defId);

    /// <summary>Returns the definition with the given numeric id; throws when it is not in this catalog.</summary>
    public IContentDef Get(DefId id) =>
        id.Value >= 1 && id.Value <= _defs.Length ? _defs[id.Value - 1] : throw new KeyNotFoundException($"Unknown DefId {id}.");

    /// <summary>Returns the definition of type <typeparamref name="T"/> with the given numeric id.</summary>
    public T Get<T>(DefId id) where T : class, IContentDef =>
        Get(id) as T ?? throw new InvalidCastException($"Definition {Get(id).Id} is not a {typeof(T).Name}.");

    /// <summary>Looks up a definition of type <typeparamref name="T"/> by string id.</summary>
    public bool TryGet<T>(string id, out T def) where T : class, IContentDef
    {
        if (_ids.TryGetValue(id, out DefId defId) && _defs[defId.Value - 1] is T typed)
        {
            def = typed;
            return true;
        }

        def = null!;
        return false;
    }

    /// <summary>
    /// Loads and validates all files of <paramref name="source"/>. Never throws for bad data: parse errors, constraint
    /// violations and duplicate ids are collected first, then (only if those passed) cross references are checked.
    /// </summary>
    public static ContentLoadResult Load(IContentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        List<ContentError> errors = [];
        List<(string File, int Index, IContentDef Def)> loaded = [];
        IReadOnlyList<ContentFile> files = source.GetFiles();

        foreach (ContentFile file in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            ParseFile(file, loaded, errors);
        }

        // Duplicate ids (one namespace across all categories).
        foreach (IGrouping<string, (string File, int Index, IContentDef Def)> group in
            loaded.GroupBy(l => l.Def.Id, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            foreach ((string file, int index, IContentDef def) in group.Skip(1))
            {
                (string firstFile, int firstIndex, _) = group.First();
                errors.Add(new ContentError(ContentErrorKind.DuplicateId, file, $"$.items[{index}].id",
                    $"Duplicate id '{def.Id}' (first defined in {firstFile} at index {firstIndex})."));
            }
        }

        RequireExactlyOne<TimeBalanceDef>(loaded, errors, "data/balance/time.json");
        RequireExactlyOne<FogBalanceDef>(loaded, errors, "data/balance/fog.json");
        RequireExactlyOne<SaveBalanceDef>(loaded, errors, "data/balance/saves.json");
        RequireExactlyOne<HeroBalanceDef>(loaded, errors, "data/balance/hero.json");
        RequireExactlyOne<ConstructionBalanceDef>(loaded, errors, "data/balance/construction.json");
        RequireExactlyOne<WorldGenParamsDef>(loaded, errors, "data/worldgen/*.json");
        RequireExactlyOne<EconomyBalanceDef>(loaded, errors, "data/balance/economy.json");
        RequireExactlyOne<RoadsBalanceDef>(loaded, errors, "data/balance/roads.json");
        RequireExactlyOne<RegrowthBalanceDef>(loaded, errors, "data/balance/regrowth.json");
        RequireExactlyOne<LootBalanceDef>(loaded, errors, "data/balance/loot.json");
        RequireExactlyOne<CombatBalanceDef>(loaded, errors, "data/balance/combat.json");
        RequireExactlyOne<FactionBalanceDef>(loaded, errors, "data/balance/factions.json");
        RequireExactlyOne<RaidBalanceDef>(loaded, errors, "data/balance/raids.json");
        RequireExactlyOne<SiegeBalanceDef>(loaded, errors, "data/balance/siege.json");
        RequireExactlyOne<TradeBalanceDef>(loaded, errors, "data/balance/trade.json");
        RequireExactlyOne<TravelBalanceDef>(loaded, errors, "data/balance/travel.json");
        RequireExactlyOne<LaborBalanceDef>(loaded, errors, "data/balance/labor.json");
        RequireExactlyOne<CampaignBalanceDef>(loaded, errors, "data/balance/campaign.json");
        RequireExactlyOne<ChiefBalanceDef>(loaded, errors, "data/balance/chief.json");
        RequireExactlyOne<CaptivesBalanceDef>(loaded, errors, "data/balance/captives.json");
        RequireExactlyOne<OrdersBalanceDef>(loaded, errors, "data/balance/orders.json");
        RequireExactlyOne<AssaultBalanceDef>(loaded, errors, "data/balance/assault.json");
        RequireExactlyOne<BattleBalanceDef>(loaded, errors, "data/balance/battle.json");
        RequireExactlyOne<CharterBalanceDef>(loaded, errors, "data/balance/charters.json");
        if (!loaded.Any(l => l.Def is NameListDef))
        {
            errors.Add(new ContentError(ContentErrorKind.Missing, string.Empty, string.Empty, "No NameListDef found (data/names/*.json)."));
        }

        // Cross-reference pass runs only on structurally valid data so it does not report follow-up noise.
        if (errors.Count == 0)
        {
            CheckReferences(loaded, errors);
        }

        if (errors.Count > 0)
        {
            return new ContentLoadResult(null, errors);
        }

        IContentDef[] defs = loaded.Select(l => l.Def).OrderBy(d => d.Id, StringComparer.Ordinal).ToArray();
        ulong contentHash;
        try
        {
            contentHash = Content.ContentHash.Compute(files);
        }
        catch (ArgumentException ex)
        {
            return new ContentLoadResult(null, [new ContentError(ContentErrorKind.Validation, string.Empty, "$", ex.Message)]);
        }

        return new ContentLoadResult(new ContentCatalog(defs, contentHash), errors);
    }

    private static void RequireExactlyOne<T>(List<(string File, int Index, IContentDef Def)> loaded, List<ContentError> errors, string where)
        where T : IContentDef
    {
        int count = loaded.Count(l => l.Def is T);
        if (count == 0)
        {
            errors.Add(new ContentError(ContentErrorKind.Missing, string.Empty, string.Empty, $"No {typeof(T).Name} found ({where})."));
        }
        else if (count > 1)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, string.Empty, string.Empty, $"More than one {typeof(T).Name} defined."));
        }
    }

    private static void ParseFile(ContentFile file, List<(string File, int Index, IContentDef Def)> loaded, List<ContentError> errors)
    {
        int slash = file.Path.IndexOf('/', StringComparison.Ordinal);
        string folder = slash < 0 ? string.Empty : file.Path[..slash];
        if (ContentCategories.NonDefinitionFolders.Contains(folder) && file.Path.EndsWith(".json", StringComparison.Ordinal))
        {
            return;
        }

        ContentCategory? category = ContentCategories.Find(file.Path);
        if (category is null || !file.Path.EndsWith(".json", StringComparison.Ordinal))
        {
            errors.Add(new ContentError(ContentErrorKind.Parse, file.Path, "$", "File is not in a known content folder or is not a .json file."));
            return;
        }

        IEnumerable<IContentDef?> defs;
        try
        {
            object? envelope = JsonSerializer.Deserialize(file.Text, category.TypeInfo);
            defs = envelope switch
            {
                TimeBalanceFile f => f.Items,
                FogBalanceFile f => f.Items,
                SaveBalanceFile f => f.Items,
                HeroBalanceFile f => f.Items,
                ConstructionBalanceFile f => f.Items,
                ItemFile f => f.Items,
                EraFile f => f.Items,
                RaceFile f => f.Items,
                BuildingFile f => f.Items,
                ProfessionFile f => f.Items,
                RelationModifierFile f => f.Items,
                WorldGenFile f => f.Items,
                EconomyBalanceFile f => f.Items,
                RoadsBalanceFile f => f.Items,
                RegrowthBalanceFile f => f.Items,
                LootBalanceFile f => f.Items,
                NameListFile f => f.Items,
                RecipeFile f => f.Items,
                UnitFile f => f.Items,
                WeaponFile f => f.Items,
                CombatBalanceFile f => f.Items,
                SiegeBalanceFile f => f.Items,
                FactionBalanceFile f => f.Items,
                RaidBalanceFile f => f.Items,
                SettlementTemplateFile f => f.Items,
                TradeBalanceFile f => f.Items,
                TravelBalanceFile f => f.Items,
                LaborBalanceFile f => f.Items,
                CampaignBalanceFile f => f.Items,
                ChiefBalanceFile f => f.Items,
                CaptivesBalanceFile f => f.Items,
                OrdersBalanceFile f => f.Items,
                TalentFile f => f.Items,
                GearFile f => f.Items,
                AssaultBalanceFile f => f.Items,
                BattleBalanceFile f => f.Items,
                CharterBalanceFile f => f.Items,
                _ => throw new JsonException("Unexpected file content."),
            };
        }
        catch (JsonException ex)
        {
            errors.Add(new ContentError(ContentErrorKind.Parse, file.Path, ex.Path ?? "$", ex.Message));
            return;
        }

        int index = 0;
        foreach (IContentDef? def in defs)
        {
            if (def is null)
            {
                errors.Add(new ContentError(ContentErrorKind.Parse, file.Path, $"$.items[{index}]", "Definition must not be null."));
            }
            else
            {
                Validate(file.Path, $"$.items[{index}]", def, errors);
                loaded.Add((file.Path, index, def));
            }

            index++;
        }
    }

    // Validates the DataAnnotations of `obj`, then recurses into IContentSection properties and lists of them
    // (Validator itself does not descend into nested objects). Properties are visited in declaration order; computed
    // members ([JsonIgnore], e.g. RecipeDef.Output) are not data and are skipped.
    private static void Validate(string file, string path, object obj, List<ContentError> errors)
    {
        List<ValidationResult> results = [];
        if (!Validator.TryValidateObject(obj, new ValidationContext(obj), results, validateAllProperties: true))
        {
            foreach (ValidationResult result in results)
            {
                string member = result.MemberNames.FirstOrDefault() ?? "id";
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"{path}.{CamelCase(member)}", result.ErrorMessage ?? "Invalid value."));
            }
        }

        foreach (System.Reflection.PropertyInfo property in obj.GetType().GetProperties().OrderBy(p => p.MetadataToken))
        {
            if (property.GetIndexParameters().Length > 0 || property.IsDefined(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), inherit: true))
            {
                continue;
            }

            string childPath = $"{path}.{CamelCase(property.Name)}";
            switch (property.GetValue(obj))
            {
                case IContentSection section:
                    Validate(file, childPath, section, errors);
                    break;
                case IEnumerable<IContentSection?> sections:
                    int index = 0;
                    foreach (IContentSection? section in sections)
                    {
                        if (section is null)
                        {
                            errors.Add(new ContentError(ContentErrorKind.Parse, file, $"{childPath}[{index}]", "Entry must not be null."));
                        }
                        else
                        {
                            Validate(file, $"{childPath}[{index}]", section, errors);
                        }

                        index++;
                    }

                    break;
            }
        }
    }

    private static string CamelCase(string member) => char.ToLowerInvariant(member[0]) + member[1..];

    private static void CheckReferences(List<(string File, int Index, IContentDef Def)> loaded, List<ContentError> errors)
    {
        Dictionary<string, IContentDef> byId = loaded.ToDictionary(l => l.Def.Id, l => l.Def, StringComparer.Ordinal);
        Dictionary<string, RecipeDef[]> recipesPerBuilding = loaded.Select(l => l.Def).OfType<RecipeDef>()
            .GroupBy(r => r.Building, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        CheckEras(loaded, errors);
        foreach ((string file, int index, IContentDef def) in loaded)
        {
            if (def is WorldGenParamsDef worldGen)
            {
                foreach ((string path, string message) in worldGen.CheckConsistency())
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].{path}", message));
                }
            }

            if (def is RelationModifierDef relation)
            {
                foreach ((string path, string message) in relation.CheckConsistency())
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].{path}", message));
                }
            }

            if (def is RoadsBalanceDef roads)
            {
                AddConsistency(file, index, roads.CheckConsistency(), errors);
            }
            else if (def is RegrowthBalanceDef regrowth)
            {
                AddConsistency(file, index, regrowth.CheckConsistency(), errors);
            }
            else if (def is LootBalanceDef loot)
            {
                AddConsistency(file, index, loot.CheckConsistency(), errors);
                CheckLoot(file, index, loot, byId, errors);
            }
            else if (def is NameListDef names)
            {
                AddConsistency(file, index, names.CheckConsistency(), errors);
            }
            else if (def is ItemDef consistentItem)
            {
                AddConsistency(file, index, consistentItem.CheckConsistency(), errors);
            }
            else if (def is TimeBalanceDef time)
            {
                AddConsistency(file, index, time.CheckConsistency(), errors);
                if (time.Seasons is not null && !(byId.TryGetValue(time.FirewoodItem, out IContentDef? firewood) && firewood is ItemDef))
                {
                    errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].firewoodItem", $"Firewood item '{time.FirewoodItem}' is not an item."));
                }
            }
            else if (def is EconomyBalanceDef economy)
            {
                AddConsistency(file, index, economy.CheckConsistency(), errors);
                CheckEconomy(file, index, economy, loaded.Count(l => l.Def is EraDef), errors);
            }
            else if (def is LaborBalanceDef labor)
            {
                AddConsistency(file, index, labor.CheckConsistency(), errors);
                CheckLabor(file, index, labor, byId, errors);
            }
            else if (def is CampaignBalanceDef campaign)
            {
                AddConsistency(file, index, campaign.CheckConsistency(), errors);

                // Wave 5b-2: the huts that can be razed are buildings, the estimate's units are units.
                for (int i = 0; i < (campaign.RazeBuildings ?? []).Count; i++)
                {
                    CheckTarget<BuildingDef>(file, $"$.items[{index}].razeBuildings[{i}]", campaign.Id, campaign.RazeBuildings![i], "building", byId, errors);
                }

                IReadOnlyList<UnitPowerDef> powers = campaign.Estimate?.Powers ?? [];
                for (int i = 0; i < powers.Count; i++)
                {
                    CheckTarget<UnitDef>(file, $"$.items[{index}].estimate.powers[{i}].unit", campaign.Id, powers[i].Unit, "unit", byId, errors);
                }

                // Iteration 2 (Б19, Б11): the power formula's reference is a unit, the militia's work is by profession.
                if (campaign.Estimate?.Formula is { } formula)
                {
                    CheckTarget<UnitDef>(file, $"$.items[{index}].estimate.formula.referenceUnit", campaign.Id, formula.ReferenceUnit, "unit", byId, errors);
                }

                IReadOnlyList<ProfessionGoldDef> work = campaign.Militia?.WorkGold ?? [];
                for (int i = 0; i < work.Count; i++)
                {
                    CheckTarget<ProfessionDef>(file, $"$.items[{index}].militia.workGold[{i}].profession", campaign.Id, work[i].Profession, "profession", byId, errors);
                }

                // Wave 4b (Г3): the scouts come from a building.
                if (campaign.Scouting is { } scouting)
                {
                    CheckTarget<BuildingDef>(file, $"$.items[{index}].scouting.building", campaign.Id, scouting.Building, "building", byId, errors);
                    AddConsistency(file, index, scouting.CheckConsistency(), errors);
                }
            }
            else if (def is CharterBalanceDef charters)
            {
                AddConsistency(file, index, charters.CheckConsistency(), errors);
                CheckTarget<EraDef>(file, $"$.items[{index}].era", charters.Id, charters.Era, "era", byId, errors);
            }
            else if (def is ChiefBalanceDef chief)
            {
                AddConsistency(file, index, chief.CheckConsistency(), errors);
                for (int i = 0; i < chief.Trophies.Count; i++)
                {
                    CheckTarget<GearDef>(file, $"$.items[{index}].trophies[{i}]", chief.Id, chief.Trophies[i], "gear", byId, errors);
                }

                CheckGoals(file, index, chief, loaded, byId, errors);
            }
            else if (def is TalentDef talent)
            {
                CheckTalent(file, index, talent, loaded, errors);
            }
            else if (def is GearDef gear && gear.Forge is { } forge)
            {
                for (int i = 0; i < forge.Cost.Count; i++)
                {
                    CheckTarget<ItemDef>(file, $"$.items[{index}].forge.cost[{i}].item", gear.Id, forge.Cost[i].Item, "item", byId, errors);
                }
            }
            else if (def is ProfessionDef profession)
            {
                CheckProfession(file, index, profession, errors);
            }
            else if (def is RecipeDef recipe)
            {
                AddConsistency(file, index, recipe.CheckConsistency(), errors);
                CheckRecipe(file, index, recipe, byId, errors);
            }

            if (def is RaceDef race)
            {
                AddConsistency(file, index, race.CheckConsistency(), errors);
                CheckRace(file, index, race, byId, errors);
            }

            CheckWar(file, index, def, byId, errors);

            if (def is TradeBalanceDef trade)
            {
                AddConsistency(file, index, trade.CheckConsistency(), errors);
                CheckTrade(file, index, trade, byId, errors);
            }

            if (def is HeroBalanceDef hero)
            {
                foreach ((string path, string message) in hero.CheckConsistency())
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].{path}", message));
                }

                for (int i = 0; i < hero.Gathering.Count; i++)
                {
                    CheckTarget<ItemDef>(file, $"$.items[{index}].gathering[{i}].item", hero.Id, hero.Gathering[i].Item, "item", byId, errors);
                }

                for (int i = 0; i < hero.StartItems.Count; i++)
                {
                    CheckTarget<ItemDef>(file, $"$.items[{index}].startItems[{i}].item", hero.Id, hero.StartItems[i].Item, "item", byId, errors);
                }
            }

            if (def is BuildingDef building)
            {
                CheckBuilding(file, index, building, byId, recipesPerBuilding, errors);
            }

            if (def is ItemDef { SpoilsInto: { } target })
            {
                if (!byId.TryGetValue(target, out IContentDef? found))
                {
                    errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].spoilsInto", $"Item '{def.Id}' references unknown id '{target}'."));
                }
                else if (found is not ItemDef)
                {
                    errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].spoilsInto", $"Item '{def.Id}' references '{target}', which is not an item."));
                }
            }
        }

        if (loaded.Select(l => l.Def).OfType<EconomyBalanceDef>().FirstOrDefault() is { } economyDef)
        {
            CheckLoads(loaded, economyDef.CarryCapacity, errors);
        }
    }

    // A worker of a field, a mine or a workshop takes a whole cycle's yield into its own load, so one cycle never yields
    // more than a resident carries (carryCapacity): the rest would never be made (JobRules.Harvest, MineCycle) or the
    // workshop would never run (JobRules.CanRunCycle).
    private static void CheckLoads(List<(string File, int Index, IContentDef Def)> loaded, int carryCapacity, List<ContentError> errors)
    {
        foreach ((string file, int index, IContentDef def) in loaded)
        {
            if (def is BuildingDef building)
            {
                for (int level = 0; level < building.Levels.Count; level++)
                {
                    if (building.Levels[level].Work is { Yield: { } yield } && yield > carryCapacity)
                    {
                        errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}].work.yield",
                            $"Building '{building.Id}' level {level + 1} yields {yield} per cycle, more than a resident carries ({carryCapacity})."));
                    }
                }
            }
            else if (def is RecipeDef { Outputs.Count: > 0 } recipe && recipe.Output.Count > carryCapacity)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].outputs[0].count",
                    $"Recipe '{recipe.Id}' makes {recipe.Output.Count} per cycle, more than a resident carries ({carryCapacity})."));
            }
        }
    }

    private static void AddConsistency(string file, int index, IEnumerable<(string Path, string Message)> problems, List<ContentError> errors)
    {
        foreach ((string path, string message) in problems)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].{path}", message));
        }
    }

    private static void CheckLoot(string file, int index, LootBalanceDef loot, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        for (int i = 0; i < loot.Tables.Count; i++)
        {
            for (int k = 0; k < loot.Tables[i].Items.Count; k++)
            {
                CheckItemOrGear(file, $"$.items[{index}].tables[{i}].items[{k}].item", loot.Id, loot.Tables[i].Items[k].Item, byId, errors);
            }

            IReadOnlyList<string> blueprints = loot.Tables[i].Blueprints ?? [];
            for (int k = 0; k < blueprints.Count; k++)
            {
                CheckBlueprint(file, $"$.items[{index}].tables[{i}].blueprints[{k}]", loot.Id, blueprints[k], byId, errors);
            }
        }

        for (int i = 0; i < loot.EngineBlueprintList.Count; i++)
        {
            string path = $"$.items[{index}].engineBlueprints[{i}].unit";
            CheckTarget<UnitDef>(file, path, loot.Id, loot.EngineBlueprintList[i].Unit, "unit", byId, errors);
            if (byId.TryGetValue(loot.EngineBlueprintList[i].Unit, out IContentDef? engine) && engine is UnitDef { Engine: null })
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{loot.Id}': '{loot.EngineBlueprintList[i].Unit}' is no siege engine (it has no engine kind)."));
            }
        }

        if (loot.Lairs is not { } lairs)
        {
            return;
        }

        // Wave 4: the places of power name a race, units with health of their own, specialists that are not hidden, a relation
        // reason and items.
        CheckTarget<RaceDef>(file, $"$.items[{index}].lairs.faction", loot.Id, lairs.Faction, "race", byId, errors);
        CheckTarget<RelationModifierDef>(file, $"$.items[{index}].lairs.captiveReason", loot.Id, lairs.CaptiveReason, "relation reason", byId, errors);
        for (int g = 0; g < lairs.Guards.Count; g++)
        {
            for (int u = 0; u < lairs.Guards[g].Units.Count; u++)
            {
                string path = $"$.items[{index}].lairs.guards[{g}].units[{u}].unit";
                CheckTarget<UnitDef>(file, path, loot.Id, lairs.Guards[g].Units[u].Unit, "unit", byId, errors);
                if (byId.TryGetValue(lairs.Guards[g].Units[u].Unit, out IContentDef? unit) && unit is UnitDef { Power: <= 0 })
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{loot.Id}': a guard's unit needs power (the units of the player have none)."));
                }
            }
        }

        for (int i = 0; i < lairs.Captives.Count; i++)
        {
            string path = $"$.items[{index}].lairs.captives[{i}]";
            CheckTarget<ProfessionDef>(file, path, loot.Id, lairs.Captives[i], "profession", byId, errors);
            if (byId.TryGetValue(lairs.Captives[i], out IContentDef? found) && found is ProfessionDef profession
                && (!string.Equals(profession.Kind, "specialist", StringComparison.Ordinal) || profession.Hidden))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{loot.Id}': a captive is a specialist of the game (not hidden)."));
            }
        }

        for (int i = 0; i < lairs.Kinds.Count; i++)
        {
            for (int k = 0; k < lairs.Kinds[i].Cache.Items.Count; k++)
            {
                CheckItemOrGear(file, $"$.items[{index}].lairs.kinds[{i}].cache.items[{k}].item", loot.Id, lairs.Kinds[i].Cache.Items[k].Item, byId, errors);
            }

            if (lairs.Kinds[i].Cache.Gear is { } gear)
            {
                CheckTarget<GearDef>(file, $"$.items[{index}].lairs.kinds[{i}].cache.gear", loot.Id, gear, "gear", byId, errors);
            }

            if (lairs.Kinds[i].Cache.Blueprint is { } blueprint)
            {
                CheckBlueprint(file, $"$.items[{index}].lairs.kinds[{i}].cache.blueprint", loot.Id, blueprint, byId, errors);
            }
        }
    }

    // Wave 5a: a loot line names an item or a piece of gear (it goes to the hero).
    private static void CheckItemOrGear(string file, string path, string owner, string target, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        if (byId.TryGetValue(target, out IContentDef? found) && found is GearDef)
        {
            return;
        }

        CheckTarget<ItemDef>(file, path, owner, target, "item", byId, errors);
    }

    // Wave 5a (AP11): a blueprint names a piece of gear the forge can make.
    private static void CheckBlueprint(string file, string path, string owner, string target, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        CheckTarget<GearDef>(file, path, owner, target, "gear", byId, errors);
        if (byId.TryGetValue(target, out IContentDef? found) && found is GearDef { Forge: null })
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{owner}': the blueprint of '{target}' is useless, the forge cannot make it (no forge)."));
        }
    }

    // Wave 5b: a milestone's era is an era, and its side is the side of some race (the camps of that side count).
    private static void CheckGoals(string file, int index, ChiefBalanceDef chief, List<(string File, int Index, IContentDef Def)> loaded,
        Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        HashSet<string> sides = [.. loaded.Select(l => l.Def).OfType<RaceDef>().Select(r => r.Side)];
        for (int g = 0; g < chief.Goals.Count; g++)
        {
            for (int k = 0; k < chief.Goals[g].Milestones.Count; k++)
            {
                MilestoneDef milestone = chief.Goals[g].Milestones[k];
                string path = $"$.items[{index}].goals[{g}].milestones[{k}]";
                if (milestone.Era is { } era)
                {
                    CheckTarget<EraDef>(file, path + ".era", chief.Id, era, "era", byId, errors);
                }

                bool namesRace = milestone.Kind == MilestoneKinds.RelationAtLeast && byId.TryGetValue(milestone.Side ?? string.Empty, out IContentDef? named) && named is RaceDef;
                if (milestone.Side is { } side && !namesRace && !sides.Contains(side))
                {
                    errors.Add(new ContentError(ContentErrorKind.Reference, file, path + ".side", $"'{chief.Id}': no race is of the side '{side}'."));
                }
            }
        }
    }

    // Wave 5a: a talent's branch is one of the chief's branches, and no two talents of a branch share a rank.
    private static void CheckTalent(string file, int index, TalentDef talent, List<(string File, int Index, IContentDef Def)> loaded, List<ContentError> errors)
    {
        ChiefBalanceDef? chief = loaded.Select(l => l.Def).OfType<ChiefBalanceDef>().FirstOrDefault();
        if (chief is not null && !chief.Branches.Contains(talent.Branch))
        {
            errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].branch", $"Talent '{talent.Id}': unknown branch '{talent.Branch}'."));
        }

        if (loaded.Select(l => l.Def).OfType<TalentDef>().Any(t => t != talent && t.Branch == talent.Branch && t.Rank == talent.Rank))
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].rank", $"Talent '{talent.Id}': another talent of '{talent.Branch}' has rank {talent.Rank}."));
        }

        if (talent.Effects.Count == 0)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].effects", $"Talent '{talent.Id}' changes nothing."));
        }
    }

    // The trading races are races, the goods items that are not the currency, the specialists professions of kind
    // specialist, the reason a relation reason.
    private static void CheckTrade(string file, int index, TradeBalanceDef trade, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        for (int i = 0; i < trade.Races.Count; i++)
        {
            CheckTarget<RaceDef>(file, $"$.items[{index}].races[{i}]", trade.Id, trade.Races[i], "race", byId, errors);
        }

        CheckTarget<RelationModifierDef>(file, $"$.items[{index}].tradeReason", trade.Id, trade.TradeReason, "relation reason", byId, errors);
        for (int i = 0; i < trade.Goods.Count; i++)
        {
            string path = $"$.items[{index}].goods[{i}].item";
            CheckTarget<ItemDef>(file, path, trade.Id, trade.Goods[i].Item, "item", byId, errors);
            if (byId.TryGetValue(trade.Goods[i].Item, out IContentDef? item) && item is ItemDef { Category: ItemCategories.Currency })
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{trade.Id}': the currency '{item.Id}' is what goods are paid with, not goods."));
            }

            if (trade.Goods[i].MinEra is { } era)
            {
                CheckTarget<EraDef>(file, $"$.items[{index}].goods[{i}].minEra", trade.Id, era, "era", byId, errors);
            }
        }

        if (trade.Market is { } memory)
        {
            for (int i = 0; i < memory.CheapGoods.Count; i++)
            {
                CheckTarget<ItemDef>(file, $"$.items[{index}].market.cheapGoods[{i}]", trade.Id, memory.CheapGoods[i], "item", byId, errors);
            }

            for (int i = 0; i < memory.WantedGoods.Count; i++)
            {
                CheckTarget<ItemDef>(file, $"$.items[{index}].market.wantedGoods[{i}]", trade.Id, memory.WantedGoods[i], "item", byId, errors);
            }
        }

        for (int i = 0; i < trade.Specialists.Count; i++)
        {
            string path = $"$.items[{index}].specialists[{i}].profession";
            CheckTarget<ProfessionDef>(file, path, trade.Id, trade.Specialists[i].Profession, "profession", byId, errors);
            if (byId.TryGetValue(trade.Specialists[i].Profession, out IContentDef? found) && found is ProfessionDef { Kind: not "specialist" })
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{trade.Id}': '{found.Id}' is not a specialist profession."));
            }
            else if (found is ProfessionDef { Hidden: true })
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{trade.Id}': '{found.Id}' is hidden (cut from the game) and cannot be hired."));
            }
        }

        if (trade.MarketBuilding is { } market)
        {
            CheckTarget<BuildingDef>(file, $"$.items[{index}].marketBuilding", trade.Id, market, "building", byId, errors);
        }

        if (trade.Poaching is { } poaching)
        {
            CheckTarget<RelationModifierDef>(file, $"$.items[{index}].poaching.reason", trade.Id, poaching.Reason, "relation reason", byId, errors);
        }
    }

    // Wave 6: the ally's guards are a unit that fights (it neither flees nor is an engine, nor strikes only structures).
    private static void CheckAllyHelp(string file, int index, FactionBalanceDef factions, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        string path = $"$.items[{index}].allyHelp.unit";
        CheckTarget<UnitDef>(file, path, factions.Id, factions.AllyHelp.Unit, "unit", byId, errors);
        if (byId.TryGetValue(factions.AllyHelp.Unit, out IContentDef? found) && found is UnitDef unit && (unit.Flees || unit.StructuresOnly || unit.Engine is not null))
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{factions.Id}': the ally's guards must be fighters, '{unit.Id}' is not."));
        }
    }

    // Wave 6: the friend's market discount must never let a purchase sell back for more than it cost. Buying a lot costs at least its price
    // × (1000 − discount) × the lowest market factor × the trader's best buy share, selling it brings at most its sale price × the highest
    // factor × the best sell share (the talents' effects combine by min and max, so the extremes are single talents), in any two towns on
    // any two days; the first must not fall below the second for any good the markets buy (equal gains nothing: a purchase rounds up, a
    // sale down).
    private static void CheckFriendDiscount(string file, int index, FactionBalanceDef factions, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        const int Permille = 1000;
        int discount = factions.FriendPerks.MarketDiscountPermille;
        if (discount is < 0 or > Permille || byId.Values.OfType<TradeBalanceDef>().FirstOrDefault() is not { } trade)
        {
            return; // the range check reports a discount out of range
        }

        IEnumerable<TalentEffectDef> effects = byId.Values.OfType<TalentDef>().SelectMany(t => t.Effects);
        long buyShare = effects.Where(e => e.Kind == TalentEffects.BuyPermille).Select(e => (long)e.Value).Append(Permille).Min();
        long sellShare = effects.Where(e => e.Kind == TalentEffects.SellPermille).Select(e => (long)e.Value).Append(Permille).Max();
        long lowest = trade.Market?.MinPricePermille ?? Permille;
        long highest = trade.Market?.MaxPricePermille ?? Permille;
        foreach (TradeGoodDef good in trade.Goods)
        {
            // A good that breaks the trade data's own rule (dearest sale below the cheapest purchase) is that file's error.
            if (good.Sell > good.Buy || (long)good.Sell * highest >= (long)good.Buy * lowest)
            {
                continue;
            }

            if (good.Sell > 0 && (long)good.Buy * (Permille - discount) * lowest * buyShare < (long)good.Sell * Permille * highest * sellShare)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].friendPerks.marketDiscountPermille",
                    $"'{factions.Id}': with the friend's discount '{good.Item}' could be bought for less than it sells for."));
                return;
            }
        }
    }

    private static void CheckProfession(string file, int index, ProfessionDef profession, List<ContentError> errors)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int i = 0; i < profession.JobTypes.Count; i++)
        {
            string job = profession.JobTypes[i];
            string path = $"$.items[{index}].jobTypes[{i}]";
            if (!JobTypes.IsValid(job))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"Profession '{profession.Id}' has unknown job type '{job}'."));
            }
            else if (!seen.Add(job))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"Profession '{profession.Id}' lists job type '{job}' twice."));
            }
        }
    }

    private static void CheckEconomy(string file, int index, EconomyBalanceDef economy, int eraCount, List<ContentError> errors)
    {
        if (economy.ArrivalEraPoints.Count != eraCount)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].arrivalEraPoints",
                $"arrivalEraPoints has {economy.ArrivalEraPoints.Count} entries but there are {eraCount} eras."));
        }
    }

    // Wave 2 (V1-C): the goods and the trophies name items, the trophies units.
    private static void CheckRaids(string file, int index, RaidBalanceDef raids, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        string root = $"$.items[{index}]";
        for (int i = 0; i < (raids.Goods?.Count ?? 0); i++)
        {
            CheckTarget<ItemDef>(file, $"{root}.goods[{i}].item", raids.Id, raids.Goods![i].Item, "item", byId, errors);
        }

        for (int i = 0; i < (raids.Trophies?.PerUnit.Count ?? 0); i++)
        {
            TrophyDef trophy = raids.Trophies!.PerUnit[i];
            CheckTarget<UnitDef>(file, $"{root}.trophies.perUnit[{i}].unit", raids.Id, trophy.Unit, "unit", byId, errors);
            CheckTarget<ItemDef>(file, $"{root}.trophies.perUnit[{i}].item", raids.Id, trophy.Item, "item", byId, errors);
        }
    }

    // Wave 1b: the laborers' profession is ordinary and has no job types of its own; a want names an ordinary profession with
    // job types (no soldier, no craftsman); a stock limit names items.
    private static void CheckLabor(string file, int index, LaborBalanceDef labor, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        string root = $"$.items[{index}]";
        if (byId.TryGetValue(labor.LaborerProfession, out IContentDef? pool) && pool is ProfessionDef { Kind: not "ordinary" } or ProfessionDef { JobTypes.Count: > 0 })
        {
            errors.Add(new ContentError(ContentErrorKind.Reference, file, $"{root}.laborerProfession",
                $"'{labor.LaborerProfession}' must be an ordinary profession without job types."));
        }
        else
        {
            CheckTarget<ProfessionDef>(file, $"{root}.laborerProfession", labor.Id, labor.LaborerProfession, "profession", byId, errors);
        }

        for (int i = 0; i < labor.Wants.Count; i++)
        {
            string path = $"{root}.wants[{i}].profession";
            string id = labor.Wants[i].Profession;
            if (byId.TryGetValue(id, out IContentDef? found) && found is ProfessionDef profession
                && (profession.Kind != "ordinary" || profession.JobTypes.Count == 0 || Jobs.WorkPriorities.IsSoldier(profession) || Jobs.WorkPriorities.IsCraftsman(profession)))
            {
                errors.Add(new ContentError(ContentErrorKind.Reference, file, path, $"'{id}' is no gathering trade: an ordinary profession with job types, no soldier, no craftsman."));
            }
            else
            {
                CheckTarget<ProfessionDef>(file, path, labor.Id, id, "profession", byId, errors);
            }
        }

        for (int i = 0; i < labor.StockLimits.Count; i++)
        {
            for (int k = 0; k < labor.StockLimits[i].Items.Count; k++)
            {
                CheckTarget<ItemDef>(file, $"{root}.stockLimits[{i}].items[{k}]", labor.Id, labor.StockLimits[i].Items[k], "item", byId, errors);
            }
        }
    }

    private static void CheckEras(List<(string File, int Index, IContentDef Def)> loaded, List<ContentError> errors)
    {
        List<(string File, int Index, EraDef Def)> eras = loaded.Where(l => l.Def is EraDef).Select(l => (l.File, l.Index, (EraDef)l.Def)).ToList();
        foreach ((int index, string path, string message) in EraDef.CheckCoverage(eras.Select(e => e.Def).ToList()))
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, eras[index].File, $"$.items[{eras[index].Index}].{path}", message));
        }
    }

    private static void CheckRace(string file, int index, RaceDef race, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        for (int i = 0; i < race.StartTechnologies.Count; i++)
        {
            if (!ContentId.IsValid(race.StartTechnologies[i]))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].startTechnologies[{i}]",
                    $"Race '{race.Id}' has an invalid id '{race.StartTechnologies[i]}'."));
            }
        }

        for (int i = 0; i < race.Army.Count; i++)
        {
            CheckTarget<UnitDef>(file, $"$.items[{index}].army[{i}].unit", race.Id, race.Army[i].Unit, "unit", byId, errors);
        }

        for (int i = 0; i < race.SettlementBuildings.Count; i++)
        {
            CheckTarget<BuildingDef>(file, $"$.items[{index}].settlementBuildings[{i}]", race.Id, race.SettlementBuildings[i], "building", byId, errors);
        }
    }

    // The M4 definitions (ADR 0014): units, weapons, the combat, faction, raid and siege balances and the camp layouts.
    private static void CheckWar(string file, int index, IContentDef def, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        switch (def)
        {
            case UnitDef unit:
                CheckUnit(file, index, unit, byId, errors);
                if (unit.AmmoItem is { } ammo)
                {
                    CheckTarget<ItemDef>(file, $"$.items[{index}].ammoItem", unit.Id, ammo, "item", byId, errors);
                }

                break;
            case WeaponDef weapon:
                AddConsistency(file, index, weapon.CheckConsistency(), errors);
                break;
            case CombatBalanceDef combat:
                AddConsistency(file, index, combat.CheckConsistency(), errors);
                CheckTarget<UnitDef>(file, $"$.items[{index}].heroUnit", combat.Id, combat.HeroUnit, "unit", byId, errors);
                CheckTarget<UnitDef>(file, $"$.items[{index}].villagerUnit", combat.Id, combat.VillagerUnit, "unit", byId, errors);
                if (byId.TryGetValue(combat.VillagerUnit, out IContentDef? villager) && villager is UnitDef { Profession: not null })
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].villagerUnit",
                        $"'{combat.Id}': the villager unit is for residents whose profession has no unit, so it names no profession."));
                }

                if (combat.Soldiers is null)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].soldiers", $"'{combat.Id}': the soldiers' rules are missing."));
                }
                else
                {
                    CheckRecruits(file, index, combat, byId, errors);
                }

                if (combat.Militia is null)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].militia", $"'{combat.Id}': the militia's rules are missing."));
                }
                else
                {
                    foreach ((string path, string message) in combat.Militia.CheckConsistency())
                    {
                        errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].militia.{path}", $"'{combat.Id}': {message}"));
                    }

                    IReadOnlyList<string> order = combat.Militia.ProfessionOrder ?? [];
                    for (int i = 0; i < order.Count; i++)
                    {
                        CheckTarget<ProfessionDef>(file, $"$.items[{index}].militia.professionOrder[{i}]", combat.Id, order[i], "profession", byId, errors);
                    }
                }

                // Iteration 2 (Б7, Б8): the squads and the morale name units.
                if (combat.Squads is null)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].squads", $"'{combat.Id}': the squads' rules are missing."));
                }
                else
                {
                    for (int i = 0; i < combat.Squads.ChargeUnits.Count; i++)
                    {
                        CheckTarget<UnitDef>(file, $"$.items[{index}].squads.chargeUnits[{i}]", combat.Id, combat.Squads.ChargeUnits[i], "unit", byId, errors);
                    }

                    for (int i = 0; i < combat.Squads.PursueUnits.Count; i++)
                    {
                        CheckTarget<UnitDef>(file, $"$.items[{index}].squads.pursueUnits[{i}]", combat.Id, combat.Squads.PursueUnits[i], "unit", byId, errors);
                    }
                }

                if (combat.Morale is null)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].morale", $"'{combat.Id}': the morale rules are missing."));
                }
                else
                {
                    for (int i = 0; i < combat.Morale.Starts.Count; i++)
                    {
                        CheckTarget<UnitDef>(file, $"$.items[{index}].morale.starts[{i}].unit", combat.Id, combat.Morale.Starts[i].Unit, "unit", byId, errors);
                    }
                }

                // Wave 4b (Г5): the stable's riders name a building and two units.
                if (combat.Riders is { } riders)
                {
                    CheckTarget<BuildingDef>(file, $"$.items[{index}].riders.building", combat.Id, riders.Building, "building", byId, errors);
                    CheckTarget<UnitDef>(file, $"$.items[{index}].riders.unit", combat.Id, riders.Unit, "unit", byId, errors);
                    CheckTarget<UnitDef>(file, $"$.items[{index}].riders.from", combat.Id, riders.From, "unit", byId, errors);

                    // The rider and the swordsman are residents of a soldier's profession; the stable is the riders' barracks with their places.
                    if (byId.GetValueOrDefault(riders.Unit) is UnitDef rider && byId.GetValueOrDefault(riders.From) is UnitDef from
                        && byId.GetValueOrDefault(riders.Building) is BuildingDef stable
                        && (rider.Profession is not { } riderProfession || from.Profession is null
                            || stable.Levels.Any(l => l.Garrison is not { } garrison || !garrison.Takes(riderProfession) || garrison.Slots != riders.Places)))
                    {
                        errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].riders",
                            $"'{combat.Id}': the rider and the swordsman fight as a profession, and every level of '{riders.Building}' holds {riders.Places} riders."));
                    }
                }

                // Wave 4: the smith and the healer are specialists of the game.
                if (combat.Specialists is { } work)
                {
                    foreach ((string field, string id) in new[] { ("smith", work.Smith), ("healer", work.Healer) })
                    {
                        string path = $"$.items[{index}].specialists.{field}";
                        CheckTarget<ProfessionDef>(file, path, combat.Id, id, "profession", byId, errors);
                        if (byId.TryGetValue(id, out IContentDef? found) && found is ProfessionDef { Kind: not "specialist" } or ProfessionDef { Hidden: true })
                        {
                            errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{combat.Id}': '{id}' is not a specialist of the game."));
                        }
                    }
                }

                break;
            case SiegeBalanceDef siege:
                AddConsistency(file, index, siege.CheckConsistency(), errors);
                CheckSiege(file, index, siege, byId, errors);
                break;
            case FactionBalanceDef factions:
                AddConsistency(file, index, factions.CheckConsistency(), errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].friendOfEvilReason", factions.Id, factions.FriendOfEvilReason, "relation reason", byId, errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].debugReason", factions.Id, factions.DebugReason, "relation reason", byId, errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].plunderReason", factions.Id, factions.PlunderReason, "relation reason", byId, errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].destroyReason", factions.Id, factions.DestroyReason, "relation reason", byId, errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].subjugation.reason", factions.Id, factions.Subjugation.Reason, "relation reason", byId, errors);

                // The tribute list covers every level of every race (a level past its end would pay nothing).
                int mostLevels = byId.Values.OfType<RaceDef>().Select(r => r.SettlementLevels.Count).DefaultIfEmpty(0).Max();
                if (factions.Subjugation.TributeGoldPerDayByLevel.Count < mostLevels)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].subjugation.tributeGoldPerDayByLevel",
                        $"'{factions.Id}': the tribute list has {factions.Subjugation.TributeGoldPerDayByLevel.Count} entries, a race has {mostLevels} levels."));
                }

                CheckAllyHelp(file, index, factions, byId, errors);
                CheckFriendDiscount(file, index, factions, byId, errors);
                break;
            case CaptivesBalanceDef captives:
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].releasedReason", captives.Id, captives.ReleasedReason, "relation reason", byId, errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].ransomedReason", captives.Id, captives.RansomedReason, "relation reason", byId, errors);
                break;
            case OrdersBalanceDef orders:
                AddConsistency(file, index, orders.CheckConsistency(), errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].doneReason", orders.Id, orders.DoneReason, "relation reason", byId, errors);
                CheckTarget<RelationModifierDef>(file, $"$.items[{index}].failedReason", orders.Id, orders.FailedReason, "relation reason", byId, errors);
                for (int i = 0; i < orders.Goods.Count; i++)
                {
                    string path = $"$.items[{index}].goods[{i}].item";
                    CheckTarget<ItemDef>(file, path, orders.Id, orders.Goods[i].Item, "item", byId, errors);
                    if (byId.TryGetValue(orders.Goods[i].Item, out IContentDef? good) && good is ItemDef { Category: "currency" })
                    {
                        errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"'{orders.Id}': '{orders.Goods[i].Item}' is the currency, not a good."));
                    }
                }

                break;
            case RaidBalanceDef raids:
                AddConsistency(file, index, raids.CheckConsistency(), errors);
                if (raids.TestRaid is { } test)
                {
                    CheckTarget<UnitDef>(file, $"$.items[{index}].testRaid.warrior", raids.Id, test.Warrior, "unit", byId, errors);
                    CheckTarget<UnitDef>(file, $"$.items[{index}].testRaid.archer", raids.Id, test.Archer, "unit", byId, errors);
                    CheckTarget<UnitDef>(file, $"$.items[{index}].testRaid.ram", raids.Id, test.Ram, "unit", byId, errors);
                    CheckTarget<UnitDef>(file, $"$.items[{index}].testRaid.catapult", raids.Id, test.Catapult, "unit", byId, errors);
                }

                CheckRaids(file, index, raids, byId, errors);
                break;
            case AssaultBalanceDef assault:
                AddConsistency(file, index, assault.CheckConsistency(), errors);
                break;
            case SettlementTemplateDef template:
                AddConsistency(file, index, template.CheckConsistency(), errors);
                CheckTemplate(file, index, template, byId, errors);
                break;
        }
    }

    // A unit's profession and weapon exist, at most one unit names a profession, and only the hero's unit has no health
    // of its own (hero.json gives it).
    private static void CheckUnit(string file, int index, UnitDef unit, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        AddConsistency(file, index, unit.CheckConsistency(), errors);
        if (unit.Profession is { } profession)
        {
            CheckTarget<ProfessionDef>(file, $"$.items[{index}].profession", unit.Id, profession, "profession", byId, errors);
            if (byId.TryGetValue(profession, out IContentDef? named) && named is ProfessionDef soldier
                && !soldier.JobTypes.Contains(JobTypes.Train, StringComparer.Ordinal))
            {
                // 24.10.2026: residents who fight as a unit are soldiers: they train and do no other work.
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].profession",
                    $"Unit '{unit.Id}' names profession '{profession}', which does not list the soldiers' job 'train'."));
            }
            if (byId.Values.OfType<UnitDef>().Any(u => string.CompareOrdinal(u.Id, unit.Id) < 0 && string.Equals(u.Profession, profession, StringComparison.Ordinal)))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].profession",
                    $"Unit '{unit.Id}' names profession '{profession}', which another unit names already."));
            }
        }

        if (unit.Weapon is { } weapon)
        {
            CheckTarget<WeaponDef>(file, $"$.items[{index}].weapon", unit.Id, weapon, "weapon", byId, errors);
        }

        bool heroUnit = byId.Values.OfType<CombatBalanceDef>().Any(c => string.Equals(c.HeroUnit, unit.Id, StringComparison.Ordinal));
        if ((unit.Hp == 0) != heroUnit)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].hp",
                $"Unit '{unit.Id}': hp is 0 exactly for the hero's unit (combat.json heroUnit; its health is hero.json's)."));
        }

        // Iteration 2 (Б19): the unit's tags are a row and a column of combat.json counters.
        if (byId.Values.OfType<CombatBalanceDef>().FirstOrDefault()?.Counters is { } counters)
        {
            if (!counters.AttackTags.Contains(unit.AttackTag, StringComparer.Ordinal))
            {
                errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].attackTag",
                    $"Unit '{unit.Id}': '{unit.AttackTag}' is not one of combat.json counters.attackTags."));
            }

            if (!counters.TargetTags.Contains(unit.TargetTag, StringComparer.Ordinal))
            {
                errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].targetTag",
                    $"Unit '{unit.Id}': '{unit.TargetTag}' is not one of combat.json counters.targetTags."));
            }
        }
    }

    private static void CheckTemplate(string file, int index, SettlementTemplateDef template, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        CheckTarget<RaceDef>(file, $"$.items[{index}].race", template.Id, template.Race, "race", byId, errors);
        if (byId.TryGetValue(template.Race, out IContentDef? found) && found is RaceDef race && race.LevelIndexOf(template.Level) < 0)
        {
            errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].level",
                $"'{template.Id}' names level '{template.Level}', which race '{race.Id}' does not have."));
        }

        for (int i = 0; i < template.Buildings.Count; i++)
        {
            TemplateBuildingDef entry = template.Buildings[i];
            string path = $"$.items[{index}].buildings[{i}]";
            CheckTarget<BuildingDef>(file, $"{path}.building", template.Id, entry.Building, "building", byId, errors);
            if (byId.TryGetValue(entry.Building, out IContentDef? building) && building is BuildingDef def
                && (entry.Level > def.Levels.Count || (!def.Rotatable && entry.Rotation != 0)))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path,
                    $"'{template.Id}' places '{entry.Building}' at level {entry.Level} with rotation {entry.Rotation}, which the building does not have."));
            }
        }

        for (int i = 0; i < template.PlunderLoot.Count; i++)
        {
            CheckTarget<ItemDef>(file, $"$.items[{index}].plunderLoot[{i}].item", template.Id, template.PlunderLoot[i].Item, "item", byId, errors);
        }

        // M5 slice C3: the peaceful figures are a unit with health of its own that flees (it never fights, the garrison does).
        if (template.CivilianUnit is { } civilian)
        {
            CheckTarget<UnitDef>(file, $"$.items[{index}].civilianUnit", template.Id, civilian, "unit", byId, errors);
            if (byId.TryGetValue(civilian, out IContentDef? unit) && unit is UnitDef def && (!def.Flees || def.Hp <= 0))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].civilianUnit",
                    $"'{template.Id}': the peaceful figures' unit '{civilian}' must flee and have health of its own."));
            }
        }
        else if (template.Civilians > 0)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].civilianUnit",
                $"'{template.Id}' has {template.Civilians} peaceful figures but no civilianUnit."));
        }

        // Slice 1d: the peaceful figures' home is a building.
        if (template.CivilianHome is { } home)
        {
            CheckTarget<BuildingDef>(file, $"$.items[{index}].civilianHome", template.Id, home, "building", byId, errors);
        }
    }

    private static void CheckBuilding(string file, int index, BuildingDef building, Dictionary<string, IContentDef> byId,
        Dictionary<string, RecipeDef[]> recipesPerBuilding, List<ContentError> errors)
    {
        if (building.Levels.Count == 0)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels", $"Building '{building.Id}' needs at least one level."));
        }

        // A workshop has exactly one main recipe, the one a new workshop starts with; alternatives may follow (P-76). They
        // share the main one's specialist, so the crew of a workshop never depends on the recipe it runs (WorkCrews.SpecialistOf).
        RecipeDef[] recipes = recipesPerBuilding.GetValueOrDefault(building.Id) ?? [];
        int main = recipes.Count(r => !r.Alternative);
        if (building.Levels.Count > 0 && building.Levels[0].Work is { IsCraft: true } && main != 1)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[0].work",
                $"Building '{building.Id}' has craft work, so exactly one main recipe (not an alternative) must name it; {main} do."));
        }
        else if (main == 1 && recipes.All(r => r.Specialist is null || (byId.TryGetValue(r.Specialist, out IContentDef? p) && p is ProfessionDef { Kind: "specialist" }))
            && recipes.Any(r => !string.Equals(r.Specialist, recipes.Single(m => !m.Alternative).Specialist, StringComparison.Ordinal)))
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[0].work",
                $"Building '{building.Id}': every recipe of a workshop needs the same specialist as its main recipe."));
        }

        CheckCenter(file, index, building, byId, errors);
        CheckOutpost(file, index, building, errors);
        if (building.EraLimits is { } limits)
        {
            // Wave 3: one limit per era, never falling with the era (a later era never takes a building away).
            int eras = byId.Values.Count(d => d is EraDef);
            if (limits.Count != eras)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].eraLimits",
                    $"Building '{building.Id}' gives {limits.Count} era limits for {eras} eras: one per era."));
            }

            for (int i = 0; i < limits.Count; i++)
            {
                if (limits[i] < 0 || (i > 0 && limits[i] < limits[i - 1]))
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].eraLimits[{i}]",
                        $"Building '{building.Id}': an era limit must be 0 or more and not below the previous era's."));
                }
            }
        }
        for (int level = 0; level < building.Levels.Count; level++)
        {
            BuildingLevelDef levelDef = building.Levels[level];
            if (level > 0 && (levelDef.Storage < building.Levels[level - 1].Storage || levelDef.Capacity < building.Levels[level - 1].Capacity))
            {
                // An upgrade never shrinks a building: residents and stock always keep their place (ADR 0012).
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}]",
                    $"Building '{building.Id}' level {level + 1} has less storage or capacity than level {level}."));
            }

            for (int i = 0; i < levelDef.Cost.Count; i++)
            {
                string path = $"$.items[{index}].levels[{level}].cost[{i}].item";
                CheckTarget<ItemDef>(file, path, building.Id, levelDef.Cost[i].Item, "item", byId, errors);
                int first = FirstEntryOf(levelDef.Cost, levelDef.Cost[i].Item);
                if (first < i)
                {
                    // Paying checks and takes each entry on its own, so a repeated item would pass the check and fail the payment.
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, path,
                        $"Building '{building.Id}' level {level + 1} lists item '{levelDef.Cost[i].Item}' twice in its cost (entries {first} and {i}); put the total in one entry."));
                }
            }

            if (levelDef.Work is { } work)
            {
                CheckWork(file, index, level, building.Id, work, byId, errors);
                CheckWorkshopLevel(file, index, level, building, work, errors);
            }

            if (level > 0 && !IsSameWork(building.Levels[0].Work, levelDef.Work))
            {
                // An upgrade keeps the building's work: its output exists while it is upgraded and the saved output and
                // jobs name the item of the current level (EconomyRules.Restore, review of M3a).
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}].work",
                    $"Building '{building.Id}' level {level + 1} changes its work; every level needs the same job and item, or no level has work."));
            }

            if (levelDef.Garrison is { } garrison)
            {
                IReadOnlyList<string> professions = garrison.Professions ?? [];
                if (professions.Count == 0 || professions.Distinct(StringComparer.Ordinal).Count() != professions.Count)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}].garrison.professions",
                        $"Building '{building.Id}' level {level + 1}: a garrison takes at least one profession, each once."));
                }

                for (int p = 0; p < professions.Count; p++)
                {
                    CheckTarget<ProfessionDef>(file, $"$.items[{index}].levels[{level}].garrison.professions[{p}]", building.Id, professions[p], "profession", byId, errors);
                }
            }

            if (levelDef.Tavern is { } tavern)
            {
                // Wave 4b (Г4): the veteran comes as a soldier's profession.
                CheckTarget<ProfessionDef>(file, $"$.items[{index}].levels[{level}].tavern.veteranProfession", building.Id, tavern.VeteranProfession, "profession", byId, errors);
            }

            if (level > 0 && levelDef.Defense?.Kind != building.Levels[0].Defense?.Kind)
            {
                // A wall stays a wall over its levels: the siege layer keys the fortification by the building.
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}].defense",
                    $"Building '{building.Id}' level {level + 1} changes its defense kind; every level needs the same kind, or no level has defense."));
            }

            for (int i = 0; i < levelDef.Requirements.Count; i++)
            {
                RequirementDef requirement = levelDef.Requirements[i];
                string path = $"$.items[{index}].levels[{level}].requirements[{i}].value";
                if ((requirement.Kind is "building" or "hero_level") != (requirement.Count is not null))
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}].requirements[{i}].count",
                        $"'{building.Id}': a requirement has a count exactly when its kind is building or hero_level."));
                }

                if (requirement.Kind == "hero_level")
                {
                    CheckTarget<HeroBalanceDef>(file, path, building.Id, requirement.Value, "hero balance", byId, errors);
                }
                else if (requirement.Kind == "building")
                {
                    CheckTarget<BuildingDef>(file, path, building.Id, requirement.Value, "building", byId, errors);
                }
                else if (requirement.Kind is "era" or "population")
                {
                    CheckTarget<EraDef>(file, path, building.Id, requirement.Value, "era", byId, errors);
                }
                else if (byId.TryGetValue(requirement.Value, out IContentDef? found) && found is ProfessionDef { Kind: not "specialist" })
                {
                    errors.Add(new ContentError(ContentErrorKind.Reference, file, path, $"'{building.Id}' requires '{requirement.Value}', which is not a specialist profession."));
                }
                else
                {
                    CheckTarget<ProfessionDef>(file, path, building.Id, requirement.Value, "profession", byId, errors);
                }
            }
        }
    }

    // Outposts (P-58): a territory radius on every level or on none, never shrinking (a building inside must stay inside);
    // an outpost stands outside the center's territory, at any distance from the center (24.10.2026, P-75); a settlement
    // center, whose territory comes from the era, has no radius of its own.
    private static void CheckOutpost(string file, int index, BuildingDef building, List<ContentError> errors)
    {
        if (building.Levels.Count == 0)
        {
            return;
        }

        bool outpost = building.Levels[0].TerritoryRadius > 0;
        for (int level = 1; level < building.Levels.Count; level++)
        {
            int radius = building.Levels[level].TerritoryRadius;
            if ((radius > 0) != outpost || radius < building.Levels[level - 1].TerritoryRadius)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[{level}].territoryRadius",
                    $"Building '{building.Id}' level {level + 1}: territoryRadius must be given on every level or none, and never shrink."));
            }
        }

        bool center = string.Equals(building.Category, "settlement_center", StringComparison.Ordinal);
        if (outpost && (center || !building.OutsideTerritory))
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].levels[0].territoryRadius",
                $"Outpost '{building.Id}' (territoryRadius) must not be a settlement center and must set outsideTerritory."));
        }
    }

    // Settlement centers (FR-TECH-03): every level names the era it opens, the eras never fall over the levels, and a
    // center that replaces another names a different center type. Other buildings name neither.
    private static void CheckCenter(string file, int index, BuildingDef building, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        bool center = string.Equals(building.Category, "settlement_center", StringComparison.Ordinal);
        if (building.RaceVariantOf is { } variantOf)
        {
            string path = $"$.items[{index}].raceVariantOf";
            if (building.PlayerBuildable || string.Equals(variantOf, building.Id, StringComparison.Ordinal)
                || (byId.TryGetValue(variantOf, out IContentDef? variant) && variant is BuildingDef { PlayerBuildable: false }))
            {
                errors.Add(new ContentError(ContentErrorKind.Reference, file, path,
                    $"Building '{building.Id}': raceVariantOf is for a building the player cannot place and names one the player can place, not '{variantOf}'."));
            }
            else
            {
                CheckTarget<BuildingDef>(file, path, building.Id, variantOf, "building", byId, errors);
            }
        }

        if (building.Replaces is { } replaced)
        {
            string path = $"$.items[{index}].replaces";
            if (!center)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"Building '{building.Id}' is not a settlement center, so it replaces nothing."));
            }
            else if (string.Equals(replaced, building.Id, StringComparison.Ordinal)
                || (byId.TryGetValue(replaced, out IContentDef? found) && found is BuildingDef { Category: not "settlement_center" }))
            {
                errors.Add(new ContentError(ContentErrorKind.Reference, file, path, $"Center '{building.Id}' must replace another settlement center, not '{replaced}'."));
            }
            else
            {
                CheckTarget<BuildingDef>(file, path, building.Id, replaced, "building", byId, errors);
            }
        }

        int previous = 0;
        for (int level = 0; level < building.Levels.Count; level++)
        {
            string path = $"$.items[{index}].levels[{level}].era";
            string? era = building.Levels[level].Era;
            if (!center)
            {
                if (era is not null)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"Building '{building.Id}' is not a settlement center, so its levels open no era."));
                }

                continue;
            }

            if (era is null)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"Center '{building.Id}' level {level + 1} needs the era it opens."));
            }
            else if (byId.TryGetValue(era, out IContentDef? found) && found is EraDef def)
            {
                if (def.Order < previous)
                {
                    errors.Add(new ContentError(ContentErrorKind.Validation, file, path, $"Center '{building.Id}' level {level + 1} opens an earlier era than level {level}."));
                }

                previous = Math.Max(previous, def.Order);
            }
            else
            {
                CheckTarget<EraDef>(file, path, building.Id, era, "era", byId, errors);
            }
        }
    }

    // The work's own consistency and its items: the work's item, and for a mine the item of every vein kind.
    private static void CheckWork(string file, int index, int level, string building, WorkDef work, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        string path = $"$.items[{index}].levels[{level}].work";
        AddConsistency(file, index, work.CheckConsistency().Select(p => ($"levels[{level}].work.{p.Path}", p.Message)), errors);
        if (string.Equals(work.Job, JobTypes.Train, StringComparison.Ordinal))
        {
            // 24.10.2026: soldiers train at the garrison of a building (its garrison section), never as its work.
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"{path}.job", $"Building '{building}': no building work is 'train'; soldiers train at a garrison."));
        }

        if (work.Item is { } item)
        {
            CheckTarget<ItemDef>(file, $"{path}.item", building, item, "item", byId, errors);
        }

        if (work.IsMine)
        {
            foreach (Core.WorldGen.ResourceKind vein in Core.WorldGen.WorldNames.VeinKinds)
            {
                // A mine yields the item named like its vein's kind (Buildings.Mines.ItemOf).
                CheckTarget<ItemDef>(file, $"{path}.job", building, Core.WorldGen.WorldNames.VeinName(vein), "item", byId, errors);
            }
        }
    }

    // A workshop (25.10.2026, owner's decision): one worker at every level, and an upgrade never makes it slower.
    private static void CheckWorkshopLevel(string file, int index, int level, BuildingDef building, WorkDef work, List<ContentError> errors)
    {
        if (!work.IsCraft)
        {
            return;
        }

        string path = $"$.items[{index}].levels[{level}].work";
        if (work.Slots != 1)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"{path}.slots",
                $"Building '{building.Id}' level {level + 1}: a workshop has exactly one worker at every level, not {work.Slots}."));
        }

        if (level > 0 && building.Levels[level - 1].Work is { IsCraft: true, CraftSpeedPercent: { } before } && work.CraftSpeedPercent < before)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"{path}.craftSpeedPercent",
                $"Building '{building.Id}' level {level + 1} works slower ({work.CraftSpeedPercent}%) than level {level} ({before}%); an upgrade never slows a workshop."));
        }
    }

    private static void CheckRecipe(string file, int index, RecipeDef recipe, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        if (byId.TryGetValue(recipe.Building, out IContentDef? workshop) && workshop is BuildingDef { Levels.Count: > 0 } def
            && def.Levels[0].Work is not { IsCraft: true })
        {
            // Residents run a recipe only through the craft job of its building (JobRules.TryStartCraft).
            errors.Add(new ContentError(ContentErrorKind.Reference, file, $"$.items[{index}].building",
                $"Recipe '{recipe.Id}' names '{recipe.Building}', whose work is not the craft job."));
        }
        else
        {
            CheckTarget<BuildingDef>(file, $"$.items[{index}].building", recipe.Id, recipe.Building, "building", byId, errors);
        }
        foreach ((string name, IReadOnlyList<ItemAmountDef> list) in new[] { ("inputs", recipe.Inputs), ("outputs", recipe.Outputs) })
        {
            for (int i = 0; i < list.Count; i++)
            {
                CheckTarget<ItemDef>(file, $"$.items[{index}].{name}[{i}].item", recipe.Id, list[i].Item, "item", byId, errors);
            }
        }

        if (recipe.Specialist is not { } specialist)
        {
            return;
        }

        string path = $"$.items[{index}].specialist";
        if (byId.TryGetValue(specialist, out IContentDef? found) && found is ProfessionDef { Kind: not "specialist" })
        {
            errors.Add(new ContentError(ContentErrorKind.Reference, file, path, $"Recipe '{recipe.Id}' needs '{specialist}', which is not a specialist profession."));
        }
        else
        {
            CheckTarget<ProfessionDef>(file, path, recipe.Id, specialist, "profession", byId, errors);
        }
    }

    // Both levels without work, or both with the same job and item (slots, cycle and yield may differ).
    private static bool IsSameWork(WorkDef? first, WorkDef? other) =>
        first is null ? other is null
            : other is not null && string.Equals(first.Job, other.Job, StringComparison.Ordinal) && string.Equals(first.Item, other.Item, StringComparison.Ordinal);

    // Reports a Reference error when `target` is missing or is not a definition of type T.
    // The roles of recruiting (25.10.2026): each names a profession (once) and an item.
    // Wave 5b-1: the items of the ladder, the cauldron and the engines exist; an engine is a unit with an engine kind built at a building.
    private static void CheckSiege(string file, int index, SiegeBalanceDef siege, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        void Items(string path, IReadOnlyList<ItemAmountDef>? cost)
        {
            for (int i = 0; cost is not null && i < cost.Count; i++)
            {
                CheckTarget<ItemDef>(file, $"$.items[{index}].{path}[{i}].item", siege.Id, cost[i].Item, "item", byId, errors);
            }
        }

        Items("ladderCost", siege.LadderCost);
        if (siege.Oil is { } oil)
        {
            Items("oil.fitCost", oil.FitCost);
            Items("oil.pourCost", oil.PourCost);
        }

        for (int i = 0; i < siege.EngineList.Count; i++)
        {
            EngineDef engine = siege.EngineList[i];
            string path = $"$.items[{index}].engines[{i}]";
            CheckTarget<UnitDef>(file, $"{path}.unit", siege.Id, engine.Unit, "unit", byId, errors);
            CheckTarget<BuildingDef>(file, $"{path}.building", siege.Id, engine.Building, "building", byId, errors);
            Items($"engines[{i}].cost", engine.Cost);
            Items($"engines[{i}].shotCost", engine.ShotCost);
            if (engine.Era is { } era)
            {
                CheckTarget<EraDef>(file, $"{path}.era", siege.Id, era, "era", byId, errors);
            }

            if (byId.TryGetValue(engine.Unit, out IContentDef? unit) && unit is UnitDef { Engine: null })
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"{path}.unit", $"'{siege.Id}': '{engine.Unit}' is no siege engine (it has no engine kind)."));
            }
        }

        if (siege.BallistaFit is { } fit)
        {
            string fitPath = $"$.items[{index}].ballistaFit";
            CheckTarget<BuildingDef>(file, $"{fitPath}.tower", siege.Id, fit.Tower, "building", byId, errors);
            CheckTarget<UnitDef>(file, $"{fitPath}.unit", siege.Id, fit.Unit, "unit", byId, errors);
            Items("ballistaFit.fitCost", fit.FitCost);
            if (byId.TryGetValue(fit.Tower, out IContentDef? tower) && tower is BuildingDef { } towerDef && fit.TowerLevel > towerDef.Levels.Count)
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, $"{fitPath}.towerLevel", $"'{siege.Id}': '{fit.Tower}' has no level {fit.TowerLevel}."));
            }
        }
    }

    private static void CheckRecruits(string file, int index, CombatBalanceDef combat, Dictionary<string, IContentDef> byId, List<ContentError> errors)
    {
        IReadOnlyList<RecruitDef> recruits = combat.Soldiers!.Recruits ?? [];
        if (recruits.Count == 0)
        {
            errors.Add(new ContentError(ContentErrorKind.Validation, file, $"$.items[{index}].soldiers.recruits", $"'{combat.Id}': no role to recruit soldiers for."));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < recruits.Count; i++)
        {
            RecruitDef recruit = recruits[i];
            string path = $"$.items[{index}].soldiers.recruits[{i}]";
            CheckTarget<ProfessionDef>(file, path + ".profession", combat.Id, recruit.Profession, "profession", byId, errors);
            CheckTarget<ItemDef>(file, path + ".weapon", combat.Id, recruit.Weapon, "item", byId, errors);
            if (!seen.Add(recruit.Profession))
            {
                errors.Add(new ContentError(ContentErrorKind.Validation, file, path + ".profession", $"'{combat.Id}': a role names a profession twice."));
            }
        }
    }

    private static void CheckTarget<T>(string file, string path, string owner, string target, string what, Dictionary<string, IContentDef> byId, List<ContentError> errors)
        where T : IContentDef
    {
        if (!byId.TryGetValue(target, out IContentDef? found))
        {
            errors.Add(new ContentError(ContentErrorKind.Reference, file, path, $"'{owner}' references unknown id '{target}'."));
        }
        else if (found is not T)
        {
            errors.Add(new ContentError(ContentErrorKind.Reference, file, path, $"'{owner}' references '{target}', which is not a {what}."));
        }
    }

    // Index of the first entry of `cost` for `item` (ordinal comparison, like ids everywhere).
    private static int FirstEntryOf(IReadOnlyList<ItemAmountDef> cost, string item)
    {
        for (int i = 0; i < cost.Count; i++)
        {
            if (string.Equals(cost[i].Item, item, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
