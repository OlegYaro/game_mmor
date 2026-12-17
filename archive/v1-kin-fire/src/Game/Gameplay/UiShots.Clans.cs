using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.18 screenshots. <c>UI_SHOTS_SCENE=clans</c> (best with <c>UI_SHOTS_SIZE=1024</c> or 2048, and a seed with camps of every character):
/// the orc camps with their palisades by character (skulls on stakes, brush and feathers, a second row of stakes) and their totem poles, from afar and
/// close, and the black column of a burnt camp (forced by the scene). <c>UI_SHOTS_SCENE=omens</c>: a raid coming at dusk — the smoke on the side of the
/// real source, the fires at the edge of the fog, the watchman's letter naming the sign on the shields. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunClansAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.SiegeLayer is not { } siege)
            {
                GD.PushError("UI_SHOTS clans: no view or siege layer");
                return;
            }

            if (Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
                sim.Step();
            }

            List<SettlementRecord> camps = [.. world.Factions.Settlements.Where(s => ClanCrest.IsRaidingCamp(sim, s.Faction) && s.State != SettlementState.Destroyed && !s.IsStand)
                .OrderBy(s => Math.Abs(s.X - world.Map.Start.X) + Math.Abs(s.Y - world.Map.Start.Y))];
            GD.Print($"UI_SHOTS clans: {camps.Count} camps, characters {string.Join(" ", camps.Select(c => $"{c.Id}:{CampLook.CharacterOf(sim, c.Id)}"))}");

            // One camp of each character first, then any other, three at most.
            List<SettlementRecord> picked = [];
            foreach (CampCharacter character in Enum.GetValues<CampCharacter>())
            {
                if (camps.FirstOrDefault(c => CampLook.CharacterOf(sim, c.Id) == character && picked.All(p => p.Id != c.Id)) is { Id: > 0 } found)
                {
                    picked.Add(found);
                }
            }

            foreach (SettlementRecord extra in camps.Where(c => picked.All(p => p.Id != c.Id)))
            {
                if (picked.Count < 3)
                {
                    picked.Add(extra);
                }
            }

            int n = 0;
            foreach (SettlementRecord camp in picked)
            {
                n++;
                CampCharacter character = CampLook.CharacterOf(sim, camp.Id);
                (int fx, int fy) = InFrontOf(world, camp, 7);
                EntityId hero = world.HeroEntity;
                sim.Positions.Get(hero) = CoreSimulation.TileCenter(fx, fy);
                world.Movers.Get(hero) = Core.Heroes.Mover.Idle;
                for (int i = 0; i < 800 && StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord now) && now.State != SettlementState.Active; i++)
                {
                    sim.Step();
                }

                sim.Step(4);
                view.Camera.SetZoom(1f);
                view.Camera.CenterOnTile(camp.X, camp.Y);
                await Seconds(2);
                sim.Step(6); // the layers look at the walls every few ticks, and the sprites of the buildings are on the map by now
                await Seconds(1);
                ClanHeraldry arms = ClanCrest.Of(sim.Seed, camp.Id);
                GD.Print($"UI_SHOTS clans: camp {camp.Id} {character}, state {StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord s2) switch { true => s2.State.ToString(), _ => "?" }}, "
                    + $"known {CampSigns.Known(sim, world, StrategicSettlements.TryGet(world, camp.Id, out SettlementRecord s3) ? s3 : camp)}, stakes {siege.StakesOf(camp.Id)} ({siege.StakeLookOf(camp.Id)}), "
                    + $"totem {arms.Totem} at {siege.TotemTileOf(camp.Id)}, totems drawn {siege.TotemCount}");
                await Shot($"w3b18_{n:00}_camp_{character.ToString().ToLowerInvariant()}");

                // Close on the totem pole and the palisade near it.
                if (siege.TotemTileOf(camp.Id) is { } totem)
                {
                    view.Camera.SetZoom(2.5f);
                    view.Camera.CenterOnTile(totem.X, totem.Y);
                    await Seconds(1);
                    await Shot($"w3b18_{n:00}_camp_{character.ToString().ToLowerInvariant()}_totem_close");
                }

                view.Camera.SetZoom(2.5f);
                view.Camera.CenterOnTile(camp.X + 5, camp.Y + 5);
                await Seconds(1);
                await Shot($"w3b18_{n:00}_camp_{character.ToString().ToLowerInvariant()}_wall_close");
            }

            // The black column of a burnt camp, forced: the first camp of the list, fresh and then half gone.
            if (picked.Count > 0)
            {
                SettlementRecord camp = picked[0];
                view.Ambient.ForcedBurnt = [new BurntColumn(camp.Id, camp.X, camp.Y, 1000)];
                view.Ambient.LookAtSmoke();
                view.Camera.SetZoom(1f);
                view.Camera.CenterOnTile(camp.X, camp.Y);
                await Seconds(8);
                GD.Print($"UI_SHOTS clans: burnt columns {view.Ambient.BurntColumns.Count}, puffs {view.Ambient.BurntPuffs()}");
                await Shot("w3b18_90_burnt_fresh");
                view.Ambient.ForcedBurnt = [new BurntColumn(camp.Id, camp.X, camp.Y, 250)];
                view.Ambient.LookAtSmoke();
                await Seconds(14);
                GD.Print($"UI_SHOTS clans: burnt (weak) puffs {view.Ambient.BurntPuffs()}");
                await Shot("w3b18_91_burnt_dying");
                view.Ambient.ForcedBurnt = null;
            }
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS clans: " + e);
        }
    }

    private async Task RunOmensAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS omens: no view or director");
                return;
            }

            director.Enabled = true;
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS omens: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            // The day goes on to dusk before the raid is told.
            int dusk = sim.Calendar.NightStartHour - Game.World.RaidOmenRules.DuskHoursBefore;
            while (sim.Calendar.At(sim.Tick).Hour < dusk)
            {
                sim.Step(30);
            }

            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            RaidForecast forecast = RaidForecast.Of(sim);
            long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            GD.Print($"UI_SHOTS omens: hour {sim.Calendar.At(sim.Tick).Hour}, outlook {forecast.Outlook}, arrives in {(forecast.ArrivalTick - sim.Tick) / (double)hour:0.0} h");
            view.Camera.SetZoom(0.5f);
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            await Frames(30);

            // The omens on the side of the source, and the fires at the edge of the fog.
            view.Ambient.LookAtSmoke();
            await Seconds(6);
            GD.Print($"UI_SHOTS omens: omen {view.Ambient.Omen} side {view.Ambient.OmenSide}, fires {view.Ambient.EdgeFires.Count}, census {view.Ambient.OmenCensus()}");
            await Shot("w3b18_21_omens_dusk_wide");
            if (view.Ambient.EdgeFires.Count > 0)
            {
                Vector2 spot = view.Ambient.EdgeFires[view.Ambient.EdgeFires.Count / 2];
                view.Camera.SetZoom(1f);
                view.Camera.CenterOnWorld(spot);
                await Seconds(2);
                await Shot("w3b18_22_fires_at_fog_edge");
            }

            // The watchman's letter, with the sign on the shields: the day goes on to the warning.
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                sim.Step(10);
                director.Advance(0.1);
            }

            await Frames(6);
            GD.Print($"UI_SHOTS omens: letter shown {director.Letter.Visible}: '{(director.Letter.Visible ? director.Letter.BodyText : string.Empty)}'");
            await Shot("w3b18_20_letter_sign");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS omens: " + e);
        }
    }
}
