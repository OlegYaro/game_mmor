using Core.Heroes;
using Core.Sim;
using Game.Menu;
using Game.Sim;
using Game.Ui;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 5-C screenshots (<c>UI_SHOTS_SCENE=menus</c>, iteration 2, В12 and В13): the four tabs of the hero window, the settings on their
/// four tabs with the colour preset of the world switched, the new game form, the pause menu, the outcome card of a victory and of a
/// defeat, and the main menu. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunMenusAsync()
    {
        string preset = UserSettings.ColorPreset;
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!TryPutGroup(sim, _fortress, [], out Rect2I area, out _) || FindView(_root) is not { } view)
            {
                GD.PushError("UI_SHOTS menus: no place for the town or no view");
                return;
            }

            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(centre.X, centre.Y);
            _host.Send(new GiveItemCommand(Core.Economy.FoodSupply.TaxItem, 300));
            _host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[3]));
            sim.Step(3);

            // The hero window, one shot a tab.
            var hero = _root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
            hero.Open();
            await Frames(5);
            hero.Refresh();
            string[] tabs = ["chief", "chronicle"]; // UI v2 wave 5: one page and the chronicle
            for (int i = 0; i < tabs.Length; i++)
            {
                hero.ShowTab(i);
                await Frames(3);
                await Shot("w5c_0" + (i + 1) + "_hero_" + tabs[i]);
            }

            hero.Close();

            // The settings: every tab, then another colour preset of the world.
            var layer = new CanvasLayer { Layer = 95 };
            var settings = new SettingsPanel();
            AddChild(layer);
            UiRoot.Attach(layer).AddChild(settings);
            await Frames(4);
            string[] settingsTabs = ["game", "interface", "sound", "language", "controls"];
            for (int i = 0; i < settingsTabs.Length; i++)
            {
                settings.ShowTab(i);
                await Frames(3);
                await Shot("w5c_0" + (i + 5) + "_settings_" + settingsTabs[i]);
            }

            settings.ShowTab(0);
            if (settings.PresetIds.Count > 1)
            {
                UserSettings.SetColorPreset(settings.PresetIds[^1]);
                settings.Refresh();
                await Frames(10);
                await Shot("w5c_09_settings_preset_" + settings.PresetIds[^1]);
            }

            // UI v2 wave 1: the other interface style switched live with the settings and the game open, then back.
            Ui.Kit.UiStyleId style = UiTheme.Style;
            Ui.Kit.UiStyleId other = style == Ui.Kit.UiStyleId.Crystal ? Ui.Kit.UiStyleId.Parchment : Ui.Kit.UiStyleId.Crystal;
            settings.ShowTab(1);
            UiTheme.Use(other);
            settings.Refresh();
            await Frames(4);
            await Shot("w5c_09b_settings_live_" + Ui.Kit.UiPrefs.Id(other));
            UiTheme.Use(style);
            settings.Refresh();
            layer.QueueFree();

            // The new game form with its cards.
            var form = new NewGamePanel { Name = "NewGameShot" };
            _root.UiRoot.AddChild(form);
            form.SetParty(_host.Content.Chief);
            await Frames(5);
            await Shot("w5c_10_new_game");
            form.QueueFree();

            // The pause menu.
            var pause = _root.GetNode<PauseMenu>("Ui/Root/PauseMenu");
            pause.Open();
            await Frames(4);
            await Shot("w5c_11_pause");
            pause.Close();

            // The outcome cards.
            PartyOutcomePanel outcome = _root.Outcome!;
            _host.Send(new DevPartyCommand("win"));
            sim.Step(2);
            for (int i = 0; i < 60 && !outcome.IsOpen; i++)
            {
                await Frames(1);
            }

            await Seconds(1);
            await Shot("w5c_12_outcome_victory");
            outcome.Close();
            if (_host.StartNew(new NewGameOptions(sim.Seed, sim.World!.Size, Difficulty.Normal)) is null)
            {
                await Frames(10);
                _host.Scheduler.IsPaused = true;
                _host.Send(new DevPartyCommand("lose"));
                _host.Simulation.Step(2);
                for (int i = 0; i < 60 && !outcome.IsOpen; i++)
                {
                    await Frames(1);
                }

                await Seconds(1);
                await Shot("w5c_13_outcome_defeat");
                outcome.Close();
            }

            await MenuShotAs("w5c_14_main_menu");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS menus: " + e);
        }
        finally
        {
            UserSettings.SetColorPreset(preset);
        }
    }

    // The main menu over its living world (as MenuShot, with this scene's file name).
    private async Task MenuShotAs(string name)
    {
        await MenuShot();
        await Shot(name);
    }
}
