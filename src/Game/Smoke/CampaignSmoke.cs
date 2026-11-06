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
/// The thin campaign of wave 5b-2 in the game scene (ADR 0029): with soldiers and an explored orc camp the campaign panel tells the
/// strength in words (no raw key); its button calls the campaign through Core (the muster begins, the panel says so, the war banner is
/// drawn at the muster); the horn of the panel calls the muster off. The phases themselves are covered by the Core tests and the
/// screenshots (<c>UI_SHOTS_SCENE=campaign</c>). Returns null when everything passed, otherwise the reason.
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
        if (root.Hud.AlertColumn.GetNodeOrNull<PlayerRaidPanel>(PlayerRaidPanel.NodeName) is not { } panel)
        {
            return "campaign: the campaign panel is missing";
        }

        panel.Refresh();
        if (!panel.Visible || panel.Target == 0)
        {
            int orcs = world.Factions.Settlements.Count(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc");
            return $"campaign: the panel shows no target camp with soldiers at home and the camps explored (orc camps {orcs}, running {host.IsRunning})";
        }

        string before = panel.StatusText;
        if (before.Length < 20 || before.Contains("ui.", StringComparison.Ordinal) || before.Contains("{", StringComparison.Ordinal))
        {
            return $"campaign: the strength in words has raw keys or no words: '{before}'";
        }

        int target = panel.Target;
        if (CampaignRules.WhyNot(sim, target, "plunder", default) is { } why)
        {
            return "campaign: a campaign on the panel's target is refused: " + why;
        }

        panel.Press(FactionNames.AssaultModes[(int)AssaultMode.Plunder]);
        panel.LastQuestion?.EmitSignal(AcceptDialog.SignalName.Confirmed);
        sim.Step(3);
        if (!CampaignRules.TryGet(world, out PartyRecord party) || party.Phase != CampaignPhase.Muster || party.Target != target)
        {
            return "campaign: the panel's button called no campaign";
        }

        panel.Refresh();
        if (!panel.StatusText.Contains(TranslationServer.Translate("ui.campaign.phase.muster"), StringComparison.Ordinal) || !panel.CampaignButtonsShown)
        {
            return $"campaign: the panel does not tell the muster or shows no horn: '{panel.StatusText}'";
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

        panel.PressCampaign(CampaignRules.WithdrawOrder);
        sim.Step(2);
        layer._Process(0.1);
        return CampaignRules.TryGet(world, out _) ? "campaign: the horn did not call the muster off" : layer.BannerShown ? "campaign: the banner stays after the muster"
            : Retaliation(host, root, panel);
    }

    // Iteration 2 И4: a raid comes and is beaten; its letter offers «Ответный поход», which aims the panel at the raid's source (not at the
    // camp it showed before); with every soldier dead the panel stays and says in words why the march is refused.
    private static string? Retaliation(SimulationHost host, GameRoot root, PlayerRaidPanel panel)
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

        int other = world.Factions.Settlements.Where(s => s.Id != last.Source && s.State != SettlementState.Destroyed && s.Faction == last.Faction)
            .Select(s => s.Id).FirstOrDefault();
        panel.SetTarget(other);
        panel.Refresh();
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
        panel.Refresh();
        if (panel.Target != last.Source || letter.Visible)
        {
            return $"campaign: «Ответный поход» aimed the panel at {panel.Target}, not at the raid's source {last.Source} (letter open {letter.Visible})";
        }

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
        panel.Refresh();
        string? why = CampaignRules.WhyNot(sim, last.Source, "plunder", default);
        if (Core.Economy.FoodSupply.Soldiers(sim) != 0 || !panel.Visible || panel.Target != last.Source || why != CampaignRules.NoArmy
            || !panel.StatusText.Contains(TranslationServer.Translate("ui.campaign.refused." + why), StringComparison.Ordinal))
        {
            return $"campaign: without soldiers the panel is hidden or does not say why ({why}): visible {panel.Visible}, '{panel.StatusText}'";
        }

        GD.Print($"Smoke campaign: the beaten raid's letter aims the panel at its source {last.Source}; without soldiers it stays: {why}");
        return null;
    }
}
