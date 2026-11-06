using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 5a screenshots (<c>UI_SHOTS_SCENE=chief</c>, ADR 0026): a fortress with the castle (the town hall III) and the barracks III
/// next to the town of the atmosphere shots; the chief's button glowing over a pending talent; the hero window with its two
/// talent cards; the window after the choice with gear worn, the armory and the forge's blueprints; the letter «Вождь возвысился»;
/// the arrival line at an era's cap. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    // The castle and the new barracks next to a small town.
    private static readonly Piece[] _fortress =
    [
        new("town_hall", 6, 4, Level: 3), new("barracks", 1, 4, Level: 3), new("house", 11, 4, Level: 3), new("house", 11, 7, Level: 2),
        new("tower", 0, 0, Level: 2), .. Line("wall", 2, 0, 8, 0, 1, 2), new("gate", 10, 0, Level: 2), new("tower", 12, 0, Level: 2),
    ];

    private async Task RunChiefAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (!TryPutGroup(sim, _fortress, [], out Rect2I area, out _) || FindView(_root) is not { } view || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS chief: no place for the fortress, no view or director");
                return;
            }

            GameWorld world = sim.World!;
            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(centre.X, centre.Y);
            await Seconds(1.5);
            await Shot("w5a_01_castle");

            // Fame for level 3 and its letter; the chief's button glows over the pending talents.
            director.Enabled = true;
            await Frames(5);
            _host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[2]));
            sim.Step(2);
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(7);
            await Shot("w5a_02_letter_chief_rose");
            await Settle(director);

            var hero = _root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
            hero.Open();
            await Frames(3);
            await Shot("w5a_03_hero_window_offer");

            // A choice, gear from the map and a blueprint; the window again.
            hero.OfferButton(0).EmitSignal(BaseButton.SignalName.Pressed);
            foreach (string gear in new[] { "gear_iron_helm", "gear_wolf_cloak", "gear_boar_spear", "gear_silver_ring", "gear_road_boots", "gear_oak_shield" })
            {
                _host.Send(new DevGearCommand(gear, Blueprint: false));
            }

            _host.Send(new DevGearCommand("gear_mail_shirt", Blueprint: true));
            _host.Send(new DevGearCommand("gear_chief_sword", Blueprint: true));
            _host.Send(new DevGearCommand("gear_fur_hat", Blueprint: false)); // worse than the helm: to the armory
            sim.Step(3);
            hero.Refresh();
            await Frames(3);
            await Shot("w5a_04_hero_window_gear");
            hero.Close();

            // The top bar: the chief's button with his level; the arrival line at the camp's cap is shown by the goals panel.
            await Frames(3);
            await Shot("w5a_05_top_bar");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS chief: " + e);
        }
    }
}
