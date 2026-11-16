using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Battle;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The campaign in the game scene (wave 5b-2, ADR 0029; iteration 2 wave 3b, Б9: the window «Войско» and the target card in place of the HUD
/// panel «Свой набег»): with soldiers and an explored orc camp the HUD holds no old panel, «Войско» tells the army in words (no raw key);
/// «Собрать войско» opens the world map on the card of the camp, which tells the intel and the strength in words; its «Выступить» calls the
/// campaign through Core (the muster begins, «Войско» counts it and offers «Выступить без них», the war banner is drawn); «Распустить сбор»
/// calls the muster off. The letter's «Ответный поход» opens the card of the raid's camp; without soldiers both say why the march is refused.
/// The phases themselves are covered by the Core tests and the screenshots (<c>UI_SHOTS_SCENE=campaign</c>). Returns null when everything
/// passed, otherwise the reason.
/// </summary>
public static class CampaignSmoke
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
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_campaign")))
            {
                return "campaign: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "campaign: new game did not start " + error;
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
        host.Send(new RevealAllCommand());
        sim.Step(2);
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int x, out int y))
        {
            return "campaign: no room for the campfire";
        }

        BuildingRenderSmoke.PutFinished(sim, "campfire", x, y, 0, made);
        for (int i = 0; i < 4; i++)
        {
            host.Send(new SpawnResidentCommand("guard"));
        }

        sim.Step(3);
        if (root.Army is not { } army)
        {
            return "campaign: the window «Войско» is missing";
        }

        if (root.Hud.AlertColumn.GetNodeOrNull("PlayerRaidPanel") is not null)
        {
            return "campaign: the old panel «Свой набег» still stands in the HUD";
        }

        army.Open();
        if (!army.IsOpen || Raw(army.SummaryText + "\n" + army.CampaignLines + "\n" + string.Join("\n", army.SquadRows)) is not null)
        {
            return $"campaign: the window «Войско» did not open or shows raw keys: '{army.SummaryText}' / '{army.CampaignLines}'";
        }

        int target = CampaignTargets.DefaultTarget(sim);
        if (target == 0 || army.MusterButton.Disabled)
        {
            int orcs = world.Factions.Settlements.Count(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc");
            return $"campaign: «Собрать войско» has no target camp with soldiers at home and the camps explored (orc camps {orcs}, shut '{army.MusterButton.Reason}')";
        }

        army.PressMuster();
        if (root.Minimap?.Window?.Card is not { Visible: true } card || card.Settlement != target || army.IsOpen)
        {
            return $"campaign: «Собрать войско» did not open the map on the card of camp {target}";
        }

        string before = card.StatusText;
        if (before.Length < 40 || Raw(before) is not null || !before.Contains(TranslationServer.Translate("ui.campaign.strength"), StringComparison.Ordinal))
        {
            return $"campaign: the target card has raw keys or no estimate: '{before}'";
        }

        string? why = CampaignRules.WhyNot(sim, target, "plunder", default);
        if (why is not null || card.GoButton.Disabled)
        {
            return $"campaign: a campaign on the card's target is refused: {why} ('{card.GoButton.Reason}')";
        }

        card.Press(AssaultMode.Plunder);
        card.LastQuestion?.EmitSignal(AcceptDialog.SignalName.Confirmed);
        sim.Step(3);
        if (!CampaignRules.TryGet(world, out PartyRecord party) || party.Phase != CampaignPhase.Muster || party.Target != target || root.Minimap!.IsExpanded)
        {
            return "campaign: «Выступить» called no campaign (or left the map open)";
        }

        army.Open();
        if (!army.CampaignLines.Contains(TranslationServer.Translate("ui.campaign.phase.muster"), StringComparison.Ordinal) || !army.MarchButton.Visible
            || Raw(army.CampaignLines) is not null)
        {
            return $"campaign: «Войско» does not tell the muster or shows no «Выступить без них»: '{army.CampaignLines}'";
        }

        if (root.CampaignLayer is not { } layer)
        {
            return "campaign: the campaign layer is missing";
        }

        layer._Process(0.1);
        if (!layer.BannerShown)
        {
            return "campaign: no war banner is drawn at the muster";
        }

        army.PressCallOff();
        sim.Step(2);
        layer._Process(0.1);
        army.Close();
        return CampaignRules.TryGet(world, out _) ? "campaign: «Распустить сбор» did not call the muster off" : layer.BannerShown ? "campaign: the banner stays after the muster"
            : Retaliation(host, root, army);
    }

    // The words of a window: no raw key or placeholder; returns the text when it has one.
    private static string? Raw(string text) => text.Contains("ui.", StringComparison.Ordinal) || text.Contains('{', StringComparison.Ordinal) ? text : null;

    // Iteration 2 И4: a raid comes and is beaten; its letter offers «Ответный поход», which opens the map on the card of the raid's source (not
    // the camp «Собрать войско» would pick); with every soldier dead the card and «Войско» say in words why the march is refused.
    private static string? Retaliation(SimulationHost host, GameRoot root, ArmyWindow army)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new DevForceRaidCommand("orc", 120));
        sim.Step();
        if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
        {
            return "campaign: the forced raid did not set out";
        }

        for (int i = 0; i < 40_000 && world.Factions.Parties.Any(p => p.Id == raid.Id && p.State != PartyState.Engaged); i++)
        {
            sim.Step();
        }

        foreach (EntityId member in RaidTactics.MembersOf(world, raid.Id))
        {
            host.Send(new DevKillCommand(member));
        }

        for (int i = 0; i < 400 && world.Factions.Parties.Any(p => p.Id == raid.Id); i++)
        {
            sim.Step();
        }

        if (world.Factions.LastRaid is not { } last || last.Source != raid.Source)
        {
            return $"campaign: the beaten raid left no last raid with its source {raid.Source} ({world.Factions.LastRaid})";
        }

        if (root.Director?.Letter is not { } letter)
        {
            return "campaign: the director has no letter card";
        }

        var moment = new Game.Cinema.Moment(Game.Cinema.MomentKind.RaidDefeated, sim.Tick) { Faction = FactionIds.NameOf(sim.Content, last.Faction) };
        letter.Present(Game.Cinema.MomentText.For(moment, Core.Buildings.Construction.CurrentEra(sim).Id, sim.Calendar.TicksPerDay / Calendar.HoursPerDay, sim.Content),
            string.Empty, instant: true, charsPerSecond: 1000);
        if (!letter.RetaliationOffered)
        {
            return "campaign: the letter of the beaten raid offers no «Ответный поход»";
        }

        letter.PressRetaliate();
        if (root.Minimap?.Window?.Card is not { Visible: true } card || card.Settlement != last.Source || letter.Visible)
        {
            return $"campaign: «Ответный поход» opened the card of {root.Minimap?.Window?.Card.Settlement}, not of the raid's source {last.Source} (letter open {letter.Visible})";
        }

        root.Minimap.ToggleExpanded();

        // Every soldier falls: after the first raid the panel stays and tells why in its text.
        foreach (EntityId resident in world.Residents.Entities)
        {
            if (Core.Jobs.WorkPriorities.IsSoldier(sim.Content.Get<Core.Content.ProfessionDef>(world.Residents.Get(resident).Profession)))
            {
                host.Send(new DevKillCommand(resident));
            }
        }

        // The raid's alarm is over and the chief has left the shelter, so the reason left is the missing army.
        for (int i = 0; i < 3000 && (world.Combat.Alarm.On || world.Heroes.Get(world.HeroEntity).Activity is Core.Heroes.HeroActivity.Sheltering
            or Core.Heroes.HeroActivity.Sheltered); i++)
        {
            sim.Step();
        }

        sim.Step(2);
        string? why = CampaignRules.WhyNot(sim, last.Source, "plunder", default);
        string refused = TranslationServer.Translate("ui.campaign.refused." + why);
        army.Open();
        if (Core.Economy.FoodSupply.Soldiers(sim) != 0 || why != CampaignRules.NoArmy || !army.MusterButton.Disabled || army.MusterButton.Reason != refused)
        {
            return $"campaign: without soldiers «Собрать войско» is not shut with why ({why}): '{army.MusterButton.Reason}'";
        }

        army.Close();
        if (root.OpenTarget(last.Source) is not { Visible: true } shut || !shut.GoButton.Disabled || !shut.StatusText.Contains(refused, StringComparison.Ordinal))
        {
            return $"campaign: without soldiers the target card does not say why ({why}): '{root.Minimap?.Window?.Card.StatusText}'";
        }

        root.Minimap!.ToggleExpanded();
        GD.Print($"Smoke campaign: «Собрать войско» opened the card, «Выступить» mustered, the letter opened the card of its source {last.Source}; without soldiers: {why}");
        return null;
    }
}
