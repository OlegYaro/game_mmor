using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;
using Game.Ui.Card;
using Game.Ui.Kit;

namespace Game.Ui;

/// <summary>
/// The scene and the state line of the building card (UI v2 wave 4, CONTROLS §4.1 п. 2–3 and §5): which looped scene the building
/// shows (the forge's sword, bow or sleep by its recipe and whether it works; the mill, the sawmill, the field, the bakery working or
/// idle; a house by day or night; the barracks drilling; the town hall; a building site at its progress; a scene of its category for
/// the rest), the round mark of the head, and the line over the scene's foot: what it does with the progress, or why it stands in red —
/// a click leads to the remedy (no workers: «Назначения»; an input missing: the building that makes it; a full store: the storage).
/// </summary>
public partial class InspectorPanel
{
    private const int NightFrom = 21;
    private const int DayFrom = 6;

    private void ShowScene(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        ContentCatalog content = sim.Content;
        _fix = null;
        Godot.Texture2D? icon = WorkshopUi.BuildingIcon(def.Id);
        bool own = building.Settlement == Building.PlayerSettlement;
        if (building.State != BuildingState.Active)
        {
            int permille = Construction.ProgressPermille(content, building);
            _scene.Show("construct", "progress", permille / 10);
            string detail = BuildingStatuses.Of(sim, Selected) is { Kind: BuildingStatusKind.Building } site
                ? site.Count == 0 ? Tr("ui.inspector.status.no_helpers") : BuildingText.Format(this, "ui.inspector.status.helpers", site.Count)
                : string.Empty;
            string left = BuildingText.Format(this, "ui.card.seconds_left", BuildingText.Seconds(content, building.TicksLeft));
            _ribbon.Set(StatusKind.Info, icon, Tr("ui.card.state." + Construction.NameOf(building.State)), detail.Length > 0 ? detail : left,
                Percent(permille), permille, false);
            _mark.Set(StatusKind.Info, MarkGlyph.Icon, icon);
            return;
        }

        (string scene, string state) = SceneOf(sim, world, def, building);
        _scene.Show(scene, state);
        if (!own)
        {
            _ribbon.Set(StatusKind.Muted, icon, Tr("ui.card.state.foreign"), string.Empty, string.Empty, -1, false);
            _mark.Set(StatusKind.Muted, MarkGlyph.Icon, icon);
            return;
        }

        if (_work.Visible)
        {
            ShowWorkState(sim, world, def, icon);
            return;
        }

        if (_dwell.Visible)
        {
            int capacity = Construction.LevelOf(content, building).Capacity;
            int dwellers = _dwellSlots.Count(s => s.Visible && !s.Empty);
            _ribbon.Set(dwellers >= capacity ? StatusKind.Good : StatusKind.Info, icon, BuildingText.Format(this, "ui.card.state.dwellers", dwellers, capacity),
                state == "night" ? Tr("ui.card.state.night") : Tr("ui.card.state.day"), string.Empty, -1, false);
            _mark.Set(StatusKind.Good, MarkGlyph.Icon, icon);
            return;
        }

        if (Construction.IsStorage(def) && world.Inventories.Has(Selected))
        {
            Core.Heroes.Inventory stock = world.Inventories.Get(Selected);
            int stacks = def.Levels[building.Level - 1].Storage;
            _ribbon.Set(stock.UsedStacks >= stacks ? StatusKind.Warn : StatusKind.Good, icon, BuildingText.Format(this, "ui.inspector.stacks", stock.UsedStacks, stacks),
                string.Empty, Percent(stacks == 0 ? 0 : stock.UsedStacks * 1000 / stacks), stacks == 0 ? -1 : stock.UsedStacks * 1000 / stacks, false);
            _mark.Set(StatusKind.Good, MarkGlyph.Icon, icon);
            return;
        }

        _ribbon.Set(StatusKind.Good, icon, Tr("ui.card.state.active"), string.Empty, string.Empty, -1, false);
        _mark.Set(StatusKind.Good, MarkGlyph.Icon, icon);
    }

    // The line of a building with work: what it makes, or why it stands and the remedy.
    private void ShowWorkState(Simulation sim, GameWorld world, BuildingDef def, Godot.Texture2D? icon)
    {
        ContentCatalog content = sim.Content;
        if (_garrison)
        {
            StatusKind kind = _crewCount >= _slotCount ? StatusKind.Good : StatusKind.Info;
            bool rule = _statusText is not null;
            _ribbon.Set(rule ? StatusKind.Warn : kind, icon, rule ? _statusText! : BuildingText.Format(this, "ui.card.state.garrison", _crewCount, _slotCount),
                string.Empty, string.Empty, -1, rule);
            _fix = rule ? () => AssignmentsRequested?.Invoke(Selected) : null;
            _mark.Set(rule ? StatusKind.Warn : kind, MarkGlyph.Icon, icon);
            return;
        }

        if (_reason is not null)
        {
            bool keep = _reason == WorkshopUi.KeepReached;
            StatusKind kind = keep ? StatusKind.Info : _reason == "limit_reached" ? StatusKind.Warn : StatusKind.Bad;
            _fix = Remedy(sim, world, _reason);
            _ribbon.Set(kind, icon, _statusText ?? string.Empty, string.Empty, string.Empty, -1, _fix is not null);
            _mark.Set(keep ? StatusKind.Info : kind, keep ? MarkGlyph.Check : MarkGlyph.Pause, icon);
            return;
        }

        if (_statusText is not null)
        {
            // The forge without its smith, the outpost's convoy: it works, but the player should know.
            _fix = () => AssignmentsRequested?.Invoke(Selected);
            _ribbon.Set(StatusKind.Warn, icon, _statusText, string.Empty, string.Empty, -1, true);
            _mark.Set(StatusKind.Warn, MarkGlyph.Check, icon);
            return;
        }

        if (_recipe is { } recipe)
        {
            int permille = WorkshopProgress.Of(sim, Selected)?.Permille ?? 0;
            string item = BuildingText.ItemName(this, content, recipe.Output.Item);
            string detail = OrderMode switch
            {
                WorkshopUi.ModeMake => BuildingText.Format(this, "ui.production.counter", _shop.Ordered - _shop.Remaining, _shop.Ordered),
                WorkshopUi.ModeKeep => BuildingText.Format(this, "ui.card.mode.keep", _shop.Keep),
                _ => Tr("ui.card.mode.unlimited"),
            };
            _ribbon.Set(StatusKind.Good, WorkshopUi.ItemIcon(recipe.Output.Item), BuildingText.Format(this, "ui.card.state.making", item), detail, Percent(permille), permille, false);
        }
        else
        {
            _ribbon.Set(StatusKind.Good, icon, Tr("ui.card.state.working"), BuildingText.Format(this, "ui.production.counter", _crewCount, _slotCount), string.Empty, -1, false);
        }

        _mark.Set(StatusKind.Good, MarkGlyph.Check, icon);
    }

    // What a click on the reason does: «Назначения» for a missing worker, the maker of a missing input, the storage for a full store.
    private Action? Remedy(Simulation sim, GameWorld world, string reason)
    {
        EntityId building = Selected;
        switch (reason)
        {
            case "no_workers":
                return () => AssignmentsRequested?.Invoke(building);
            case "storage_full":
            case "limit_reached":
                return () => StorageRequested?.Invoke();
            case "no_inputs":
                string? item = WorkshopUi.WaitedItem(sim, building) ?? _recipe?.Inputs.FirstOrDefault()?.Item;
                EntityId maker = item is null ? EntityId.None : MakerOf(sim, world, item);
                return maker != EntityId.None ? () => SelectRequested?.Invoke(maker) : () => StorageRequested?.Invoke();
            default:
                return null;
        }
    }

    // The player's finished building that makes `item` (a workshop's recipe, a field's or a mine's work), or none.
    private static EntityId MakerOf(Simulation sim, GameWorld world, string item)
    {
        ContentCatalog content = sim.Content;
        foreach (EntityId entity in world.Buildings.Entities)
        {
            Building b = world.Buildings.Get(entity);
            if (b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active)
            {
                continue;
            }

            if (world.Workshops.TryGet(entity, out Workshop shop) && string.Equals(content.Get<RecipeDef>(shop.Recipe).Output.Item, item, StringComparison.Ordinal))
            {
                return entity;
            }

            if (string.Equals(Construction.LevelOf(content, b).Work?.Item, item, StringComparison.Ordinal))
            {
                return entity;
            }
        }

        return EntityId.None;
    }

    // The scene of a finished building and its state.
    private (string Scene, string State) SceneOf(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        bool works = _work.Visible && _reason is null && (_crewCount > 0 || _garrison);
        string scene = def.Id switch
        {
            "mill" => "mill",
            "bakery" => "bakery",
            "house" => "house",
            "town_hall" or "campfire" => "hall",
            _ => def.Category switch
            {
                "crafting" => "forge",
                "food" => def.Levels[0].Work is not null ? "field" : "hall",
                "extraction" => "sawmill",
                "housing" => "house",
                "military" or "defense" => "barracks",
                _ => "hall",
            },
        };
        string state = scene switch
        {
            "forge" => !works ? "sleep" : _recipe is { } r && r.Output.Item.Contains("bow", StringComparison.Ordinal) ? "bow" : "sword",
            "house" => sim.Calendar.At(sim.Tick).Hour is >= DayFrom and < NightFrom ? "day" : "night",
            "barracks" => works && _crewCount > 0 ? "drill" : "idle",
            "hall" => "idle",
            _ => works ? "work" : "idle",
        };
        return (scene, state);
    }

    private static string Percent(int permille) => (Math.Clamp(permille, 0, 1000) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + " %";
}
