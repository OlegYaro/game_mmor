using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Sim;
using Core.Trade;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 3 screenshots (<c>UI_SHOTS_SCENE=winter</c>, ADR 0024): the world runs to the first winter (day 21) before the town of
/// the atmosphere shots and a tavern are put down with thirty residents and firewood in the storage. Then: the town in winter
/// (the cold grade and the snow, the season in the top bar), the build menu at the era's house limit and on the luxury tab, the
/// tavern in the inspector (a building only since its feast was cut in step 2, wave 2.2, CUT-07), the caravan's trade window (constant prices since step 2 wave 2.4б, CUT-12) and after selling all
/// the wood, and the houses without firewood ("cold" in the top bar). Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private const int WinterResidents = 30;
    private const int WinterDay = 21;
    private const int WinterHour = 10;

    private async Task RunWinterAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            long winter = sim.Calendar.FirstTickOf(WinterDay, WinterHour);
            while (sim.Tick < winter)
            {
                sim.Step();
            }

            List<Rect2I> taken = [];
            if (!TryPutGroup(sim, _town, taken, out Rect2I area, out Dictionary<Piece, EntityId> town)
                || !TryPutGroup(sim, [new("tavern", 0, 0)], taken, out _, out Dictionary<Piece, EntityId> tavernGroup)
                || FindView(_root) is not { } view || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS winter: no place for the town or the tavern, or no view or director");
                return;
            }

            // The dev shortcut puts buildings down without their stock: the storage gets its empty stock here (step 2 wave 2.3г: piles
            // bounded by its capacity in units).
            EntityId storage = town.First(p => p.Key.Id == "storage").Value;
            Building placed = sim.World!.Buildings.Get(storage);
            sim.World.Inventories.Add(storage, Core.Heroes.Inventory.Create(0, 0));
            EntityId tavern = tavernGroup.Values.First();
            for (int i = 0; i < WinterResidents; i++)
            {
                _host.Send(new SpawnResidentCommand(string.Empty));
            }

            // The hero carries the firewood, the bread and the gold to the storage (a deposit works only next to it).
            Building store = placed;
            _host.Send(new MoveHeroCommand(store.X - 1, store.Y));
            for (int i = 0; i < 3000 && (sim.World.Movers.Get(sim.World.HeroEntity).IsMoving || i < 5); i++)
            {
                sim.Step();
            }

            for (int load = 0; load < 2; load++)
            {
                Give("wood", 60);
                Give("bread", 100);
                _host.Send(new DepositHeroItemsCommand(storage));
                sim.Step(2);
            }

            Give("gold", 400);
            _host.Send(new DepositHeroItemsCommand(storage));
            sim.Step(300);
            await Seconds(8); // the toasts of the days run through go by
            director.Enabled = true;
            await Settle(director);
            GD.Print($"UI_SHOTS winter: day {sim.Now.Day}, winter {Seasons.IsWinter(sim)}, cold {Seasons.IsCold(sim)}, firewood {Seasons.FirewoodPerDay(sim)}, gold {TradeRules.GoldOf(sim)}");

            Vector2I centre = area.Position + (area.Size / 2);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(centre.X, centre.Y);
            await Seconds(3); // the grade blends in and the snow falls
            await Shot("w3_01_winter_town");
            view.Camera.SetZoom(4f);
            await Seconds(2);
            await Shot("w3_02_winter_close");

            // The build menu: the houses at the era's limit, the luxury tab with the tavern and the chapel.
            var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
            menu.ToggleVisible();
            menu.SelectCategory("housing");
            menu.Preview("house");
            await Shot("w3_03_build_house_limit");
            GD.Print($"UI_SHOTS winter: house reason '{menu.ReasonOf("house")}'");
            if (menu.HasTab("luxury"))
            {
                menu.SelectCategory("luxury");
                menu.Preview("tavern");
                await Shot("w3_04_build_luxury");
            }

            menu.ToggleVisible();
            _root.Selection.Select(tavern);
            await Shot("w3_05_tavern");
            _root.Selection.Clear();

            // The caravan: constant prices per ten (step 2 wave 2.4б, CUT-12: no price movement to show); selling all the wood leaves
            // the houses cold.
            _host.Send(new DevCaravanCommand());
            sim.Step(2);
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(1);
            director.Letter.Close(); // the merchant's letter (wave 2 shots show it)
            director.Herald.Clear();
            _host.Scheduler.IsPaused = true;
            TradePane trade = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow").Trade;
            trade.Open();
            trade.ChooseQuantity(10);
            trade.Refresh();
            await Shot("w3_06_trade_caravan");
            int wood = TradeRules.CountTradable(sim, ItemId(sim, "wood"));
            _host.Console.Execute($"trade wood -{wood}");
            sim.Step(2);
            trade.Refresh();
            await Shot("w3_08_trade_after_selling_wood");
            trade.Close();
            long morning = sim.Calendar.FirstTickOf(sim.Now.Day + 1, 1);
            while (sim.Tick < morning)
            {
                sim.Step();
            }

            await Settle(director);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(centre.X, centre.Y);
            await Seconds(2);
            GD.Print($"UI_SHOTS winter: cold {Seasons.IsCold(sim)} after selling {wood} wood");
            await Shot("w3_09_cold_houses");

            // Step 3a, wave 3а.3 (A1-10, A1-09): the town hall makes the camp a village, and a day later the townsfolk ask for things; the
            // advisor shows the requests and the prosperity line (the log line has the growth sheet with the town hall II's prosperity).
            // The village's scene is not this shot's subject: the director rests (its scene hiding the HUD moves the toasts' rows while
            // they are being set up and logs an error of Godot, a matter of ToastHost, not of this wave).
            director.Enabled = false;
            PlaceTownHall(sim, centre);
            long later = sim.Calendar.FirstTickOf(sim.Now.Day + 1, 7);
            while (sim.Tick < later)
            {
                sim.Step();
            }

            await Frames(10);
            if (_root.Hud.Advisor is { } advisor)
            {
                advisor.Refresh(1.0);
                await Frames(6);
                GD.Print($"UI_SHOTS winter advisor: shown {advisor.IsVisibleInTree()} at {advisor.GetGlobalRect()}, requests {sim.World.OpenRequests.Count} «{advisor.RequestsText}» / «{advisor.ProsperityText}» / «{advisor.GrowthText}»");
                await Shot("w3_10_advisor_requests");
            }
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS winter: " + e);
        }
    }

    private static DefId ItemId(CoreSimulation sim, string item) => sim.Content.TryGetId(item, out DefId id) ? id : default;

    // The town hall I at the valid spot nearest to `centre` (its wood and stone given), built: the settlement becomes a village.
    private void PlaceTownHall(CoreSimulation sim, Vector2I centre)
    {
        Give("wood", 40);
        Give("stone", 20);
        for (int ring = 2; ring < 40; ring++)
        {
            for (int y = centre.Y - ring; y <= centre.Y + ring; y++)
            {
                for (int x = centre.X - ring; x <= centre.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - centre.X), Math.Abs(y - centre.Y)) == ring && Core.Buildings.Construction.CheckPlacement(sim, "town_hall", x, y, 0).IsOk)
                    {
                        _host.Send(new PlaceBuildingCommand("town_hall", x, y));
                        for (int i = 0; i < 3000 && Core.Buildings.Construction.CurrentEra(sim).Order < 2; i++)
                        {
                            sim.Step();
                        }

                        GD.Print($"UI_SHOTS winter: the town hall at {x},{y}, era {Core.Buildings.Construction.CurrentEra(sim).Id}");
                        return;
                    }
                }
            }
        }
    }
}
