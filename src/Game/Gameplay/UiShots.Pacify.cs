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
/// Wave 6 screenshots (<c>UI_SHOTS_SCENE=pacify</c>): the living world. The target card with the third aim «Подчинить» (its words
/// and its tooltip), the camp that pays tribute under the banner of tribute, the letter «Лагерь покорён», the factions window with the
/// subjugated camp and its «Отпустить лагерь», with the captives of a beaten raid and their two buttons, and with a neighbour's order
/// and its «Отдать» (or «Показать на карте»), and the order's letter. The world is made by <see cref="PacifyScenario"/> through Core's
/// rules. Not a test: the pictures are looked at by a person.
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
            // Wave 3b: the target card of the world map with the aim «Подчинить» (the HUD panel before).
            if (_root.OpenTarget(camp.Id) is { } card)
            {
                card.Choose(AssaultMode.Subjugate);
                await Frames(6);
                await Shot("w6_01_campaign_subjugate");

                // The tooltip of the third aim: what it gives and costs.
                Hover(card.GetNode<Control>("Column/TargetAim/Option2").GetGlobalRect().GetCenter());
                await Seconds(1.6);
                await Shot("w6_02_subjugate_tooltip");
                Hover(new Vector2(40, 40));
                card.Window?.Close();
            }

            // The campaign with the new aim, stepped in chunks so the director sees every moment.
            _host.Send(new CampaignSetCommand(camp.Id, FactionNames.AssaultModes[(int)AssaultMode.Subjugate], new UnitSelection([])));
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
            await Shot("w6_03_hold_panel");

            Step(sim, () => PacifyScenario.IsSubjugated(world, camp.Id), 15000);
            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(12);
            await Shot("w6_04_letter_subjugated");
            await Settle(director);

            view.Camera.SetZoom(4f);
            view.Camera.CenterOnTile(camp.X + 1, camp.Y + 1);
            layer._Process(0.1);
            await Frames(8);
            if (layer.GetNodeOrNull<Sprite2D>("TributeBanner" + camp.Id) is { } banner)
            {
                GD.Print($"UI_SHOTS pacify: banner at {banner.GlobalPosition} visible {banner.IsVisibleInTree()} region {banner.RegionRect} offset {banner.Offset} zoom {view.Camera.Zoom}");
            }

            await Shot("w6_05_banner_of_tribute");

            // The captives of a beaten test raid (the real raids stop once the only camp pays tribute).
            if (PacifyScenario.TakeCaptives(_host) is { } noCaptive)
            {
                GD.PushError("UI_SHOTS pacify: " + noCaptive);
            }

            // The factions window: the orcs (camp, tribute, captives), then the humans (the neighbour's order).
            await Settle(director);
            await Seconds(2);
            await Settle(director);
            _root.LeaveBattle(); // wave 3b: the last battle's card goes, the city's windows come back
            var factions = _root.GetNode<FactionsWindow>("Ui/Root/FactionsWindow");
            factions.Open();
            FactionIds.TryOfRace(sim.Content, "orc", out byte orc);
            FactionIds.TryOfRace(sim.Content, "human", out byte human);
            factions.Select(orc);
            await Frames(8);
            await Shot("w6_06_factions_orcs");

            // A day or more later: a neighbour gives an order (its letter), the window shows it.
            if (PacifyScenario.WaitForOrder(sim) is { } noOrder)
            {
                GD.PushError("UI_SHOTS pacify: " + noOrder);
            }

            for (int i = 0; i < 300 && !director.Letter.Visible; i++)
            {
                await Frames(1);
            }

            await Seconds(12);
            await Shot("w6_07_letter_order");
            await Settle(director);
            factions.Open();
            factions.Select(human);
            await Frames(8);
            await Shot("w6_08_factions_humans_order");
            GD.Print("UI_SHOTS pacify: events " + string.Join(" ", world.FactionEvents.Select(e => e.Kind.ToString())));
        }
        catch (Exception e)
        {
            GD.PushError("UI_SHOTS pacify: " + e);
        }
    }
}
