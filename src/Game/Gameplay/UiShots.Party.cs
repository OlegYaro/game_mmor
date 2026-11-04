using Core.Heroes;
using Core.Sim;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 5b screenshots (<c>UI_SHOTS_SCENE=party</c>, ADR 0027): the hero window with the party's goal and the decrees; two decrees in
/// force; the goal panel's long line; the letters of a milestone and of the setback; the outcome card of a victory and of a defeat;
/// the new game form with the goal and the mode. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunPartyAsync()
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
                GD.PushError("UI_SHOTS party: no place for the town, no view or director");
                return;
            }

            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoomIndex(2);
            view.Camera.CenterOnTile(centre.X, centre.Y);
            _host.Send(new GiveItemCommand(Core.Economy.FoodSupply.TaxItem, 300));
            _host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[3]));
            sim.Step(3);

            var hero = _root.GetNode<HeroWindow>("Ui/HeroWindow");
            hero.Open();
            await Frames(5);
            hero.Refresh();
            await Frames(3);
            await Shot("w5b_01_hero_window_party");

            // Two decrees in force; the others say why not (the limit).
            hero.EdictButton(0).EmitSignal(BaseButton.SignalName.Pressed);
            hero.EdictButton(3).EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(2);
            hero.Refresh();
            await Frames(2);
            hero.ShowEdicts();
            await Frames(3);
            await Shot("w5b_02_edicts_in_force");
            hero.Close();
            await Frames(3);
            await Shot("w5b_03_goal_panel");

            // A milestone's letter, then the setback's.
            director.Enabled = true;
            await Frames(5);
            foreach ((string action, string name) in new[] { ("step", "w5b_04_letter_milestone"), ("setback", "w5b_05_letter_setback") })
            {
                _host.Send(new DevPartyCommand(action));
                sim.Step(2);
                for (int i = 0; i < 300 && !director.Letter.Visible; i++)
                {
                    await Frames(1);
                }

                await Seconds(12);
                await Shot(name);
                await Settle(director);
            }

            // The victory's card.
            _host.Send(new DevPartyCommand("win"));
            sim.Step(2);
            PartyOutcomePanel outcome = _root.Outcome!;
            for (int i = 0; i < 60 && !outcome.IsOpen; i++)
            {
                await Frames(1);
            }

            await Seconds(1);
            await Shot("w5b_06_outcome_victory");
            outcome.Close();

            // A defeat in a new game of the same seed.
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
                await Shot("w5b_07_outcome_defeat");
                outcome.Close();
            }

            // The new game form with the goal and the mode.
            var form = new NewGamePanel { Name = "NewGameShot" };
            CenterContainer wrapper = UiKit.CenteredPanel(form);
            wrapper.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _root.GetNode<Node>("Ui").AddChild(wrapper);
            UiTheme.ApplyTo(wrapper);
            form.SetParty(_host.Content.Chief);
            await Frames(5);
            await Shot("w5b_08_new_game");
            wrapper.QueueFree();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS party: " + e);
        }
    }
}
