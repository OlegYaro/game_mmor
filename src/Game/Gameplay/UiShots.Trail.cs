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
/// Step 3b wave 3б.3 screenshots (<c>UI_SHOTS_SCENE=trail</c>, best with <c>UI_SHOTS_SIZE=512</c>: a smaller map has no room for an orc camp): the
/// dust of an announced raid over the fog; the raiders' column walking in over the unexplored land; the same at dusk with torches; the
/// survivors walking out through the town; the trail they left in the town with its sign, near and far; the sign pressed twice (the scout sets
/// out, the second press says why not); the camp's worn war path on the big map and on the ground. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunTrailAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.TrailSign is not { } sign || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS trail: no view, director, trail sign or minimap");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS trail: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            _host.Send(new SpawnResidentCommand(sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id));
            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            int size = world.Size;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);

            // The raid is announced: its dust over the fog at the place the raiders will appear, at the view's edge while that place is off the screen.
            PartyRecord? raid = await ForceRaidAsync(sim, world, 200);
            if (raid is null)
            {
                return;
            }

            Step(sim, () => sim.Tick >= raid.WarnTick + 1, 60_000);
            await Frames(200);
            GD.Print($"UI_SHOTS trail: dust {view.Ambient.RaidDust}, puffs {view.Ambient.PlumeCount()}, approach tile {raid.ApproachTile}");
            await Shot("w3b3_01_dust_over_fog");
            view.Camera.SetZoom(0.5f);
            await Frames(200);
            await Shot("w3b3_02_dust_over_fog_wide");

            // The raiders appear: a column of dark figures with their dust over the unexplored land.
            Step(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id || p.State == PartyState.Engaged), 60_000);
            view.Column.ForcedDusk = false;
            view.Camera.SetZoom(1f);

            // They walk in over the land the player has not seen: the battle's view follows the column once it is within its bounds.
            Step(sim, () => DeepInTown(sim, world, raid.Id, home, 14), 20_000);
            (int mx, int my) = ColumnCentre(sim, world, raid.Id);
            view.Camera.CenterOnTile(mx, my);
            await Frames(20);
            GD.Print($"UI_SHOTS trail: column {view.Column.FigureCount} figures, {view.Column.InFogCount} in the fog, centre {mx},{my}");
            await Shot("w3b3_03_column_in_the_fog");
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(mx, my);
            await Frames(10);
            await Shot("w3b3_03b_column_in_the_fog_close");

            // The light fails: a torch in the hand of every third.
            view.Column.ForcedDusk = true;
            await Frames(20);
            GD.Print($"UI_SHOTS trail: dusk, {view.Column.TorchCount} torches");
            await Shot("w3b3_04_column_at_dusk_close");
            view.Camera.SetZoom(1f);
            view.Camera.CenterOnTile(mx, my);
            await Frames(10);
            await Shot("w3b3_05_column_at_dusk");

            // They come on into the town; the player beats them back, and the survivors walk out through it.
            view.Column.ForcedDusk = false;
            Step(sim, () => DeepInTown(sim, world, raid.Id, home), 20_000);
            GD.Print($"UI_SHOTS trail: before the retreat tick {sim.Tick}, members {string.Join(" ", RaidTactics.MembersOf(world, raid.Id).Select(m => $"{sim.Positions.Get(m).TileX},{sim.Positions.Get(m).TileY}"))}, territory {home.CenterX},{home.CenterY} r{home.Radius}");
            if (!RaidRules.BeginRetreat(sim, raid.Id))
            {
                GD.PushError("UI_SHOTS trail: the raid would not retreat");
                return;
            }

            sim.Step(150);
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            await Frames(20);
            await Shot("w3b3_06_survivors_walking_out");
            Step(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id || p.State == PartyState.Returning), 20_000);
            await LeaveBattleAsync();
            director.Letter.Close();

            // The trail in the town, with its sign.
            view.Trails.Refresh(force: true);
            if (view.Trails.Town is not { } town)
            {
                GD.Print($"UI_SHOTS trail: trails {string.Join(" | ", world.Factions.Trails.All.Select(t => $"{t.Leg} marks {t.Marks.Count} town {t.TownTileList.Count}"))}; parties {world.Factions.Parties.Count}; tick {sim.Tick}");
                GD.PushError("UI_SHOTS trail: the retreat left no trail in the town");
                return;
            }

            // The whole stretch from deep in the town to its end, then the deep part close (the end lies in the land not yet seen, its sign over the fog).
            (int sx, int sy) = town.Points[0];
            view.Camera.SetZoom(1f);
            view.Camera.CenterOnTile((sx + town.EndX) / 2, (sy + town.EndY) / 2);
            sign.Refresh();
            await Frames(20);
            sign.Refresh();
            // Step 4 wave 4.1 (AX48 (в)): the sign stands at the last explored tile of the stretch, not over the fog at its end.
            int signIndex = RaidTrailRules.SignIndex(town, world.Fog.IsExplored);
            GD.Print($"UI_SHOTS trail: town trail {town.Points.Count} tiles from {sx},{sy}, {view.Trails.PrintCount} prints, side {town.Side}, end {town.EndX},{town.EndY}, sign '{sign.SignText}' at tile {signIndex} of {town.Points.Count} ({(signIndex >= 0 ? town.Points[signIndex] : default)}), hint {RaidTrailRules.HasTownTrail(sim)}");
            await Shot("w3b3_07_town_trail_and_sign");
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(sx, sy + 3);
            sign.Refresh();
            await Frames(10);
            sign.Refresh();
            await Shot("w3b3_08_town_trail_close");
            view.Camera.SetZoom(0.5f);
            sign.Refresh();
            await Frames(10);
            sign.Refresh();
            await Shot("w3b3_09_town_trail_wide");
            view.Camera.SetZoom(1f);
            sign.Refresh();

            // One click on the sign sends the scout; the second says why not.
            bool sent = sign.Press();
            sim.Step(2);
            bool refused = sign.Press();
            await Frames(10);
            GD.Print($"UI_SHOTS trail: sign pressed {sent}, again {refused}, scout out {TrackTextTripOut(sim)}");
            await Shot("w3b3_10_sign_pressed_twice");
            director.Letter.Close();

            // A second raid of the camp wears its war path; the whole map is revealed so the path shows on the map and on the ground.
            Step(sim, () => world.Factions.Parties.Count == 0, 80_000);
            PartyRecord? second = await ForceRaidAsync(sim, world, 200);
            if (second is null)
            {
                return;
            }

            Step(sim, () => world.Factions.Parties.All(p => p.Id != second.Id || p.State == PartyState.Engaged), 60_000);
            Step(sim, () => DeepInTown(sim, world, second.Id, home), 20_000);
            RaidRules.BeginRetreat(sim, second.Id);
            Step(sim, () => world.Factions.Parties.Count == 0, 80_000);
            await LeaveBattleAsync();
            _host.Send(new RevealAllCommand());
            sim.Step(2);
            director.Letter.Close();
            IReadOnlyList<IReadOnlyList<int>> paths = MinimapMarks.WornWarPaths(sim);
            GD.Print($"UI_SHOTS trail: war paths {world.Factions.WarPaths.All.Count}, worn runs {paths.Count}, wear {string.Join(',', world.Factions.WarPaths.All.Select(p => p.Wear))}");
            minimap.OpenWorld();
            await Frames(10);
            await Shot("w3b3_11_war_path_on_the_map");
            minimap.Window?.Close();

            if (paths.Count > 0)
            {
                IReadOnlyList<int> run = paths.OrderByDescending(p => p.Count).First();
                int node = run[run.Count / 2];
                view.Camera.CenterOnTile(node % size, node / size);
                view.Trails.Refresh(force: true);
                await Frames(20);
                GD.Print($"UI_SHOTS trail: {view.Trails.StripCount} strips of trodden grass, centred on {node % size},{node / size}");
                await Shot("w3b3_12_war_path_on_the_ground");
                view.Camera.SetZoom(2f);
                await Frames(10);
                await Shot("w3b3_13_war_path_on_the_ground_close");
            }

            await ShowNothingToBurnAsync(sim, world, minimap);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS trail: " + e);
        }
    }

    // Step 4 wave 4.1 (AX54 (а), AX56 (б), AX64): the card of a march to burn the camp with nobody who can burn — archers only, no militia,
    // the chief a banner — says «сжечь нечем»; then the same card with the guards, who can.
    private async Task ShowNothingToBurnAsync(CoreSimulation sim, GameWorld world, MinimapView minimap)
    {
        SettlementRecord[] camps = [.. world.Factions.Settlements.Where(s => s.State != SettlementState.Destroyed && FactionIds.IsEvil(sim.Content, s.Faction))];
        if (camps.Length == 0)
        {
            GD.PushError("UI_SHOTS trail: no camp for the burn card");
            return;
        }

        SettlementRecord camp = camps[0];

        _host.Send(new SpawnResidentCommand("archer"));
        _host.Send(new SpawnResidentCommand("archer"));
        sim.Step(2);
        EntityId[] archers = [.. world.Combatants.Entities.ToArray().Where(e => e != world.HeroEntity && world.Combatants.Get(e).Faction == FactionIds.Player
            && sim.Content.Get<Core.Content.UnitDef>(world.Combatants.Get(e).Unit).IsRanged)];
        EntityId[] all = [.. world.Combatants.Entities.ToArray().Where(e => e != world.HeroEntity && world.Combatants.Get(e).Faction == FactionIds.Player)];
        Func<IReadOnlyList<EntityId>>? selection = TargetCard.SelectionSource;
        Func<int>? militia = TargetCard.MilitiaSource;
        TargetCard.SelectionSource = () => archers;
        TargetCard.MilitiaSource = () => 0;
        try
        {
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } window)
            {
                ZoomOn(window, world, camp.X, camp.Y, 4);
                await Frames(10);
                window.ClickAt(window.CurrentLayout().ToLocal(PixelOf(camp.X, camp.Y)));
                await Frames(12);
                window.Card.Choose(AssaultMode.Plunder); // step 4, wave 4.13: the burner line shows only on a plundered camp (it burns then)
                await Frames(8);
                GD.Print($"UI_SHOTS trail: burn card, {archers.Length} archers, burners {CampaignRules.BurnersOf(sim, archers, 0)}: '{window.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w4_1_02_card_nothing_to_burn");
                TargetCard.SelectionSource = () => all;
                window.Card.Refresh();
                await Frames(8);
                GD.Print($"UI_SHOTS trail: burn card, {all.Length} fighters, burners {CampaignRules.BurnersOf(sim, all, 0)}: '{window.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w4_1_03_card_burners_go");
            }

            minimap.Window?.Close();
        }
        finally
        {
            TargetCard.SelectionSource = selection;
            TargetCard.MilitiaSource = militia;
        }
    }

    // Forces an orc raid of `points` points and returns its party, or null (an error is logged).
    private async Task<PartyRecord?> ForceRaidAsync(CoreSimulation sim, GameWorld world, int points)
    {
        _host.Send(new DevForceRaidCommand("orc", points));
        sim.Step();
        await Frames(1);
        if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
        {
            GD.PushError("UI_SHOTS trail: the forced raid did not set out");
            return null;
        }

        return raid;
    }

    // The fight's result card is up when the raiders have left: «В город» goes back to the town view, where the sign shows.
    private async Task LeaveBattleAsync()
    {
        await Frames(8);
        if (_root.BattleResult is { Visible: true } card)
        {
            card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);
            await Seconds(1);
        }
    }

    private static (int X, int Y) ColumnCentre(CoreSimulation sim, GameWorld world, int party)
    {
        List<Position> at = [.. RaidTactics.MembersOf(world, party).Select(m => sim.Positions.Get(m))];
        return at.Count == 0 ? (0, 0) : ((int)at.Average(p => p.TileX), (int)at.Average(p => p.TileY));
    }

    // True once a raider stands well inside the territory, so its way back leaves a stretch of tiles in the town.
    private static bool DeepInTown(CoreSimulation sim, GameWorld world, int party, Territory home, int margin = 28)
    {
        long inner = Math.Max(1, home.Radius - margin);
        return RaidTactics.MembersOf(world, party).Any(m =>
        {
            Position p = sim.Positions.Get(m);
            long dx = p.TileX - home.CenterX;
            long dy = p.TileY - home.CenterY;
            return (dx * dx) + (dy * dy) <= inner * inner;
        });
    }

    private static bool TrackTextTripOut(CoreSimulation sim) => Ui.TrackText.TripOf(sim) is not null;
}
