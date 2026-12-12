using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Geometry;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.10 screenshots (<c>UI_SHOTS_SCENE=stand</c>, best with <c>UI_SHOTS_SIZE=2048 UI_SHOTS_SEED=1001 UI_SHOTS_TIMEOUT=900</c>: the stand needs
/// a band of 110 to 170 tiles round the town): a raid the camp decides pitches a stand; the map keeps it unmarked while it is unfound; a guard
/// sent near it finds it (the letter «Клан поставил стоянку»); its ground close up (the small shield with the pennant, the heap of loot, the fire);
/// the window «Мир» with the tent and the shield, the camps beside it as dots (everything seen), the card of the stand with its aim; then the
/// clan is made friendly so it raids no more, the days pass, the stand is left: its ashes on the map and on the ground, and the card of the ashes.
/// Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunStandAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS stand: no view, director or minimap");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS stand: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            sim.Step(2);

            // The director stays off (a scene of its own would hide the HUD while the shots go on): the watcher is read here and the letter is put up by hand.
            var watcher = new MomentWatcher { RumourTicks = 0 };
            var moments = new List<Moment>();
            watcher.Collect(sim, moments);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);

            // The camp decides its raid: the first one pitches the stand on the clan's path.
            byte orcs = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc").Faction;
            if (!RaidParty.TryLaunch(sim, world, orcs, PartyKind.Raid, 0, 0, out PartyRecord? raid, out string? why, ladder: true) || raid is null)
            {
                GD.PushError("UI_SHOTS stand: no raid was decided: " + why);
                return;
            }

            SettlementRecord stand = world.Factions.Settlements.FirstOrDefault(s => s.IsStand);
            if (!stand.IsStand)
            {
                GD.PushError($"UI_SHOTS stand: the raid from camp {raid.Source} pitched no stand (map {world.Size})");
                return;
            }

            SettlementRecord camp = world.Factions.Settlements.First(s => s.Id == stand.Owner);
            GD.Print($"UI_SHOTS stand: map {world.Size}, stand {stand.Id} at {stand.X},{stand.Y} of camp {camp.Id} at {camp.X},{camp.Y}, town {home.CenterX},{home.CenterY}, "
                + $"{Math.Max(Math.Abs(stand.X - home.CenterX), Math.Abs(stand.Y - home.CenterY))} tiles away, garrison {stand.Garrison}");
            moments.Clear();
            watcher.Collect(sim, moments);
            GD.Print($"UI_SHOTS stand: moments after the pitch: {string.Join(",", moments.Select(m => m.Kind))}");

            // 1. The map while the stand is unfound: nothing on it.
            minimap.OpenWorld();
            await Frames(10);
            GD.Print($"UI_SHOTS stand: unfound: {MinimapMarks.StandsSeen(sim).Count} stands marked, {StandRules.Found(sim).Count} found");
            await Shot("w3b10_01_map_unfound");
            minimap.Window?.Close();

            // 2. The raid's trail is read (its hunters and trackers walk it): the stand's tile is seen, the stand is found, the letter comes.
            Step(sim, () => StandRules.Found(sim).Count > 0, 60_000);
            sim.Step(20);
            GD.Print($"UI_SHOTS stand: tick {sim.Tick}, found {StandRules.Found(sim).Count}, fog at the stand {world.Fog.GetState(stand.X, stand.Y)}, signs {CampSigns.Of(sim).Count}");
            moments.Clear();
            watcher.Collect(sim, moments);
            GD.Print($"UI_SHOTS stand: moments after the find: {string.Join(",", moments.Select(m => m.Kind))}");
            string era = Construction.CurrentEra(sim).Id;
            long hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            if (moments.FirstOrDefault(m => m.Kind == MomentKind.StandFound) is { } found)
            {
                director.Letter.Present(MomentText.For(found, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                GD.Print($"UI_SHOTS stand: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
                await Shot("w3b10_02_letter_stand_found");
                director.Letter.Close();
            }

            // 3. The ground: the stand close up, then with its camp's shield for the comparison.
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(stand.X, stand.Y);
            await Seconds(1.5);
            await Frames(10);
            GD.Print($"UI_SHOTS stand: ground: {StandSights.Of(sim).Count} sights, crests {string.Join(",", FindSiege(_root)?.Crests?.Crests.Select(c => c.Settlement + (FindSiege(_root)!.Crests!.IsStand(c.Settlement) ? "s" : "c")) ?? [])}");
            await Shot("w3b10_03_stand_ground");
            view.Camera.SetZoom(4f);
            await Frames(10);
            await Shot("w3b10_04_stand_ground_close");
            view.Camera.SetZoom(1f);

            // 4. The window «Мир»: the stand's tent and shield; with everything seen the camps are dots beside it.
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } window)
            {
                ZoomOn(window, world, stand.X, stand.Y, 4);
                await Frames(10);
                GD.Print($"UI_SHOTS stand: map marks {MinimapMarks.StandsSeen(sim).Count} stands, {MinimapMarks.CampsSeen(sim).Count} camps");
                await Shot("w3b10_05_map_stand_found");
                window.ClickAt(window.CurrentLayout().ToLocal(PixelOf(stand.X, stand.Y)));
                await Frames(12);
                GD.Print($"UI_SHOTS stand: card '{window.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w3b10_06_target_card");
                window.Card.Choose(AssaultMode.Plunder); // step 4, wave 4.13: «Разорить» (a stand plundered is ashes)
                await Frames(8);
                GD.Print($"UI_SHOTS stand: card, burn '{window.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w3b10_07_target_card_burn");
                window.ResetView();
            }

            minimap.Window?.Close();
            _host.Send(new RevealAllCommand());
            sim.Step(2);
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } all)
            {
                GD.Print($"UI_SHOTS stand: all seen: {MinimapMarks.StandsSeen(sim).Count} stands, {MinimapMarks.CampsSeen(sim).Count} camps");
                ZoomOn(all, world, (stand.X + camp.X) / 2, (stand.Y + camp.Y) / 2, 5);
                await Frames(10);
                await Shot("w3b10_08_map_stand_and_camp");
                all.ResetView();
            }

            minimap.Window?.Close();

            // 5. The clan is friendly: it raids no more, the days pass, the stand is left. The ashes, on the ground and on the map.
            _host.Send(new DevRelationCommand("orc", 1000));
            sim.Step(2);
            int hourTicks = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            Step(sim, () => StrategicSettlements.TryGet(world, stand.Id, out SettlementRecord s) && s.State == SettlementState.Destroyed, sim.Calendar.TicksPerDay * 40);
            SettlementRecord after = world.Factions.Settlements.First(s => s.Id == stand.Id);
            GD.Print($"UI_SHOTS stand: day {sim.Tick / sim.Calendar.TicksPerDay}, the stand is {after.State}, taken {StandRules.IsTaken(after)}, events {string.Join(" ", world.FactionEvents.Where(e => e.Kind.ToString().StartsWith("Stand", StringComparison.Ordinal)).Select(e => e.Kind + "@" + e.Tick))}");
            sim.Step(hourTicks);

            // The empty town of the scene is lost long before day 20; the defeat is waved away so that the ground stays in the shots.
            await Frames(6);
            _root.Outcome?.Close();
            await Frames(4);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(stand.X, stand.Y);
            await Seconds(1.5);
            await Frames(10);
            GD.Print($"UI_SHOTS stand: layer shows {_root.CampaignLayer?.StandSightCount} marks, {_root.CampaignLayer?.StandSmokeCount} smoking, camera {view.Camera.Position}");
            GD.Print($"UI_SHOTS stand: ashes: {StandSights.Of(sim).Count} sights ({string.Join(",", StandSights.Of(sim).Select(s => s.Kind))})");

            // The letter of a stand taken, as the watcher would tell it (the stand was left here, not taken: the words are looked at).
            var taken = new Moment(MomentKind.StandTaken, sim.Tick, stand.X, stand.Y)
            {
                Faction = "orc",
                Reason = PlunderRules.Destroyed,
                Amount = sim.Content.Raids.Stands?.StandPeaceDays ?? 7,
                Clan = CampNames.Of(sim, stand.Id)?.Clan ?? string.Empty,
                Chief = CampNames.Of(sim, stand.Id)?.Chief ?? string.Empty,
            };
            director.Letter.Present(MomentText.For(taken, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS stand: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
            await Shot("w3b10_12_letter_stand_taken");
            director.Letter.Close();
            await Shot("w3b10_09_ashes_ground");
            view.Camera.SetZoom(1f);

            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } ashes)
            {
                ZoomOn(ashes, world, stand.X, stand.Y, 4);
                await Frames(10);
                await Shot("w3b10_10_map_ashes");
                ashes.ClickAt(ashes.CurrentLayout().ToLocal(PixelOf(stand.X, stand.Y)));
                await Frames(12);
                GD.Print($"UI_SHOTS stand: ashes card '{ashes.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w3b10_11_card_ashes");
            }

            minimap.Window?.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS stand: " + e);
        }
    }

    // The window's map zoomed on tile (x, y).
    private static void ZoomOn(MapWindow window, GameWorld world, int x, int y, int steps)
    {
        window.ZoomAt(window.CurrentLayout().ToLocal(PixelOf(Math.Clamp(x, 0, world.Size - 1), Math.Clamp(y, 0, world.Size - 1))), steps);
    }

    private static Vector2 PixelOf(int x, int y)
    {
        (int px, int py) = IsoProjection.TileCenter(x, y);
        return new Vector2(px, py);
    }

    private static SiegeLayer? FindSiege(Node node)
    {
        if (node is SiegeLayer layer)
        {
            return layer;
        }

        foreach (Node child in node.GetChildren())
        {
            if (FindSiege(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
