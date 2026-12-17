using Core.Battle;
using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Cinema;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.3 screenshots (<c>UI_SHOTS_SCENE=small_raid</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_3/</c>): the first raid as a lesson and a small raid without the battle mode (CUT-20, A2-28). A village (a town
/// hall, a storage with goods, two guards, laborers); the camps decide the first raid — the hunter's letter names its side, force and hour, the
/// advisor ticks the three things to do; at the warning the raid block shows the banner, the ticks and «К бою»; the raiders at the storage while the
/// city's windows stay open; the result as one line with «Подробнее», the card «Итог боя» over the city, the lesson's letter. Not a test: the pictures
/// are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunSmallRaidAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.RaidPanel is not { } panel || _root.BattleResult is not { } card)
            {
                GD.PushError("UI_SHOTS small_raid: no view, director, raid panel or result card");
                return;
            }

            // A village: the town hall, a storage with goods, two guards and four laborers.
            List<EntityId> made = [];
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS small_raid: no room for the town hall");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, made);
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int sx, out int sy))
            {
                GD.PushError("UI_SHOTS small_raid: no room for the storage");
                return;
            }

            EntityId storage = Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, made);
            foreach (string item in (string[])["berries", "wood", "lumber"])
            {
                Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, sim.Content.TryGetId(item, out DefId id) ? id : default, 40);
            }

            for (int i = 0; i < 2; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 4; i++)
            {
                _host.Send(new SpawnResidentCommand(sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            AdvisorPanel? advisor = _root.FindChild(AdvisorPanel.NodeName, true, false) as AdvisorPanel;
            var watcher = new MomentWatcher { RumourTicks = 2 * sim.Calendar.TicksPerDay, Lesson = AdvisorConfig.Shared?.FirstRaid };
            var moments = new List<Moment>();
            watcher.Collect(sim, moments); // the first look takes the game in
            watcher.Collect(sim, moments); // the second reads the hour: no raid near yet

            // The first raid the camps decide: the lesson.
            byte orcs = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc").Faction;
            if (!RaidParty.TryLaunch(sim, world, orcs, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true) || party is null)
            {
                GD.PushError("UI_SHOTS small_raid: the camps' raid was not decided: " + why);
                return;
            }

            GD.Print($"UI_SHOTS small_raid: lesson {FirstRaidLesson.IsLesson(sim.Content, world, party)}, {RaidParty.CountOf(party.Composition)} fighters, "
                + $"arrives at {sim.Calendar.At(party.ArriveTick).Hour}:00, step {RaidTiers.IdOf(sim.Content, party.Tier)}");
            long ticksPerHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            sim.Step((int)ticksPerHour);
            watcher.Collect(sim, moments);
            if (moments.FirstOrDefault(m => m.Kind == MomentKind.RaidRumour) is not { } rumour)
            {
                GD.PushError("UI_SHOTS small_raid: no rumour of the lesson");
                return;
            }

            director.Letter.Present(MomentText.For(rumour, Construction.CurrentEra(sim).Id, ticksPerHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
            advisor?.Refresh(5);
            await Frames(8);
            GD.Print($"UI_SHOTS small_raid: letter '{director.Letter.TitleText}': {director.Letter.BodyText}; advisor '{advisor?.LessonLine}'");
            await Shot("w4_3_01_rumour_letter");

            // The warning: the banner, the lesson's ticks, «К бою».
            director.Letter.Close();
            Step(sim, () => sim.Tick >= party.WarnTick + 1, 60_000);
            panel.Refresh(0.1);
            panel.BattleButton.Refresh();
            advisor?.Refresh(5);
            await Frames(10);
            GD.Print($"UI_SHOTS small_raid: raid block '{panel.IncomingText}', lesson '{panel.LessonText}', button '{panel.BattleButton.Text}' {panel.BattleButton.Visible}");
            await Shot("w4_3_02_banner_lesson");

            // The raiders at the storage: the city stays open (the storage window), no battle mode.
            BattleTheatre? theatre = BattleRules.CityTheatre(world);
            Step(sim, () => theatre is null || theatre.Phase == BattlePhase.Fight || BattleModeRules.Ended(world, theatre), 60_000);
            Step(sim, () => false, 200);
            _root.UpdateBattleMode(0.016);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(sx, sy);
            panel.Refresh(0.1);
            panel.BattleButton.Refresh();
            await Frames(12);
            GD.Print($"UI_SHOTS small_raid: the fight, raid block '{panel.IncomingText}', mode {_root.InputState.Mode}");
            await Shot("w4_3_03a_small_fight_banner");

            var window = _root.GetNode<StorageWindow>("Ui/Root/StorageWindow");
            window.Open();
            window.Select(storage);
            await Frames(12);
            GD.Print($"UI_SHOTS small_raid: theatre {theatre?.Scale} at {theatre?.Phase}, mode {_root.InputState.Mode}, storage window {window.Visible}");
            await Shot("w4_3_03_small_fight_city_open");
            window.Close();

            // The end: one line with «Подробнее».
            Step(sim, () => theatre is null || BattleModeRules.Ended(world, theatre), 60_000);
            Step(sim, () => false, 3);
            _root.UpdateBattleMode(0.016);
            panel.Refresh(0.1);
            await Frames(10);
            GD.Print($"UI_SHOTS small_raid: result line '{panel.SmallResultText}'");
            await Shot("w4_3_04_small_result");

            panel.PressDetails();
            await Frames(10);
            GD.Print($"UI_SHOTS small_raid: card '{card.OutcomeText}' visible {card.Visible}");
            await Shot("w4_3_05_details_card");
            card.CityButton.EmitSignal(BaseButton.SignalName.Pressed);

            // The lesson's letter: what worked, what to mend.
            Step(sim, () => world.Factions.LastRaid is not null, 60_000);
            watcher.Collect(sim, moments);
            if (moments.LastOrDefault(m => m.Kind == MomentKind.FirstRaidLesson) is { } lesson)
            {
                director.Letter.Present(MomentText.For(lesson, Construction.CurrentEra(sim).Id, ticksPerHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                GD.Print($"UI_SHOTS small_raid: lesson letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
                await Shot("w4_3_06_lesson_letter");
            }
            else
            {
                GD.PushError("UI_SHOTS small_raid: no lesson letter");
            }
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS small_raid: " + e);
        }
    }
}
