using Core.Army;
using Core.Battle;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.17 screenshots (<c>UI_SHOTS_SCENE=wounded</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_17/</c>): the wounded and the infirmary (A3-29). A town with a barracks, an infirmary and 13 swordsmen: the
/// infirmary's card with its free beds; a campaign with a medium train storms the nearest orc camp — the stretchers on the battle's strip; the result
/// card «Пали N · Ранены M»; the wounded home in the beds; a healer at work (twice as fast); a wounded risen again. Not a test: the pictures are
/// looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunWoundedAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view)
            {
                GD.PushError("UI_SHOTS wounded: no view");
                return;
            }

            List<EntityId> made = [];
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS wounded: no room for the town hall");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, made);
            EntityId storage = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx + 1, sy + 1, 0, made) : EntityId.None;
            EntityId infirmary = Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int ix, out int iy)
                ? Smoke.BuildingRenderSmoke.PutFinished(sim, "infirmary", ix + 1, iy + 1, 0, made) : EntityId.None;
            if (storage == EntityId.None || infirmary == EntityId.None)
            {
                GD.PushError("UI_SHOTS wounded: no room for the storage or the infirmary");
                return;
            }

            foreach ((string item, int count) in new[] { ("berries", 900), ("stone", 40), ("wood", 60) })
            {
                if (sim.Content.TryGetId(item, out DefId id))
                {
                    Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, id, count);
                }
            }

            Spawn(13, "guard");
            Spawn(4, "farmer");
            sim.Step(4);

            // 1. The infirmary's card: six free beds.
            Building ib = world.Buildings.Get(infirmary);
            view.Camera.SetZoom(3f);
            view.Camera.CenterOnTile(ib.X + 1, ib.Y + 1);
            var inspector = _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");
            inspector.Show(infirmary);
            await Frames(8);
            GD.Print($"UI_SHOTS wounded: infirmary beds {WoundedRules.BedsOf(sim, infirmary)}, in town {WoundedRules.BedsInTown(sim)}");
            await Shot("w4_17_01_infirmary_beds_free");
            inspector.Hide();

            // 2. A campaign with a medium train storms the nearest orc camp: the stretchers on the battle's strip.
            Position heroAt = sim.Positions.Get(world.HeroEntity);
            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && s.State != SettlementState.Destroyed)
                .OrderBy(s => Math.Abs(s.X - heroAt.TileX) + Math.Abs(s.Y - heroAt.TileY))];
            if (camps.Count == 0)
            {
                GD.PushError("UI_SHOTS wounded: no orc camp on the map");
                return;
            }

            _host.Send(new CampaignSetCommand(camps[0].Id, "plunder", new UnitSelection([]), Wagon: WagonSize.Medium));
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out PartyRecord party))
            {
                GD.PushError("UI_SHOTS wounded: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
                return;
            }

            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 9000);
            _host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
            sim.Step(2);
            Step(sim, () => WoundedRules.InWagon(sim, party.Id) >= 3 || !CampaignRules.TryGet(world, out _), 4000);
            if (_root.Director is { } director)
            {
                await Settle(director);
            }

            _host.Scheduler.IsPaused = true;
            CampaignRules.TryGet(world, out party);
            SettlementRecord target = camps[0];
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(target.X, target.Y);
            await Frames(90); // the storm's title card fades
            _host.Scheduler.IsPaused = true;
            GD.Print($"UI_SHOTS wounded: in the wagons {WoundedRules.InWagon(sim, party.Id)} of {WoundedRules.WagonPlaces(sim, party.Id)}, stripes '{CampaignText.Stripes(sim, key => TranslationServer.Translate(key))}'");
            await Shot("w4_17_02_battle_stretchers");

            // 3. Home: the result card counts the fallen and the wounded apart.
            _host.Send(new CampaignOrderCommand(CampaignRules.WithdrawOrder));
            sim.Step(2);
            Step(sim, () => BattleRules.Theatres(world).Any(t => t.Kind == BattleKind.Assault && t.Result is not null) || !CampaignRules.TryGet(world, out _), 6000);
            await Frames(10);
            BattleResult? result = BattleRules.Theatres(world).LastOrDefault(t => t.Kind == BattleKind.Assault)?.Result;
            GD.Print($"UI_SHOTS wounded: result fallen {result?.Fallen.Count}, carried {result?.Carried.Count}, lightly {result?.Wounded.Count}");
            await Shot("w4_17_03_result_fallen_wounded");

            // 4. The wounded in the beds of the infirmary (the wagons hand them over the hour after the campaign is home).
            if (_root.BattleResult is { } card)
            {
                card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
                sim.Step();
                await Frames(4);
            }

            Step(sim, () => !CampaignRules.TryGet(world, out _), 20000);
            sim.Step((int)(sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay) + 2);
            view.Camera.SetZoom(3f);
            view.Camera.CenterOnTile(ib.X + 1, ib.Y + 1);
            inspector.Show(infirmary);
            await Frames(8);
            GD.Print($"UI_SHOTS wounded: beds {WoundedRules.BedsInTown(sim)}, at home {WoundedRules.CountAt(sim, WoundedPlace.Home)}, wounded {WoundedRules.Count(sim)}");
            await Shot("w4_17_04_infirmary_beds_taken");

            // 5. A healer at work: twice as fast.
            if (sim.Content.Combat.Specialists is { } specialists)
            {
                Spawn(1, specialists.Healer);
                sim.Step(4);
            }

            inspector.Show(infirmary);
            await Frames(8);
            await Shot("w4_17_05_infirmary_healer");
            inspector.Hide();

            // 6. One rises again: the toast «… встал после ран».
            long seen = world.ResidentEvents.Count == 0 ? 0 : world.ResidentEvents[^1].Sequence;
            Step(sim, () => world.ResidentEvents.Any(e => e.Sequence > seen && e.Kind == ResidentEventKind.Recovered), 40000);
            EntityId risen = world.ResidentEvents.Last(e => e.Kind == ResidentEventKind.Recovered).Resident;
            if (sim.Positions.TryGet(risen, out Position stands))
            {
                view.Camera.CenterOnTile(stands.TileX, stands.TileY);
            }

            await Seconds(3); // the toasts before it go one by one
            await Shot("w4_17_06_risen_toast");
            GD.Print($"UI_SHOTS wounded: risen {world.Wounded.Risen}, died {world.Wounded.Died}, carried {world.Wounded.Carried}");
            GD.Print($"UI_SHOTS done: {_count} files in {_dir}");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS wounded: " + e);
        }
    }
}
