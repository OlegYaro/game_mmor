using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The top bar part of the smoke test (FR-UI-01, docs/research/resource-bar.md variant A): at 1920×1080 and 1280×720 the bar's
/// three parts (clock, resources, window buttons) and every slot lie side by side inside the screen without touching each
/// other, the bar stays above the windows and clear of the minimap; every catalog item in the backpack keeps the strip at
/// eight slots and the bar as tall as before; the slots show what Core says (<see cref="ResourceOverview"/> and the direct
/// Core numbers); each slot's tooltip lists its group's items; a click on a slot opens the storage window, which lists every
/// catalog item. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class TopBarSmoke
{
    private static readonly Vector2I[] _windowSizes = [new(1920, 1080), new(1280, 720)];

    /// <summary>Runs the checks on a running game scene with a settlement.</summary>
    public static string? Check(SimulationHost host, GameRoot root)
    {
        Hud hud = root.Hud;
        TopBar bar = hud.Bar;
        ResourceBar resources = hud.Resources;
        CoreSimulation sim = host.Simulation;
        Window window = root.GetWindow();
        Vector2I original = window.Size;
        try
        {
            resources.RefreshNow();
            float heightBefore = 0;
            foreach (Vector2I size in _windowSizes)
            {
                window.Size = size;
                string? layout = CheckLayout(root, bar, size);
                if (layout is not null)
                {
                    return layout;
                }

                heightBefore = Math.Max(heightBefore, bar.Size.Y);
            }

            // Every catalog item in the backpack: still eight slots (wave 1a: the storage fill), the bar no taller and no wider.
            foreach (ItemDef item in sim.Content.Items)
            {
                host.Send(new GiveItemCommand(item.Id, 1));
            }

            sim.Step();
            resources.RefreshNow();
            foreach (Vector2I size in _windowSizes)
            {
                window.Size = size;
                string? layout = CheckLayout(root, bar, size);
                if (layout is not null)
                {
                    return "with every item: " + layout;
                }

                if (bar.Size.Y > heightBefore + 0.5f || resources.SlotCount != ItemUiGroups.All.Count + 2)
                {
                    return $"top bar: {sim.Content.Items.Count} items made the bar {bar.Size.Y} px tall (was {heightBefore}) with {resources.SlotCount} slots";
                }
            }

            return CheckValues(sim, resources) ?? CheckClick(root, resources, sim.Content.Items.Count);
        }
        finally
        {
            window.Size = original;
        }
    }

    // The three parts and the slots side by side inside the screen, above the windows' top clear zone, clear of the minimap.
    private static string? CheckLayout(GameRoot root, TopBar bar, Vector2I size)
    {
        bar.LayoutNow();
        Rect2 screen = root.Hud.GetViewportRect();
        if (screen.Size.X < 1920 - 0.5f)
        {
            return $"top bar: at {size} the logical width is {screen.Size.X}, the layout assumes at least 1920";
        }

        Rect2 clock = bar.Clock.GetGlobalRect();
        Rect2 resources = bar.Resources.GetGlobalRect();
        Rect2 buttons = bar.Buttons.GetGlobalRect();
        Rect2 whole = bar.GetGlobalRect();
        string where = string.Create(CultureInfo.InvariantCulture, $"at {size.X}x{size.Y} (clock {clock}, resources {resources}, buttons {buttons})");
        if (clock.Size.X <= 0 || resources.Size.X <= 0 || buttons.Size.X <= 0)
        {
            return "top bar: a part has no width " + where;
        }

        if (Touch(clock, resources) || Touch(resources, buttons) || Touch(clock, buttons))
        {
            return "top bar: parts overlap " + where;
        }

        if (whole.Position.X < 0 || whole.End.X > screen.Size.X + 0.5f || buttons.End.X > screen.Size.X + 0.5f || clock.Position.X < 0)
        {
            return "top bar: leaves the screen " + where;
        }

        if (whole.End.Y > TopBar.ClearBelow)
        {
            return $"top bar: {whole.End.Y} px tall reaches into the windows' zone (below {TopBar.ClearBelow}) {where}";
        }

        Control? previous = null;
        foreach (Control slot in bar.Resources.SlotControls)
        {
            Rect2 r = slot.GetGlobalRect();
            if (!resources.Grow(0.5f).Encloses(r))
            {
                return $"top bar: slot {slot.Name} {r} sticks out of the strip " + where;
            }

            if (previous is not null && Touch(previous.GetGlobalRect(), r))
            {
                return $"top bar: slots {previous.Name} and {slot.Name} overlap " + where;
            }

            previous = slot;
        }

        var minimap = root.GetNode<Control>("Ui/Root/MinimapSlot");
        if (whole.Intersects(minimap.GetGlobalRect()))
        {
            return "top bar: overlaps the minimap " + where;
        }

        foreach (string path in new[] { "Ui/Root/StorageWindow", "Ui/Root/ResidentsWindow", "Ui/Root/FactionsWindow", "Ui/Root/TradeWindow" })
        {
            // The window's frame from its centre anchors and offsets (a closed window's content is not laid out yet).
            var toggle = root.GetNode<ToggleWindow>(path);
            toggle.FitToScreen();
            var frame = new Rect2((screen.Size / 2) + new Vector2(toggle.OffsetLeft, toggle.OffsetTop),
                new Vector2(toggle.OffsetRight - toggle.OffsetLeft, toggle.OffsetBottom - toggle.OffsetTop));
            if (whole.Intersects(frame))
            {
                return $"top bar: overlaps {path} {frame} " + where;
            }
        }

        return null;
    }

    // Overlap with a positive area (touching edges is fine).
    private static bool Touch(Rect2 a, Rect2 b) => a.Grow(-0.5f).Intersects(b.Grow(-0.5f));

    // Each slot shows what Core says, and each tooltip lists the group's items.
    private static string? CheckValues(CoreSimulation sim, ResourceBar resources)
    {
        ResourceOverview overview = ResourceOverview.Capture(sim);
        foreach (string id in ItemUiGroups.All)
        {
            ResourceGroup group = overview.Group(id)!;
            string expected = id == ItemUiGroups.Food
                ? (group.Value < 0 ? "—" : string.Format(CultureInfo.InvariantCulture, resources.Tr("ui.res.food_days"), group.Value))
                : group.Value.ToString(CultureInfo.InvariantCulture);
            if (resources.ValueText(id) != expected)
            {
                return $"top bar: slot {id} shows '{resources.ValueText(id)}', Core says '{expected}'";
            }

            string tooltip = resources.TooltipOf(id);
            foreach (ItemStock item in group.Items)
            {
                string name = resources.Tr(sim.Content.Get<ItemDef>(item.Item).EffectiveNameKey);
                if (!tooltip.Contains(name, StringComparison.Ordinal))
                {
                    return $"top bar: the {id} tooltip does not list {item.Id}: '{tooltip}'";
                }
            }
        }

        // The same numbers straight from Core, not through the overview.
        long wood = sim.Content.TryGetId("wood", out DefId woodId) ? Construction.CountAvailable(sim, woodId) : -1;
        long gold = sim.World?.Treasury ?? -1; // wave 1b: the treasury
        long days = FoodSupply.DaysLeft(sim);
        string food = days < 0 ? "—" : string.Format(CultureInfo.InvariantCulture, resources.Tr("ui.res.food_days"), days);
        int places = Housing.TotalFreePlaces(sim) + sim.World!.Residents.Values.ToArray().Count(r => r.Home != Core.Entities.EntityId.None);
        string people = string.Create(CultureInfo.InvariantCulture, $"{sim.World.Residents.Count}/{places}");
        if (resources.ValueText(ItemUiGroups.Wood) != wood.ToString(CultureInfo.InvariantCulture)
            || resources.ValueText(ItemUiGroups.Money) != gold.ToString(CultureInfo.InvariantCulture)
            || resources.ValueText(ItemUiGroups.Food) != food || resources.ValueText(ResourceBar.ResidentsSlot) != people)
        {
            return $"top bar: '{resources.ShownText}' differs from Core (wood {wood}, gold {gold}, food {food}, residents {people})";
        }

        // Wave 1a (UI-006): the storage slot shows the stacks in use of the main storages, as Core counts them.
        StorageFill fill = StorageFill.Capture(sim);
        string stacks = fill.Capacity == 0 ? "—" : string.Create(CultureInfo.InvariantCulture, $"{fill.Used}/{fill.Capacity}");
        if (resources.ValueText(ResourceBar.StorageSlot) != stacks || !resources.TooltipOf(ResourceBar.StorageSlot).Contains(resources.Tr("ui.res.storage.rule"), StringComparison.Ordinal))
        {
            return $"top bar: the storage slot shows '{resources.ValueText(ResourceBar.StorageSlot)}', Core says '{stacks}'";
        }

        // Wave 1a (ONB-003): the residents slot names the next wanderer and the terms of the chance.
        if (!resources.TooltipOf(ResourceBar.ResidentsSlot).Contains(resources.Tr("ui.goals.arrival.rule"), StringComparison.Ordinal)
            && sim.World!.Residents.Count < sim.Content.Economy.MaxResidents)
        {
            return "top bar: the residents tooltip does not explain the arrivals: " + resources.TooltipOf(ResourceBar.ResidentsSlot);
        }

        if (!resources.TooltipOf(ItemUiGroups.Money).Contains(string.Format(CultureInfo.InvariantCulture, resources.Tr("ui.res.tax"), overview.TaxPerDay), StringComparison.Ordinal))
        {
            return "top bar: the gold tooltip does not show the tax";
        }

        GD.Print($"Smoke top bar: {resources.ShownText} OK");
        return null;
    }

    // A click on a slot opens the storage window, which lists every catalog item.
    private static string? CheckClick(GameRoot root, ResourceBar resources, int catalog)
    {
        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        storage.Close();
        Control wood = resources.SlotControls.First(c => c.Name == ItemUiGroups.Wood);
        wood.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { Pressed = true, ButtonIndex = MouseButton.Left });
        if (!storage.IsOpen)
        {
            return "top bar: a click on the wood slot did not open the storage window";
        }

        storage.Refresh();
        int items = storage.ShownItems;
        storage.Close();
        return items == catalog ? null : $"top bar: the storage window lists {items} items, the catalog has {catalog}";
    }
}
