using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.15 screenshots (<c>UI_SHOTS_SCENE=campaign_stages</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_15/</c>): one campaign by its stages, «разведка → зал» (A3-04). The nearest orc camp is made a stronghold by the
/// developer's helper (a young map has none) so the campaign has the fifth stage; the card of the сборы before the scout's look and after it (the mock-up,
/// «что взять», the regiments' boxes), the banner's pips on the world map, the siege, the storm and the hall with the stage row of the battle's strip.
/// Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunCampaignStagesAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.Minimap is not { } minimap || _root.Army is not { } army || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS campaign_stages: no view, minimap, director or window «Войско»");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS campaign_stages: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
            sim.Step();
            foreach ((string item, int count) in new[] { ("berries", 1600), ("stone", 60), ("wood", 300) })
            {
                if (storage != EntityId.None && sim.Content.TryGetId(item, out Core.Content.DefId id))
                {
                    Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, id, count);
                }
            }

            EntityId lodge = EntityId.None;
            if (sim.Content.Campaign.Scouting is { } scouting && Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int lx, out int ly))
            {
                lodge = Smoke.BuildingRenderSmoke.PutFinished(sim, scouting.Building, lx, ly, 0, []);
                _host.Send(new SpawnResidentCommand("farmer"));
            }

            for (int i = 0; i < 20; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            sim.Step(4);
            Position hero = sim.Positions.Get(world.HeroEntity);
            SettlementRecord? nearest = world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed
                && !s.IsStand).OrderBy(s => Math.Abs(s.X - cx) + Math.Abs(s.Y - cy)).Cast<SettlementRecord?>().FirstOrDefault();
            if (nearest is not { } first)
            {
                GD.PushError("UI_SHOTS campaign_stages: no orc camp on the map");
                return;
            }

            _host.Send(new DevStrongholdCommand(first.Id, 40));
            sim.Step(2);
            SettlementRecord camp = world.Factions.Settlements.First(s => s.Id == first.Id);
            GD.Print($"UI_SHOTS campaign_stages: target {camp.Id} level {camp.Level} garrison {camp.Garrison}, stages {CampaignPlanRules.StagesOf(sim, camp.Id).Count}");

            // 1. The card before the scout's look: «[Разведка]», the mock-up of one look or none.
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(6);
            army.Open();
            await Frames(4);
            army.PressMuster();
            if (minimap.Window?.Card is not { } card)
            {
                GD.PushError("UI_SHOTS campaign_stages: no target card");
                return;
            }

            card.Show(camp.Id);
            await Frames(8);
            GD.Print($"UI_SHOTS campaign_stages: before the look '{card.StatusText.Replace('\n', '|')}'");
            await Shot("w4_15_01_card_scouting");

            // 2. A scout looks at the camp (or the watch, until the mock-up has the scouting's detail); the card again: «[Подготовка]», «что взять».
            int needed = sim.Content.Campaign.Stages?.ScoutDetail ?? 2;
            for (int trip = 0; trip < needed && (CampaignPlanRules.MockupOf(sim, camp.Id)?.Detail ?? 0) < needed; trip++)
            {
                sim.Step(200); // the farmer takes the lodge
                LadderText.LodgeFor(sim, camp.Id, out string? why);
                GD.Print($"UI_SHOTS campaign_stages: lodge {lodge}, scout {(why ?? "can go")}");
                card.Scout(); // «Разведать», as the player would
                sim.Step(2);
                int before = CampaignPlanRules.MockupOf(sim, camp.Id)?.Looks ?? 0;
                Step(sim, () => (CampaignPlanRules.MockupOf(sim, camp.Id)?.Looks ?? 0) > before, 20000);
                GD.Print($"UI_SHOTS campaign_stages: looks {CampaignPlanRules.MockupOf(sim, camp.Id)?.Looks}, detail {CampaignPlanRules.MockupOf(sim, camp.Id)?.Detail}");
            }
            if (CampaignPlanRules.Advise(sim, camp.Id, CampaignRules.DefaultFighters(sim, camp.Id)) is { Wagon: not WagonSize.None } advice)
            {
                card.ChooseWagon(advice.Wagon);
            }

            card.Show(camp.Id);
            await Frames(8);
            GD.Print($"UI_SHOTS campaign_stages: after the look '{card.StatusText.Replace('\n', '|')}', regiments {string.Join(' ', card.Regiments)}");
            await Shot("w4_15_02_card_prepared");
            if (card.Regiments.Count > 1)
            {
                card.TickRegiment(card.Regiments[^1].Number, false);
                await Frames(6);
                GD.Print($"UI_SHOTS campaign_stages: regiment {card.Regiments[^1].Number} stays home, '{card.StatusText.Replace('\n', '|')}'");
                await Shot("w4_15_03_regiment_unticked");
                card.TickRegiment(card.Regiments[^1].Number, true);
                await Frames(2);
            }

            card.Press(AssaultMode.Plunder);
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out PartyRecord party))
            {
                GD.PushError("UI_SHOTS campaign_stages: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
                return;
            }

            // 3. The march: the banner's pips on the world map (the scouting and the preparation settled).
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.March, 3000);
            sim.Step(60);
            minimap.OpenWorld();
            await Frames(10);
            GD.Print($"UI_SHOTS campaign_stages: march, plan {Plan(world)}");
            await Shot("w4_15_04_map_banner_stages");
            minimap.Window?.Close();

            // 4. The siege: a day of blockade meets the siege stage; the stage row under the battle's strip.
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 12000);
            sim.Step(60);
            await Settle(director);
            _host.Scheduler.IsPaused = false;
            await Frames(20);
            _host.Scheduler.IsPaused = true;
            if (_root.BattleHud is not { ApproachShown: true } hud)
            {
                GD.PushError("UI_SHOTS campaign_stages: the approaches are not shown");
                return;
            }

            hud.PressSiegeOrder("blockade");
            sim.Step(2);
            _host.Scheduler.IsPaused = true;
            Step(sim, () => SiegeDayRules.Of(sim) is { Order: SiegeOrder.None }, (int)sim.Calendar.TicksPerDay + 10);
            sim.Step(2);
            await Settle(director);
            CampaignRules.TryGet(world, out party);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(party.CampTile % world.Size, party.CampTile / world.Size);
            await Frames(10);
            GD.Print($"UI_SHOTS campaign_stages: after a day of siege, plan {Plan(world)}");
            await Shot("w4_15_05_siege_stage");

            // 5. The storm: the walls passed meet the storm stage.
            _host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
            sim.Step(2);
            Step(sim, () => !CampaignRules.TryGet(world, out PartyRecord p) || p.Plan?.IsSettled(CampaignStage.Storm) != false, 9000);
            await Settle(director);
            await Look(view, sim, camp.Id, 2f);
            GD.Print($"UI_SHOTS campaign_stages: storm, plan {Plan(world)}");
            await Shot("w4_15_06_storm_stage");

            // 6. The hall: the chief called out when he may be (the duel decides at once), else the storm goes on until his fate or the end.
            if (CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1) is null)
            {
                hud.PressDuel();
                sim.Step(2);
            }

            Step(sim, () => !CampaignRules.TryGet(world, out PartyRecord p) || p.Plan?.IsSettled(CampaignStage.Hall) != false
                || CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1) is null, 9000);
            if (CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1) is null)
            {
                hud.PressDuel();
                sim.Step(2);
                Step(sim, () => !CampaignRules.TryGet(world, out PartyRecord p) || p.Plan?.IsSettled(CampaignStage.Hall) != false, 6000);
            }

            await Settle(director);
            await Look(view, sim, camp.Id, 2f);
            GD.Print($"UI_SHOTS campaign_stages: hall, fate {world.Factions.ChiefHalls.Of(camp.Id).Fate}, plan {Plan(world)}");
            await Shot("w4_15_07_hall_stage");

            // 7. Home: the report counts the stages; the chronicle keeps them.
            if (CampaignRules.TryGet(world, out _))
            {
                _host.Send(new CampaignOrderCommand(CampaignRules.WithdrawOrder));
                sim.Step(2);
            }

            Step(sim, () => !CampaignRules.TryGet(world, out PartyRecord _), 20000);
            await Settle(director);
            CampaignReport? report = world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Report)?.Report;
            GD.Print($"UI_SHOTS campaign_stages: home, report {report}, stage events "
                + string.Join(" ", world.CampaignEvents.Where(e => e.Kind == CampaignEventKind.StageMet).Select(e => $"{e.Reason}:+{e.Ticks}")));
            var heroWindow = _root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
            heroWindow.Open();
            await Frames(10);
            GD.Print($"UI_SHOTS campaign_stages: fame {Core.Heroes.ChiefRules.Fame(sim)}");
            await Shot("w4_15_08_hero_fame");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS campaign_stages: " + e);
        }
    }

    private static string Plan(GameWorld world) => CampaignRules.TryGet(world, out PartyRecord p) ? p.Plan?.ToString() ?? "none" : "over";
}
