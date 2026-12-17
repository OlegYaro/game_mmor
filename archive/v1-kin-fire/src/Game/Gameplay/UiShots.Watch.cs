using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.13 screenshots (<c>UI_SHOTS_SCENE=watch</c>): a raid walks out with the town's goods (the letter «Враг ушёл … след тяжёлый»); it is
/// home and the card of its place says «У них наше: N возов» with «Оставить наблюдать»; a scout goes and watches it («наблюдает» at his token on the
/// map, the card names him); the next raid gathers there and the watch tells it at once (the letter with its force); the letters of the loads taken
/// back and of a watch ambushed, as the watcher tells them. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunWatchAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS watch: no view, director or minimap");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS watch: no room for the campfire");
                return;
            }

            // A small town with a full storage: the raid has something to carry off.
            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            foreach (string building in new[] { "house", "storage" })
            {
                if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int bx, out int by))
                {
                    continue;
                }

                EntityId put = Smoke.BuildingRenderSmoke.PutFinished(sim, building, bx, by, 0, []);
                if (building == "storage")
                {
                    if (!world.Inventories.Has(put))
                    {
                        world.Inventories.Add(put, Core.Heroes.Inventory.Create(0, 0));
                    }

                    ref Core.Heroes.Inventory stock = ref world.Inventories.Get(put);
                    foreach ((string item, int count) in new[] { ("wood", 200), ("berries", 400) })
                    {
                        if (sim.Content.TryGetId(item, out Core.Content.DefId id))
                        {
                            stock = stock.AddPile(id, count);
                        }
                    }
                }
            }

            foreach (string profession in new[] { "builder", "builder" })
            {
                _host.Send(new SpawnResidentCommand(profession));
            }

            sim.Step(2);
            var watcher = new MomentWatcher { RumourTicks = 0 };
            var moments = new List<Moment>();
            watcher.Collect(sim, moments);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            string era = Construction.CurrentEra(sim).Id;
            long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;

            // 1. A raid comes, takes what it takes and walks out with it: the letter «Враг ушёл … след тяжёлый».
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } raid)
            {
                GD.PushError("UI_SHOTS watch: no raid");
                return;
            }

            Step(sim, () => world.Factions.Parties.FirstOrDefault(p => p.Id == raid.Id) is not { State: not PartyState.Retreating }, sim.Calendar.TicksPerDay * 5);
            Step(sim, () => world.Factions.Parties.FirstOrDefault(p => p.Id == raid.Id) is not { State: PartyState.Retreating } || LootRules.CarriedBy(world, raid.Id) > 0,
                sim.Calendar.TicksPerDay);
            Step(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidRetreated && e.Shift == raid.Id)
                || !world.Factions.Parties.Any(p => p.Id == raid.Id && p.State == PartyState.Retreating), sim.Calendar.TicksPerDay);
            moments.Clear();
            watcher.Collect(sim, moments);
            GD.Print($"UI_SHOTS watch: tick {sim.Tick}, carried {LootRules.CarriedBy(world, raid.Id)} loads, moments {string.Join(",", moments.Select(m => m.Kind))}");
            if (moments.FirstOrDefault(m => m.Kind == MomentKind.RaidRetreated) is { } gone)
            {
                director.Letter.Present(MomentText.For(gone, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                GD.Print($"UI_SHOTS watch: letter '{director.Letter.TitleText}': {director.Letter.BodyText}; search offered {director.Letter.SearchOffered}");
                await Shot("w3b13_01_letter_heavy_trail");
                director.Letter.Close();
            }

            await LeaveBattleAsync();
            _root.Outcome?.Close();

            // 2. The raid is home: the loads lie at its place. Everything seen, so the place is found; its card.
            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id), sim.Calendar.TicksPerDay * 4);
            int holder = world.Factions.LootHeld.All.Where(l => !l.Carried).Select(l => l.Holder).FirstOrDefault(raid.Source);
            GD.Print($"UI_SHOTS watch: tick {sim.Tick}, held {world.Factions.LootHeld.All.Count(l => !l.Carried)} loads at {holder}");
            _host.Send(new RevealAllCommand());
            sim.Step(2);
            if (!StrategicSettlements.TryGet(world, holder, out SettlementRecord camp))
            {
                GD.PushError($"UI_SHOTS watch: no holder {holder}");
                return;
            }

            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } window)
            {
                ZoomOn(window, world, camp.X, camp.Y, 4);
                await Frames(10);
                window.ClickAt(window.CurrentLayout().ToLocal(PixelOf(camp.X, camp.Y)));
                await Frames(12);
                GD.Print($"UI_SHOTS watch: card of {camp.Id} '{window.Card.StatusText.Replace('\n', '|')}', watch button {window.Card.WatchButton.Visible} "
                    + $"enabled {!window.Card.WatchButton.Disabled} '{window.Card.WatchButton.Reason}'");
                await Shot("w3b13_02_target_card_loot_watch");

                // 3. «Оставить наблюдать»: a scout walks there and watches.
                window.Card.Watch();
                sim.Step(2);
                Step(sim, () => CampWatch.WatchOf(world, camp.Id) is { } w && CampWatch.IsWatching(w), sim.Calendar.TicksPerDay * 2);
                window.Card.Refresh();
                await Frames(12);
                GD.Print($"UI_SHOTS watch: tick {sim.Tick}, watching {CampWatch.WatchOf(world, camp.Id) is { } t && CampWatch.IsWatching(t)}, "
                    + $"card '{window.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w3b13_03_map_watching");
                window.ResetView();
            }

            minimap.Window?.Close();

            // 4. The next raid gathers at the place watched: the watch tells it at once, with its force.
            moments.Clear();
            watcher.Collect(sim, moments);
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            moments.Clear();
            watcher.Collect(sim, moments);
            Moment? word = moments.FirstOrDefault(m => m.Kind == MomentKind.RaidWatched);
            GD.Print($"UI_SHOTS watch: tick {sim.Tick}, raid from {world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement)?.Source}, "
                + $"word {word is not null}, moments {string.Join(",", moments.Select(m => m.Kind))}");
            word ??= new Moment(MomentKind.RaidWatched, sim.Tick, camp.X, camp.Y)
            {
                Faction = "orc", AtTick = sim.Tick + (hour * 9), Amount = 6, Direction = CompassDirection.East,
                Force = ["4*unit.orc_warrior.name", "2*unit.wolf_rider.name"],
            };
            director.Letter.Present(MomentText.For(word, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS watch: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
            await Shot("w3b13_04_letter_raid_watched");
            director.Letter.Close();

            // 5. The letters of the loads taken back and of a watch ambushed, as the watcher would tell them.
            var back = new Moment(MomentKind.LootRecovered, sim.Tick, camp.X, camp.Y) { Faction = "orc", Amount = 3, Numbers = [3, 72] };
            director.Letter.Present(MomentText.For(back, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS watch: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
            await Shot("w3b13_05_letter_loot_recovered");
            director.Letter.Close();
            var hurt = new Moment(MomentKind.CampaignReport, sim.Tick, camp.X, camp.Y)
            {
                Faction = "orc", Reason = MomentText.TrackPrefix + CampWatch.WatchAmbushed, Name = "Рэй", Amount = 1, AtTick = sim.Tick + (hour * 6),
            };
            director.Letter.Present(MomentText.For(hurt, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS watch: letter '{director.Letter.TitleText}': {director.Letter.BodyText}; search offered {director.Letter.SearchOffered}");
            await Shot("w3b13_06_letter_watch_ambushed");
            director.Letter.Close();

            // 6. A found clan's raid foreseen on its road, without a watch (the early word; the messenger and the bell keep their time).
            var road = (word ?? new Moment(MomentKind.RaidWatched, sim.Tick)) with { Reason = MomentText.ForeseenReason, Tick = sim.Tick };
            director.Letter.Present(MomentText.For(road, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS watch: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
            await Shot("w3b13_07_letter_raid_foreseen");
            director.Letter.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS watch: " + e);
        }
    }
}
