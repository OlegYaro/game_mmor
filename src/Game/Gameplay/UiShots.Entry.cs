using Core.Save;
using Core.Sim;
using Game.Menu;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using Calendar = Core.Sim.Calendar;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 7 screenshots (<c>UI_SHOTS_SCENE=entry</c>, FINAL-SPEC §5.9 screens 10–16): the pause menu over the game, its saves window
/// on «Сохранить» and «Загрузить», then over the menu's living world the main menu with saves, the new game window, the saves, the
/// settings on each tab, the credits and the engine's license, and the loading screen on a running step. The saves are written to a
/// directory of the run's own (a day apart, an autosave and a manual one), never into the player's. Run once per style
/// (<c>UI_SHOTS_THEME</c>). Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunEntryAsync()
    {
        string dir = ProjectSettings.GlobalizePath("user://ui_shots_saves");
        try
        {
            await Frames(10);
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is { } view && sim.World?.Map.Start is { } start)
            {
                view.Camera.SetZoom(2f);
                view.Camera.CenterOnTile(start.X, start.Y);
            }

            // Saves of the run's own: an autosave on day 1, a manual save and a newer autosave a day later.
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }

            var slots = new SaveSlots(dir, _host.Content.Saves, _host.Content.Time);
            var calendar = new Calendar(_host.Content.Time);
            sim.Step(calendar.TicksPerDay / 3);
            slots.Autosave(sim);
            sim.Step(calendar.TicksPerDay / 2);
            slots.SaveManual(sim, new SaveSlotId(SaveSlotKind.Manual, 1));
            sim.Step(calendar.TicksPerDay * 2 / 3);
            slots.Autosave(sim);
            _host.Scheduler.IsPaused = true;
            await Frames(5);

            // The pause menu over the game, then its saves window on both pages.
            var pause = _root.GetNode<PauseMenu>("Ui/Root/PauseMenu");
            pause.Open();
            await Frames(6);
            await Shot("e01_pause");
            pause.OpenSaves(SlotListMode.Save);
            pause.Saves.Bind(slots, calendar, canSave: true);
            pause.Saves.SetMode(SlotListMode.Save);
            await Frames(4);
            await Shot("e02_pause_save");
            pause.Saves.SetMode(SlotListMode.Load);
            await Frames(4);
            await Shot("e03_pause_load");
            pause.Close();

            // The menu over its living world (the game hidden, as MenuShot does).
            MainMenu menu = await OpenMenu(slots);
            await Shot("e04_main_menu");
            menu.ShowWindow(menu.NewGame);
            await Frames(4);
            await Shot("e05_new_game");
            if (menu.NewGame.GoalCards.Count > 1)
            {
                menu.NewGame.GoalCards[1].Press();
                menu.NewGame.DifficultyCards[^1].Press();
                await Frames(3);
                await Shot("e06_new_game_choice");
            }

            menu.ShowWindow(menu.Saves);
            await Frames(4);
            await Shot("e07_saves");
            menu.ShowWindow(menu.Settings);
            string[] tabs = ["game", "interface", "sound", "language", "controls"];
            for (int i = 0; i < tabs.Length; i++)
            {
                menu.Settings.ShowTab(i);
                await Frames(4);
                await Shot("e" + (8 + i).ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + "_settings_" + tabs[i]);
            }

            menu.ShowWindow(menu.Credits);
            await Seconds(4.5);
            await Shot("e13_credits");
            KitIds.Find<Button>(menu.Credits, "CreditsLicense")?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(3);
            await Shot("e14_credits_license");
            menu.ShowWindow(null);

            // The loading screen on its third step, over the same world.
            menu.Visible = false;
            var layer = new CanvasLayer { Layer = 96 };
            AddChild(layer);
            var loading = new LoadingScreen();
            UiRoot.Attach(layer).AddChild(loading);
            loading.Begin("ui.loading.new", BuildingText.Format(loading, "ui.saves.seed", sim.Seed) + " · 1024 × 1024 · " + Tr("ui.difficulty.normal"), Main.NewGameSteps, 0);
            loading.SetStep(2);
            await Seconds(0.8);
            await Shot("e15_loading");
            layer.QueueFree();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS entry: " + e);
        }
        finally
        {
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    // Hides the game and shows the main menu over the menu's world, its slots those of `slots`.
    private async Task<MainMenu> OpenMenu(SaveSlots slots)
    {
        if (_root.GetNodeOrNull<CanvasLayer>("Ui") is { } ui)
        {
            ui.Visible = false;
        }

        if (_root.GetNodeOrNull<Node2D>("World") is { } world)
        {
            world.Visible = false;
        }

        if (GetParent()?.GetNodeOrNull<CanvasItem>("Overlay/Root/Toasts") is { } toasts)
        {
            toasts.Visible = false;
        }

        _root.Director?.Screen.HideTitle();
        var backdrop = new MenuBackdrop().Attach(_host.Content);
        AddChild(backdrop);
        var layer = new CanvasLayer { Layer = 95 };
        MainMenu menu = GD.Load<PackedScene>("res://Menu/MainMenu.tscn").Instantiate<MainMenu>();
        AddChild(layer);
        UiRoot.Attach(layer).AddChild(menu);
        menu.Bind(_host, slots);
        await Seconds(2.0);
        return menu;
    }
}
