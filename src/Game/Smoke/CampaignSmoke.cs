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
        return CampaignRules.TryGet(world, out _) ? "campaign: the horn did not call the muster off" : layer.BannerShown ? "campaign: the banner stays after the muster" : null;
    }
}
