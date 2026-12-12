using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.11 screenshots (<c>UI_SHOTS_SCENE=siege_days</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_11/</c>): the days of the siege (A3-05). The field camp's «Приказ дня» with the garrison's line, the
/// blockade given (one click) and its day at ×8, the next morning with the garrison smaller, the bombardment with the catapult and its crew at
/// the wall, the envoys sent away. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunSiegeDaysAsync()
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
                GD.PushError("UI_SHOTS siege_days: no view, minimap or window «Войско»");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS siege_days: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
            sim.Step();
            foreach ((string item, int count) in new[] { ("berries", 900), ("stone", 100) })
            {
                if (storage != EntityId.None && sim.Content.TryGetId(item, out Core.Content.DefId id))
                {
                    Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, id, count);
                }
            }

            for (int i = 0; i < 14; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            sim.Step(4);
            Position hero = sim.Positions.Get(world.HeroEntity);
            if (sim.Content.TryGetId("siege_catapult", out Core.Content.DefId catapultId) && Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int kx, out int ky))
            {
                Core.Combat.CombatRules.Spawn(sim, catapultId, FactionIds.Player, ((ky + 1) * world.Size) + kx + 1); // the workshop's catapult, put out
                sim.Step(2);
            }

            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed)
                .OrderBy(s => Math.Abs(s.X - cx) + Math.Abs(s.Y - cy))];
            if (camps.Count == 0)
            {
                GD.PushError("UI_SHOTS siege_days: no orc camp on the map");
                return;
            }

            SettlementRecord camp = camps[0];
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(6);

            army.Open();
            await Frames(4);
            army.PressMuster();
            if (minimap.Window?.Card is not { } card)
            {
                GD.PushError("UI_SHOTS siege_days: no target card");
                return;
            }

            card.Show(camp.Id);
            await Frames(6);
            card.ChooseWagon(WagonSize.Large);
            card.Press(AssaultMode.Plunder);
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out PartyRecord party))
            {
                GD.PushError("UI_SHOTS siege_days: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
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
            CampaignRules.TryGet(world, out PartyRecord seen);
            GD.Print($"UI_SHOTS siege_days: phase {seen.Phase}, theatre {_root.BattleTheatre?.Phase}, hud {_root.BattleHud?.Visible}/{_root.BattleHud?.ApproachShown}");
            if (_root.BattleHud is not { ApproachShown: true } hud)
            {
                GD.PushError("UI_SHOTS siege_days: the approaches are not shown");
                return;
            }

            CampaignRules.TryGet(world, out party);
            _host.Scheduler.IsPaused = true;
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(party.CampTile % world.Size, party.CampTile / world.Size);
            await Frames(10);

            // 1. The field camp: «Приказ дня» with its four orders, the garrison's line.
            GD.Print($"UI_SHOTS siege_days: line '{hud.SiegeText}', buttons {string.Join(" ", hud.SiegeButtons.Select(b => $"{b.Key}:{(b.Value.Disabled ? "off" : "on")}"))}");
            await Shot("w4_11_01_order_of_the_day");

            // 2. The blockade, one click: the day runs at ×8; the line says the order.
            hud.PressSiegeOrder("blockade");
            sim.Step(2);
            await Frames(10);
            GD.Print($"UI_SHOTS siege_days: blockade given, speed {_host.Scheduler.Speed}, line '{hud.SiegeText}'");
            await Shot("w4_11_02_blockade_given");

            // 3. The next morning: the garrison smaller, the morale lower, a new order may be given.
            _host.Scheduler.IsPaused = true;
            Step(sim, () => SiegeDayRules.Of(sim) is { Order: SiegeOrder.None }, (int)sim.Calendar.TicksPerDay + 10);
            sim.Step(2);
            await Frames(10);
            GD.Print($"UI_SHOTS siege_days: next morning, line '{hud.SiegeText}'");
            await Shot("w4_11_03_next_morning");

            // 4. The bombardment: the catapult and its crew go up to the wall nearest the field camp and shoot.
            hud.PressSiegeOrder("bombard");
            _host.Scheduler.IsPaused = true;
            sim.Step((int)(sim.Calendar.TicksPerDay / 6));
            EntityId catapult = world.Combatants.Entities.ToArray().FirstOrDefault(e => sim.Content.Get(world.Combatants.Get(e).Unit).Id == "siege_catapult"
                && world.Combatants.Get(e).Faction == FactionIds.Player);
            if (catapult != EntityId.None && sim.Positions.TryGet(catapult, out Position at))
            {
                view.Camera.SetZoom(3f);
                view.Camera.CenterOnTile(at.TileX, at.TileY - 4);
            }

            await Frames(10);
            int shots = world.CombatEvents.Count(e => e.Kind == Core.Combat.CombatEventKind.EngineFired);
            string where = sim.Positions.TryGet(catapult, out Position now) ? $"{now.TileX},{now.TileY}" : "?";
            GD.Print($"UI_SHOTS siege_days: bombardment, {shots} shots seen, catapult {catapult} at {where}, camp {party.CampTile % world.Size},{party.CampTile / world.Size}, line '{hud.SiegeText}'");
            await Shot("w4_11_04_bombardment");

            // 5. The envoys the next day: heard by a broken garrison (the camp taken without a storm), or sent away (a toast).
            Step(sim, () => SiegeDayRules.Of(sim) is { Order: SiegeOrder.None }, (int)sim.Calendar.TicksPerDay + 10);
            hud.PressSiegeOrder("parley");
            _host.Scheduler.IsPaused = true;
            sim.Step(2);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(party.CampTile % world.Size, party.CampTile / world.Size);
            await Frames(10);
            GD.Print($"UI_SHOTS siege_days: parley, line '{hud.SiegeText}', events " + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}")));
            bool surrendered = world.CampaignEvents.Any(e => e.Kind == CampaignEventKind.Surrendered);
            await Shot(surrendered ? "w4_11_05_parley_surrendered" : "w4_11_05_parley_refused");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS siege_days: " + e);
        }
    }
}
