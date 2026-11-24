using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Wave 4b-4 screenshots (<c>UI_SHOTS_SCENE=ladder</c>, ADR 0037): the development ladder. The town hall's charters before they open and when
/// they may be chosen, the charter in force and a change waiting out its delay; the tavern's rumour and veteran; the scout lodge with its camps
/// and a scout on the road; the stable with the swordsmen it may mount; the world map's card of a camp with «Разведать» and the strip of the
/// declared Great Horde; the letters «Что открылось» (the era of the charters and a charter taken) and the letter of the Horde. Not a test:
/// the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private InspectorPanel Inspector => _root.GetNode<InspectorPanel>("Ui/Root/InspectorPanel");

    private async Task RunLadderAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            _host.Send(new RevealAllCommand());
            sim.Step();
            if (FindView(_root) is not { } view || _root.Selection is not { } selection || _root.Director is not { } director)
            {
                GD.PushError("UI_SHOTS ladder: no view, selection or director");
                return;
            }

            GameWorld world = sim.World!;
            _host.Send(new GiveItemCommand("gold", 1000));
            sim.Step(2);

            // The town hall is the centre of the settlement (no campfire beside it: the centre of the era comes from the first one found).
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS ladder: no room for the town hall");
                return;
            }

            EntityId hall = Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, []);
            sim.Step(2);
            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(hx + 1, hy + 1);
            await LadderCharters(sim, selection, hall);
            await LadderTavern(sim, view, selection);
            await LadderScouts(sim, view, selection);
            await LadderStable(sim, view, selection);
            await LadderMap(sim, world);
            await LadderLetters(sim, director);
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS ladder: " + e);
        }
    }

    // The town hall's panel: the charters still shut (a camp), then open, the first taken, a change waiting out its delay.
    private async Task LadderCharters(CoreSimulation sim, BuildingSelection selection, EntityId hall)
    {
        selection.Select(hall);
        await Frames(6);
        await Shot("w4b4_01_charters_locked");
        for (int i = 0; i < 18; i++)
        {
            _host.Send(new SpawnResidentCommand(string.Empty));
        }

        // The town hall of the second level opens the era of the town once the residents are there (Core's gate: population and centre).
        ref Building centre = ref sim.World!.Buildings.Get(hall);
        centre = centre with { Level = 2 };
        sim.Step(10);
        await Frames(6);
        GD.Print($"UI_SHOTS ladder: era {Construction.CurrentEra(sim).Id}, residents {Construction.EraPopulation(sim)}, centre era {Construction.CenterEra(sim).Id}, level {sim.World.Buildings.Get(hall).Level}, charters: {Inspector.Charters.Text.Replace('\n', ' ')}");
        await Shot("w4b4_02_charters_open");
        string first = sim.Content.Charters.Charters[0].Id;
        string second = sim.Content.Charters.Charters[1].Id;
        _host.Send(new ChooseCharterCommand(first));
        sim.Step(2);
        await Frames(6);
        await Shot("w4b4_03_charter_in_force");
        _host.Send(new ChooseCharterCommand(second));
        sim.Step(2);
        await Frames(6);
        await Shot("w4b4_04_charter_change_waiting");
        selection.Select(EntityId.None);
    }

    // The tavern: a rumour and a veteran with their prices, the days they rest and what is missing.
    private async Task LadderTavern(CoreSimulation sim, WorldView view, BuildingSelection selection)
    {
        if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int x, out int y))
        {
            GD.PushError("UI_SHOTS ladder: no place for the tavern");
            return;
        }

        EntityId tavern = Smoke.BuildingRenderSmoke.PutFinished(sim, "tavern", x, y, 0, []);
        sim.Step(2);
        view.Camera.CenterOnTile(x + 1, y + 1);
        selection.Select(tavern);
        await Frames(6);
        await Shot("w4b4_05_tavern");
        _host.Send(new Core.Economy.BuyRumourCommand(tavern));
        sim.Step(2);
        await Frames(6);
        GD.Print($"UI_SHOTS ladder: tavern {Inspector.Tavern.Text.Replace('\n', ' ')}");
        await Shot("w4b4_06_tavern_rumour_rests");
        selection.Select(EntityId.None);
    }

    // The scout lodge: the camps nearest first, then a scout on the road.
    private async Task LadderScouts(CoreSimulation sim, WorldView view, BuildingSelection selection)
    {
        if (sim.Content.Campaign.Scouting is not { } rules || !Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int x, out int y))
        {
            GD.PushError("UI_SHOTS ladder: no scouting or no place for the lodge");
            return;
        }

        EntityId lodge = Smoke.BuildingRenderSmoke.PutFinished(sim, rules.Building, x, y, 0, []);
        _host.Send(new SpawnResidentCommand("farmer"));
        sim.Step(3);
        view.Camera.CenterOnTile(x + 1, y + 1);
        selection.Select(lodge);
        await Frames(6);
        await Shot("w4b4_07_scout_lodge");
        if (LadderText.KnownCamps(sim, lodge).FirstOrDefault() is { Id: not 0 } camp)
        {
            _host.Send(new ScoutCommand(lodge, camp.Id));
            sim.Step(3);
            await Frames(6);
            GD.Print($"UI_SHOTS ladder: lodge {Inspector.Scouts.Text.Replace('\n', ' ')}");
            await Shot("w4b4_08_scout_on_the_road");
        }

        selection.Select(EntityId.None);
    }

    // The stable: swordsmen to mount (the soldiers of the guard's profession), each with the reason or «Всадник».
    private async Task LadderStable(CoreSimulation sim, WorldView view, BuildingSelection selection)
    {
        if (sim.Content.Combat.Riders is not { } riders || !Smoke.BuildingRenderSmoke.TryFreeArea(sim, 4, 4, out int x, out int y))
        {
            GD.PushError("UI_SHOTS ladder: no riders or no place for the stable");
            return;
        }

        EntityId stable = Smoke.BuildingRenderSmoke.PutFinished(sim, riders.Building, x, y, 0, []);
        for (int i = 0; i < 3; i++)
        {
            _host.Send(new SpawnResidentCommand("guard"));
        }

        sim.Step(3);
        view.Camera.CenterOnTile(x + 1, y + 1);
        selection.Select(stable);
        await Frames(6);
        await Shot("w4b4_09_stable");
        if (Stables.Candidates(sim, stable).FirstOrDefault() is { } swordsman && swordsman != EntityId.None)
        {
            _host.Send(new TrainRiderCommand(stable, swordsman));
            sim.Step(3);
            await Frames(6);
            GD.Print($"UI_SHOTS ladder: stable {Inspector.Stable.Text.Replace('\n', ' ')}");
            await Shot("w4b4_10_stable_one_rider");
        }

        selection.Select(EntityId.None);
    }

    // The world map: the card of a known camp with «Разведать», then the strip of the declared Great Horde.
    private async Task LadderMap(CoreSimulation sim, GameWorld world)
    {
        if (_root.Minimap is not { } minimap)
        {
            GD.PushError("UI_SHOTS ladder: no minimap");
            return;
        }

        // An orc camp when the small map has one (its chief declares the Horde), else any camp of an AI faction.
        SettlementRecord stronghold = world.Factions.Settlements.Where(s => FactionIds.IsAi(sim.Content, s.Faction))
            .OrderBy(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc" ? 0 : 1).ThenBy(s => s.Id).FirstOrDefault();
        if (stronghold.Id == 0)
        {
            GD.PushError("UI_SHOTS ladder: no camp on the map");
            return;
        }

        minimap.ToggleExpanded();
        await Frames(8);
        if (minimap.Window is { } window)
        {
            window.ShowSettlement(stronghold.Id);
            await Frames(8);
            await Shot("w4b4_11_target_card_scout");

            // The Horde of this camp's chief, declared a day ago, marching in three days (the strip reads it as Core's own state).
            long day = sim.Calendar.TicksPerDay;
            string? problem = HordeState.Read(sim, new HordeDto("declared", stronghold.Faction, stronghold.Id, sim.Tick, sim.Tick + (3 * day), 0, 0, FactionTable.Never,
                FactionTable.Never, 0, 0));
            GD.Print($"UI_SHOTS ladder: horde {problem ?? "declared"}");
            sim.Step((int)(day / 2));
            window.Horde.Refresh();
            await Frames(8);
            GD.Print($"UI_SHOTS ladder: strip {window.Horde.Text}");
            await Shot("w4b4_12_horde_strip");
        }

        minimap.ToggleExpanded();
    }

    // The letters of the ladder: the era of the charters, the charter taken, the Horde declared and beaten.
    private async Task LadderLetters(CoreSimulation sim, MomentDirector director)
    {
        director.Enabled = true;
        await Frames(5);
        Moment[] letters =
        [
            new Moment(MomentKind.EraReached, sim.Tick) { EraId = sim.Content.Charters.Era },
            new Moment(MomentKind.CharterChosen, sim.Tick) { Name = sim.Content.Charters.Charters[0].Id, Reason = "later", Amount = sim.Content.Charters.SwitchGold },
            new Moment(MomentKind.HordeDeclared, sim.Tick) { Faction = "orc", Amount = sim.Content.Chief.Horde?.WarnDays ?? 5 },
            new Moment(MomentKind.HordeBeaten, sim.Tick) { Faction = "orc", Amount = sim.Content.Chief.Horde?.WeakenDays ?? 5 },
        ];
        string[] names = ["w4b4_13_letter_era_charters", "w4b4_14_letter_charter", "w4b4_15_letter_horde", "w4b4_16_letter_horde_beaten"];
        for (int i = 0; i < letters.Length; i++)
        {
            director.Show(letters[i]);
            for (int j = 0; j < 300 && !director.Letter.Visible; j++)
            {
                await Frames(1);
            }

            await Seconds(12);
            await Shot(names[i]);
            await Settle(director);
        }
    }
}
