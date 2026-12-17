using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.7 screenshots (<c>UI_SHOTS_SCENE=threats</c>, best with <c>UI_SHOTS_SIZE=512</c>: a smaller map has no room for an orc camp):
/// the ladder of threats in a village (a town hall, a storage with goods, three guards). A raid the camps decide comes as the step a fresh camp
/// sends a village (the thieves since AX50: the foray waits for a war camp): the messenger's letter names the step and says what it aims at; the
/// raid block's head names the step and its band of fighters; at the alarm the guards take post by the storage the band goes for, and the
/// raiders come up to it. The pictures are named by the step. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunThreatsAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.RaidPanel is not { } panel)
            {
                GD.PushError("UI_SHOTS threats: no view, director or raid panel");
                return;
            }

            // A village: the town hall (the village's center) and a storage with goods, three guards and two laborers.
            List<EntityId> made = [];
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int hx, out int hy))
            {
                GD.PushError("UI_SHOTS threats: no room for the town hall");
                return;
            }

            Smoke.BuildingRenderSmoke.PutFinished(sim, "town_hall", hx, hy, 0, made);
            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int sx, out int sy))
            {
                GD.PushError("UI_SHOTS threats: no room for the storage");
                return;
            }

            EntityId storage = Smoke.BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, made);
            foreach (string item in (string[])["berries", "wood", "stone"])
            {
                Smoke.BuildingRenderSmoke.PutIntoStorage(sim, storage, sim.Content.TryGetId(item, out DefId id) ? id : default, 40);
            }
            for (int i = 0; i < 3; i++)
            {
                _host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 2; i++)
            {
                _host.Send(new SpawnResidentCommand(sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id));
            }

            sim.Step(2);
            Territory home = Construction.GetTerritory(sim)!.Value;
            view.Camera.CenterOnTile(home.CenterX, home.CenterY);
            GD.Print($"UI_SHOTS threats: era {Construction.CurrentEra(sim).Id}, population {Construction.SettlementPopulation(sim)}, storage {storage} holds "
                + $"{(world.Inventories.TryGet(storage, out Core.Heroes.Inventory stock) ? stock.UsedStacks : -1)} stacks");

            // A raid the camps decide (on the ladder; the console's raid is not): the step a fresh orc camp sends a village.
            byte orcs = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc").Faction;
            if (!RaidParty.TryLaunch(sim, world, orcs, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true) || party is null)
            {
                GD.PushError("UI_SHOTS threats: the camps' raid was not decided: " + why);
                return;
            }

            string step = RaidTiers.IdOf(sim.Content, party.Tier);
            RaidObjective objective = RaidTiers.ObjectiveOf(sim.Content, party.Tier);
            GD.Print($"UI_SHOTS threats: step {step}, {RaidParty.CountOf(party.Composition)} fighters");
            Step(sim, () => sim.Tick >= party.WarnTick + 1, 60_000);

            // The messenger's letter, as the watcher reads the warning (the scene is paused, so it is put up at once).
            if (world.FactionEvents.LastOrDefault(e => e.Kind == FactionEventKind.RaidWarning && e.Shift == party.Id) is not { } warning)
            {
                GD.PushError("UI_SHOTS threats: the raid was not announced");
                return;
            }

            var moment = new Cinema.Moment(Cinema.MomentKind.RaidWarning, warning.Tick)
            {
                Faction = FactionIds.NameOf(sim.Content, warning.Faction),
                Direction = warning.Direction,
                AtTick = warning.AtTick,
                Reason = "raid",
                Force = [.. party.Composition.Select(c => $"{c.Count}*unit.{sim.Content.Get(c.Unit).Id}.name")],
                Habit = warning.Reason.Length == 0 ? "none" : warning.Reason,
                Amount = warning.Total,
                Tier = warning.Tier,
            };
            director.Letter.Present(Cinema.MomentText.For(moment, Construction.CurrentEra(sim).Id, sim.Calendar.TicksPerDay / Calendar.HoursPerDay, sim.Content),
                string.Empty, instant: true, charsPerSecond: 1000);
            await Frames(8);
            GD.Print($"UI_SHOTS threats: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
            await Shot($"w3b7_01_{step}_letter");

            // The letter put away: the raid block names the step and the band.
            director.Letter.Close();
            panel.Refresh(0.1);
            await Frames(10);
            GD.Print($"UI_SHOTS threats: raid block '{panel.IncomingText}'");
            await Shot($"w3b7_02_{step}_raid_block");

            // At the alarm the guards stand by the storage the band goes for; the raiders come up to it.
            int target = RaidTactics.TargetTile(sim, world, party, objective);
            Step(sim, () => world.Factions.Parties.All(p => p.Id != party.Id || p.State != PartyState.Marching && p.State != PartyState.Gathering), 60_000);
            Step(sim, () => target < 0 || RaidTactics.MembersOf(world, party.Id).Any(m =>
            {
                Position p = sim.Positions.Get(m);
                return Math.Max(Math.Abs(p.TileX - (target % world.Size)), Math.Abs(p.TileY - (target / world.Size))) <= 6;
            }), 20_000);
            // The raid on the map opens the battle mode: let its camera glide into the theatre first, then look at the storage.
            await Seconds(2);
            view.Camera.SetZoom(2f);
            if (target >= 0)
            {
                view.Camera.CenterOnTile(target % world.Size, target / world.Size);
            }

            await Frames(20);
            GD.Print($"UI_SHOTS threats: target {target}, raiders {RaidTactics.MembersOf(world, party.Id).Count} on the map, tick {sim.Tick}");
            await Shot($"w3b7_03_{step}_guards_at_the_storage");
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS threats: " + e);
        }
    }
}
