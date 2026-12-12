using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.16 screenshots (<c>UI_SHOTS_SCENE=review</c>, best with <c>UI_SHOTS_SIZE=512</c>): a town with a campfire, a storage and guards is raided
/// and the raid ends; the letter of the end with «Разбор»; the review laid over the town with its card (the red way, the sack, the blue guards, the green
/// tips); the same close up; «Построить здесь» of the first tip, which opens the build shelf on its building at the place. Not a test: the pictures are
/// looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunReviewAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.ReviewOverlay is not { } overlay || _root.ReviewCard is not { } card)
            {
                GD.PushError("UI_SHOTS review: no view, director or review overlay");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS review: no room for the campfire");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            EntityId storage = EntityId.None;
            if (Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int sx, out int sy))
            {
                storage = Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, []);
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            view.Camera.SetZoom(1f);

            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } raid)
            {
                GD.PushError("UI_SHOTS review: no raid");
                return;
            }

            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id), sim.Calendar.TicksPerDay * 8);
            await LeaveBattleAsync();
            _root.Outcome?.Close();
            director.Letter.Close();
            if (world.Factions.LastRaid is not { } last)
            {
                GD.PushError("UI_SHOTS review: no last raid");
                return;
            }

            RaidReview? probe = RaidReview.Of(sim, last);
            GD.Print($"UI_SHOTS review: last raid from {last.Source} entered at {last.EntryTile % world.Size},{last.EntryTile / world.Size}, {last.Outcome}, fallen {last.Fallen}, fled {last.Fled}; "
                + $"review: path {probe?.Path.Count}, loot {probe?.Loot.Count}, defenders {probe?.Defenders.Count}, tips {string.Join(",", probe?.Tips.Select(t => $"{t.Kind}@{t.Tile % world.Size},{t.Tile / world.Size}") ?? [])}");

            // 1. The letter of the end offers «Разбор».
            string era = Construction.CurrentEra(sim).Id;
            long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            var end = new Cinema.Moment(Cinema.MomentKind.RaidDefeated, sim.Tick) { Faction = FactionIds.NameOf(sim.Content, last.Faction) };
            director.Letter.Present(Cinema.MomentText.For(end, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(4);
            GD.Print($"UI_SHOTS review: letter offers review {director.Letter.ReviewOffered}");
            await Shot("w3b16_01_letter_with_review");

            // 2. «Разбор» lays the diagram over the town with its card.
            director.Letter.ReviewButton.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(6);
            GD.Print($"UI_SHOTS review: showing {overlay.IsShowing}, left {overlay.SecondsLeft:0.0} s, card {card.Visible}: {card.SummaryText} | {string.Join(" | ", card.TipTexts)}");
            await Shot("w3b16_02_review_over_town");

            // 3. Close up on the way in the town.
            if (overlay.Review is { } review)
            {
                int tile = review.Path.Count > 1 ? review.Path[1] : review.EntryTile;
                view.Camera.SetZoom(2f);
                view.Camera.CenterOnTile(tile % world.Size, tile / world.Size);
                await Frames(6);
                await Shot("w3b16_03_review_close_up");
                view.Camera.SetZoom(1f);
                view.Camera.CenterOnTile(home.CenterX, home.CenterY);
                await Frames(4);

                // 4. «Построить здесь» of the first tip: the camera goes there, the shelf opens on the building.
                if (card.BuildButtons.Count > 0)
                {
                    card.BuildButtons[0].EmitSignal(BaseButton.SignalName.Pressed);
                    await Frames(8);
                    var menu = _root.GetNode<BuildMenu>("Ui/Root/BuildMenu");
                    GD.Print($"UI_SHOTS review: build pressed, shelf open {menu.IsOpen}, preview {menu.PreviewId}, tab {menu.Category}");
                    await Shot("w3b16_04_build_here");
                    menu.ToggleVisible();
                }
            }

            // 5. The card goes by a click on it; the town is clean again.
            overlay.Dismiss();
            await Frames(4);
            await Shot("w3b16_05_dismissed");
            _ = storage;
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS review: " + e);
        }
    }
}
