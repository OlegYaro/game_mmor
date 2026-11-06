using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>
/// The Kit components in the engine (iteration 2, В2, ADR 0032): built under an interface root, each is found by its stable id
/// and takes the shared theme; a disabled button must name its reason; a locked card cannot be chosen; a short price is red; the
/// stepper clamps; the segments report the choice; a long list builds only the rows in view, a short one every row; a Kit window
/// takes its width from its class and names its key on the cross. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class KitSmoke
{
    /// <summary>Builds every component under <paramref name="root"/> (removed before returning) and checks them.</summary>
    public static string? Check(UiRoot root, SimulationHost host)
    {
        var box = new VBoxContainer { Name = "KitSmoke" };
        root.AddChild(box);
        try
        {
            return Run(box, root, host);
        }
        finally
        {
            root.RemoveChild(box);
            box.QueueFree();
        }
    }

    private static string? Run(VBoxContainer box, UiRoot root, SimulationHost host)
    {
        var primary = new KitButton("KitPrimary", ButtonKind.Primary, "ui.menu.back");
        var icon = new KitButton("KitIcon", ButtonKind.Icon);
        icon.SetKey("B");
        var panel = new KitPanel("KitPanel", PanelKind.Inset);
        var header = new KitHeader("KitHeader", "ui.settings.title") { Count = "3" };
        var tabs = new KitTabBar("KitTabs");
        tabs.Add("TabA", "ui.settings.language");
        tabs.Add("TabB", "ui.settings.volume");
        var chip = new ResourceChip("KitChip", ChipKind.Cost);
        chip.SetCost(20, 5);
        var card = new BuildingCard("KitCard");
        card.Fill("house", null, [new CardCost(null, 20, 5)], "+2", 1, null, 3, 4);
        var stepper = new Stepper("KitStepper", 0, 10, 5);
        var segmented = new Segmented("KitModes", ["ui.kit.empty", "ui.kit.locked"]);
        var bar = new Bar("KitBar", Bar.KindFor(850));
        bar.Set(85, 100);
        var badge = new Badge("KitBadge", BadgeKind.Alert);
        var status = new StatusLine("KitStatus");
        status.Set(StatusKind.Bad, "ui.kit.empty");
        var notice = new Notice("KitNotice", NoticeLevel.News, new string('a', Notice.MaxChars + 10));
        notice.Repeat();
        var recipe = new RecipeCard("KitRecipe", ["ui.kit.empty", "ui.kit.locked"], 100, 1);
        recipe.Set(new RecipeView([new RecipePart(null, 2)], new RecipePart(null, 1), "4 h", StatusKind.Good, "ok", 1, 10, string.Empty, 520, "4/10"));
        KitColumn[] columns = [new("ui.kit.empty", Tok.IconXl * 2, Expand: true, Sortable: true), new("ui.kit.locked", Tok.IconXl)];
        var longList = new KitList("KitLongList", columns);
        var shortList = new KitList("KitShortList", columns);
        panel.AddChild(header);
        foreach (Control c in new Control[] { primary, icon, panel, tabs, chip, card, stepper, segmented, bar, badge, status, notice, recipe, longList, shortList })
        {
            box.AddChild(c);
        }

        foreach (string id in new[] { "KitPrimary", "KitIcon", "KitPanel", "KitHeader", "KitTabs", "TabB", "KitChip", "KitCard", "KitStepper", "KitModes", "KitBar", "KitBadge", "KitStatus", "KitNotice", "KitRecipe", "KitLongList" })
        {
            if (KitIds.Find<Control>(root, id) is not { } found || UiRoot.Of(found) != root || found.GetThemeFont("font", "Label") is null)
            {
                return $"kit: '{id}' is not found by its id under the root or has no theme font";
            }
        }

        try
        {
            primary.Disable(string.Empty);
            return "kit: a button was disabled without a reason";
        }
        catch (ArgumentException)
        {
        }

        primary.Disable("ui.kit.locked");
        if (!primary.Disabled || primary.TooltipText != "ui.kit.locked" || !primary.ReasonLine.Visible)
        {
            return "kit: a disabled button does not show its reason";
        }

        if (!chip.IsShort || card.State != CardState.Short)
        {
            return $"kit: a price of 20 with 5 in the stores is not short (chip {chip.IsShort}, card {card.State})";
        }

        card.SetState(CardState.Locked, "ui.kit.locked");
        if (!card.Disabled || card.ButtonPressed)
        {
            return "kit: a locked card can be chosen";
        }

        long changed = -1;
        stepper.ValueChanged += v => changed = v;
        stepper.Press(up: true);
        stepper.Press(up: true);
        stepper.Press(up: true);
        if (stepper.Value != 10 || changed != 10)
        {
            return $"kit: the stepper went to {stepper.Value} past its maximum 10";
        }

        int chosen = -1;
        segmented.Chosen += i => chosen = i;
        segmented.Press(1);
        if (segmented.Selected != 1 || chosen != 1)
        {
            return "kit: the segments did not report the choice";
        }

        longList.SetItems(200, (row, i) => row.SetCell(0, i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        shortList.SetItems(Tok.List.VirtualizeFrom - 1, (row, i) => row.SetCell(0, "x"));
        if (longList.BuiltRows <= 0 || longList.BuiltRows >= 200 || shortList.BuiltRows != Tok.List.VirtualizeFrom - 1 || longList.RowOf(0)?.CellText(0) != "0")
        {
            return $"kit: the lists built {longList.BuiltRows} of 200 and {shortList.BuiltRows} of {Tok.List.VirtualizeFrom - 1} rows";
        }

        var window = new SmokeKitWindow();
        root.AddChild(window);
        window.Bind(host);
        window.Open();
        bool sized = window.CustomMinimumSize.X == Math.Min(Tok.WindowWidth(WindowClass.M), root.Size.X - (2 * Tok.WindowEdge));
        bool keyed = window.CloseButton.TooltipText.Contains(OS.GetKeycodeString(Key.F10), StringComparison.Ordinal);
        bool body = window.Body.GetChildCount() == 1 && window.Tabs?.Tabs.Count == 2;
        root.RemoveChild(window);
        window.QueueFree();
        if (!sized || !keyed || !body)
        {
            return $"kit: the window is not of class M ({sized}), does not name its key ({keyed}) or lost its body or tabs ({body})";
        }

        GD.Print($"Smoke kit: 16 components found by id under the root, reasons, locked card, stepper, segments, list of 200 built {longList.BuiltRows} rows OK");
        return null;
    }
}
