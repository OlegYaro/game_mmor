using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Cinema;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Gameplay;

/// <summary>
/// Step 3b wave 3б.11 screenshots (<c>UI_SHOTS_SCENE=abducted</c>): a first raid is beaten (the first raid carries nobody off); a second one comes, the
/// bell is rung off while it walks out and a farmer stands by its first raider: he is seized (the herald), the raid leaves with him (the letter «Они
/// увели …» with «Розыск»); the advisor's problem «Уведён житель»; the card of the camp that holds him («У них: …»); the letters of a resident taken
/// back and come home, as the watcher tells them. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunAbductedAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.Minimap is not { } minimap)
            {
                GD.PushError("UI_SHOTS abducted: no view, director or minimap");
                return;
            }

            if (!Smoke.BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int cx, out int cy))
            {
                GD.PushError("UI_SHOTS abducted: no room for the campfire");
                return;
            }

            // A small town past the advisor's prologue (a house, a storage with wood and food, a field, a guard), so its problem is the one of this wave.
            Smoke.BuildingRenderSmoke.PutFinished(sim, "campfire", cx, cy, 0, []);
            foreach (string building in new[] { "house", "storage", "field" })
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
                    foreach ((string item, int count) in new[] { ("wood", 60), ("berries", 400) })
                    {
                        if (sim.Content.TryGetId(item, out Core.Content.DefId id))
                        {
                            stock = stock.AddPile(id, count);
                        }
                    }
                }
            }

            foreach (string profession in new[] { "farmer", "builder", "builder", "guard" })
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

            // 1. The first raid: beaten on the spot (the first raid on the town carries nobody off).
            if (!await BeatenRaidAsync(sim, world))
            {
                return;
            }

            // 2. The second raid: it comes, takes what it takes and walks out; the bell is rung off and a farmer stands by its first raider.
            _host.Send(new DevForceRaidCommand("orc", 60));
            sim.Step(2);
            if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } raid)
            {
                GD.PushError("UI_SHOTS abducted: no second raid");
                return;
            }

            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id) || world.Factions.Parties.First(p => p.Id == raid.Id).State == PartyState.Retreating,
                sim.Calendar.TicksPerDay * 5);
            if (world.Factions.Parties.FirstOrDefault(p => p.Id == raid.Id) is not { State: PartyState.Retreating })
            {
                PartyRecord? stuck = world.Factions.Parties.FirstOrDefault(p => p.Id == raid.Id);
                GD.PushError($"UI_SHOTS abducted: the second raid never walked out ({stuck?.State}, tick {sim.Tick}, arrived {stuck?.ArriveTick}, "
                    + $"members {RaidTactics.MembersOf(world, raid.Id).Count}, theatre {Core.Battle.BattleRules.CityTheatre(world) is not null}, alarm {AlarmRules.IsOn(sim)})");
                return;
            }

            _host.Send(new SetAlarmCommand(false));
            sim.Step(2);
            EntityId raider = RaidTactics.MembersOf(world, raid.Id).FirstOrDefault();
            EntityId farmer = world.Residents.Entities.ToArray().FirstOrDefault(r => world.Residents.Get(r).State != Core.Residents.ResidentState.Travelling
                && sim.Content.Get(world.Residents.Get(r).Profession).Id is "builder" or "farmer");
            if (raider == EntityId.None || farmer == EntityId.None)
            {
                GD.PushError("UI_SHOTS abducted: no raider or no farmer");
                return;
            }

            Position at = sim.Positions.Get(raider);
            int fx = Math.Min(world.Size - 1, at.TileX + 1);
            sim.Positions.Get(farmer) = CoreSimulation.TileCenter(fx, at.TileY);
            world.Movers.Get(farmer) = Core.Heroes.Mover.Idle;
            Step(sim, () => AbductionRules.Count(world) > 0, 20);
            moments.Clear();
            watcher.Collect(sim, moments);
            GD.Print($"UI_SHOTS abducted: tick {sim.Tick}, carried off {AbductionRules.Count(world)}, moments {string.Join(",", moments.Select(m => m.Kind))}");
            view.Camera.CenterOnTile(at.TileX, at.TileY);
            await Frames(10);
            if (moments.FirstOrDefault(m => m.Kind == MomentKind.ResidentSeized) is { } seized)
            {
                MomentCard card = MomentText.For(seized, era, hour, sim.Content);
                GD.Print($"UI_SHOTS abducted: herald «{LineText.Of(card.Herald!)}»");
                _host.ShowToast(LineText.Of(card.Herald!));
                await Frames(6);
                await Shot("w3b11_01_seized_herald");
            }

            // 3. The raid leaves with him: the letter «Они увели …» with «Розыск».
            Step(sim, () => !world.Factions.Parties.Any(p => p.Id == raid.Id && p.State == PartyState.Retreating), sim.Calendar.TicksPerDay);
            sim.Step(2);
            moments.Clear();
            watcher.Collect(sim, moments);
            GD.Print($"UI_SHOTS abducted: tick {sim.Tick}, held {AbductionRules.HeldCount(world)}, moments {string.Join(",", moments.Select(m => m.Kind))}");
            if (moments.FirstOrDefault(m => m.Kind == MomentKind.ResidentAbducted) is { } abducted)
            {
                director.Letter.Present(MomentText.For(abducted, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                GD.Print($"UI_SHOTS abducted: letter '{director.Letter.TitleText}': {director.Letter.BodyText}; search offered {director.Letter.SearchOffered}");
                await Shot("w3b11_02_letter_abducted");
                director.Letter.Close();
            }

            // 4. The advisor's problem (back in the town view: the fight's card is closed).
            await LeaveBattleAsync();
            sim.Step((int)hour * 3); // the alarm ends after its quiet hours; the town's HUD is back
            await Frames(10);
            await LeaveBattleAsync();
            if (_root.Hud.InBattle)
            {
                _root.LeaveBattle(); // the city's windows again
            }

            // The news column stands over the advisor's corner on this screen and the advisor steps away (UX-17); for the picture the column is hidden.
            director.Column?.Clear();
            if (director.Column is { } news)
            {
                news.Visible = false;
            }

            await Frames(6);
            if (_root.Hud.Advisor is { } advisor)
            {
                advisor.Refresh(1.0);
                await Frames(6);
                if (!advisor.ProblemText.Contains("Уведён", StringComparison.Ordinal))
                {
                    advisor.ToggleDetails(); // the problem stands below a more pressing one: the details list it
                    advisor.Refresh(1.0);
                    await Frames(6);
                }

                GD.Print($"UI_SHOTS abducted: advisor shown {advisor.IsVisibleInTree()} problem «{advisor.ProblemText}»; others {string.Join(" | ", advisor.OthersTexts)}; "
                    + $"alarm {AlarmRules.IsOn(sim)}, theatre {Core.Battle.BattleRules.CityTheatre(world) is not null}, column {_root.Hud.TaskColumn.Visible}, "
                    + $"in battle {_root.Hud.InBattle}, page {_root.Hud.Router.OpenPage?.Id}, news {director.Column?.IsVisibleInTree()}");
                await Shot("w3b11_03_advisor_problem");
            }

            if (director.Column is { } column)
            {
                column.Visible = true;
            }

            // 5. The card of the camp that holds him (everything seen, so that the camp is on the map).
            List<CaptiveRecord> carried = [.. AbductionRules.All(world)];
            CaptiveRecord? held = carried.Count > 0 ? carried[0] : null;
            _host.Send(new RevealAllCommand());
            sim.Step(2);
            minimap.OpenWorld();
            await Frames(10);
            if (held is { } h && minimap.Window is { } window && StrategicSettlements.TryGet(world, h.Settlement, out SettlementRecord camp))
            {
                ZoomOn(window, world, camp.X, camp.Y, 4);
                await Frames(10);
                window.ClickAt(window.CurrentLayout().ToLocal(PixelOf(camp.X, camp.Y)));
                await Frames(12);
                GD.Print($"UI_SHOTS abducted: card of {camp.Id} '{window.Card.StatusText.Replace('\n', '|')}'");
                await Shot("w3b11_04_target_card_held");
                window.ResetView();
            }
            else
            {
                GD.PushError($"UI_SHOTS abducted: no card: held {held?.Settlement}, window {minimap.Window is not null}");
            }

            minimap.Window?.Close();

            // 6. The letters of a resident back, as the watcher would tell them (taken back on the map; come home after his holder fell).
            string name = held is { } r ? Ui.LadderText.ResidentName(sim, r.Resident) : "?";
            foreach ((string why, string shot) in new[] { (AbductionRules.Rescued, "w3b11_05_letter_rescued"), (AbductionRules.Returned, "w3b11_06_letter_returned") })
            {
                var back = new Moment(MomentKind.ResidentFreed, sim.Tick, home.CenterX, home.CenterY) { Faction = "orc", Reason = why, Name = name, Amount = 12 };
                director.Letter.Present(MomentText.For(back, era, hour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
                await Frames(8);
                GD.Print($"UI_SHOTS abducted: letter '{director.Letter.TitleText}': {director.Letter.BodyText}");
                await Shot(shot);
                director.Letter.Close();
            }
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS abducted: " + e);
        }
    }

    // A raid comes and every fighter of it is killed on the map: the last raid is set (the first raid carries nobody off). False when none came.
    private async Task<bool> BeatenRaidAsync(CoreSimulation sim, GameWorld world)
    {
        _host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step(2);
        if (world.Factions.Parties.FirstOrDefault(p => p.Target == Building.PlayerSettlement) is not { } first)
        {
            GD.PushError("UI_SHOTS abducted: no first raid");
            return false;
        }

        Step(sim, () => world.Factions.Parties.First(p => p.Id == first.Id).State == PartyState.Engaged, sim.Calendar.TicksPerDay * 2);
        foreach (EntityId member in RaidTactics.MembersOf(world, first.Id))
        {
            _host.Send(new DevKillCommand(member));
        }

        Step(sim, () => world.Factions.LastRaid is not null, 400);
        GD.Print($"UI_SHOTS abducted: the first raid ended {world.Factions.LastRaid?.Outcome} at tick {sim.Tick}");
        await LeaveBattleAsync();
        _root.Outcome?.Close();
        return world.Factions.LastRaid is not null;
    }
}
