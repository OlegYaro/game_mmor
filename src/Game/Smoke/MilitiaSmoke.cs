using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Wave 2b smoke (the militia, the formation and the squad's banner, the raid's composition): on a 512² map a campfire, three
/// guards and ten farmers; the console forces an orc raid. At the warning the raid panel names the composition and the habit and
/// shows the militia button; pressing it opens the question with the price (how many leave their work, out of how many, about how
/// many hours, the health at which the wounded withdraw) and changes nothing yet; confirming calls the militia — the villagers stand
/// at the posts, the panel's line counts them, the world takes the muster's tone, the button turns into «dismiss», and dismissing
/// sends them back to work. The guards, saved as squad 1, get one banner over their formation; a click on it selects the squad;
/// a move sends them to distinct cells of a line facing the way. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class MilitiaSmoke
{
    private const int MapSize = 512;
    private const string Folder = "user://smoke_militia";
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
                return "militia: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "militia: new game did not start " + startError;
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
        if (root.RaidPanel is not RaidPanel panel || root.CommandMode is not { View: { } view } mode || root.CommandOverlay is not { } overlay)
        {
            return "militia: the raid panel, the army control or its overlay is missing";
        }

        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var toasts = new List<string>();
        host.Toast += toasts.Add;
        try
        {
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
            for (int i = 0; i < 3; i++)
            {
                host.Send(new SpawnResidentCommand("guard"));
            }

            for (int i = 0; i < 10; i++)
            {
                host.Send(new SpawnResidentCommand("farmer"));
            }

            sim.Step(3);
            return CheckFormation(host, mode, overlay, view, sim, world) ?? CheckMilitia(host, panel, sim, world, toasts);
        }
        finally
        {
            host.Toast -= toasts.Add;
        }
    }

    // The guards as squad 1: one banner over them, a click on it selects the squad, a move lays them out on distinct cells.
    private static string? CheckFormation(SimulationHost host, CommandMode mode, CommandOverlay overlay, WorldView view, CoreSimulation sim, GameWorld world)
    {
        var start = world.Map.Start;
        view.Camera.CenterOnTile(start.X, start.Y);
        mode._Process(0);
        List<EntityId> guards = [.. mode.Squad.Where(m => m.Role == SquadRole.Melee).Select(m => m.Entity)];
        if (guards.Count != 3)
        {
            return $"militia: {guards.Count} guards to command, expected 3";
        }

        mode.SetSelection(guards, add: false);
        mode.SaveGroup(1);
        sim.Step();
        mode.ClearSelection();
        mode._Process(0);
        IReadOnlyList<(int Group, Vector2 Head)> banners = overlay.PlanBanners(mode);
        if (banners.Count != 1 || banners[0].Group != 1 || overlay.Banners.Count != 1)
        {
            return $"militia: the squad of three guards standing together has {banners.Count} banners, expected one";
        }

        Vector2 flag = overlay.Banners[0].Rect.GetCenter();
        if (overlay.BannerAt(flag) != 1 || !mode.SelectAt(flag) || mode.Selected.Count != 3)
        {
            return $"militia: a click on the banner selected {mode.Selected.Count} (banner at it: {overlay.BannerAt(flag)})";
        }

        // A move 12 tiles away: three distinct cells, held as the player's posts once there.
        int gx = start.X + 12;
        int gy = start.Y;
        host.Send(UnitOrderCommand.Move(new UnitSelection(guards), (gy * world.Size) + gx));
        sim.Step();
        int[] cells = [.. guards.Select(g => world.CombatOrders.TryGet(g, out CombatOrder o) ? o.Tile : -1)];
        if (cells.Any(c => c < 0) || cells.Distinct().Count() != 3)
        {
            return $"militia: a move gave the cells {string.Join(", ", cells)}";
        }

        mode.ClearSelection();
        host.Send(UnitOrderCommand.Release(new UnitSelection(guards)));
        sim.Step();
        GD.Print("Smoke militia: squad 1 marches under one banner, a click on it selects the squad, a move gives distinct cells");
        return null;
    }

    private static string? CheckMilitia(SimulationHost host, RaidPanel panel, CoreSimulation sim, GameWorld world, List<string> toasts)
    {
        panel.Refresh(0);
        if (panel.MilitiaButton.Visible)
        {
            return "militia: the button shows in peace";
        }

        host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step();
        if (world.Factions.Parties.Count != 1)
        {
            return "militia: the forced raid was not decided";
        }

        PartyRecord party = world.Factions.Parties[0];
        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        panel.Refresh(0.1);
        string unit = TranslationServer.Translate("unit." + sim.Content.Get(party.Composition[0].Unit).Id + ".name");
        if (!panel.ForceText.Contains(unit, StringComparison.Ordinal) || !panel.ForceText.Contains('×', StringComparison.Ordinal))
        {
            return $"militia: the raid's composition reads '{panel.ForceText}' (expected '{unit}')";
        }

        if (!panel.MilitiaButton.Visible || world.Combat.Militia is not null)
        {
            return "militia: no militia button at the warning";
        }

        // The question with the price; nothing changes before the answer.
        MilitiaQuote quote = AlarmRules.QuoteMilitia(sim);
        panel.PressMilitia();
        if (panel.MilitiaQuestion is not { } question)
        {
            return "militia: the button asked nothing";
        }

        string price = question.DialogText;
        if (quote.Count != 3 || !price.Contains("−" + quote.Count, StringComparison.Ordinal) || !price.Contains(quote.Residents.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            || !price.Contains((quote.WithdrawHpPermille / 10).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"militia: the price reads '{price}' for {quote.Count} of {quote.Residents}";
        }

        sim.Step();
        if (world.Combat.Militia is not null)
        {
            return "militia: called before the answer";
        }

        question.EmitSignal(AcceptDialog.SignalName.Confirmed);
        question.Hide();
        sim.Step();
        panel.Refresh(0.1);
        if (world.Combat.Militia is not { } militia || militia.Members.Count != quote.Count || !panel.MilitiaText.Contains(quote.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return $"militia: after the answer the militia is {world.Combat.Militia?.Members.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, line '{panel.MilitiaText}'";
        }

        if (Atmosphere.StateOf(sim) != AtmosphereState.Militia)
        {
            return $"militia: the world's tone is {Atmosphere.StateOf(sim)} with the militia at the posts";
        }

        // The undo: one press dismisses, the villagers go back (they shelter while the alarm lasts).
        panel.PressMilitia();
        sim.Step();
        panel.Refresh(0.1);
        if (world.Combat.Militia is not null || panel.MilitiaText.Length != 0 || militia.Members.Any(m => AlarmRules.IsMilitia(world, m)))
        {
            return "militia: the dismissal did not send the militia home";
        }

        if (!world.CombatEvents.Any(e => e.Kind == CombatEventKind.MilitiaChanged && e.Name == "off" && e.Reason == "player"))
        {
            return "militia: no dismissal event";
        }

        GD.Print($"Smoke militia: composition '{panel.ForceText}', price asked ({quote.Count} of {quote.Residents}), called, muster tone, dismissed; toasts {toasts.Count}");
        return null;
    }
}
