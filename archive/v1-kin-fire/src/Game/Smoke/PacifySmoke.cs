using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The living world of wave 6 in the game scene: the target card's aim «Подчинить» (iteration 2 wave 3b: the card of the world map, the storm
/// from the battle mode's «Штурм!») calls a campaign with the subjugation aim and,
/// once the camp is subjugated through Core, the camp flies the banner of tribute; the factions window tells the camp and the captives the
/// raid left in words (no raw key) and its buttons send the Core commands (release the camp, set a captive free or ransom it). Returns null
/// when everything passed, otherwise the reason.
/// </summary>
public static class PacifySmoke
{
    private const int MapSize = 512;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_pacify")))
            {
                return "pacify: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "pacify: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return Run(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (PacifyScenario.BuildTown(host) is { } town)
        {
            return "pacify: " + town;
        }

        if (root.CampaignLayer is not { } layer || PacifyScenario.NearestOrcCamp(sim) is not { } camp)
        {
            return "pacify: the campaign layer or the orc camp is missing";
        }

        // Wave 3b: the target card of the world map holds the campaign's buttons (the HUD panel «Свой набег» is gone).
        if (root.OpenTarget(camp.Id) is not { Visible: true } card)
        {
            return "pacify: the map shows no target card of the camp";
        }

        // Step 4, wave 4.13 (A3-21): two aims; «Взять» tells what it gives in its tooltip (the income a day, the relation, the hold, the retake),
        // without a raw key, and so does «Разорить».
        string tip = card.TakeTip;
        if (tip.Length < 30 || tip.Contains("ui.", StringComparison.Ordinal) || tip.Contains("{", StringComparison.Ordinal)
            || !tip.Contains(TakeRules.IncomeOf(sim.Content, camp).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"pacify: the take aim is shut or silent: '{tip}'";
        }

        if (card.PlunderTip is not { Length: > 10 } plunderTip || plunderTip.Contains("ui.", StringComparison.Ordinal))
        {
            return $"pacify: «Разорить» is silent: '{card.PlunderTip}'";
        }

        // The route's clicks (ClickGauge, the plan's «взять лагерь ≤ 5»): the camp's mark opens the card (1), «Взять» and «Выступить» (Press: 2, 3),
        // a question when one is asked (a friendly camp; none here), «Штурм!» at the field camp (4).
        int clicks = 3;
        card.Press(AssaultMode.Take);
        if (card.LastQuestion is { } question)
        {
            question.EmitSignal(AcceptDialog.SignalName.Confirmed);
            clicks++;
        }

        sim.Step(3);
        if (!CampaignRules.TryGet(world, out PartyRecord party) || party.Target != camp.Id
            || world.Factions.Settlements.Single(s => s.Id == camp.Id).AssaultMode != AssaultMode.Take)
        {
            return "pacify: the button called no campaign with the take aim";
        }

        if (!PacifyScenario.StepUntil(sim, () => CampaignRules.TryGet(world, out PartyRecord p) && p.Phase == CampaignPhase.Camp, 12000))
        {
            return "pacify: the campaign did not pitch its camp";
        }

        sim.Step(60);
        // The field camp opens the battle mode at its approaches; «Штурм!» of its HUD sounds the storm.
        root.UpdateBattleMode(0.016);
        if (root.BattleHud is not { ApproachShown: true } hud)
        {
            return $"pacify: the field camp did not open the battle mode at its approaches ({root.InputState.Mode})";
        }

        hud.PressStorm();
        if (ClickGauge.Record("take_camp", clicks + 1) is { } over)
        {
            return over;
        }

        if (!PacifyScenario.StepUntil(sim, () => PacifyScenario.IsSubjugated(world, camp.Id), 15000))
        {
            return "pacify: the camp was not taken";
        }

        // The clan plans to win it back (its letter's day), and the land around the camp is the player's.
        if (!world.FactionEvents.Any(e => e.Kind == FactionEventKind.RetakePlanned && e.Settlement == camp.Id)
            || !Core.Buildings.Construction.IsInTerritory(sim, camp.X, camp.Y, 1, 1))
        {
            return "pacify: the taken camp has no planned retake or no land of the player around it";
        }

        root.LeaveBattle(); // the city's windows again (the mode would show the withdrawal's card next)
        layer._Process(0.1);
        if (layer.TributeBannerCount < 1)
        {
            return "pacify: no banner is drawn over the subjugated camp";
        }

        FactionsPane factions = root.Factions!;
        factions.Open();
        if (!FactionIds.TryOfRace(host.Content, "orc", out byte orc))
        {
            return "pacify: no orc faction";
        }

        factions.Select(orc);
        if (Text(factions) is { } raw)
        {
            return "pacify: the factions window shows raw keys after the subjugation: " + raw;
        }

        if (!factions.DeedsText.Contains(TakeRules.IncomeOf(sim.Content, world.Factions.Settlements.Single(s => s.Id == camp.Id)).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || !factions.DetailsText.Contains(TranslationServer.Translate("ui.factions.state.subjugated").ToString()[..8], StringComparison.Ordinal))
        {
            return $"pacify: the factions window does not tell the tribute: '{factions.DeedsText}' / '{factions.DetailsText}'";
        }

        // The captives of a raid beaten after the campaign: «Отпустить» and «Выкуп» send their commands.
        if (PacifyScenario.TakeCaptives(host) is { } noCaptive)
        {
            return "pacify: " + noCaptive;
        }

        factions.Select(orc);
        if (Text(factions) is { } raw2)
        {
            return "pacify: the factions window shows raw keys with captives: " + raw2;
        }

        CaptiveRecord first = CaptiveRules.Held(world).First();
        if (FindButton(factions, "captive_release_" + first.Id) is not { } release || FindButton(factions, "captive_ransom_" + first.Id) is not { } ransom)
        {
            return "pacify: the captive has no «Отпустить» or «Выкуп» button";
        }

        if (ransom.Disabled != (CaptiveRules.WhyNotRansom(sim, first.Id) is not null) || !ransom.Text.Contains(host.Content.Captives.RansomGoldPerUnit.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"pacify: the ransom button does not follow Core (disabled {ransom.Disabled}, text '{ransom.Text}')";
        }

        // Step 3b, wave 3б.6 (A2-20, A2-21): «Допросить ▾» opens the three ways under the captive's row, «Запугать» asks it at once (it may be set
        // free after).
        if (AskSmoke(factions, sim, world, orc, first.Id) is { } askFailed)
        {
            return askFailed;
        }

        factions.Select(orc);
        if (FindButton(factions, "captive_release_" + first.Id) is not { Disabled: false } release2)
        {
            return "pacify: «Отпустить» is shut after the captive answered";
        }

        release = release2;
        int relation = RelationRules.Get(sim, FactionIds.Player, orc);
        int held = CaptiveRules.HeldCount(sim);
        release.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        if (CaptiveRules.HeldCount(sim) != held - 1 || RelationRules.Get(sim, FactionIds.Player, orc) <= relation)
        {
            return "pacify: «Отпустить» did not set the captive free and raise the relation";
        }

        factions.Select(orc);
        if (CaptiveRules.Held(world).FirstOrDefault() is { } second && FindButton(factions, "captive_ransom_" + second.Id) is { Disabled: false } ransom2)
        {
            int gold = Core.Economy.Treasury.GoldOf(sim);
            ransom2.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(2);
            if (CaptiveRules.Held(world).Any(c => c.Id == second.Id) || Core.Economy.Treasury.GoldOf(sim) <= gold)
            {
                return "pacify: «Выкуп» did not ransom the captive for gold";
            }
        }

        // Releasing the camp: the command goes through Core and the banner goes.
        factions.Select(orc);
        if (FindButton(factions, "release_camp_" + camp.Id) is not { Disabled: false } releaseCamp)
        {
            return "pacify: no «Отпустить лагерь» button";
        }

        releaseCamp.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        layer._Process(0.1);
        if (PacifyScenario.IsSubjugated(world, camp.Id) || layer.TributeBannerCount != 0)
        {
            return "pacify: the camp is not released or its banner stays";
        }

        GD.Print($"Smoke pacify: camp {camp.Id} subjugated, banner drawn, captives handled, camp released OK");
        return null;
    }

    // The captive's row of wave 3б.6: «Допросить ▾», «Отпустить и проследить» follow Core; the ways open; «Запугать» asks the captive.
    private static string? AskSmoke(FactionsPane factions, CoreSimulation sim, GameWorld world, byte orc, int id)
    {
        if (!CaptiveRules.TryGet(sim, id, out CaptiveRecord captive))
        {
            return "pacify: the captive to ask is gone";
        }

        factions.Select(orc);
        if (FindButton(factions, "captive_ask_" + captive.Id) is not { } ask || FindButton(factions, "captive_follow_" + captive.Id) is not { } follow)
        {
            return "pacify: the captive has no «Допросить» or «Отпустить и проследить» button";
        }

        if (follow.Disabled != (CaptiveFollow.WhyNot(sim, captive.Id) is not null) || ask.Disabled != !FactionsText.CanBeAsked(sim, captive.Id))
        {
            return $"pacify: the captive's buttons do not follow Core (ask {ask.Disabled}, follow {follow.Disabled})";
        }

        if (ask.Disabled)
        {
            return null;
        }

        ask.EmitSignal(BaseButton.SignalName.Pressed);
        if (factions.Asking != captive.Id || FindButton(factions, "captive_intimidate_" + captive.Id) is not { } intimidate
            || FindButton(factions, "captive_bribe_" + captive.Id) is null || FindButton(factions, "captive_feed_" + captive.Id) is null)
        {
            return "pacify: «Допросить ▾» did not open the three ways";
        }

        if (Text(factions) is { } raw)
        {
            return "pacify: the ways of asking show raw keys: " + raw;
        }

        if (intimidate.Disabled != (Interrogation.WhyNot(sim, captive.Id, InterrogationWay.Intimidate) is not null))
        {
            return "pacify: «Запугать» does not follow Core";
        }

        if (intimidate.Disabled)
        {
            return null;
        }

        intimidate.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        if (!CaptiveRules.TryGet(sim, captive.Id, out CaptiveRecord asked) || asked.Way != InterrogationWay.Intimidate || factions.Asking != -1
            || !world.FactionEvents.Any(e => e.Kind == FactionEventKind.CaptiveAnswered && e.AtTick == captive.Id))
        {
            return "pacify: «Запугать» did not ask the captive";
        }

        // The clicks of the route: the clan's row (Select), «Допросить ▾», the way.
        return ClickGauge.Record("interrogate", 3);
    }

    private static Button? FindButton(FactionsPane window, string name) => window.DeedButtons.FirstOrDefault(b => b.Name == name);

    // The window's visible words must hold no raw key or placeholder; returns the offending text, or null.
    private static string? Text(FactionsPane window)
    {
        string all = window.DetailsText + "\n" + window.DeedsText + "\n" + string.Join('\n', window.DeedButtons.Select(b => b.Text + " " + b.TooltipText));
        return all.Contains("ui.", StringComparison.Ordinal) || all.Contains("relation.", StringComparison.Ordinal) || all.Contains("{", StringComparison.Ordinal)
            || all.Contains("item.", StringComparison.Ordinal) || all.Contains("unit.", StringComparison.Ordinal) ? all : null;
    }
}
