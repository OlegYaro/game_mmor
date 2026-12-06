using Core.Combat;
using Core.Entities;
using Core.Sim;
using Game.Battle;
using Game.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 6 screenshots (<c>UI_SHOTS_SCENE=orders</c>; mockups 09_orders and 05_info): the town of the atmosphere shots (a wall line
/// with a gate and a tower) with four guards and two archers selected — the ring of orders with «На стену» pointed at (its sector, the
/// wall's places on the map, the card beside the ring, the hint line over the group panel), «К башне» and «Атака» (refused: no enemy), the
/// group panel alone, the key sheet of F1 with and without a selection (step 2 wave 2.7); then a farmer's mini-card, and the town with «Плашки жителей у всех» (put back afterwards). Not a test: the pictures
/// are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunOrdersAsync()
    {
        bool plates = UserSettings.PlatesForAll;
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!TryPutGroup(sim, _town, [], out Rect2I area, out _) || FindView(_root) is not { } view || _root.CommandMode is not { } mode
                || _root.OrderRing is not { } ring)
            {
                GD.PushError("UI_SHOTS orders: no place for the town, or no view, army control or ring");
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 2; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            for (int i = 0; i < 12; i++)
            {
                _host.Send(new SpawnResidentCommand("farmer"));
            }

            sim.Step(200);
            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(centre.X - 2, centre.Y - 3);
            mode._Process(0);
            List<EntityId> fighters = [.. mode.Squad.Where(m => m.Role is SquadRole.Melee or SquadRole.Ranged).Select(m => m.Entity)];
            mode.SetSelection(fighters, add: false);
            _host.Send(new CommandHoldCommand(new UnitSelection(fighters)));
            sim.Step(2);
            mode._Process(0);
            await Frames(6);

            Vector2 middle = mode.SelectionMiddle() ?? GetViewport().GetVisibleRect().Size / 2;
            ring.Open(middle + new Vector2(260, -40), byHold: false);
            foreach ((string action, string name) in new[] { (RingOrders.Wall, "o01_ring_wall"), (RingOrders.Tower, "o02_ring_tower"), (RingOrders.Attack, "o03_ring_attack_refused") })
            {
                ring.Point(ring.Actions.ToList().IndexOf(action));
                await Frames(8);
                GD.Print($"UI_SHOTS orders {action}: «{ring.CentreText}», note «{ring.CardNote}», target {mode.RingPreview}");
                await Shot(name);
            }

            ring.Close();
            await Frames(4);
            await Shot("o04_group_panel");

            // Step 2 wave 2.7 (UX-03): the key sheet of F1 with fighters selected, then without a selection (the city's keys).
            if (_root.CommandOverlay is { } overlay)
            {
                overlay.ForceKeySheet = true;
                await Frames(4);
                await Shot("o04b_keys_selection");
                mode.ClearSelection();
                await Frames(4);
                await Shot("o04c_keys_city");
                overlay.ForceKeySheet = false;
            }

            mode.ClearSelection();

            // A farmer's mini-card (mockup 05_info).
            EntityId farmer = sim.World!.Residents.Entities.ToArray().FirstOrDefault(e => !ResidentIsFighter(sim, e));
            if (farmer != EntityId.None)
            {
                _root.ResidentSelection.Select(farmer);
                await Seconds(0.8);
                await Shot("o05_resident_card");
                _root.ResidentSelection.Clear();
            }

            UserSettings.SetPlatesForAll(true);
            _root.Plates?.Scan();
            await Frames(8);
            await Shot("o06_plates_for_all");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS orders: " + e);
        }
        finally
        {
            UserSettings.SetPlatesForAll(plates);
        }
    }

    private static bool ResidentIsFighter(CoreSimulation sim, EntityId resident) =>
        sim.World!.Residents.TryGet(resident, out Core.Residents.Resident r) && Ui.ResidentFaces.IsSoldier(sim, r);
}
