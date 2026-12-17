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
/// days (the fill bar «Склад: N из M», the food, the groups, the per-day column, the hold steppers), the "from / to" tooltip of the
/// boards, the storages tab with the chosen storage's fill, then the storage at 95 % (the window and the storage's card warn). Not a
/// test: the pictures are looked at by a person.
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
            // The sawmill works by itself up to the hold of boards.
            foreach (string profession in new[] { "lumberjack", "lumberjack", "lumberjack", "farmer", "farmer", "craftsman" })
            {
                _host.Send(new SpawnResidentCommand(profession));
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
                // In the tooltip's own frame (the theme's TooltipPanel), as the game shows it.
                var card = new PanelContainer { Name = "TipShot", ThemeTypeVariation = "TooltipPanel", Position = new Vector2(Tok.WindowEdge, Tok.WindowEdge * 3) };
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

            // Step 2 wave 2.3г: the storage at 95 % of its capacity in units — «Склад: N из M» amber in the top bar, the window and the
            // storage's card, with the warning in words.
            if (built.TryGetValue("storage", out EntityId full) && sim.Content.TryGetId("stone", out Core.Content.DefId stone))
            {
                int capacity = Storages.CapacityOf(sim.Content, sim.World!.Buildings.Get(full));
                Smoke.BuildingRenderSmoke.PutIntoStorage(sim, full, stone, (capacity * 95 / 100) - Storages.TotalStored(sim.World, full));
                window.Refresh();
                _root.Hud.Resources.RefreshNow();
                await Frames(3);
                await Shot("storage_04_almost_full");
                window.Close();
                var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
                inspector.Show(full);
                await Frames(3);
                await Shot("storage_05_card_almost_full");
                inspector.Hide();
            }

            window.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS storage: " + e);
        }
    }
}
