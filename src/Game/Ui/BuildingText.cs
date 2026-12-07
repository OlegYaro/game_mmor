using System.Globalization;
using System.Text;
using Core.Buildings;
using Core.Content;
using Godot;

namespace Game.Ui;

/// <summary>
/// Text helpers shared by the building panels: localization keys of buildings (name, description) and results, item lists,
/// requirement names, sizes and what a building gives.
/// </summary>
public static class BuildingText
{
    /// <summary>Key of the building name, <c>building.{id}.name</c>.</summary>
    public static string NameKey(string buildingId) => "building." + buildingId.Replace(':', '.') + ".name";

    /// <summary>Key of the building description, <c>building.{id}.desc</c> (the build menu's details column).</summary>
    public static string DescKey(string buildingId) => "building." + buildingId.Replace(':', '.') + ".desc";

    /// <summary>A footprint size, "2×3" (width × height in tiles).</summary>
    public static string SizeText(int width, int height) => string.Create(CultureInfo.InvariantCulture, $"{width}×{height}");

    /// <summary>Key of the build menu category, <c>ui.build.category.{category}</c>.</summary>
    public static string CategoryKey(string category) => "ui.build.category." + category;

    /// <summary>Key of the message for a building order outcome, <c>ui.build.result.{name}</c>.</summary>
    public static string ResultKey(BuildResult result) => "ui.build.result." + Construction.NameOf(result);

    /// <summary>Key of the name of a building state, <c>ui.inspector.state.{name}</c>.</summary>
    public static string StateKey(BuildingState state) => "ui.inspector.state." + Construction.NameOf(state);

    /// <summary>The translated name of an item, falling back to its id when the item is unknown.</summary>
    public static string ItemName(Node owner, ContentCatalog content, string itemId) =>
        content.TryGet(itemId, out ItemDef item) ? owner.Tr(item.EffectiveNameKey) : itemId;

    /// <summary>Appends "Wood 20, Stone 10" for <paramref name="items"/> to <paramref name="text"/>; "-" when empty.</summary>
    public static void AppendItems(StringBuilder text, Node owner, ContentCatalog content, IReadOnlyList<ItemAmountDef> items)
    {
        if (items.Count == 0)
        {
            text.Append('-');
            return;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0)
            {
                text.Append(", ");
            }

            text.Append(ItemName(owner, content, items[i].Item)).Append(' ').Append(items[i].Count.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>"Wood 20, Stone 10" for <paramref name="items"/>.</summary>
    public static string FormatItems(Node owner, ContentCatalog content, IReadOnlyList<ItemAmountDef> items)
    {
        var text = new StringBuilder();
        AppendItems(text, owner, content, items);
        return text.ToString();
    }

    /// <summary>Key of the name of an era, <c>era.{id}.name</c>.</summary>
    public static string EraKey(string eraId) => "era." + eraId + ".name";

    /// <summary>
    /// Why <paramref name="requirement"/> holds the building back (MVP i4: unavailable buildings show their reason): the
    /// era needed and the current one, the residents needed and the current number, or the specialist needed.
    /// </summary>
    public static string RequirementText(Node owner, Core.Sim.Simulation sim, RequirementDef requirement)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(requirement);
        return requirement.Kind switch
        {
            Construction.EraRequirement => Format(owner, "ui.build.reason.need_era", owner.Tr(EraKey(requirement.Value)), owner.Tr(EraKey(Construction.CurrentEra(sim).Id))),
            Construction.PopulationRequirement when sim.Content.TryGet(requirement.Value, out EraDef era) =>
                Format(owner, "ui.build.reason.need_population", era.MinPopulation, Construction.SettlementPopulation(sim)),
            Construction.SpecialistRequirement => Format(owner, "ui.build.reason.need_specialist", owner.Tr("profession." + requirement.Value + ".name")),
            Construction.BuildingRequirement => Format(owner, "ui.build.reason.need_building", owner.Tr(NameKey(requirement.Value)),
                requirement.Count ?? 1, Construction.CountFinished(sim, requirement.Value)),
            Construction.HeroLevelRequirement => Format(owner, "ui.build.reason.need_hero_level", requirement.Count ?? 1, Core.Heroes.ChiefRules.Level(sim)),
            Construction.ProsperityRequirement => Format(owner, "ui.build.reason.need_prosperity", requirement.Count ?? 0, Core.Economy.Prosperity.Of(sim)),
            _ => owner.Tr("ui.build.reason.requirement"),
        };
    }

    /// <summary>What <paramref name="requirement"/> asks for, whether met or not: "Era: Village", "Residents: 10", "Specialist: Smith", "Barracks ×1".</summary>
    public static string RequirementName(Node owner, ContentCatalog content, RequirementDef requirement)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(requirement);
        return requirement.Kind switch
        {
            Construction.EraRequirement => Format(owner, "ui.build.req.era", owner.Tr(EraKey(requirement.Value))),
            Construction.PopulationRequirement when content.TryGet(requirement.Value, out EraDef era) =>
                Format(owner, "ui.build.req.population", era.MinPopulation),
            Construction.SpecialistRequirement => Format(owner, "ui.build.req.specialist", owner.Tr("profession." + requirement.Value + ".name")),
            Construction.BuildingRequirement => Format(owner, "ui.build.req.building", owner.Tr(NameKey(requirement.Value)), requirement.Count ?? 1),
            Construction.HeroLevelRequirement => Format(owner, "ui.build.req.hero_level", requirement.Count ?? 1),
            Construction.ProsperityRequirement => Format(owner, "ui.build.req.prosperity", requirement.Count ?? 0),
            _ => owner.Tr("ui.build.reason.requirement"),
        };
    }

    /// <summary>
    /// What the first level of <paramref name="def"/> gives, one line each: places to live, storage in units, work places and
    /// what the work yields (the recipes for a workshop, the vein for a mine), a fortification, a garrison, the era a center
    /// opens. "-" when it gives none of these.
    /// </summary>
    public static string Gives(Node owner, ContentCatalog content, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(def);
        BuildingLevelDef level = def.Levels[0];
        var lines = new List<string>();
        if (level.Capacity > 0)
        {
            lines.Add(Format(owner, "ui.build.gives.housing", level.Capacity));
        }

        if (level.Storage > 0)
        {
            lines.Add(Format(owner, "ui.build.gives.storage", level.Storage));
        }

        if (level.Work is { } work)
        {
            string yields;
            if (work.IsCraft)
            {
                var outputs = content.Recipes.Where(r => r.Building == def.Id).SelectMany(r => r.Outputs).Select(o => ItemName(owner, content, o.Item)).Distinct();
                yields = string.Join(", ", outputs);
            }
            else if (work.IsMine)
            {
                yields = owner.Tr("ui.build.gives.vein");
            }
            else
            {
                yields = work.Item is null ? string.Empty
                    : string.Create(CultureInfo.InvariantCulture, $"{ItemName(owner, content, work.Item)} {work.Yield ?? 1}");
            }

            lines.Add(Format(owner, "ui.build.gives.work", work.Slots, yields));
        }

        if (level.Defense is { } defense)
        {
            lines.Add(Format(owner, "ui.build.gives.defense", defense.Hp, defense.Defense));
        }

        if (level.Garrison is { } garrison)
        {
            lines.Add(Format(owner, "ui.build.gives.garrison", garrison.Slots, owner.Tr("profession." + garrison.Profession + ".name")));
        }

        if (level.Era is { } eraId)
        {
            lines.Add(Format(owner, "ui.build.gives.era", owner.Tr(EraKey(eraId))));
        }

        if (Construction.IsCenter(def))
        {
            lines.Add(owner.Tr("ui.build.gives.territory"));
        }

        return lines.Count == 0 ? "-" : string.Join('\n', lines);
    }

    /// <summary>
    /// What the first level of <paramref name="def"/> gives in one short line for a card («Жильё: 2», «Овощи ×4», «→ Хлеб»): the
    /// first thing of the work's yield, the housing, the storage, a fortification, a garrison, the era a center opens, the
    /// territory. Empty when it gives none of these; <see cref="Gives"/> has them all.
    /// </summary>
    public static string GivesShort(Node owner, ContentCatalog content, BuildingDef def)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(def);
        BuildingLevelDef level = def.Levels[0];
        if (level.Work is { } work)
        {
            if (work.IsCraft)
            {
                var outputs = content.Recipes.Where(r => r.Building == def.Id).SelectMany(r => r.Outputs).Select(o => ItemName(owner, content, o.Item)).Distinct();
                return Format(owner, "ui.build.short.craft", string.Join(", ", outputs));
            }

            return work.IsMine ? owner.Tr("ui.build.short.vein")
                : work.Item is null ? string.Empty
                : Format(owner, "ui.build.short.yield", ItemName(owner, content, work.Item), work.Yield ?? 1);
        }

        if (level.Capacity > 0)
        {
            return Format(owner, "ui.build.short.housing", level.Capacity);
        }

        if (level.Storage > 0)
        {
            return Format(owner, "ui.build.short.storage", level.Storage);
        }

        if (level.Defense is { } defense)
        {
            return Format(owner, "ui.build.short.defense", defense.Hp);
        }

        if (level.Garrison is { } garrison)
        {
            return Format(owner, "ui.build.short.garrison", garrison.Slots);
        }

        if (level.Era is { } eraId)
        {
            return Format(owner, "ui.build.short.era", owner.Tr(EraKey(eraId)));
        }

        return Construction.IsCenter(def) ? owner.Tr("ui.build.short.territory") : string.Empty;
    }

    /// <summary>
    /// Step 3a (A1-03, A1-16): what a site waiting to start waits for, «расчистка: 3 · ждёт: Дерево 8» (the parts it has; empty when it
    /// waits for nothing).
    /// </summary>
    public static string WaitingText(Node owner, ContentCatalog content, int clearing, IReadOnlyList<ItemAmountDef> missing)
    {
        var parts = new List<string>(2);
        if (clearing > 0)
        {
            parts.Add(Format(owner, "ui.build.wait.clearing", clearing));
        }

        if (missing.Count > 0)
        {
            parts.Add(Format(owner, "ui.build.wait.materials", FormatItems(owner, content, missing)));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Seconds a number of ticks takes at the content's tick rate, rounded up.</summary>
    public static int Seconds(ContentCatalog content, int ticks) => (ticks + content.Time.TicksPerSecond - 1) / content.Time.TicksPerSecond;

    /// <summary>Translates <paramref name="key"/> and fills its <c>{0}</c>, <c>{1}</c> placeholders.</summary>
    public static string Format(Node owner, string key, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, owner.Tr(key), args);
}
