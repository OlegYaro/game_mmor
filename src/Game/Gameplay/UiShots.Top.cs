using Core.Content;
using Core.Sim;
using Game.Cinema;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// The HUD's screenshots (<c>UI_SHOTS_SCENE=top</c>; iteration 2 wave 2, UI v2 wave 3, mockups 01 and 05): the top bar of 40 with its
/// slots, changes and extras, the dock of the five hubs; the card of the food slot with the week's line; «чего не хватает» — a price
/// lit in the bar; the dock with a hub open and its pages, the badges; the news column on the right with its three levels, the danger
/// pinned and the small news folded and opened, the herald's line and a letter in it, the morning summary (step 2 wave 2.6c); a window
/// that covers the column, which folds into its counter; the task ribbon left of the building card. Not a test: the
/// pictures are looked at by a person (the checks are <c>TopBarSmoke</c>).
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

            // Two game days of work, so that the trends of the slots are known and the cards have a week to draw.
            for (int day = 0; day < 4; day++)
            {
                sim.Step(sim.Calendar.TicksPerDay);
                _root.Hud.Resources.RefreshNow();
            }

            // A caravan at the storage: its hours on «Город».
            _host.Send(new DevCaravanCommand());
            sim.Step(2);
            _root.Hud.Resources.RefreshNow();
            await Frames(10);
            await Shot("top_01_bar");

            // The food slot's card (05_info).
            _root.Hud.OpenCard(ItemUiGroups.Food);
            await Seconds(0.8);
            await Shot("top_02_card_food");
            _root.Hud.HideCard();

            // «Чего не хватает»: a price of wood (enough), stone and gold (not enough) under the pointer (01_town).
            CostHighlight.Show(this, [new CostLine("wood", 25), new CostLine("stone", 400), new CostLine("gold", 60)]);
            _root.Hud.Resources.RefreshNow();
            await Frames(6);
            await Shot("top_03_need");
            CostHighlight.Clear(this);
            _root.Hud.Resources.RefreshNow();

            // A window open: «Город» lit with its page bar in the head, the pointer on «Летопись».
            _root.Hubs.Open(GameRoot.StoragePage);
            _root.Hud.Dock.Refresh();
            _root.Hud.Dock.Hover(Hub.Chronicle);
            await Frames(6);
            await Shot("top_04_hub_open");
            _root.Hud.Dock.Hover(null);
            _root.Hubs.CloseOpen();
            _root.Hud.Dock.Refresh();

            // The building card open on the right: the task ribbon steps left of it.
            if (sim.World!.Buildings.Entities.Length > 0)
            {
                Core.Entities.EntityId building = sim.World.Buildings.Entities[0];
                _root.Selection.Select(building);
                await Frames(8);
                await Shot("top_08_card_and_task");
                _root.Selection.Clear();
                await Frames(4);
            }

            // Step 2 wave 2.6c (UX-17): the one column on the right above the minimap — the danger pinned on top, the important under it,
            // the newest small news and the older folded into «Ещё сведений: N», then opened.
            var toasts = _root.GetNode<ToastHost>("../" + ToastHost.MainPath);
            _host.ShowToast("ui.toast.saved");
            _host.ShowToast("ui.residents.toast.arrived");
            _host.ShowToast("ui.residents.toast.arrived");
            _host.ShowToast("ui.residents.toast.arrived");
            _host.ShowToast("event.combat.gate_restored");
            _host.ShowToast("ui.residents.toast.food_shortage");
            _host.ShowToast("event.combat.ladder_pushed");
            _host.ShowToast("event.combat.hero_downed");
            await Frames(8);
            await Shot("top_05_feed_levels");
            toasts.ToggleMore();
            await Frames(6);
            await Shot("top_05b_feed_opened");
            toasts.ToggleMore();

            // The herald's line and a letter as rows of the column (no strip and no card in the middle of the screen).
            if (_root.Director is { } director)
            {
                director.Enabled = true;
                director.Planner?.ResetCooldown();
                director.Herald.Clear();
                director.Show(new Moment(MomentKind.CaravanSetOut, sim.Tick) { Faction = "human", AtTick = sim.Tick + (3 * sim.Calendar.TicksPerDay / Calendar.HoursPerDay) });
                await Seconds(2.6);
                await Shot("top_06_herald_and_feed");
                director.Herald.Clear();
                director.Planner?.ResetCooldown();
                (int x, int y) = sim.World!.Map.Start is { } start ? (start.X, start.Y) : (0, 0);
                director.Show(new Moment(MomentKind.RaidRumour, sim.Tick, x, y) { Faction = "orc", AtTick = sim.Tick + (2 * sim.Calendar.TicksPerDay) });
                await Seconds(4.5);
                await Shot("top_06b_letter_in_column");
                director.Letter.Close();
                director.Enabled = false;
                await Frames(4);
            }

            // The morning summary (UX-18): the next morning's hour comes, one card in the column.
            if (_root.MorningNews is { } morning)
            {
                long next = Core.Residents.Arrivals.NextArrivalTick(sim);
                sim.Step((int)Math.Max(1, next - sim.Tick + 1));
                morning.Collect();
                await Frames(8);
                await Shot("top_06c_morning");
                GD.Print($"UI_SHOTS top: morning '{morning.LastText}'");
            }

            // A window that reaches into the feed's place: the feed folds into a counter and counts what comes.
            var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            storage.Open();
            _host.ShowToast("ui.residents.toast.arrived");
            toasts.RefreshFold();
            await Frames(6);
            await Shot("top_07_window_folds_feed");
            storage.Close();
            toasts.RefreshFold();
            await Frames(6);
            GD.Print($"UI_SHOTS top: bar {_root.Hud.Bar.Size}, trends compact {_root.Hud.Resources.TrendsCompact}, feed folded {toasts.Folded}, dock {_root.Hud.Dock.Size}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS top: " + e);
        }
    }
}
