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
/// once the camp is subjugated through Core, the camp flies the banner of tribute; the factions window tells the camp, the captives the raid
/// left and the neighbour's order in words (no raw key) and its buttons send the Core commands (release the camp, set a captive free or
/// ransom it, hand the goods over); the lair order's button centres the camera. Returns null when everything passed, otherwise the reason.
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

        // The third aim: it tells what it gives in its tooltip (the tribute a day, the relation, the hold), without a raw key.
        string tip = card.SubjugateTip;
        if (tip.Length < 30 || tip.Contains("ui.", StringComparison.Ordinal) || tip.Contains("{", StringComparison.Ordinal)
            || !tip.Contains(SubjugationRules.TributeOf(sim.Content, camp).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"pacify: the subjugation aim is shut or silent: '{tip}'";
        }

        card.Press(AssaultMode.Subjugate);
        card.LastQuestion?.EmitSignal(AcceptDialog.SignalName.Confirmed);
        sim.Step(3);
        if (!CampaignRules.TryGet(world, out PartyRecord party) || party.Target != camp.Id
            || world.Factions.Settlements.Single(s => s.Id == camp.Id).AssaultMode != AssaultMode.Subjugate)
        {
            return "pacify: the button called no campaign with the subjugation aim";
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
        if (!PacifyScenario.StepUntil(sim, () => PacifyScenario.IsSubjugated(world, camp.Id), 15000))
        {
            return "pacify: the camp was not subjugated";
        }

        root.LeaveBattle(); // the city's windows again (the mode would show the withdrawal's card next)
        layer._Process(0.1);
        if (layer.TributeBannerCount < 1)
        {
            return "pacify: no banner is drawn over the subjugated camp";
        }

        var factions = root.GetNode<FactionsWindow>("Ui/Root/FactionsWindow");
        factions.Open();
        if (!FactionIds.TryOfRace(host.Content, "orc", out byte orc) || !FactionIds.TryOfRace(host.Content, "human", out byte human))
        {
            return "pacify: no orc or human faction";
        }

        factions.Select(orc);
        if (Text(factions) is { } raw)
        {
            return "pacify: the factions window shows raw keys after the subjugation: " + raw;
        }

        if (!factions.DeedsText.Contains(SubjugationRules.TributeOf(sim.Content, world.Factions.Settlements.Single(s => s.Id == camp.Id)).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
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

        // The neighbour's order: its row, «Отдать» (goods; handed over once the storage holds them) or «Показать на карте» (a lair).
        if (PacifyScenario.WaitForOrder(sim) is { } noOrder)
        {
            return "pacify: " + noOrder;
        }

        factions.Select(human);
        if (Text(factions) is { } raw3)
        {
            return "pacify: the factions window shows raw keys with an order: " + raw3;
        }

        FactionOrderView order = FactionsView.Build(sim).Single(f => f.Faction == human).Order!;
        if (order.Kind == "goods")
        {
            if (FindButton(factions, "order_deliver_human") is not { } deliver || !deliver.Disabled || deliver.TooltipText.Length < 10 || deliver.TooltipText.Contains("ui.", StringComparison.Ordinal))
            {
                return "pacify: «Отдать» must be shut with its reason while the goods are short";
            }

            if (!PacifyScenario.Stock(sim, order.Item, order.Amount))
            {
                return "pacify: no storage to put the ordered goods in";
            }

            sim.Step(2);
            factions.Select(human);
            if (FindButton(factions, "order_deliver_human") is not { Disabled: false } ready)
            {
                return "pacify: «Отдать» stays shut with the goods in the storage";
            }

            ready.EmitSignal(BaseButton.SignalName.Pressed);
            sim.Step(2);
            if (world.FactionEvents.All(e => e.Kind != FactionEventKind.OrderDone))
            {
                return "pacify: «Отдать» did not do the order";
            }
        }
        else
        {
            (int, int)? shown = null;
            factions.ShowOnMapRequested += (x, y) => shown = (x, y);
            if (FindButton(factions, "order_show_human") is not { } show)
            {
                return "pacify: a lair order has no «Показать на карте»";
            }

            show.EmitSignal(BaseButton.SignalName.Pressed);
            if (shown != (order.LairX, order.LairY))
            {
                return $"pacify: «Показать на карте» asked for {shown}, the lair is at {order.LairX},{order.LairY}";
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

        GD.Print($"Smoke pacify: camp {camp.Id} subjugated, banner drawn, captives and order handled, camp released OK");
        return null;
    }

    private static Button? FindButton(FactionsWindow window, string name) => window.DeedButtons.FirstOrDefault(b => b.Name == name);

    // The window's visible words must hold no raw key or placeholder; returns the offending text, or null.
    private static string? Text(FactionsWindow window)
    {
        string all = window.DetailsText + "\n" + window.DeedsText + "\n" + string.Join('\n', window.DeedButtons.Select(b => b.Text + " " + b.TooltipText));
        return all.Contains("ui.", StringComparison.Ordinal) || all.Contains("relation.", StringComparison.Ordinal) || all.Contains("{", StringComparison.Ordinal)
            || all.Contains("item.", StringComparison.Ordinal) || all.Contains("unit.", StringComparison.Ordinal) ? all : null;
    }
}
