using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 5b-2 screenshots (<c>UI_SHOTS_SCENE=campaign</c>): the thin campaign. A town with a storage of food and eleven soldiers; iteration 2
/// wave 3b: the window «Войско», the target card of the world map, the muster's count, the battle mode at the approaches, the storm with
/// the squads strip and the squad panel, the retreat's price, the second theatre (a raid on the city) and the defence with the storm's card;
/// then as before: the war banner at the muster, the panel on the march,
/// the column walking the last tiles, the field camp before the orc camp with the captain's letter, the storm, the raze hint over a hut
/// (refused while the palisade is whole) and the razers, and the report's letter once the campaign is home. Not a test: the pictures are looked at by
/// a person.
/// </summary>
public partial class UiShots
{
    private async Task RunCampaignAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.CommandMode is not { } mode || _root.Director is not { } director || view.Chunks.Art is not { } art)
            {
                GD.PushError("UI_SHOTS campaign: no view, army control, director or art");
                return;
            }

            director.Enabled = true;
            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS campaign: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
            sim.Step();
            if (storage != EntityId.None && !world.Inventories.Has(storage))
            {
                // Put straight into the world, the storage has no stock yet (Core gives it one when a construction finishes).
                int stacks = Construction.LevelOf(sim.Content, world.Buildings.Get(storage)).Storage;
                world.Inventories.Add(storage, new Core.Heroes.Inventory(new Core.Heroes.ItemSlot[stacks], []));
            }

            if (sim.Content.TryGetId("berries", out Core.Content.DefId berries) && world.Inventories.Has(storage))
            {
                ref Core.Heroes.Inventory stock = ref world.Inventories.Get(storage);
                stock = stock.Add(berries, 400, sim.Content.Get<Core.Content.ItemDef>(berries).StackSize, out int added);
                GD.Print($"UI_SHOTS campaign: storage {storage} at {sx},{sy} holds {added} berries");
            }
            else
            {
                GD.PushError($"UI_SHOTS campaign: no storage ({storage} at {sx},{sy})");
            }

            for (int i = 0; i < 8; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 3; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            sim.Step(2);
            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed)
                .OrderBy(s => Math.Abs(s.X - cx) + Math.Abs(s.Y - cy))];
            if (camps.Count == 0)
            {
                GD.PushError("UI_SHOTS campaign: no orc camp on the map");
                return;
            }

            SettlementRecord camp = camps[0];
            await CampaignShots(sim, view, mode, art, camp);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS campaign: " + e);
        }
    }

    private async Task CampaignShots(CoreSimulation sim, WorldView view, CommandMode mode, WorldArt art, SettlementRecord camp)
    {
        GameWorld world = sim.World!;
        Position hero = sim.Positions.Get(world.HeroEntity);
        view.Camera.SetZoom(2f);
        view.Camera.CenterOnTile(hero.TileX, hero.TileY);
        await Frames(6);
        // Iteration 2 wave 3b (Б9): «Войско», then «Собрать войско» opens the target card of the camp on the world map.
        if (_root.Army is not { } army)
        {
            GD.PushError("UI_SHOTS campaign: no window «Войско»");
            return;
        }

        army.Open();
        army.Militia.SetValueNoSignal(2);
        await Frames(8);
        await Shot("w3b_01_army_window");
        army.PressMuster();
        if (_root.Minimap?.Window?.Card is { } card)
        {
            card.Show(camp.Id);
        }

        await Frames(8);
        await Shot("w3b_02_target_card");
        _root.Minimap?.Window?.Close();

        _host.Send(new CampaignSetCommand(camp.Id, "plunder", new UnitSelection([]), army.MilitiaWanted));
        sim.Step(2);
        if (!CampaignRules.TryGet(world, out PartyRecord party))
        {
            GD.PushError("UI_SHOTS campaign: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
            return;
        }

        sim.Step(3);
        view.Camera.SetZoom(4f);
        view.Camera.CenterOnTile(party.EntryTile % world.Size, party.EntryTile / world.Size);
        army.Open();
        await Frames(8);
        await Shot("w3b_03_muster_count");
        army.Close();

        Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.March, 2000);
        await Frames(6);
        await Shot("w5b2_03_march_panel");

        Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && !CampaignRules.IsOffMap(sim, p), 6000);
        sim.Step(40);
        Position walking = sim.Positions.Get(world.HeroEntity);
        view.Camera.SetZoom(4f);
        view.Camera.CenterOnTile(walking.TileX, walking.TileY);
        await Frames(6);
        await Shot("w5b2_04_column_walk");

        Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 4000);
        sim.Step(120);
        CampaignRules.TryGet(world, out party);
        view.Camera.SetZoom(4f);
        view.Camera.CenterOnTile(party.CampTile % world.Size, party.CampTile / world.Size);
        if (_root.Director is { } director)
        {
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(12);
            await Shot("w5b2_05_field_camp_letter");
            await Settle(director);
        }

        // Wave 3b (Б22 part 2): the field camp opens the battle mode at its approaches — «Штурм!», «В город», the squads strip.
        await Frames(10);
        await Shot("w3b_04_approach");
        _host.Scheduler.IsPaused = true;

        // The storm through the HUD's «Штурм!» (the slow start ×0,5 until the first order), a squad selected: its panel with the orders.
        if (_root.BattleHud is { ApproachShown: true } hud)
        {
            hud.PressStorm();
            _host.Scheduler.IsPaused = true;
            sim.Step(150);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(camp.X, camp.Y + 6);
            if (Battle.BattleOrders.SquadsIn(world, _root.BattleTheatre).FirstOrDefault() is { } squad)
            {
                mode._Process(0);
                mode.SetSelection(squad.Members, add: false);
            }

            await Frames(10);
            await Shot("w3b_05_storm_squads");
            hud.PressRetreat();
            await Frames(6);
            await Shot("w3b_06_retreat_question");
            hud.LastQuestion?.Answer(false);
            mode.ClearSelection();
            await TwoTheatres(sim, view, hud);
        }

        await Frames(6);
        await Shot("w5b2_06_field_camp");

        Step(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.GateBroken && e.Reason == "enemy") || !CampaignRules.TryGet(world, out _), 2500);
        List<EntityId> fighters = [.. PlayerRaidRules.Members(world).Where(m => m != world.HeroEntity && CombatRules.IsAlive(sim, m))];
        EntityId hut = SettlementMaterializer.BuildingsOf(world, camp.Id)
            .Where(b => Core.Buildings.Construction.DefOf(sim.Content, world.Buildings.Get(b)).Id == "orc_hut")
            .OrderBy(b => CommandOrders.WhyNotRaze(sim, new UnitSelection(fighters), b) is null ? 0 : 1)
            .FirstOrDefault();
        if (hut != EntityId.None && fighters.Count > 0)
        {
            Building h = world.Buildings.Get(hut);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(h.X, h.Y);
            mode._Process(0);
            mode.SetSelection(fighters, add: false);
            await Frames(2);
            Vector2 hutAt = Near(view.Camera.WorldToScreen(BuildingGeometry.TileTop(art, world, h.X, h.Y)), p => mode.TryEnemyHutAt(p, out EntityId picked) && picked == hut);
            Hover(hutAt);
            await Frames(6);
            await Shot("w5b2_08_raze_hint");
            mode.OrderAt(hutAt);
            mode.ClearSelection();
            Hover(new Vector2(40, 40));
            Step(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.Sortie) || !world.Buildings.Has(hut), 1500);
            sim.Step(30);
            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(h.X, h.Y);
            await Frames(6);
            await Shot("w5b2_09_raze");
        }

        if (_root.Director is { } d)
        {
            await Settle(d);
        }

        Step(sim, () => !CampaignRules.TryGet(world, out _), 30000);
        Position home = sim.Positions.Get(world.HeroEntity);
        view.Camera.CenterOnTile(home.TileX, home.TileY);
        if (_root.Director is { } reporter)
        {
            for (int i = 0; i < 300 && !(reporter.Letter.Visible && reporter.Letter.TitleText.Length > 0); i++)
            {
                await Frames(1);
            }

            await Seconds(14);
        }

        await Shot("w5b2_10_report_letter");
        GD.Print("UI_SHOTS campaign: events " + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}")));
    }

    // Wave 3b (03 §17.2 «Два театра сразу»): a raid on the city during the storm — the card of the second theatre with «К обороне», then the
    // defence shown with the card of the storm on top.
    private async Task TwoTheatres(CoreSimulation sim, WorldView view, Ui.Battle.BattleHud hud)
    {
        GameWorld world = sim.World!;
        _host.Send(new DevTestRaidCommand(4, "auto", Ram: false)); // the camp on the map sends no raid of its own
        sim.Step();
        Step(sim, () => Core.Battle.BattleRules.CityTheatre(world) is not null, 20_000);
        await Frames(10);
        GD.Print($"UI_SHOTS campaign: second theatre '{hud.OtherText}'");
        await Shot("w3b_07_second_theatre");
        hud.PressDefence();
        sim.Step(2);
        await Frames(12);
        Position home = sim.Positions.Get(world.HeroEntity);
        view.Camera.CenterOnTile(home.TileX, home.TileY);
        await Frames(6);
        GD.Print($"UI_SHOTS campaign: shown {_root.BattleTheatre?.Kind}, other '{hud.OtherText}'");
        await Shot("w3b_08_defence_with_storm_card");
    }

    // Steps the simulation until `done` (at most `limit` ticks).
    private static void Step(CoreSimulation sim, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit && !done(); i++)
        {
            sim.Step();
        }
    }
}
