using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.14 screenshots (<c>UI_SHOTS_SCENE=chief_hall</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_14/</c>): the chief's hall (A3-33). The nearest orc camp is made a stronghold by the developer's helper
/// (<see cref="DevStrongholdCommand"/>: a young map has none), the campaign storms it; the chief in his hall with his guard and his line in «Вести», the rally,
/// «Поединок» with its chance, the duel's scene and what came of it. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunChiefHallAsync()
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
                GD.PushError("UI_SHOTS chief_hall: no view, minimap or window «Войско»");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS chief_hall: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
            sim.Step();
            foreach ((string item, int count) in new[] { ("berries", 1200), ("stone", 60), ("wood", 200) })
            {
                if (storage != EntityId.None && sim.Content.TryGetId(item, out Core.Content.DefId id))
                {
                    Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, id, count);
                }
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
                GD.PushError("UI_SHOTS chief_hall: no orc camp on the map");
                return;
            }

            _host.Send(new DevStrongholdCommand(first.Id, 150));
            sim.Step(2);
            SettlementRecord camp = world.Factions.Settlements.First(s => s.Id == first.Id);
            GD.Print($"UI_SHOTS chief_hall: target {camp.Id} level {camp.Level} garrison {camp.Garrison} at {camp.X},{camp.Y}, chief level {ChiefHallRules.IsChiefLevel(sim.Content, camp)}");

            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(6);
            army.Open();
            await Frames(4);
            army.PressMuster();
            if (minimap.Window?.Card is not { } card)
            {
                GD.PushError("UI_SHOTS chief_hall: no target card");
                return;
            }

            card.Show(camp.Id);
            await Frames(6);
            card.Press(AssaultMode.Plunder);
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out PartyRecord party))
            {
                GD.PushError("UI_SHOTS chief_hall: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
                return;
            }

            minimap.Window?.Close();
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 12000);
            sim.Step(60);
            if (_root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS chief_hall: no director");
                return;
            }

            await Settle(director);
            _host.Scheduler.IsPaused = false;
            await Frames(20);
            _host.Scheduler.IsPaused = true;
            if (_root.BattleHud is not { ApproachShown: true } hud)
            {
                GD.PushError("UI_SHOTS chief_hall: the approaches are not shown");
                return;
            }

            // 1. The storm reaches the hall: the chief with his guard, his line in «Вести».
            _host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
            sim.Step(2);
            Step(sim, () => Chief(sim, camp.Id) is var c && c != EntityId.None && AnyOfOursNear(sim, world, c, 8), 6000);
            await Look(view, sim, camp.Id, 3f);
            GD.Print($"UI_SHOTS chief_hall: at the hall, line '{hud.ChiefText}', duel button {(hud.DuelButton.Visible ? hud.DuelButton.Text : "hidden")}");
            await Shot("w4_14_01_chief_in_hall");

            // 2. «Поединок» with its chance once the hall is surrounded.
            Step(sim, () => CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1) is null || Chief(sim, camp.Id) == EntityId.None, 3000);
            await Look(view, sim, camp.Id, 2f);
            string? why = CampaignRules.WhyNotOrder(sim, ChiefHallRules.DuelOrder, -1);
            GD.Print($"UI_SHOTS chief_hall: duel {(why ?? "open")}, button '{hud.DuelButton.Text}' {(hud.DuelButton.Disabled ? "off" : "on")}, line '{hud.ChiefText}'");
            await Shot("w4_14_02_duel_button");

            // 3. The duel's scene (ten seconds, a click skips it) and 4. what came of it.
            if (why is null)
            {
                director.Enabled = true; // off in an automated run; the duel's scene is the picture wanted
                await Frames(2);
                await Settle(director);
                director.Planner?.ResetCooldown();
                hud.PressDuel();
                sim.Step(2);
                _host.Scheduler.IsPaused = false;
                await Frames(150);
                GD.Print($"UI_SHOTS chief_hall: duel scene playing {director.IsPlaying}, events " + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}:{e.Ticks}").TakeLast(3)));
                await Shot("w4_14_03_duel_scene");
                await WaitScene(director);
                await Settle(director);
                ulong start = Time.GetTicksUsec();
                while ((Time.GetTicksUsec() - start) / 1e6 < 4)
                {
                    await Frames(1); // the title stays three seconds past the scene (cinema.json titleSeconds); the shots after it are of the battle
                }

                await Look(view, sim, camp.Id, 2f);
                GD.Print($"UI_SHOTS chief_hall: after the duel, fate {world.Factions.ChiefHalls.Of(camp.Id).Fate}, duel {world.Factions.ChiefHalls.Of(camp.Id).Duel}, line '{hud.ChiefText}'");
                await Shot("w4_14_04_duel_result");
            }

            // 5. The rally, when the storm goes on: the line «сплотил гарнизон»; 6. the chief's fate (fallen, fled, yielded) or the storm's end.
            Step(sim, () => world.Factions.ChiefHalls.Of(camp.Id) is { Rallied: true } or { Fate: not ChiefFate.None } || !CampaignRules.TryGet(world, out PartyRecord _), 6000);
            await Look(view, sim, camp.Id, 3f);
            GD.Print($"UI_SHOTS chief_hall: rally {world.Factions.ChiefHalls.Of(camp.Id).Rallied}, line '{hud.ChiefText}', events "
                + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}").TakeLast(4)));
            await Shot("w4_14_05_rally");
            Step(sim, () => ChiefHallRules.View(sim, camp.Id) is { Fate: not ChiefFate.None } or { Fleeing: true } || !CampaignRules.TryGet(world, out PartyRecord _), 9000);
            await Look(view, sim, camp.Id, 2f);
            GD.Print($"UI_SHOTS chief_hall: fate {world.Factions.ChiefHalls.Of(camp.Id).Fate}, fleeing {ChiefHallRules.View(sim, camp.Id).Fleeing}, line '{hud.ChiefText}', events "
                + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Reason}").TakeLast(4)));
            await Shot("w4_14_06_fate");

            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS chief_hall: " + e);
        }
    }

    private static EntityId Chief(CoreSimulation sim, int camp) =>
        sim.World is { } world && StrategicSettlements.TryGet(world, camp, out SettlementRecord s) ? ChiefHallRules.ChiefOf(sim, world, s) : EntityId.None;

    private static bool AnyOfOursNear(CoreSimulation sim, GameWorld world, EntityId chief, int tiles)
    {
        Position at = sim.Positions.Get(chief);
        return CampaignRules.TryGet(world, out PartyRecord party) && RaidTactics.MembersOf(world, party.Id).Any(m => m != world.HeroEntity
            && sim.Positions.TryGet(m, out Position p) && Math.Max(Math.Abs(p.TileX - at.TileX), Math.Abs(p.TileY - at.TileY)) <= tiles);
    }

    // The camera on the chief (or on the camp when he is gone) at the zoom.
    private async Task Look(Game.World.WorldView view, CoreSimulation sim, int camp, float zoom)
    {
        EntityId chief = Chief(sim, camp);
        (int x, int y) = chief != EntityId.None && sim.Positions.TryGet(chief, out Position p) ? (p.TileX, p.TileY)
            : StrategicSettlements.TryGet(sim.World!, camp, out SettlementRecord s) ? (s.X, s.Y) : (0, 0);
        view.Camera.SetZoom(zoom);
        view.Camera.CenterOnTile(x, y);
        await Frames(10);
    }
}
