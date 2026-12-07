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
/// The top bar part of the smoke test (FR-UI-01, docs/research/resource-bar.md variant A; UI v2 wave 3, FINAL-SPEC §5.1–5.3): at
/// 1920×1080 and 1280×720 the bar is 40 high, its three parts (clock, resources, tools) and every slot lie side by side inside the
/// screen without touching each other, the bar stays above the windows and clear of the minimap, the dock of the five hubs stands
/// under it on the left; every catalog item in the backpack keeps the strip at eight slots and the bar as tall as before; the slots
/// show what Core says (<see cref="ResourceOverview"/> and the direct Core numbers); each slot's explanation lists its group's items
/// and its card shows the week, «Запас / Приход / Расход»; a price under the pointer (<see cref="CostHighlight"/>) lights the slots
/// «✓» or «✕»; the dock's hubs open and close their windows one at a time; a click on a slot opens the storage window, which lists
/// every catalog item. Returns null when everything passed, otherwise the reason.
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

            if ((CheckDock(root, hud.Dock) ?? CheckNeed(sim, resources)) is { } dockProblem)
            {
                return dockProblem;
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

                if (bar.Size.Y > heightBefore + 0.5f || resources.SlotCount != ItemUiGroups.All.Count + 3)
                {
                    return $"top bar: {sim.Content.Items.Count} items made the bar {bar.Size.Y} px tall (was {heightBefore}) with {resources.SlotCount} slots";
                }
            }

            return CheckValues(sim, resources) ?? CheckCard(hud) ?? CheckClick(root, resources, sim.Content.Items.Count);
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
        Rect2 buttons = bar.Tools.GetGlobalRect();
        Rect2 whole = bar.GetGlobalRect();
        string where = string.Create(CultureInfo.InvariantCulture, $"at {size.X}x{size.Y} (clock {clock}, resources {resources}, tools {buttons})");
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

        if (whole.End.Y > TopBar.ClearBelow || Math.Abs(bar.Size.Y - Tok.TopBarHeight) > 0.5f)
        {
            return $"top bar: {bar.Size.Y} px tall (want {Tok.TopBarHeight}) or reaches into the windows' zone (below {TopBar.ClearBelow}) {where}";
        }

        Rect2 dock = root.Hud.Dock.GetGlobalRect();
        if (dock.Intersects(whole) || dock.Position.X < 0 || dock.Size.X > Tok.DockWidth + 0.5f)
        {
            return $"top bar: the dock {dock} meets the bar or is wider than {Tok.DockWidth} " + where;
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

        foreach (string path in new[] { "Ui/Root/StorageWindow", "Ui/Root/ResidentsWindow", "Ui/Root/HeroWindow" })
        {
            // The window's frame from its anchors and offsets (a closed window's content is not laid out yet; a hub is anchored top left).
            var toggle = root.GetNode<ToggleWindow>(path);
            toggle.FitToScreen();
            var frame = new Rect2(new Vector2(toggle.AnchorLeft * screen.Size.X, toggle.AnchorTop * screen.Size.Y) + new Vector2(toggle.OffsetLeft, toggle.OffsetTop),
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

    // The dock (step 2 wave 2.6b): the build shelf and the three windows in one column under the bar, each with its key cap; the
    // badges change no size; a press opens the window's first page and lights it, another window's press closes it (one big window at a
    // time), a second press closes it; the window's pages switch by its page bar and the bar marks the page open.
    private static string? CheckDock(GameRoot root, HubDock dock)
    {
        IReadOnlyList<Button> all = dock.All;
        if (all.Count != 4)
        {
            return $"dock: {all.Count} buttons, expected 4 (the shelf and three windows)";
        }

        foreach (Button button in all)
        {
            if (KitIds.Find<KeyCap>(button, "Key") is not { Visible: true } key || key.Key.Length != 1)
            {
                return $"dock: {button.Name} has no key cap";
            }
        }

        dock.SetCaravanHere(false);
        dock.SetChief(1, false);
        Vector2[] before = all.Select(b => b.Size).ToArray();
        dock.SetCaravanHere(true, 11);
        dock.SetChief(3, true);
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Size != before[i])
            {
                return $"dock: {all[i].Name} changed from {before[i]} to {all[i].Size} with its badge";
            }

            if (i > 0 && (Math.Abs(all[i].Position.X - all[0].Position.X) > 0.5f || all[i].Position.Y < all[i - 1].Position.Y + all[i - 1].Size.Y - 0.5f))
            {
                return $"dock: {all[i].Name} is not under {all[i - 1].Name} in one column";
            }
        }

        if (!dock.CaravanBadgeText.Contains("11", StringComparison.Ordinal) || !dock.ChiefBadgeShown)
        {
            return $"dock: badges show '{dock.CaravanBadgeText}' and chief {dock.ChiefBadgeShown}";
        }

        dock.SetCaravanHere(false);
        dock.SetChief(1, false);
        if (dock.CaravanBadgeText.Length != 0 || dock.ChiefBadgeShown)
        {
            return "dock: the badges stay after the caravan left and the talent was chosen";
        }

        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        var residents = root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
        var hero = root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
        dock.Press(Hub.Chronicle);
        dock.Press(Hub.City);
        dock.Refresh();
        if (!storage.IsOpen || hero.IsOpen || dock.Active != Hub.City || !storage.Trade.IsOpen)
        {
            return $"dock: «Город» after «Летопись»: storage {storage.IsOpen}, chronicle {hero.IsOpen}, window {dock.Active}";
        }

        // «Город» is one window of three pages: its page bar stands in the head of every page and swaps them in place.
        if (storage.PageBar is not { } bar || residents.PageBar is null || root.Assignments?.PageBar is null
            || !bar.PageIds.SequenceEqual([GameRoot.StoragePage, GameRoot.AssignPage, GameRoot.ResidentsPage]) || bar.MarkedPage != GameRoot.StoragePage)
        {
            return $"dock: «Город» has no page bar of «Склад», «Назначения», «Люди» (pages '{string.Join(',', storage.PageBar?.PageIds ?? [])}', marked {storage.PageBar?.MarkedPage})";
        }

        bar.Press(GameRoot.ResidentsPage);
        dock.Refresh();
        if (!residents.IsOpen || storage.IsOpen || dock.Active != Hub.City || residents.PageBar!.MarkedPage != GameRoot.ResidentsPage)
        {
            return $"dock: the tab «Люди» of «Город»: residents {residents.IsOpen}, storage {storage.IsOpen}, window {dock.Active}";
        }

        dock.Press(Hub.City);
        dock.Refresh();
        if (residents.IsOpen || storage.IsOpen || dock.Active is not null)
        {
            return "dock: a second press on «Город» did not close it";
        }

        GD.Print("Smoke dock: the shelf and three windows, keys, badges, page bar, one window at a time OK");
        return null;
    }

    // «Чего не хватает»: a price of a little wood and of more gold than the treasury holds lights the wood slot «✓» (when there
    // is wood) and the gold slot «✕ have из need»; a stranger's clear changes nothing, the owner's puts both out.
    private static string? CheckNeed(CoreSimulation sim, ResourceBar resources)
    {
        long gold = sim.World!.Treasury;
        int asked = (int)Math.Min(int.MaxValue - 1, gold + 50);
        object owner = new();
        CostHighlight.Show(owner, [new CostLine("wood", 1), new CostLine("gold", asked)]);
        CostHighlight.Clear(new object());
        resources.RefreshNow();
        ResourceSlot wood = resources.SlotOf(ItemUiGroups.Wood)!;
        ResourceSlot money = resources.SlotOf(ItemUiGroups.Money)!;
        bool woodOk = sim.Content.TryGetId("wood", out DefId woodId) && Construction.CountAvailable(sim, woodId) >= 1;
        string? problem = null;
        if (wood.Need != (woodOk ? SlotNeed.Enough : SlotNeed.Lack) || money.Need != SlotNeed.Lack
            || !money.TagText.Contains(asked.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            problem = $"top bar: the price lit wood {wood.Need} '{wood.TagText}' and gold {money.Need} '{money.TagText}'";
        }

        CostHighlight.Clear(owner);
        resources.RefreshNow();
        if (problem is null && (wood.Need != SlotNeed.None || money.Need != SlotNeed.None || CostHighlight.Active))
        {
            problem = "top bar: the price stays lit after it was cleared";
        }

        return problem;
    }

    // The card of the food slot: the week's line has a value, the three columns are there; it hides again.
    private static string? CheckCard(Hud hud)
    {
        if (!hud.OpenCard(ItemUiGroups.Food) || hud.Card is not { Visible: true, Data: { } data } card)
        {
            return "top bar: the food slot's card did not open";
        }

        hud.HideCard();
        if (data.Week.Count == 0 || data.Columns.Count != 3 || data.Title.Length == 0 || data.Hint.Length == 0 || card.Visible)
        {
            return $"top bar: the food card shows {data.Week.Count} days, {data.Columns.Count} columns, title '{data.Title}' (still shown {card.Visible})";
        }

        return null;
    }

    // The news column (step 2 wave 2.6c, UX-17): levels, the repeat counter, the order (the critical pinned on top), the older plain news
    // folded into «Ещё сведений» and opened by it, the place on the right above the minimap clear of the bar, the herald and the letter as
    // rows of the director's column, and the fold into the counter under a window that reaches into its place.
    private static string? CheckNews(GameRoot root, Vector2I size)
    {
        // The smoke scene has no overlay of the game's own: a host of its own sits on the interface root, like the game's.
        var hud = root.GetNode<Hud>("Ui/Root/Hud");
        Node ui = root.GetNode("Ui/Root");
        var toasts = new ToastHost { Name = "SmokeToasts" };
        ui.AddChild(toasts);
        toasts.Bind(ui);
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
        if (toasts.Notices is not [{ Times: 3, Level: NoticeLevel.News }] || toasts.MoreLine.Visible)
        {
            return $"news at {size}: three equal messages gave {toasts.Notices.Count} notices (want one with ×3 and no «Ещё сведений»)";
        }

        toasts.Show("ui.residents.toast.food_shortage");
        toasts.Show("event.combat.hero_downed");
        toasts.Show("ui.toast.saved");
        IReadOnlyList<Notice> shown = toasts.ShownNotices;
        if (shown.Count != 3 || shown[0].Level != NoticeLevel.Critical || shown[1].Level != NoticeLevel.Important || shown[2].Level != NoticeLevel.News
            || shown[2].Times != 1)
        {
            return $"news at {size}: expected the critical, the important and the newest plain news in the column, got {string.Join(", ", shown.Select(n => n.Level))}";
        }

        // The older plain news (the newcomer ×3) folds into one line; a click opens it under the line and folds it again.
        if (!toasts.MoreLine.Visible || toasts.FoldedNews != 1 || !toasts.MoreLine.Fact.Contains('1', StringComparison.Ordinal))
        {
            return $"news at {size}: the older plain news is not folded into «Ещё сведений» ('{toasts.MoreLine.Fact}', folded {toasts.FoldedNews})";
        }

        toasts.ToggleMore();
        int opened = toasts.ShownNotices.Count;
        toasts.ToggleMore();
        if (opened != 4 || toasts.ShownNotices.Count != 3 || toasts.Expanded)
        {
            return $"news at {size}: «Ещё сведений» opened {opened} messages (want 4) and folded back to {toasts.ShownNotices.Count}";
        }

        hud.Bar.LayoutNow();
        Rect2 bar = Local(hud.Bar);
        Rect2 region = toasts.FeedRegion;
        Rect2 minimap = Local(root.GetNode<Control>("Ui/Root/MinimapSlot"));
        float canvas = UiRoot.Of(toasts)?.Size.X ?? 0;
        if (bar.Intersects(region) || region.Intersects(minimap) || Math.Abs(region.End.X - (canvas - Tok.SpaceL)) > 0.5f || region.End.Y > minimap.Position.Y)
        {
            return $"news at {size}: the column {region} is not on the right above the minimap {minimap}, or lies on the top bar {bar}";
        }

        // The herald and the letter are rows of the director's column, no strip or card in the middle of the screen.
        if (root.Director is { } director && (!director.Column.IsAncestorOf(director.Herald) || !director.Column.IsAncestorOf(director.Letter)))
        {
            return $"news at {size}: the herald or the letter is not in the news column";
        }

        // A window over the column's place folds its messages and the herald's row into the counter; a letter being read stays; closing the
        // window opens the column.
        var letter = new Label { Name = "SmokeLetter", Text = "letter" };
        var herald = new Label { Name = "SmokeHerald", Text = "herald" };
        toasts.Adopt(letter, pinned: true);
        toasts.Adopt(herald, pinned: false);
        if (!letter.IsVisibleInTree() || !herald.IsVisibleInTree())
        {
            return $"news at {size}: the adopted letter ({letter.IsVisibleInTree()}) or herald ({herald.IsVisibleInTree()}) is not shown in the open column";
        }

        var storage = root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
        storage.Open();
        toasts.RefreshFold();
        bool covered = Local(storage).Intersects(region);
        string? problem = null;
        if (toasts.Folded != covered)
        {
            problem = $"news at {size}: the window {Local(storage)} and the feed {region}: folded {toasts.Folded}, overlap {covered}";
        }
        else if (covered && (toasts.ShownNotices.Count > 0 || !letter.IsVisibleInTree() || herald.IsVisibleInTree()))
        {
            problem = $"news at {size}: the window {Local(storage)} covers the column, {toasts.ShownNotices.Count} messages still lie on it,"
                + $" the pinned letter shown {letter.IsVisibleInTree()}, the herald shown {herald.IsVisibleInTree()}";
        }
        else if (covered)
        {
            toasts.Show("ui.toast.saved");
            if (!toasts.Counter.Visible || !toasts.Counter.Fact.Contains('1', StringComparison.Ordinal))
            {
                problem = $"news at {size}: the counter '{toasts.Counter.Fact}' is hidden or counts wrong";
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
            string expected = (id == ItemUiGroups.Food ? overview.FoodStored : group.Value).ToString(CultureInfo.InvariantCulture);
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
        string food = days < 0 ? string.Empty : string.Format(CultureInfo.InvariantCulture, resources.Tr("ui.res.food_days"), days);
        int places = Housing.TotalFreePlaces(sim) + sim.World!.Residents.Values.ToArray().Count(r => r.Home != Core.Entities.EntityId.None);
        string people = string.Create(CultureInfo.InvariantCulture, $"{sim.World.Residents.Count}/{places}");
        if (resources.ValueText(ItemUiGroups.Wood) != wood.ToString(CultureInfo.InvariantCulture)
            || resources.ValueText(ItemUiGroups.Money) != gold.ToString(CultureInfo.InvariantCulture)
            || !resources.ExtraText(ItemUiGroups.Food).Contains(food, StringComparison.Ordinal) || resources.ValueText(ResourceBar.ResidentsSlot) != people)
        {
            return $"top bar: '{resources.ShownText}' differs from Core (wood {wood}, gold {gold}, food {food}, residents {people})";
        }

        // Wave 1a (UI-006; step 2 wave 2.3г: in units): the storage slot shows the items in the main storages of all they store, as
        // Core counts them, and its card says "Storage: N of M".
        StorageFill fill = StorageFill.Capture(sim);
        string units = fill.Capacity == 0 ? "—" : string.Create(CultureInfo.InvariantCulture, $"{fill.Used}/{fill.Capacity}");
        string total = string.Format(CultureInfo.InvariantCulture, resources.Tr("ui.res.storage.total"), fill.Used, fill.Capacity, fill.Permille / 10);
        string tip = resources.TooltipOf(ResourceBar.StorageSlot);
        if (resources.ValueText(ResourceBar.StorageSlot) != units || !tip.Contains(resources.Tr("ui.res.storage.rule"), StringComparison.Ordinal)
            || (fill.Capacity > 0 && !tip.Contains(total, StringComparison.Ordinal)))
        {
            return $"top bar: the storage slot shows '{resources.ValueText(ResourceBar.StorageSlot)}', Core says '{units}'";
        }

        // Wave 1a (ONB-003), step 2 wave 2.3a: the residents slot names the next wanderers and the three reasons.
        string rule = resources.Tr("ui.arrival.rule");
        if (!resources.TooltipOf(ResourceBar.ResidentsSlot).Contains(rule[..rule.IndexOf('{', StringComparison.Ordinal)], StringComparison.Ordinal)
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
