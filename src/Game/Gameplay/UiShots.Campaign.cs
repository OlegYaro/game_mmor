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
/// Wave 5b-2 screenshots (<c>UI_SHOTS_SCENE=campaign</c>): the thin campaign. A town with a storage of food and eleven soldiers; the
/// campaign panel tells the strength in words before the march; «В поход» calls it: the war banner at the muster, the panel on the march,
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
        PlayerRaidPanel? panel = _root.Hud.AlertColumn.GetNodeOrNull<PlayerRaidPanel>(PlayerRaidPanel.NodeName);
        Position hero = sim.Positions.Get(world.HeroEntity);
        view.Camera.SetZoomIndex(2);
        view.Camera.CenterOnTile(hero.TileX, hero.TileY);
        panel?.Refresh();
        await Frames(6);
        await Shot("w5b2_01_campaign_estimate");

        _host.Send(new CampaignSetCommand(camp.Id, "plunder", new UnitSelection([])));
        sim.Step(2);
        if (!CampaignRules.TryGet(world, out PartyRecord party))
        {
            GD.PushError("UI_SHOTS campaign: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
            return;
        }

        view.Camera.SetZoomIndex(3);
        view.Camera.CenterOnTile(party.EntryTile % world.Size, party.EntryTile / world.Size);
        panel?.Refresh();
        await Frames(6);
        await Shot("w5b2_02_muster_banner");

        Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.March, 2000);
        panel?.Refresh();
        await Frames(6);
        await Shot("w5b2_03_march_panel");

        Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && !CampaignRules.IsOffMap(sim, p), 6000);
        sim.Step(40);
        Position walking = sim.Positions.Get(world.HeroEntity);
        view.Camera.SetZoomIndex(3);
        view.Camera.CenterOnTile(walking.TileX, walking.TileY);
        await Frames(6);
        await Shot("w5b2_04_column_walk");

        Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 4000);
        sim.Step(120);
        CampaignRules.TryGet(world, out party);
        view.Camera.SetZoomIndex(3);
        view.Camera.CenterOnTile(party.CampTile % world.Size, party.CampTile / world.Size);
        panel?.Refresh();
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

        await Frames(6);
        await Shot("w5b2_06_field_camp");

        // The storm; once the gate is broken, a hut behind it: the raze hint, then the razers draw a sortie (a hut behind a whole palisade
        // shows the refusal instead).
        if (CampaignRules.TryGet(world, out party) && CampaignRules.WhyNotOrder(sim, CampaignRules.AssaultOrder, -1) is null)
        {
            _host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
            sim.Step(150);
            view.Camera.SetZoomIndex(2);
            view.Camera.CenterOnTile(camp.X, camp.Y + 6);
            panel?.Refresh();
            await Frames(10);
            await Shot("w5b2_07_storm");
        }

        Step(sim, () => world.CombatEvents.Any(e => e.Kind == CombatEventKind.GateBroken && e.Reason == "enemy") || !CampaignRules.TryGet(world, out _), 2500);
        List<EntityId> fighters = [.. PlayerRaidRules.Members(world).Where(m => m != world.HeroEntity && CombatRules.IsAlive(sim, m))];
        EntityId hut = SettlementMaterializer.BuildingsOf(world, camp.Id)
            .Where(b => Core.Buildings.Construction.DefOf(sim.Content, world.Buildings.Get(b)).Id == "orc_hut")
            .OrderBy(b => CommandOrders.WhyNotRaze(sim, new UnitSelection(fighters), b) is null ? 0 : 1)
            .FirstOrDefault();
        if (hut != EntityId.None && fighters.Count > 0)
        {
            Building h = world.Buildings.Get(hut);
            view.Camera.SetZoomIndex(2);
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
            view.Camera.SetZoomIndex(3);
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

    // Steps the simulation until `done` (at most `limit` ticks).
    private static void Step(CoreSimulation sim, Func<bool> done, int limit)
    {
        for (int i = 0; i < limit && !done(); i++)
        {
            sim.Step();
        }
    }
}
