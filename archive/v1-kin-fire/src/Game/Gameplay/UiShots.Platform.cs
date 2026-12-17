using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.12 screenshots (<c>UI_SHOTS_SCENE=platform</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_12/</c>): the siege platform (A3-09). The field camp's «Площадка» buttons, the trebuchet's site at its first
/// and last stages with the builders, the trebuchet standing, its day of bombardment on the war camp's tower, the siege tower at the wall with its
/// bridge in the storm. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunPlatformAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.Minimap is not { } minimap || _root.Army is not { } army)
            {
                GD.PushError("UI_SHOTS platform: no view, minimap or window «Войско»");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS platform: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
            sim.Step();
            foreach ((string item, int count) in new[] { ("berries", 900), ("stone", 60), ("wood", 200) })
            {
                if (storage != EntityId.None && sim.Content.TryGetId(item, out Core.Content.DefId id))
                {
                    Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, id, count);
                }
            }

            for (int i = 0; i < 16; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            sim.Step(4);
            Position hero = sim.Positions.Get(world.HeroEntity);
            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed
                && !s.IsStand).OrderBy(s => Math.Abs(s.X - cx) + Math.Abs(s.Y - cy))];
            if (camps.Count == 0)
            {
                GD.PushError("UI_SHOTS platform: no orc camp on the map");
                return;
            }

            // A camp with towers for the trebuchet to break when there is one (a war camp or a stronghold), else the nearest.
            SettlementRecord camp = camps.Exists(s => s.Level >= 1) ? camps.First(s => s.Level >= 1) : camps[0];
            GD.Print($"UI_SHOTS platform: target {camp.Id} level {camp.Level} at {camp.X},{camp.Y}");

            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(6);
            army.Open();
            await Frames(4);
            army.PressMuster();
            if (minimap.Window?.Card is not { } card)
            {
                GD.PushError("UI_SHOTS platform: no target card");
                return;
            }

            card.Show(camp.Id);
            await Frames(6);
            card.ChooseWagon(WagonSize.Large);
            card.Press(AssaultMode.Plunder);
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out PartyRecord party))
            {
                GD.PushError("UI_SHOTS platform: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
                return;
            }

            minimap.Window?.Close();
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 12000);
            sim.Step(60);
            if (_root.Director is { } director)
            {
                await Settle(director);
            }

            _host.Scheduler.IsPaused = false;
            await Frames(20);
            _host.Scheduler.IsPaused = true;
            if (_root.BattleHud is not { ApproachShown: true } hud)
            {
                GD.PushError("UI_SHOTS platform: the approaches are not shown");
                return;
            }

            CampaignRules.TryGet(world, out party);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(party.CampTile % world.Size, party.CampTile / world.Size);
            await Frames(10);

            // 1. The field camp: «Площадка» with a button per engine beside «Приказ дня».
            GD.Print($"UI_SHOTS platform: buttons {string.Join(" ", hud.PlatformButtons.Select(b => $"{b.Key}:{(b.Value.Disabled ? "off" : "on")}"))}, stock {WagonRules.StockLeft(sim.Content, party)}");
            await Shot("w4_12_01_platform_buttons");

            // 2. The trebuchet ordered, one click: the site behind the camp, the builders walking to it, stage 1.
            hud.PressPlatform("siege_trebuchet");
            sim.Step(2);
            int site = SiegePlatformRules.Sites(sim) is { Count: > 0 } sites ? sites[0].Tile : party.CampTile;
            Step(sim, () => SiegePlatformRules.Sites(sim) is { Count: > 0 } s && s[0].Progress > 20, 2000);
            view.Camera.SetZoom(3f);
            view.Camera.CenterOnTile(site % world.Size, site / world.Size);
            await Frames(10);
            GD.Print($"UI_SHOTS platform: site at {site % world.Size},{site / world.Size}, line '{hud.PlatformText}'");
            await Shot("w4_12_02_site_begun");

            // 3. The last stage: the frame nearly whole.
            Step(sim, () => SiegePlatformRules.Sites(sim) is { Count: > 0 } s && (s[0].Stage >= SiegePlatformRules.Stages - 1 || s[0].Built), 4000);
            await Frames(10);
            GD.Print($"UI_SHOTS platform: last stage, line '{hud.PlatformText}'");
            await Shot("w4_12_03_site_last_stage");

            // 4. The trebuchet stands on its site; the tower is ordered next to it.
            Step(sim, () => SiegePlatformRules.Sites(sim) is { Count: > 0 } s && s[0].Built, 4000);
            sim.Step(2);
            hud.PressPlatform("siege_tower");
            sim.Step(40);
            await Frames(10);
            GD.Print($"UI_SHOTS platform: trebuchet built, tower ordered, line '{hud.PlatformText}', events " + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}").TakeLast(4)));
            await Shot("w4_12_04_trebuchet_built");

            // 5. The bombardment: the trebuchet strikes the war camp's tower from behind the field camp.
            Step(sim, () => SiegePlatformRules.Sites(sim).All(s => s.Built), 6000);
            hud.PressSiegeOrder("bombard");
            _host.Scheduler.IsPaused = true;
            sim.Step((int)(sim.Calendar.TicksPerDay / 8));
            EntityId trebuchet = Party(world).Platform?.Works.FirstOrDefault(w => sim.Content.Get(w.Unit).Id == "siege_trebuchet")?.Engine ?? EntityId.None;
            if (StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord target))
            {
                view.Camera.SetZoom(2f);
                view.Camera.CenterOnTile((target.X + (site % world.Size)) / 2, (target.Y + (site / world.Size)) / 2);
            }

            await Frames(10);
            int shots = world.CombatEvents.Count(e => e.Kind == Core.Combat.CombatEventKind.EngineFired && e.Subject == trebuchet);
            GD.Print($"UI_SHOTS platform: bombardment, {shots} trebuchet shots, line '{hud.SiegeText}'");
            await Shot("w4_12_05_trebuchet_bombard");

            // 6. The storm: the siege tower rolls to the wall and lays its bridge.
            Step(sim, () => SiegeDayRules.Of(sim) is { Order: SiegeOrder.None }, (int)sim.Calendar.TicksPerDay + 10);
            _host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
            sim.Step(2);
            Step(sim, () => !CampaignRules.TryGet(world, out PartyRecord p) || p.Platform?.Works.Any(w => w.BridgeList.Count > 0) == true, 4000);
            PlatformWork? tower = CampaignRules.TryGet(world, out PartyRecord stormed) ? stormed.Platform?.Works.FirstOrDefault(w => sim.Content.Get(w.Unit).Id == "siege_tower") : null;
            if (tower is not null && sim.Positions.TryGet(tower.Engine, out Position towerAt))
            {
                view.Camera.SetZoom(3f);
                view.Camera.CenterOnTile(towerAt.TileX, towerAt.TileY - 2);
            }

            sim.Step(30);
            await Frames(10);
            GD.Print($"UI_SHOTS platform: storm, tower bridges {tower?.BridgeList.Count ?? -1}, events " + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}").TakeLast(5)));
            await Shot("w4_12_06_tower_bridge");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS platform: " + e);
        }
    }

    private static PartyRecord Party(GameWorld world) => CampaignRules.TryGet(world, out PartyRecord party) ? party : throw new InvalidOperationException("no campaign");
}
