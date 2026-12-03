using Core.Combat;
using Core.Entities;
using Game.Battle;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;

namespace Game.Smoke;

/// <summary>
/// UI v2 wave 6 (CONTROLS §4.5, FINAL-SPEC §5.7, mockups 03_build, 05_info, 09_orders), on the town of the readability smoke: «Меню стройки:
/// кольцо» opens the build ring instead of the shelf (and the dock's «Город» too), the arc of a category lists its buildings, pointing at one
/// shows the hover card, a click starts the build mode; switching the setting while a menu is open swaps it live. With fighters selected the
/// ring of orders opens with Z, offers the city's seven orders with their keys, the centre counts them, pointing at an order lights its goal,
/// a refused order says why and stays, and «Держать» on the ring sends the hold; the group panel shows the same orders and lights the one
/// carried out. A click on a resident opens its mini-card (name, trade, «Сейчас»), «Сменить» opens «Назначения», the cross drops the
/// selection; «Плашки жителей у всех» gives every resident a plate. Leaves the settings as they were. Returns null when everything passed.
/// </summary>
public static class RingsSmoke
{
    /// <summary>Runs the checks on the game scene <paramref name="root"/> bound to <paramref name="host"/>.</summary>
    public static string? Check(SimulationHost host, GameRoot root)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(root);
        BuildMenuMode mode = UserSettings.BuildMenu;
        bool plates = UserSettings.PlatesForAll;
        try
        {
            return BuildRing(root) ?? OrderRing(host, root) ?? ResidentCard(host, root);
        }
        finally
        {
            UserSettings.SetBuildMenu(mode);
            UserSettings.SetPlatesForAll(plates);
            root.BuildRing?.Close();
            root.OrderRing?.Close();
            if (root.GetNode<BuildMenu>("Ui/Root/BuildMenu").IsOpen)
            {
                root.GetNode<BuildMenu>("Ui/Root/BuildMenu").ToggleVisible();
            }

            root.BuildMode.Cancel();
            root.CommandMode?.ClearSelection();
            root.ResidentSelection.Clear();
        }
    }

    private static string? BuildRing(GameRoot root)
    {
        var menu = root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
        if (root.BuildRing is not { } ring)
        {
            return "rings: no build ring";
        }

        UserSettings.SetBuildMenu(BuildMenuMode.Ring);
        root.ToggleBuildMenu(root.GetViewport().GetVisibleRect().Size / 2);
        if (!ring.IsOpen || menu.IsOpen || root.Hubs.Page("build")?.IsOpen() != true)
        {
            return $"rings: «Меню стройки: кольцо» must open the ring (ring {ring.IsOpen}, shelf {menu.IsOpen})";
        }

        int category = -1;
        string? open = null;
        for (int i = 0; i < menu.Categories.Count && open is null; i++)
        {
            ring.ShowCategory(i);
            if (ring.ArcIds.Count != menu.IdsOf(menu.Categories[i]).Count)
            {
                return $"rings: the arc of '{menu.Categories[i]}' shows {ring.ArcIds.Count} buildings, the shelf {menu.IdsOf(menu.Categories[i]).Count}";
            }

            open = ring.ArcIds.FirstOrDefault(id => !menu.IsLocked(id));
            category = i;
        }

        if (open is null)
        {
            return "rings: no building of the town can be placed from the ring";
        }

        ring.ShowCategory(category);
        ring.PointBuilding(ring.ArcIds.ToList().IndexOf(open));
        if (ring.PointedBuilding != open || !ring.Card.Visible || ring.Card.BuildingId != open)
        {
            return $"rings: pointing at '{open}' on the ring must show its hover card";
        }

        if (!ring.ChoosePointed() || ring.IsOpen || !root.BuildMode.IsActive || root.BuildMode.BuildingId != open)
        {
            return $"rings: a click on '{open}' must close the ring and start the build mode";
        }

        root.BuildMode.Cancel();

        // The setting switched while a menu is open swaps it at once.
        root.ToggleBuildMenu();
        UserSettings.SetBuildMenu(BuildMenuMode.Shelf);
        if (ring.IsOpen || !menu.IsOpen)
        {
            return $"rings: switching to the shelf with the ring open must swap them (ring {ring.IsOpen}, shelf {menu.IsOpen})";
        }

        menu.ToggleVisible();
        GD.Print($"Smoke rings: build ring — {menu.Categories.Count} categories, '{open}' chosen, the setting applied live");
        return null;
    }

    private static string? OrderRing(SimulationHost host, GameRoot root)
    {
        if (root.CommandMode is not { } mode || root.OrderRing is not { } ring || root.SelectionBar is not { } bar || root.CommandOverlay is null)
        {
            return "rings: no army control, ring of orders or group panel";
        }

        mode._Process(0);
        List<EntityId> fighters = [.. mode.Squad.Where(m => m.Role is SquadRole.Melee or SquadRole.Ranged).Select(m => m.Entity)];
        if (fighters.Count == 0)
        {
            return "rings: the town has no fighters to order";
        }

        mode.SetSelection(fighters, add: false);
        if (!mode.ToggleRing() || !ring.IsOpen)
        {
            return "rings: Z with fighters selected must open the ring of orders";
        }

        string[] expected = [RingOrders.Hold, RingOrders.Attack, RingOrders.Wall, RingOrders.Tower, RingOrders.Retreat, RingOrders.Release, RingOrders.Follow];
        if (!ring.Actions.SequenceEqual(expected) || ring.Actions.Any(a => mode.KeyOf(a).Length == 0)
            || !ring.CentreText.Contains(fighters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"rings: the ring offers {string.Join(", ", ring.Actions)} («{ring.CentreText}»), not the city's seven orders with their keys";
        }

        // A refused order (no tower in the town) says why on its card and does not close the ring.
        ring.Point(ring.Actions.ToList().IndexOf(RingOrders.Tower));
        if (mode.WhyNot(RingOrders.Tower) is { } why && (ring.RunPointed() || !ring.IsOpen || ring.CardNote.Length == 0))
        {
            return $"rings: «К башне» refused ({why}) must stay open with the reason on its card (note «{ring.CardNote}»)";
        }

        // Pointing at «За героем» lights the hero on the map.
        ring.Point(ring.Actions.ToList().IndexOf(RingOrders.Follow));
        if (mode.RingPreview is null)
        {
            return "rings: pointing at «За героем» must light its goal on the map";
        }

        int pending = host.Simulation.PendingCommands.Count;
        ring.Point(ring.Actions.ToList().IndexOf(RingOrders.Hold));
        if (!ring.RunPointed() || ring.IsOpen || host.Simulation.PendingCommands.Count <= pending || mode.RingPreview is not null)
        {
            return "rings: «Держать» on the ring must send the hold and close the ring";
        }

        host.Simulation.Step(2);
        mode._Process(0);
        bar.Refresh();
        if (!bar.Shown || bar.Orders.Count != expected.Length || bar.LitAction != RingOrders.Hold || bar.HoldButton.Disabled)
        {
            return $"rings: the group panel must show the ring's orders and light «Держать» (lit {bar.LitAction}, {bar.Orders.Count} buttons)";
        }

        mode.ClearSelection();
        GD.Print($"Smoke rings: ring of orders — {ring.Actions.Count} orders with keys, the refusal stays, the hold sent; the group panel lights it");
        return null;
    }

    private static string? ResidentCard(SimulationHost host, GameRoot root)
    {
        if (root.ResidentCard is not { } card || root.Assignments is not { } assignments || host.Simulation.World is not { } world)
        {
            return "rings: no resident card";
        }

        EntityId resident = world.Residents.Entities.ToArray().FirstOrDefault();
        root.ResidentSelection.Select(resident);
        if (!card.Visible || card.Resident != resident || card.NameText.Length == 0 || card.TradeText.Length == 0 || card.NowText.Length == 0)
        {
            return $"rings: a selected resident must open its mini-card (name «{card.NameText}», now «{card.NowText}»)";
        }

        card.ChangeButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (!assignments.IsOpen)
        {
            return "rings: «Сменить» on the mini-card must open «Назначения»";
        }

        assignments.Close();
        root.Selection.Clear();
        root.ResidentSelection.Select(resident);
        root.ResidentSelection.Clear();
        if (card.Visible)
        {
            return "rings: dropping the resident's selection must close the mini-card";
        }

        // «Плашки жителей у всех»: every resident carries its plate.
        if (root.Plates is { } plates)
        {
            UserSettings.SetPlatesForAll(true);
            plates.Scan();
            int all = plates.Carriers;
            UserSettings.SetPlatesForAll(false);
            plates.Scan();
            int some = plates.Carriers;
            if (all < world.Residents.Count - 1 || some > all)
            {
                return $"rings: «Плашки жителей у всех» must give every resident a plate ({all} of {world.Residents.Count}, {some} without it)";
            }

            GD.Print($"Smoke rings: resident card OK; plates: {all} for all, {some} by need");
        }

        return null;
    }
}
