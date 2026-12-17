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

    /// <summary>
    /// Step 2 wave 2.4б (ADR 0041): the cart line of an outpost's card («Повозка: в 06:00», «в пути, ещё ~2 ч», «ждёт места на складе»,
    /// «нет дороги к складу»); empty for any other building.
    /// </summary>
    public string OutpostCartText { get; private set; } = string.Empty;

    private void ShowScene(Simulation sim, GameWorld world, BuildingDef def, Building building)
    {
        ContentCatalog content = sim.Content;
        _fix = null;
        OutpostCartText = string.Empty;
        Godot.Texture2D? icon = WorkshopUi.BuildingIcon(def.Id);
        bool own = building.Settlement == Building.PlayerSettlement;
        if (Blueprints.StatusOf(sim, Selected) is { } waiting)
        {
            // Step 3a: a site waiting to start — its place in the queue and what it waits for (the trees to clear, the materials).
            _scene.Show("construct", "progress", 0);
            _ribbon.Set(StatusKind.Warn, icon, BuildingText.Format(this, "ui.card.state.waiting", waiting.Position, world.BlueprintQueue.Count),
                BuildingText.WaitingText(this, content, waiting.Clearing, waiting.Missing), string.Empty, -1, false);
            _mark.Set(StatusKind.Warn, MarkGlyph.Icon, icon);
            return;
        }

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

        if (_dwell.Visible && Core.Army.WoundedRules.BedsOf(sim, Selected) is > 0 and int beds)
        {
            // Step 4, wave 4.17 (A3-29): the infirmary's ribbon counts its beds.
            int taken = Core.Army.WoundedRules.BedsTaken(sim, Selected);
            _ribbon.Set(taken >= beds ? StatusKind.Warn : StatusKind.Info, icon, BuildingText.Format(this, "ui.card.beds", taken, beds), string.Empty, string.Empty, -1, false);
            _mark.Set(StatusKind.Good, MarkGlyph.Icon, icon);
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
            // Step 2 wave 2.3г: "Storage: N of M" in units; amber from 90 %, red when full, with the warning in words.
            int stored = Storages.TotalStored(world, Selected);
            int capacity = Storages.CapacityOf(content, building);
            int permille = capacity == 0 ? 0 : (int)Math.Min(1000, (long)stored * 1000 / capacity);
            Advice.StorageAlert alert = StorageAlertOf(stored, capacity);
            StatusKind kind = alert == Advice.StorageAlert.Full ? StatusKind.Bad : alert == Advice.StorageAlert.AlmostFull ? StatusKind.Warn : StatusKind.Good;
            _ribbon.Set(kind, icon, BuildingText.Format(this, StorageFillKey, stored, capacity), StorageWarning(stored, capacity) is { } warning ? Tr(warning) : string.Empty,
                Percent(permille), capacity == 0 ? -1 : permille, false);
            _mark.Set(kind, MarkGlyph.Icon, icon);
            return;
        }

        _ribbon.Set(StatusKind.Good, icon, Tr("ui.card.state.active"), string.Empty, string.Empty, -1, false);
        _mark.Set(StatusKind.Good, MarkGlyph.Icon, icon);
    }

    // The line of a building with work: what it makes, or why it stands and the remedy.
    private void ShowWorkState(Simulation sim, GameWorld world, BuildingDef def, Godot.Texture2D? icon)
    {
        ContentCatalog content = sim.Content;
        if (_garrison && Outposts.IsOutpost(def))
        {
            ShowOutpost(sim, world, icon);
            return;
        }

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
            // A workshop whose product is at its «держать N» is no problem: the hold is right above, in the card.
            bool keep = _reason == "limit_reached" && _recipe is not null;
            StatusKind kind = keep ? StatusKind.Info : _reason == "limit_reached" ? StatusKind.Warn : StatusKind.Bad;
            _fix = keep ? null : Remedy(sim, world, _reason);
            _ribbon.Set(kind, icon, _statusText ?? string.Empty, string.Empty, string.Empty, -1, _fix is not null);
            _mark.Set(keep ? StatusKind.Info : kind, keep ? MarkGlyph.Check : MarkGlyph.Pause, icon);
            return;
        }

        if (_statusText is not null)
        {
            // The forge without its smith: it works, but the player should know.
            _fix = () => AssignmentsRequested?.Invoke(Selected);
            _ribbon.Set(StatusKind.Warn, icon, _statusText, string.Empty, string.Empty, -1, true);
            _mark.Set(StatusKind.Warn, MarkGlyph.Check, icon);
            return;
        }

        if (_recipe is { } recipe)
        {
            int permille = WorkshopProgress.Of(sim, Selected)?.Permille ?? 0;
            string item = BuildingText.ItemName(this, content, recipe.Output.Item);
            _ribbon.Set(StatusKind.Good, WorkshopUi.ItemIcon(recipe.Output.Item), BuildingText.Format(this, "ui.card.state.making", item), _modeText.Text, Percent(permille), permille, false);
        }
        else
        {
            _ribbon.Set(StatusKind.Good, icon, Tr("ui.card.state.working"), BuildingText.Format(this, "ui.production.counter", _crewCount, _slotCount), string.Empty, -1, false);
        }

        _mark.Set(StatusKind.Good, MarkGlyph.Check, icon);
    }

    // Step 2 wave 2.4б (ADR 0041, replaces the plaque «аванпост полон»): an outpost's line is its stock «Склад аванпоста: N из 500»
    // with the fill bar, and under it its cart; red without a road, amber while the cart waits for room or the stock fills up.
    private void ShowOutpost(Simulation sim, GameWorld world, Godot.Texture2D? icon)
    {
        int stored = Storages.TotalStored(world, Selected);
        int capacity = Storages.CapacityOf(sim.Content, world.Buildings.Get(Selected));
        int permille = capacity == 0 ? 0 : (int)Math.Min(1000, (long)stored * 1000 / capacity);
        OutpostCartStatus cart = OutpostCarts.StatusOf(sim, Selected);
        OutpostCartText = CartLine(sim, cart);
        Advice.StorageAlert alert = StorageAlertOf(stored, capacity);
        StatusKind kind = cart.State == OutpostCartState.NoRoad ? StatusKind.Bad
            : cart.State == OutpostCartState.WaitsForRoom || alert != Advice.StorageAlert.None ? StatusKind.Warn
            : StatusKind.Good;
        _ribbon.Set(kind, icon, BuildingText.Format(this, "ui.inspector.outpost.fill", stored, capacity), OutpostCartText, Percent(permille),
            capacity == 0 ? -1 : permille, false);
        _mark.Set(kind, MarkGlyph.Icon, icon);
    }

    // The words of an outpost's cart.
    private string CartLine(Simulation sim, OutpostCartStatus cart)
    {
        long hour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        return cart.State switch
        {
            OutpostCartState.OnRoad => BuildingText.Format(this, "ui.inspector.outpost.cart_road", Math.Max(1, (cart.Tick - sim.Tick + hour - 1) / hour)),
            OutpostCartState.WaitsForRoom => Tr("ui.inspector.outpost.cart_waits"),
            OutpostCartState.NoRoad => Tr("ui.inspector.outpost.cart_no_road"),
            _ => BuildingText.Format(this, "ui.inspector.outpost.cart_at",
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{sim.Content.Economy.OutpostCart.Hour:D2}:00")),
        };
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

    /// <summary>Key of a storage's "Storage: N of M" line (step 2 wave 2.3г: its capacity in units).</summary>
    internal const string StorageFillKey = "ui.inspector.storage_fill";

    // The warning share of one storage (data/ui/goals.json alerts: amber from 90 %, red when full); none without the goals data.
    private static Advice.StorageAlert StorageAlertOf(int stored, int capacity) =>
        AdvisorConfig.Shared is { } advisor ? Advice.StorageAlerts.WarningOf(advisor.Alerts, stored, capacity) : Advice.StorageAlert.None;

    // The words of that warning ("almost full", "full"), or null.
    private static string? StorageWarning(int stored, int capacity) => StorageAlertOf(stored, capacity) switch
    {
        Advice.StorageAlert.Full => "ui.inspector.storage_full",
        Advice.StorageAlert.AlmostFull => "ui.inspector.storage_almost",
        _ => null,
    };

    private static string Percent(int permille) => (Math.Clamp(permille, 0, 1000) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + " %";
}
