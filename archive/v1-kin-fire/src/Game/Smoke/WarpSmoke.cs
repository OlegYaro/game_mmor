using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The fast time of the game scene (concept rework step 1, wave 3, UX-19, A1-35): the speed switch has ×8 and «Ждать до…» stands
/// beside it; ×8 runs in peace and brakes to ×1 at the alarm, and is refused while the alarm is on; the menu of «Ждать до…» lists
/// the five goals (the end of a construction greyed while nothing is built) and the construction brake; «До утра» runs at ×8 with
/// its caption lit and stops at 06:00 paused, with the reason in the feed; a letter and the battle mode brake ×8; a press on the lit
/// button calls the wait off. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class WarpSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_warp";

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string dir = ProjectSettings.GlobalizePath(Folder);
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(dir))
            {
                return "warp: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "warp: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            root.Hud.SetProcess(false); // the smoke drives the brake itself, frame by frame
            return Run(host, root.Hud);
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

    private static string? Run(SimulationHost host, Hud hud)
    {
        CoreSimulation sim = host.Simulation;
        TimeWarpDriver warp = hud.Warp;
        if (SpeedSwitch.Segments != 5 || hud.Bar.Wait.Caption != hud.Tr("ui.warp.button") || !hud.Bar.Wait.IsVisibleInTree())
        {
            return $"warp: the switch has {SpeedSwitch.Segments} segments, «Ждать до…» reads '{hud.Bar.Wait.Caption}'";
        }

        // ×8 in peace, then the alarm: braked to ×1, and ×8 refused while it rings.
        hud.Bar.Speed.Click(SpeedSwitch.FastSegment);
        if (host.Scheduler.Speed != GameSpeed.X8 || !warp.Active || warp.Goal != WaitGoal.None)
        {
            return $"warp: ×8 in peace gave {host.Scheduler.Speed}, active {warp.Active}";
        }

        host.Send(new SetAlarmCommand(true));
        sim.Step();
        warp.Step(host, inBattle: false);
        if (host.Scheduler.Speed != GameSpeed.X1 || warp.LastStop != "ui.warp.stop.alarm" || warp.Active)
        {
            return $"warp: the alarm left {host.Scheduler.Speed}, stop '{warp.LastStop}'";
        }

        hud.Bar.Speed.Click(SpeedSwitch.FastSegment);
        if (host.Scheduler.Speed != GameSpeed.X1 || TimeWarp.WhyNotFast(sim) != FastBlock.Alarm)
        {
            return $"warp: ×8 during the alarm gave {host.Scheduler.Speed}";
        }

        host.Send(new SetAlarmCommand(false));
        sim.Step();

        // The menu: five goals, a separator and the brake; nothing is being built, so «До конца стройки» is greyed.
        hud.OpenWaitMenu();
        PopupMenu menu = hud.WaitMenu;
        int construction = menu.GetItemIndex((int)WaitGoal.Construction);
        bool built = TimeWarp.WhyNotWait(sim, WaitGoal.Construction) == WaitRefusal.None;
        if (menu.ItemCount != 7 || construction < 0 || menu.IsItemDisabled(construction) == built
            || menu.IsItemDisabled(menu.GetItemIndex((int)WaitGoal.Morning)) || menu.GetItemText(menu.GetItemIndex((int)WaitGoal.Morning)) != hud.Tr("ui.warp.goal.morning"))
        {
            return $"warp: the menu has {menu.ItemCount} lines, construction greyed {construction >= 0 && menu.IsItemDisabled(construction)} with sites {built}";
        }

        menu.Hide();

        // «До утра»: ×8 with the caption lit, then 06:00 stops it paused.
        hud.ChooseWait((int)WaitGoal.Morning);
        long morning = TimeWarpWatch.NextMorning(sim);
        if (host.Scheduler.Speed != GameSpeed.X8 || host.Scheduler.IsPaused || warp.Goal != WaitGoal.Morning)
        {
            return $"warp: «До утра» gave {host.Scheduler.Speed}, paused {host.Scheduler.IsPaused}, goal {warp.Goal}";
        }

        while (sim.Tick < morning + 1 && warp.Active)
        {
            sim.Step();
            warp.Step(host, inBattle: false);
        }

        if (sim.Tick != morning || !host.Scheduler.IsPaused || host.Scheduler.Speed != GameSpeed.X1 || warp.LastStop != "ui.warp.stop.morning"
            || sim.Now.Hour != sim.Calendar.Balance.MorningHour)
        {
            return $"warp: «До утра» stopped at tick {sim.Tick} (morning {morning}), paused {host.Scheduler.IsPaused}, {host.Scheduler.Speed}, '{warp.LastStop}'";
        }

        // A letter brakes ×8; the battle mode never runs it.
        int letters = 0;
        warp.Letters = () => letters;
        hud.Bar.Speed.Click(SpeedSwitch.FastSegment);
        letters++;
        warp.Step(host, inBattle: false);
        if (host.Scheduler.Speed != GameSpeed.X1 || warp.LastStop != "ui.warp.stop.letter")
        {
            return $"warp: a letter left {host.Scheduler.Speed}, stop '{warp.LastStop}'";
        }

        hud.Bar.Speed.Click(SpeedSwitch.FastSegment);
        warp.Step(host, inBattle: true);
        if (host.Scheduler.Speed != GameSpeed.X1 || warp.LastStop != "ui.warp.stop.battle")
        {
            return $"warp: the battle mode left {host.Scheduler.Speed}, stop '{warp.LastStop}'";
        }

        // A wait on: the button reads the goal; a press calls it off at ×1.
        hud.ChooseWait((int)WaitGoal.Resident);
        hud._Process(0); // one refresh of the bar's caption
        for (int i = 0; i < 6 && hud.Bar.Wait.Caption != hud.Tr("ui.warp.on.resident"); i++)
        {
            hud._Process(0);
        }

        if (hud.Bar.Wait.Caption != hud.Tr("ui.warp.on.resident") || !hud.Bar.Wait.Selected)
        {
            return $"warp: during the wait the button reads '{hud.Bar.Wait.Caption}'";
        }

        hud.Bar.Wait.EmitSignal(BaseButton.SignalName.Pressed);
        if (warp.Active || host.Scheduler.Speed != GameSpeed.X1)
        {
            return $"warp: the press did not call the wait off ({host.Scheduler.Speed})";
        }

        GD.Print($"Smoke warp: morning at tick {morning}, stops alarm/morning/letter/battle, menu {menu.ItemCount} lines");
        return null;
    }
}
