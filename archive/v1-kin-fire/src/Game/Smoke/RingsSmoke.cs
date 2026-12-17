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
/// UI v2 wave 6 (CONTROLS §4.5, FINAL-SPEC §5.7, mockups 05_info, 09_orders), on the town of the readability smoke. Step 2 wave 2.7 (P-256):
/// the shelf is the one build menu — B and «Стройка» open it, no ring of buildings is made. With fighters selected the ring of orders opens
/// with Z, offers the city's seven orders (those with a key of the city show it: H, Q, T, X; tower, release and follow live on the ring only),
/// the centre counts them, pointing at an order lights its goal, a refused order says why and stays, and «Держать» on the ring sends the
/// hold; the group panel shows the same orders and lights the one carried out. A click on a resident opens its mini-card (name, trade,
/// «Сейчас»), «Сменить» opens «Назначения», the cross drops the selection; «Плашки жителей у всех» gives every resident a plate. Leaves the
/// settings as they were. Returns null when everything passed.
/// </summary>
public static class RingsSmoke
{
    /// <summary>Runs the checks on the game scene <paramref name="root"/> bound to <paramref name="host"/>.</summary>
    public static string? Check(SimulationHost host, GameRoot root)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(root);
        bool plates = UserSettings.PlatesForAll;
        try
        {
            return BuildShelf(root) ?? OrderRing(host, root) ?? ResidentCard(host, root);
        }
        finally
        {
            UserSettings.SetPlatesForAll(plates);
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

    // Step 2 wave 2.7 (P-256): B opens the shelf and closes it again, «Стройка» of the dock does the same; no ring of buildings exists.
    private static string? BuildShelf(GameRoot root)
    {
        var menu = root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
        if (menu.IsOpen)
        {
            menu.ToggleVisible();
        }

        root.ToggleBuildMenu();
        if (!menu.IsOpen || !root.BuildMenuOpen || root.Hubs.Page("build")?.IsOpen() != true)
        {
            return $"rings: B must open the build shelf (shelf {menu.IsOpen})";
        }

        root.ToggleBuildMenu();
        root.Hud.Dock.Press(Hub.Build);
        bool docked = menu.IsOpen;
        root.Hud.Dock.Press(Hub.Build);
        if (menu.IsOpen || !docked || root.UiRoot.FindChild("BuildRing", recursive: true, owned: false) is not null)
        {
            return $"rings: «Стройка» must open and close the shelf (opened {docked}, open {menu.IsOpen}) and no build ring may exist";
        }

        GD.Print("Smoke rings: the build shelf is the one build menu (B and «Стройка»)");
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
        string[] keys = ["H", "Q", "T", string.Empty, "X", string.Empty, string.Empty];
        if (!ring.Actions.SequenceEqual(expected) || !ring.Actions.Select(mode.KeyOf).SequenceEqual(keys)
            || !ring.CentreText.Contains(fighters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"rings: the ring offers {string.Join(", ", ring.Actions)} with keys {string.Join(" ", ring.Actions.Select(mode.KeyOf))} («{ring.CentreText}»), not the city's seven orders";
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
        GD.Print($"Smoke rings: ring of orders — {ring.Actions.Count} orders (keys H Q T X, the rest on the ring only), the refusal stays, the hold sent; the group panel lights it");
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
