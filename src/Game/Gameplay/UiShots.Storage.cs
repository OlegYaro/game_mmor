using Core.Economy;
using Core.Entities;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 2-E screenshots (<c>UI_SHOTS_SCENE=storage</c>, 04_ui_design.md B3): the Storage window's stock tab after a few game
/// days (the cells bar, the food, the groups, the per-day column, the hold steppers), the "from / to" tooltip of the boards, and
/// the storages tab with the chosen storage's filter. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    // Game days the settlement runs before the window opens, so that the per-day column and the tooltip have numbers.
    private const int StorageDays = 4;

    private async Task RunStorageAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            Dictionary<string, EntityId> built = Setup();
            Give("lumber", 40);
            Give("berries", 60);
            Give("vegetable", 30);
            if (built.TryGetValue("storage", out EntityId store))
            {
                _host.Send(new DepositHeroItemsCommand(store));
            }

            // Workers so that the buckets have something in them: wood and berries gathered, boards sawn.
            foreach (string profession in new[] { "lumberjack", "lumberjack", "lumberjack", "farmer", "farmer", "craftsman" })
            {
                _host.Send(new SpawnResidentCommand(profession));
            }

            if (built.TryGetValue("sawmill", out EntityId sawmill))
            {
                _host.Send(new SetWorkshopOrderCommand(sawmill, Workshop.Unlimited));
            }

            sim.Step(StorageDays * sim.Calendar.TicksPerDay);
            await Seconds(8); // the toasts of the days that passed fade first
            await Frames(5);

            var window = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            window.Open();
            window.ShowTab(0);
            window.Refresh();
            await Frames(3);
            await Shot("storage_01_stock");

            // The tooltip of the boards beside the window: where they come from and where they go.
            if (window.PreviewTip("lumber") is { } tip)
            {
                var card = new KitPanel("TipShot", PanelKind.Parchment) { Position = new Vector2(Tok.WindowEdge, Tok.WindowEdge * 3) };
                card.AddChild(tip);
                _root.UiRoot.AddChild(card);
                await Frames(3);
                await Shot("storage_02_tooltip_lumber");
                card.QueueFree();
            }

            if (built.TryGetValue("storage", out EntityId chosen))
            {
                window.Select(chosen);
            }

            window.ShowTab(1);
            window.Refresh();
            await Frames(3);
            await Shot("storage_03_storages");
            window.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS storage: " + e);
        }
    }
}
