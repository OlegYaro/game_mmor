using Core.Buildings;
using Core.Combat;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Sound;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The raid part of the smoke test (M4, slice C3): on a 512² map (every one has an orc camp) a campfire, a guard and a
/// farmer; the console forces an orc raid. At the warning the HUD's raid panel shows the alarm and the arrow of the
/// warning's direction, a toast comes, the minimap marks the entry; the farmer shelters and is not drawn; at the arrival the
/// minimap marks the raiders; the bell ends the alarm. The sound (ADR 0017) plays the warning: the voice pool starts at least
/// one sound and the music turns to the threat. Then a raid the camps decide (step 3b, wave 3б.7) comes on the ladder of threats: at a campfire the
/// thieves, and the raid block's head names the step and its band of fighters. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class RaidSmoke
{
    private const int MapSize = 512;
    private const string Folder = "user://smoke_raid";
    private const int BuildTicks = 130;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "raid: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "raid: new game did not start " + startError;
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
            if (System.IO.Directory.Exists(dir))
            {
                System.IO.Directory.Delete(dir, recursive: true);
            }
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        if (root.RaidPanel is not RaidPanel panel)
        {
            return "raid: the raid panel is missing";
        }

        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (!world.Factions.Settlements.Any(s => s.Faction == 2))
        {
            return "raid: the 512² map has no orc camp";
        }

        var toasts = new List<string>();
        host.Toast += toasts.Add;
        // The sound of this game: its first look takes the current state, the warning below must then make a sound.
        GameAudio? audio = root.GetNodeOrNull<GameAudio>(nameof(GameAudio));
        audio?.Events?.Poll();
        int playedBefore = AudioRoot.Instance?.Pool.PlayCount ?? 0;
        host.Send(new RevealAllCommand());
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        var start = world.Map.Start;
        bool placed = false;
        for (int ring = 2; ring < 32 && !placed; ring++)
        {
            for (int x = start.X - ring; x <= start.X + ring && !placed; x++)
            {
                if (Construction.CheckPlacement(sim, "campfire", x, start.Y + ring, 0).IsOk)
                {
                    host.Send(new PlaceBuildingCommand("campfire", x, start.Y + ring));
                    placed = true;
                }
            }
        }

        sim.Step(BuildTicks);
        host.Send(new SpawnResidentCommand("guard"));
        host.Send(new SpawnResidentCommand("farmer"));
        sim.Step(3);
        host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step();
        panel.Refresh(0);
        if (world.Factions.Parties.Count != 1)
        {
            return "raid: the forced raid was not decided";
        }

        PartyRecord party = world.Factions.Parties[0];
        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        panel.Refresh(0.1);
        CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, party.EntryTile);
        if (!panel.AlarmShown || !panel.IncomingText.StartsWith(RaidPanel.ArrowOf(direction), StringComparison.Ordinal))
        {
            return $"raid: the panel shows alarm {panel.AlarmShown}, incoming '{panel.IncomingText}' (direction {direction})";
        }

        if (!toasts.Any(t => t.StartsWith(RaidPanel.ArrowOf(direction), StringComparison.Ordinal)))
        {
            return $"raid: no warning toast with the arrow ({string.Join(" | ", toasts)})";
        }

        if (MinimapView.RaidMarks(sim, null) != 1)
        {
            return "raid: the minimap does not mark the entry";
        }

        audio?.Events?.Poll();
        if (audio?.Events is not { Played: > 0 } events || AudioRoot.Instance is not { } sound || sound.Pool.PlayCount <= playedBefore
            || MusicMoods.Of(sim, 0) != MusicMood.Threat)
        {
            return $"raid: the warning made no sound (game audio {audio is not null}, played {audio?.Events?.Played}, pool {AudioRoot.Instance?.Pool.PlayCount} from {playedBefore}, mood {MusicMoods.Of(sim, 0)})";
        }

        GD.Print($"Smoke raid: the warning sounded ({events.Played} sound(s), last '{sound.Pool.LastPlayed}'), music mood Threat");

        while (sim.Tick < party.ArriveTick)
        {
            sim.Step();
        }

        panel.Refresh(0.1);
        int raiders = RaidTactics.MembersOf(world, party.Id).Count;
        if (raiders == 0 || MinimapView.RaidMarks(sim, null) != raiders || panel.IncomingText.Length != 0)
        {
            return $"raid: {raiders} raiders arrived, minimap marks {MinimapView.RaidMarks(sim, null)}, incoming '{panel.IncomingText}'";
        }

        if (!world.Residents.Values.ToArray().Any(r => r.State == ResidentState.Sheltered))
        {
            return "raid: the farmer is not sheltered";
        }

        // Step 2 wave 2.6c (CUT-33): the raid block has no bell of its own; the bell is the selection bar's, shown while the alarm is on.
        root.SelectionBar?.Refresh();
        if (root.SelectionBar is not { Visible: true } selection || !selection.AlarmButton.Visible)
        {
            return "raid: no bell on the selection bar while the alarm is on";
        }

        selection.AlarmButton.EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step();
        panel.Refresh(0.1);
        if (world.Combat.Alarm.On || panel.AlarmShown)
        {
            return "raid: the bell did not end the alarm";
        }

        GD.Print($"Smoke raid: warning from the {direction} with the arrow, alarm, minimap marks, {raiders} raiders, bell OK");
        return LadderStep(sim, world, panel, party.Faction);
    }

    // Step 3b, wave 3б.7 (A2-26): a raid the camps decide (not the console's) climbs the ladder of threats; at a campfire it is the thieves, and
    // the raid block names the step and its band of fighters at the warning.
    private static string? LadderStep(CoreSimulation sim, GameWorld world, RaidPanel panel, byte faction)
    {
        if (!RaidParty.TryLaunch(sim, world, faction, PartyKind.Raid, 0, 0, out PartyRecord? party, out string? why, ladder: true) || party is null)
        {
            return "raid: the camps' raid was not decided: " + why;
        }

        if (RaidTiers.Of(sim.Content, party.Tier) is not { Id: "theft" } tier)
        {
            return $"raid: the camps' raid at a campfire is on step {party.Tier}, not the thieves";
        }

        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        panel.Refresh(0.1);
        CompassDirection direction = RaidParty.DirectionFromCenter(sim, world, party.EntryTile);
        string head = RaidPanel.ArrowOf(direction) + " " + string.Format(System.Globalization.CultureInfo.InvariantCulture, panel.Tr(EnemyIntent.TierHeadKey(tier.Id)),
            panel.DirectionName(direction), tier.MinFighters, tier.MaxFighters);
        if (!panel.IncomingText.StartsWith(head, StringComparison.Ordinal))
        {
            return $"raid: the raid block reads '{panel.IncomingText}', not the step '{head}'";
        }

        GD.Print($"Smoke raid: the camps' raid names its step: '{head}'");
        return null;
    }
}
