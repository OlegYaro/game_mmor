using Core.Entities;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Screenshots of the three windows (<c>UI_SHOTS_SCENE=hubs</c>; step 2 wave 2.6b, UX-35; mockups 05_info, 06_world, 07_hero, 08_stock): a
/// village with its trades, a caravan at the storage, soldiers and an explored world — «Город» («Склад»: the baskets with the caravan's
/// exchange and the storages; «Назначения»; «Люди»), «Мир» (the map with the army and the embassies, a camp's dossier) and «Летопись»
/// («Вождь»: the road of the arc, the doll, the decrees, the talents; «Хроника»: the news and the letters). Not a test: the pictures are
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

            // «Город»: «Склад» (the baskets beside the caravan's exchange, the storages), «Назначения», «Люди».
            var storage = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            storage.Trade._Process(0);
            storage.OpenOn("food");
            storage.Trade.Pick("wood");
            await Frames(6);
            await Shot("h01_city_stock_food");
            storage.ChooseBasket("wood");
            await Frames(4);
            await Shot("h02_city_stock_wood");
            storage.ShowTab(StorageWindow.StoragesTab);
            await Frames(4);
            await Shot("h03_city_storages");
            storage.ShowTab(StorageWindow.StockTab);
            _root.Hubs.Open(GameRoot.AssignPage);
            await Frames(12);
            await Shot("h04_city_assign");
            _root.Hubs.Open(GameRoot.ResidentsPage);
            await Frames(6);
            await Shot("h05_city_people");
            _root.Hubs.CloseOpen();

            // «Мир»: the map with the army at the left and the embassies under the dossier, then a camp's dossier.
            _root.Hubs.Open(GameRoot.MapPage);
            await Frames(6);
            await Shot("h06_world");
            int target = Battle.CampaignTargets.DefaultTarget(sim);
            if (target == 0 && sim.World!.Factions.Settlements.Count > 0)
            {
                target = sim.World.Factions.Settlements[0].Id; // no camp to march on: the dossier of the first settlement known
            }

            if (target != 0)
            {
                _root.OpenTarget(target);
                await Frames(6);
                await Shot("h07_world_dossier");
            }

            _root.Hubs.Page(GameRoot.MapPage)?.Close();

            // «Летопись»: «Вождь», a decree in force, then «Хроника» with its news and letters.
            var hero = _root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
            hero.Open();
            hero.ShowTab(HeroWindow.ChiefTab);
            await Frames(6);
            await Shot("h08_chronicle_chief");
            hero.EdictButton(0).EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step();
            hero.Refresh();
            await Frames(4);
            await Shot("h09_chronicle_chief_edict");
            hero.OpenChronicle(ChroniclePane.NewsTab);
            await Frames(6);
            await Shot("h10_chronicle_news");
            hero.OpenChronicle(ChroniclePane.LettersTab);
            await Frames(6);
            await Shot("h11_chronicle_letters");
            hero.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS hubs: " + e);
        }
    }
}
