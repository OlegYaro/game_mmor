using System.Globalization;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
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
                string? layout = CheckLayout(root, bar, size) ?? CheckNews(root, size);
                if (layout is not null)
                {
                    return layout;
                }

                heightBefore = Math.Max(heightBefore, bar.Size.Y);
            }

            if (CheckButtons(hud.Buttons) is { } buttonsProblem)
            {
                return buttonsProblem;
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

        foreach (string path in new[] { "Ui/Root/StorageWindow", "Ui/Root/ResidentsWindow", "Ui/Root/FactionsWindow", "Ui/Root/TradeWindow", "Ui/Root/ProductionWindow" })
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

    // A control's rectangle in the coordinates of its interface root (the root scales what it holds, so global sizes would lie).
    private static Rect2 Local(Control control) =>
        new(UiRoot.Of(control) is { } root ? root.GetGlobalTransform().AffineInverse() * control.GlobalPosition : control.GlobalPosition, control.Size);

    // The window buttons: seven icon buttons side by side in one row, each with its key badge; their size does not change when the
    // trade button shows the caravan's timer and the chief's shows «!».
    private static string? CheckButtons(WindowButtons buttons)
    {
        IReadOnlyList<Button> all = buttons.All;
        if (all.Count != 7)
        {
            return $"window buttons: {all.Count} buttons, expected 7";
        }

        foreach (Button button in all)
        {
            if (KitIds.Find<Badge>(button, "Key") is not { Visible: true } key || key.Text.Length != 1)
            {
                return $"window buttons: {button.Name} has no key badge";
            }

            if (button.TooltipText.Length == 0)
            {
                return $"window buttons: {button.Name} has no tooltip";
            }
        }

        buttons.SetCaravanHere(false);
        buttons.SetChief(1, false);
        buttons.GetParent<Container>().Notification((int)Container.NotificationSortChildren);
        Vector2[] before = all.Select(b => b.Size).ToArray();
        buttons.SetCaravanHere(true, 11);
        buttons.SetChief(3, true);
        buttons.Notification((int)Container.NotificationSortChildren);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Size != before[i])
            {
                return $"window buttons: {all[i].Name} changed from {before[i]} to {all[i].Size} with its badge";
            }

            if (i > 0 && (Math.Abs(all[i].Position.Y - all[0].Position.Y) > 0.5f || all[i].Position.X < all[i - 1].Position.X + all[i - 1].Size.X - 0.5f))
            {
                return $"window buttons: {all[i].Name} is not beside {all[i - 1].Name} in one row";
            }
        }

        if (!buttons.TradeBadgeText.Contains("11", StringComparison.Ordinal) || !buttons.HeroBadgeShown)
        {
            return $"window buttons: badges show '{buttons.TradeBadgeText}' and chief {buttons.HeroBadgeShown}";
        }

        buttons.SetCaravanHere(false);
        buttons.SetChief(1, false);
        if (buttons.TradeBadgeText.Length != 0 || buttons.HeroBadgeShown)
        {
            return "window buttons: the badges stay after the caravan left and the talent was chosen";
        }

        return null;
    }

    // The news feed: levels, the repeat counter, the cap, the order, no overlap with the bar and the herald's strip, and the fold
    // into the counter under a window that reaches into its place.
    private static string? CheckNews(GameRoot root, Vector2I size)
    {
        // The smoke scene has no overlay of the game's own: a host of its own sits on the interface root, like the game's.
        var hud = root.GetNode<Hud>("Ui/Root/Hud");
        Node ui = root.GetNode("Ui/Root");
        var toasts = new ToastHost { Name = "SmokeToasts" };
        ui.AddChild(toasts);
        toasts.Bind(ui, hud);
        try
        {
            return CheckFeed(root, toasts, hud, size);
        }
        finally
        {
            ui.RemoveChild(toasts);
            toasts.Free();
        }
    }

    private static string? CheckFeed(GameRoot root, ToastHost toasts, Hud hud, Vector2I size)
    {
        toasts.Clear();
        toasts.Show("ui.residents.toast.arrived");
        toasts.Show("ui.residents.toast.arrived");
        toasts.Show("ui.residents.toast.arrived");
        if (toasts.Notices is not [{ Times: 3, Level: NoticeLevel.News }])
        {
            return $"news at {size}: three equal messages gave {toasts.Notices.Count} notices (want one with ×3)";
        }

        toasts.Show("ui.residents.toast.food_shortage");
        toasts.Show("event.combat.hero_downed");
        toasts.Show("ui.toast.saved");
        IReadOnlyList<Notice> shown = toasts.Notices;
        if (shown.Count != 3 || shown[0].Level != NoticeLevel.Critical || shown[1].Level != NoticeLevel.Important || shown[2].Level != NoticeLevel.News)
        {
            return $"news at {size}: expected critical, important, news in the feed, got {string.Join(", ", shown.Select(n => n.Level))}";
        }

        hud.Bar.LayoutNow();
        Rect2 bar = Local(hud.Bar);
        Rect2 region = toasts.FeedRegion;
        if (bar.Intersects(region))
        {
            return $"news at {size}: the feed's place {region} lies on the top bar {bar}";
        }

        // The herald's strip, centred under the bar (where the director puts it), beside the feed and above the windows.
        if (root.Director is { } director)
        {
            float width = UiRoot.Of(toasts)?.Size.X ?? 0;
            var herald = new Rect2((width - HeraldBar.StripWidth) / 2, bar.End.Y + UiTheme.SpaceS, HeraldBar.StripWidth, director.Herald.GetCombinedMinimumSize().Y);
            if (herald.Intersects(region) || herald.Intersects(bar) || herald.End.Y > TopBar.ClearBelow)
            {
                return $"news at {size}: the herald's strip {herald} meets the feed {region}, the bar {bar} or the windows' zone (below {TopBar.ClearBelow})";
            }
        }

        // A window over the feed's place folds it; the counter stays above the windows' zone; closing the window opens the feed.
        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        storage.Open();
        toasts.RefreshFold();
        bool covered = Local(storage).Intersects(region);
        string? problem = null;
        if (toasts.Folded != covered)
        {
            problem = $"news at {size}: the window {Local(storage)} and the feed {region}: folded {toasts.Folded}, overlap {covered}";
        }
        else if (covered)
        {
            toasts.Show("ui.toast.saved");
            if (!toasts.Counter.Visible || toasts.Counter.OffsetTop + toasts.Counter.GetCombinedMinimumSize().Y > TopBar.ClearBelow || !toasts.Counter.Fact.Contains('1', StringComparison.Ordinal))
            {
                problem = $"news at {size}: the counter '{toasts.Counter.Fact}' is hidden, counts wrong or lies in the windows' zone";
            }
        }

        storage.Close();
        toasts.RefreshFold();
        if (problem is null && toasts.Folded)
        {
            problem = $"news at {size}: the feed stays folded after the window closed";
        }

        toasts.Clear();
        return problem;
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
        string people = string.Format(CultureInfo.InvariantCulture, resources.Tr("ui.res.people_short"), sim.World.Residents.Count, places);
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
