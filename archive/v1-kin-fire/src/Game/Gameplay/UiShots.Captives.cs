using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Smoke;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.6 screenshots (<c>UI_SHOTS_SCENE=captives</c>, best with <c>UI_SHOTS_SIZE=512</c>): the captives who talk. The captive's row in
/// the embassies of the window «Мир» with «Допросить ▾» and «Отпустить и проследить», the three ways opened under it and the tooltip of the bribe,
/// an answer awaited in the line, the letter of an answer, the board of the clues with the captive's words and «Допросить пленного», the scout's
/// card on his token with «Вернуть» and the same card after it. The world is made by <see cref="PacifyScenario"/> through Core's rules. Not a test:
/// the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunCaptivesAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (_root.Director is not { } director || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS captives: no director or minimap");
                return;
            }

            // A defended town with the camps left in the fog (the investigation stays open, a scout may follow).
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS captives: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            sim.Step();
            if (Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int sx, out int sy) && sim.Content.TryGetId("berries", out Core.Content.DefId berries))
            {
                Smoke.BuildingRenderSmoke.PutIntoStorage(sim, Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []), berries, 600);
            }

            for (int i = 0; i < 12; i++)
            {
                _host.Send(new SpawnResidentCommand(i < 8 ? "guard" : "archer"));
            }

            _host.Send(new GiveItemCommand("gold", 200));
            sim.Step(3);
            director.Enabled = true;
            if (PacifyScenario.TakeCaptives(_host) is { } noCaptive)
            {
                GD.PushError("UI_SHOTS captives: " + noCaptive);
                return;
            }

            await Settle(director);
            _root.LeaveBattle();
            await LeaveBattleAsync();
            await Settle(director);
            List<CaptiveRecord> held = [.. CaptiveRules.Held(world)];
            GD.Print($"UI_SHOTS captives: gold {world.Treasury}, {held.Count} held, sources {string.Join(",", held.Select(c => c.Source))}, investigations {world.Investigations.All.Count}");
            FactionIds.TryOfRace(sim.Content, "orc", out byte orc);

            // The window «Мир» with the embassies of the orcs: the captive's row.
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is not { } window || _root.Factions is not { } factions)
            {
                GD.PushError("UI_SHOTS captives: no world window");
                return;
            }

            CaptiveRecord first = held[0];
            window.AskCaptive(orc, -1);
            await Frames(10);
            await Shot("w3b6_01_captive_row");

            // «Допросить ▾»: the three ways under the row, the bribe's tooltip.
            window.AskCaptive(orc, first.Id);
            await Seconds(0.3);
            await Shot("w3b6_02_ways_open");
            if (factions.DeedButtons.FirstOrDefault(b => b.Name == "captive_bribe_" + first.Id) is { } bribe)
            {
                Hover(bribe.GetGlobalRect().GetCenter());
                await Seconds(1.6);
                await Shot("w3b6_03_bribe_tooltip");
                Hover(new Vector2(40, 40));
                bribe.EmitSignal(BaseButton.SignalName.Pressed);
                sim.Step(2);
                factions.Select(orc);
                await Frames(10);
                await Shot("w3b6_04_answer_awaited");
            }

            // A second captive intimidated: the answer at once, its letter.
            minimap.Window?.Close();
            if (held.Count > 1)
            {
                _host.Send(new CaptiveOrderCommand(held[1].Id, CaptiveOrder.Intimidate));
                sim.Step(2);
                for (int i = 0; i < 300 && !director.Letter.Visible; i++)
                {
                    await Frames(1);
                }

                await Seconds(10);
                await Shot("w3b6_05_letter_answered");
                await Settle(director);
            }

            // The board of the clues with the captive's words and «Допросить пленного».
            minimap.OpenWorld();
            await Frames(10);
            if (minimap.Window is { } board)
            {
                board.ShowSearch();
                await Frames(10);
                GD.Print($"UI_SHOTS captives: board '{board.Search.TitleText}' | {board.Search.Clues.Count} clues | ask {board.Search.AskButton.Visible} '{board.Search.AskButton.TooltipText}'");
                await Shot("w3b6_06_board_with_captive_words");
            }

            minimap.Window?.Close();

            // «Отпустить и проследить» on the last one: the scout's token and his card with «Вернуть».
            CaptiveRecord last = held[^1];
            for (int i = 0; i < 2; i++)
            {
                _host.Send(new SpawnResidentCommand("farmer")); // the scout who follows is an ordinary resident, not a soldier
            }

            Step(sim, () => CaptiveFollow.WhyNot(sim, last.Id) is null, 3000);
            string? why = CaptiveFollow.WhyNot(sim, last.Id);
            GD.Print($"UI_SHOTS captives: follow of captive {last.Id}: {why ?? "allowed"}");
            if (why is null)
            {
                _host.Send(new CaptiveOrderCommand(last.Id, CaptiveOrder.ReleaseFollow));
                sim.Step(2);
                await Settle(director);
                Step(sim, () => world.Scouting.Trips.Any(t => t.OnTrack && t.Mode == ScoutMode.Reading), 20_000);
                await Frames(20);
                await Settle(director);
                await Seconds(2);
                await Settle(director);
                minimap.OpenWorld();
                await Frames(10);
                if (minimap.Window is { } map && MinimapMarks.Scouts(sim).FirstOrDefault() is { Scout.IsValid: true } token)
                {
                    (int px, int py) = Core.Geometry.IsoProjection.TileCenter(token.Tile % world.Size, token.Tile / world.Size);
                    map.ZoomAt(map.CurrentLayout().ToLocal(new Vector2(px, py)), 3);
                    await Frames(10);
                    map.ClickAt(map.CurrentLayout().ToLocal(new Vector2(px, py)));
                    await Frames(10);
                    GD.Print($"UI_SHOTS captives: scout card '{map.ScoutCard.StatusText.Replace('\n', '|')}'");
                    await Shot("w3b6_07_scout_card");
                    map.ScoutCard.RecallButton.EmitSignal(BaseButton.SignalName.Pressed);
                    sim.Step(2);
                    map.ScoutCard.Refresh();
                    await Frames(10);
                    GD.Print($"UI_SHOTS captives: after «Вернуть» '{map.ScoutCard.StatusText.Replace('\n', '|')}' disabled {map.ScoutCard.RecallButton.Disabled}");
                    await Shot("w3b6_08_scout_recalled");
                }

                minimap.Window?.Close();
            }

            GD.Print("UI_SHOTS captives: events " + string.Join(" ", world.FactionEvents.Select(e => e.Kind + ":" + e.Reason)));
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS captives: " + e);
        }
    }
}
