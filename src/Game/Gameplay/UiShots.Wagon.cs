using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Travel;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.10 screenshots (<c>UI_SHOTS_SCENE=wagon</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_10/</c>): the wagon train of the campaign (A3-19). The target card with the train's choice (medium at
/// first, then large), «Выступить» pressed on the card (the three clicks), the campaign's banner on the world map with its two stripes, the field
/// camp with the wagons standing in it and the stripes on the battle's strip, the stripes after a day out. Not a test: the pictures are looked
/// at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunWagonAsync()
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
                GD.PushError("UI_SHOTS wagon: no view, minimap or window «Войско»");
                return;
            }

            GameWorld world = sim.World!;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS wagon: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []) : EntityId.None;
            sim.Step();
            foreach ((string item, int count) in new[] { ("berries", 600), ("stone", 40), ("wood", 60), ("lumber", 30) })
            {
                if (storage != EntityId.None && sim.Content.TryGetId(item, out Core.Content.DefId id))
                {
                    Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, id, count);
                }
            }

            for (int i = 0; i < 13; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 3; i++)
            {
                _host.Send(new SpawnResidentCommand("archer"));
            }

            sim.Step(4);
            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed)
                .OrderBy(s => Math.Abs(s.X - cx) + Math.Abs(s.Y - cy))];
            if (camps.Count == 0)
            {
                GD.PushError("UI_SHOTS wagon: no orc camp on the map");
                return;
            }

            SettlementRecord camp = camps[0];
            Position hero = sim.Positions.Get(world.HeroEntity);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(6);

            // 1. «Войско» → «Собрать войско» → the camp's card: the train's choice, medium at first, with its line.
            army.Open();
            await Frames(4);
            army.PressMuster();
            if (minimap.Window?.Card is not { } card)
            {
                GD.PushError("UI_SHOTS wagon: no target card");
                return;
            }

            card.Show(camp.Id);
            await Frames(8);
            GD.Print($"UI_SHOTS wagon: card '{card.StatusText.Replace('\n', '|')}', train {card.Wagon}");
            await Shot("w4_10_01_card_medium");
            card.ChooseWagon(WagonSize.Large);
            await Frames(6);
            await Shot("w4_10_02_card_large");
            card.ChooseWagon(WagonSize.Medium);
            card.Press(AssaultMode.Plunder); // the third click: «Выступить» with the medium train
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out PartyRecord party) || party.Train is null)
            {
                GD.PushError("UI_SHOTS wagon: the campaign with a train was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
                return;
            }

            // 2. The march: the banner on the world map carries the two stripes (food, stock).
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.March, 3000);
            sim.Step(60);
            minimap.OpenWorld();
            await Frames(10);
            GD.Print($"UI_SHOTS wagon: march, stripes {WagonRules.StripesOf(sim)}, armies {minimap.Armies.Count(a => a.Kind == MapArmyKind.Campaign)}");
            await Shot("w4_10_03_map_banner_stripes");
            minimap.Window?.Close();

            // 3. The field camp: the wagons stand around it; the battle's strip shows the stripes.
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 6000);
            sim.Step(60);
            CampaignRules.TryGet(world, out party);
            GD.Print($"UI_SHOTS wagon: camp {party.CampTile}, train {party.Train}");
            if (_root.Director is { } director)
            {
                await Settle(director);
            }

            EntityId cart = party.Train?.CartList.FirstOrDefault(c => sim.Positions.Has(c)) ?? EntityId.None;
            Position at = cart != EntityId.None ? sim.Positions.Get(cart) : default;
            GD.Print($"UI_SHOTS wagon: carts {party.Train?.CartList.Count}, first at {at.TileX},{at.TileY}");
            // A day and a half in the camp (the storm's title card is gone, the camera is ours): the food stripe on the battle's strip goes down.
            sim.Step((int)(sim.Calendar.TicksPerDay * 3 / 2));
            _host.Scheduler.IsPaused = true;
            await Frames(10);
            (int x, int y) look = cart != EntityId.None ? (at.TileX, at.TileY) : (party.CampTile % world.Size, party.CampTile / world.Size);
            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(look.x, look.y);
            await Frames(10);
            GD.Print($"UI_SHOTS wagon: a day and a half later, stripes {WagonRules.StripesOf(sim)}");
            await Shot("w4_10_04_field_camp_wagons");
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(look.x, look.y);
            await Frames(10);
            await Shot("w4_10_05_stripes_later");
            GD.Print("UI_SHOTS wagon: events " + string.Join(" ", world.CampaignEvents.Select(e => $"{e.Kind}:{e.Ticks}")));
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS wagon: " + e);
        }
    }
}
