using Core.Entities;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// UI v2 wave 5 screenshots (<c>UI_SHOTS_SCENE=hubs</c>; mockups 05_info, 06_world, 07_hero, 08_stock): a village with its trades, a caravan
/// at the storage, soldiers and an explored world — the hub «Люди» (the trades' gauges, the residents, a preset lit), «Склад и торговля»
/// (the baskets with the caravan's exchange, the storages, the masters), «Мир и войско» (the map, the embassies, the army, a camp's dossier)
/// and «Вождь» (the road of the goal, the doll, the decrees, the talents; the chronicle's news and letters). Not a test: the pictures are
/// looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunHubsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            Dictionary<string, EntityId> built = Setup();
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            string[] trades = ["farmer", "lumberjack", "stonemason", "miner", "craftsman", "farmer", "lumberjack", "builder", "builder"];
            foreach (string trade in trades)
            {
                _host.Send(new SpawnResidentCommand(trade));
                sim.Step();
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 3; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            _host.Send(new DevFameCommand(sim.Content.Chief.LevelFame[1]));
            Give("wood", 120);
            Give("stone", 80);
            Give("gold", 400);
            Place(built, "town_hall");
            StepUntilActive(built.GetValueOrDefault("town_hall"));
            sim.Step(600);
            _host.Send(new DevCaravanCommand());
            sim.Step(2);

            // «Люди»: the trades and the residents, then «Сначала еда» lit.
            var residents = _root.GetNode<ResidentsWindow>("Ui/Root/ResidentsWindow");
            residents.Open();
            await Frames(6);
            await Shot("h01_people");
            residents.PressPreset(WorkPreset.Food);
            sim.Step();
            residents.Refresh();
            await Frames(4);
            await Shot("h02_people_preset_food");
            residents.PressPreset(WorkPreset.Food);
            sim.Step();
            residents.Close();

            // «Склад и торговля»: the baskets beside the caravan's exchange, the storages, the masters.
            var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            storage.Trade._Process(0);
            storage.OpenOn("food");
            storage.Trade.Pick("wood");
            await Frames(6);
            await Shot("h03_stock_food");
            storage.ChooseBasket("wood");
            await Frames(4);
            await Shot("h04_stock_wood");
            storage.ShowTab(StorageWindow.StoragesTab);
            await Frames(4);
            await Shot("h05_stock_storages");
            storage.ShowTab(StorageWindow.MastersTab);
            await Frames(4);
            await Shot("h06_stock_masters");
            storage.ShowTab(StorageWindow.StockTab);
            storage.Close();

            // «Мир и войско»: the map, the embassies, the army, a camp's dossier.
            _root.Hubs.Open(GameRoot.MapPage);
            await Frames(6);
            await Shot("h07_world_map");
            _root.Hubs.Open(GameRoot.FactionsPage);
            await Frames(6);
            await Shot("h08_world_factions");
            _root.Hubs.Open(GameRoot.ArmyPage);
            await Frames(6);
            await Shot("h09_world_army");
            int target = Battle.CampaignTargets.DefaultTarget(sim);
            if (target == 0 && sim.World!.Factions.Settlements.Count > 0)
            {
                target = sim.World.Factions.Settlements[0].Id; // no camp to march on: the dossier of the first settlement known
            }

            if (target != 0)
            {
                _root.OpenTarget(target);
                await Frames(6);
                await Shot("h10_world_dossier");
            }

            _root.Hubs.Page(GameRoot.MapPage)?.Close();

            // «Вождь»: the page, a decree in force, then the chronicle's news and letters.
            var hero = _root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
            hero.Open();
            hero.ShowTab(HeroWindow.ChiefTab);
            await Frames(6);
            await Shot("h11_chief");
            hero.EdictButton(0).EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step();
            hero.Refresh();
            await Frames(4);
            await Shot("h12_chief_edict");
            hero.OpenChronicle(ChroniclePane.NewsTab);
            await Frames(6);
            await Shot("h13_chronicle_news");
            hero.OpenChronicle(ChroniclePane.LettersTab);
            await Frames(6);
            await Shot("h14_chronicle_letters");
            hero.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS hubs: " + e);
        }
    }
}
