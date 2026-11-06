using Core.Sim;
using Game.Cinema;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Iteration 2 wave 2 screenshots (<c>UI_SHOTS_SCENE=top</c>, В7 and В8): the top bar in one row with its chips, trends and window
/// buttons; the news feed with its three levels and a repeat; the herald's strip beside the feed; a window that covers the feed,
/// which folds into its counter; the window buttons' badges (the caravan's timer, the chief's «!»). Not a test: the pictures are
/// looked at by a person (the checks are <c>TopBarSmoke</c>).
/// </summary>
public partial class UiShots
{
    private async Task RunTopAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Setup();
            CoreSimulation sim = _host.Simulation;

            // Two game days of work, so that the trends of the chips are known.
            sim.Step(2 * sim.Calendar.TicksPerDay);
            _root.Hud.Resources.RefreshNow();
            await Frames(10);
            await Shot("top_01_bar");

            // The three levels, a plain one repeated three times.
            var toasts = _root.GetNode<ToastHost>("../Overlay/Root/Toasts");
            _host.ShowToast("ui.toast.saved");
            _host.ShowToast("ui.residents.toast.arrived");
            _host.ShowToast("ui.residents.toast.arrived");
            _host.ShowToast("ui.residents.toast.arrived");
            _host.ShowToast("ui.residents.toast.food_shortage");
            _host.ShowToast("event.combat.hero_downed");
            await Frames(8);
            await Shot("top_02_feed_levels");

            // The herald's line (important) next to the feed.
            if (_root.Director is { } director)
            {
                director.Enabled = true;
                director.Planner?.ResetCooldown();
                director.Herald.Clear();
                director.Show(new Moment(MomentKind.CaravanSetOut, sim.Tick) { Faction = "human", AtTick = sim.Tick + (3 * sim.Calendar.TicksPerDay / Calendar.HoursPerDay) });
                await Seconds(2.6);
                await Shot("top_03_herald_and_feed");
                director.Herald.Clear();
            }

            // A window that reaches into the feed's place: the feed folds into a counter and counts what comes.
            var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            storage.Open();
            _host.ShowToast("ui.residents.toast.arrived");
            toasts.RefreshFold();
            await Frames(6);
            await Shot("top_04_window_folds_feed");
            storage.Close();
            toasts.RefreshFold();
            await Frames(6);

            // The badges of the window buttons: the caravan's hours and the chief's «!».
            _root.Hud.Buttons.SetCaravanHere(true, 11);
            _root.Hud.Buttons.SetChief(3, true);
            await Frames(6);
            await Shot("top_05_button_badges");
            GD.Print($"UI_SHOTS top: bar {_root.Hud.Bar.Size}, trends compact {_root.Hud.Resources.TrendsCompact}, feed folded {toasts.Folded}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS top: " + e);
        }
    }
}
