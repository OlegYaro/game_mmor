using Core.Entities;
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
/// Wave 6 screenshots (<c>UI_SHOTS_SCENE=pacify</c>; step 4 wave 4.13: «Взять»): the living world. The target card with the two aims
/// «Разорить» and «Взять» (their tooltips), the hold, the letter of the taken camp, the camp under the player's banner, the factions window
/// with the taken camp and its «Отпустить лагерь», and with the captives of a beaten raid and their two buttons. The world is made by
/// <see cref="PacifyScenario"/> through Core's rules. Not a test: the pictures are looked at by a person.
/// </summary>
public partial class UiShots
{
    private async Task RunPacifyAsync()
    {
        try
        {
            await Frames(10);
            _host.Scheduler.IsPaused = true;
            CoreSimulation sim = _host.Simulation;
            GameWorld world = sim.World!;
            if (FindView(_root) is not { } view || _root.Director is not { } director || _root.CampaignLayer is not { } layer)
            {
                GD.PushError("UI_SHOTS pacify: no view, director or campaign layer");
                return;
            }

            if (PacifyScenario.BuildTown(_host) is { } town || PacifyScenario.NearestOrcCamp(sim) is not { } camp)
            {
                GD.PushError("UI_SHOTS pacify: no town or no orc camp");
                return;
            }

            director.Enabled = true;
            Position hero = sim.Positions.Get(world.HeroEntity);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(hero.TileX, hero.TileY);
            await Frames(8);
            // Wave 3b: the target card of the world map; step 4 wave 4.13 (A3-21): two aims, «Разорить» and «Взять».
            if (_root.OpenTarget(camp.Id) is { } card)
            {
                await Frames(6); // the card lays itself out first; a hover before it shows no tooltip
                Hover(new Vector2(40, 40));
                await Frames(4);
                Hover(card.GetNode<Control>("Column/TargetAim/Option0").GetGlobalRect().GetCenter());
                await Seconds(1.6);
                await Shot("w4_13_01_card_plunder_tooltip");
                card.Choose(AssaultMode.Take);
                await Frames(6);

                // The tooltip of «Взять»: what it gives and costs.
                Hover(card.GetNode<Control>("Column/TargetAim/Option1").GetGlobalRect().GetCenter());
                await Seconds(1.6);
                await Shot("w4_13_02_card_take_tooltip");
                Hover(new Vector2(40, 40));
                card.Window?.Close();
            }

            // The campaign with the new aim, stepped in chunks so the director sees every moment.
            _host.Send(new CampaignSetCommand(camp.Id, FactionNames.AssaultModes[(int)AssaultMode.Take], new UnitSelection([])));
            sim.Step(2);
            if (!CampaignRules.TryGet(world, out _))
            {
                GD.PushError("UI_SHOTS pacify: the campaign was refused: " + world.CampaignEvents.LastOrDefault(e => e.Kind == CampaignEventKind.Refused)?.Reason);
                return;
            }

            await Settle(director);
            Step(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 12000);
            sim.Step(60);
            await Frames(10);
            await Settle(director); // the captain's letter of the field camp is read first
            _host.Send(new CampaignOrderCommand(CampaignRules.AssaultOrder));
            Step(sim, () => world.FactionEvents.Any(e => e.Kind == FactionEventKind.SubjugationStarted) || PacifyScenario.IsSubjugated(world, camp.Id), 15000);
            view.Camera.SetZoom(2f);
            view.Camera.CenterOnTile(camp.X, camp.Y + 4);
            await Frames(6);
            await Shot("w4_13_03_hold");

            Step(sim, () => PacifyScenario.IsSubjugated(world, camp.Id), 15000);
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(12);
            await Shot("w4_13_04_letter_taken");
            await Settle(director);

            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(camp.X + 1, camp.Y + 1);
            layer._Process(0.1);
            await Frames(8);
            if (layer.GetNodeOrNull<Sprite2D>("TributeBanner" + camp.Id) is { } banner)
            {
                GD.Print($"UI_SHOTS pacify: banner at {banner.GlobalPosition} visible {banner.IsVisibleInTree()} region {banner.RegionRect} offset {banner.Offset} zoom {view.Camera.Zoom}");
            }

            await Shot("w4_13_05_banner_taken");

            // The captives of a beaten test raid (the real raids stop once the only camp pays tribute).
            if (PacifyScenario.TakeCaptives(_host) is { } noCaptive)
            {
                GD.PushError("UI_SHOTS pacify: " + noCaptive);
            }

            // The factions window: the orcs (camp, tribute, captives).
            await Settle(director);
            await Seconds(2);
            await Settle(director);
            _root.LeaveBattle(); // wave 3b: the last battle's card goes, the city's windows come back
            FactionsPane factions = _root.Factions!;
            factions.Open();
            FactionIds.TryOfRace(sim.Content, "orc", out byte orc);
            factions.Select(orc);
            await Frames(8);
            await Shot("w4_13_06_factions_taken");
            GD.Print("UI_SHOTS pacify: events " + string.Join(" ", world.FactionEvents.Select(e => e.Kind.ToString())));
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS pacify: " + e);
        }
    }
}
