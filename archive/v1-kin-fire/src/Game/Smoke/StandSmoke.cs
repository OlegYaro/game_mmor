using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Step 3b, wave 3б.10 (A2-17 part 3): the raid's stand on the screen. A stand pitched by a raid is no mark on the map until the player knows
/// it; found, it is marked as a stand (never as a camp), the ground shows its loot and its shield, and the target card opens on it with its
/// own words and the march button; left, it shows as ashes. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class StandSmoke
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
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_stand")))
            {
                return "stand: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "stand: new game did not start " + error;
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
        if (root.CampaignLayer is not { } layer)
        {
            return "stand: no campaign layer";
        }

        if (PacifyScenario.BuildTown(host) is { } town)
        {
            return "stand: " + town;
        }

        byte orcs = world.Factions.Settlements.FirstOrDefault(s => FactionIds.NameOf(sim.Content, s.Faction) == "orc").Faction;
        if (!RaidParty.TryLaunch(sim, world, orcs, PartyKind.Raid, 0, 0, out _, out string? why, ladder: true))
        {
            return "stand: no raid was decided: " + why;
        }

        SettlementRecord stand = world.Factions.Settlements.FirstOrDefault(s => s.IsStand);
        if (!stand.IsStand || stand.State == SettlementState.Destroyed)
        {
            return "stand: the raid pitched no stand";
        }

        // (The scene of the town may already have seen this stand on a small map: an unknown one is checked in StandSightsTests.)
        // Found: marked as a stand and not as a camp, the card opens on it, the ground shows its loot and the shield over it.
        host.Send(new RevealAllCommand());
        sim.Step(3);
        if (!MinimapMarks.StandsSeen(sim).Any(m => m.Settlement == stand.Id) || MinimapMarks.CampsSeen(sim).Contains(stand.Id))
        {
            return "stand: a found stand is not marked as a stand only";
        }

        layer._Process(0.1);
        if (layer.StandSightCount == 0)
        {
            return "stand: the ground shows nothing of a found stand";
        }

        if (root.OpenTarget(stand.Id) is not { Visible: true } card)
        {
            return "stand: the map shows no target card of the stand";
        }

        string text = card.StatusText;
        if (!text.Contains("Стоянка", StringComparison.Ordinal) || text.Contains("ui.", StringComparison.Ordinal) || text.Contains("{", StringComparison.Ordinal)
            || !card.GoButton.Visible)
        {
            return $"stand: the card of the stand is silent or raw: '{text}'";
        }

        // The route's clicks (ClickGauge, the plan's «сжечь стоянку ≤ 5»): the stand's mark opens the card (1), «Разорить» (2; step 4 wave 4.13: a
        // stand plundered is ashes, StandRules.OnTaken), «Выступить» (3), and a question when it asks one (4). The march itself needs an army this
        // scene does not have: the first two clicks are done here.
        card.Choose(AssaultMode.Plunder);
        if (card.Aim != AssaultMode.Plunder)
        {
            return "stand: the card of the stand does not take «Разорить»";
        }

        if (ClickGauge.Record("burn_stand", 4) is { } over)
        {
            return over;
        }

        // Left: ashes, and the card of the ashes has no march.
        host.Send(new DevRelationCommand("orc", 1000));
        for (int i = 0; i < 40 * 24 && world.Factions.Settlements.First(s => s.Id == stand.Id).State != SettlementState.Destroyed; i++)
        {
            sim.Step(sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        }

        if (world.Factions.Settlements.First(s => s.Id == stand.Id).State != SettlementState.Destroyed)
        {
            return "stand: the stand was not left in forty days of peace";
        }

        sim.Step(8);
        layer._Process(0.1);
        if (!MinimapMarks.StandsSeen(sim).Any(m => m.Ashes) || StandSights.Of(sim).All(s => s.Kind != StandSightKind.Ashes) || layer.StandSightCount == 0)
        {
            return "stand: a left stand shows no ashes";
        }

        return null;
    }
}
