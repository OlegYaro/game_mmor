using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 4, wave 4.4 screenshots (<c>UI_SHOTS_SCENE=readiness</c>, best with <c>UI_SHOTS_SIZE=512</c> and an absolute out dir
/// <c>docs/concept-rework/_screens/w4_4/</c>): the player's readiness for war (A3-01, CUT-22). A village with a town hall: the camp's card with the
/// readiness line and the next step; then the town with residents — the merchant's letter «Нас заметили» (the war camp); then the fortress — the spy's
/// letter «Тешут таран»; the chief's envoy; the camp's card once every step is reached. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunReadinessAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS readiness: no view or director");
                return;
            }

            List<EntityId> made = [];
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS readiness: no room for the town hall");
                return;
            }

            EntityId hall = Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, made);
            Spawn(4, string.Empty);
            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            long ticksPerHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
            var watcher = new MomentWatcher();
            var moments = new List<Moment>();
            watcher.Collect(sim, moments);
            int camp = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" && !s.IsStand).Id;

            // The camp's card in the first era: the readiness is low, the next step the war camp.
            World.TargetCard? card = _root.OpenTarget(camp);
            await Frames(8);
            GD.Print($"UI_SHOTS readiness: era {Construction.CurrentEra(sim).Id}, readiness {WarReadiness.Of(sim)}, card '{card?.StatusText}'");
            await Shot("w4_4_01_camp_card_low");
            _root.Minimap?.Window?.Close();

            // The town (the hall of the second level and 20 residents): the war camp's step and the merchant's letter.
            Level(sim, hall, 2);
            Spawn(16, string.Empty);
            sim.Step(10);
            await ReadinessLetter(sim, watcher, moments, director, ticksPerHour, "w4_4_02_letter_warcamp", "warcamp");

            // Five guards: the ram's step and the spy's letter.
            Spawn(5, "guard");
            sim.Step(10);
            await ReadinessLetter(sim, watcher, moments, director, ticksPerHour, "w4_4_03_letter_ram", "ram");

            // The fortress (the hall of the third level and 40 residents): the chief's envoy.
            Level(sim, hall, 3);
            Spawn(15, string.Empty);
            sim.Step(10);
            await ReadinessLetter(sim, watcher, moments, director, ticksPerHour, "w4_4_04_letter_envoy", "envoy");

            card = _root.OpenTarget(camp);
            await Frames(8);
            GD.Print($"UI_SHOTS readiness: era {Construction.CurrentEra(sim).Id}, readiness {WarReadiness.Of(sim)}, card '{card?.StatusText}'");
            await Shot("w4_4_05_camp_card_high");
            _root.Minimap?.Window?.Close();
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS readiness: " + e);
        }
    }

    private void Spawn(int count, string profession)
    {
        for (int i = 0; i < count; i++)
        {
            _host.Send(new SpawnResidentCommand(profession));
        }
    }

    private static void Level(CoreSimulation sim, EntityId hall, int level)
    {
        ref Building centre = ref sim.World!.Buildings.Get(hall);
        centre = centre with { Level = level };
    }

    // An hour on, the readiness's letter of that hour; `fallback` makes the step's letter when the town did not reach it.
    private async Task ReadinessLetter(CoreSimulation sim, MomentWatcher watcher, List<Moment> moments, MomentDirector director, long ticksPerHour, string shot, string? fallback = null)
    {
        GD.Print($"UI_SHOTS readiness: era {Construction.CurrentEra(sim).Id}, residents {Construction.SettlementPopulation(sim)}, parts {WarReadiness.PartsOf(sim)}");
        int before = moments.Count;
        sim.Step((int)ticksPerHour);
        watcher.Collect(sim, moments);
        Moment? letter = moments.Skip(before).LastOrDefault(m => m.Kind == MomentKind.WarReadiness);
        if (letter is null && fallback is not null)
        {
            GD.Print($"UI_SHOTS readiness: {fallback} not reached at {WarReadiness.Of(sim)}, the letter made by hand");
            letter = new Moment(MomentKind.WarReadiness, sim.Tick) { Faction = "orc", Reason = fallback, Amount = WarReadiness.Of(sim) };
        }

        if (letter is null)
        {
            GD.PushError($"UI_SHOTS readiness: no letter for {shot} at readiness {WarReadiness.Of(sim)}");
            return;
        }

        director.Letter.Present(MomentText.For(letter, Construction.CurrentEra(sim).Id, ticksPerHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
        await Frames(8);
        GD.Print($"UI_SHOTS readiness: step {letter.Reason} at {letter.Amount}, letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
        await Shot(shot);
        director.Letter.Close();
    }
}
