using Core.Heroes;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The party of wave 5b in the game scene (ADR 0027): a new game started with the iron mode sends it on the first tick (step 2 wave 2.5:
/// no goal to choose, one arc); the hero window words the arc, its milestones and the decrees (no raw key); a decree's card proclaims it (the first
/// day paid, the card lit) and a second click lifts it for free; the era's feast says why not in the first era; the next milestone shows on the goal panel's long line; a victory
/// pauses the game under the outcome card with «Continue», which gives the game back; a defeat shows the card with «Load» and
/// «Menu»; the setback's letter has its words. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class PartySmoke
{
    private const int MapSize = 128;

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
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_party")))
            {
                return "party: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal), new PartyChoice("hard")) is { } error)
            {
                return "party: new game did not start " + error;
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
        sim.Step(2);
        if (PartyRules.Mode(sim).Id != "hard")
        {
            return $"party: the new game's choice did not reach the simulation (mode {PartyRules.Mode(sim).Id})";
        }

        // The rest in the soft mode (still the first day): the hero walks among wolves here, and the iron mode ends the party at his fall.
        host.Send(new ChooseModeCommand("soft"));
        sim.Step(2);
        if (PartyRules.Mode(sim).Id != "soft" || world.Chief.Outcome != PartyRules.None)
        {
            return $"party: the mode did not change on the first day ({PartyRules.Mode(sim).Id}, {world.Chief.Outcome})";
        }

        // The window words the arc and the decrees; without a center every decree says why not.
        var window = root.GetNode<HeroWindow>("Ui/Root/HeroWindow");
        root.Hud.Dock.Press(Hub.Chronicle);
        window.Refresh();
        string party = window.PartyText;
        if (party.Length < 20 || party.Contains("goal.", StringComparison.Ordinal) || party.Contains("party.", StringComparison.Ordinal) || party.Contains("ui.hero", StringComparison.Ordinal))
        {
            return $"party: the arc in the hero window has raw keys or no words: '{party}'";
        }

        Button call = window.EdictButton(0);
        if (!call.Disabled || call.Text.Contains("edict.", StringComparison.Ordinal) || window.MilitiaButton.Text.Contains("ui.hero", StringComparison.Ordinal)
            || !window.FeastButton.Disabled || window.FeastButton.Text.Contains("edict.", StringComparison.Ordinal))
        {
            return $"party: a decree's card without a center: '{call.Text}' (disabled {call.Disabled}), feast '{window.FeastButton.Text}'";
        }

        // A center and gold: the first decree's card switches it on, a second click lifts it; the era's feast stays closed in the first era.
        host.Send(new GiveItemCommand("wood", 40));
        sim.Step(2);
        (int hx, int hy) = (sim.Positions.Get(world.HeroEntity).TileX, sim.Positions.Get(world.HeroEntity).TileY);
        for (int r = 2; r < 12 && Core.Buildings.Construction.FindCenter(sim) == Core.Entities.EntityId.None; r++)
        {
            if (Core.Buildings.Construction.CheckPlacement(sim, "campfire", hx + r, hy, 0).IsOk)
            {
                host.Send(new PlaceBuildingCommand("campfire", hx + r, hy, 0));
                sim.Step(1);
            }
        }

        for (int i = 0; i < 2000 && world.Buildings.Get(Core.Buildings.Construction.FindCenter(sim)).State != Core.Buildings.BuildingState.Active; i++)
        {
            sim.Step();
        }

        host.Send(new GiveItemCommand(Core.Economy.FoodSupply.TaxItem, 100));
        sim.Step(2);
        int gold = world.Treasury;
        window.Refresh();
        Core.Content.EdictDef first = sim.Content.Chief.Edicts[0];
        if (window.EdictButton(0).Disabled)
        {
            return $"party: the decree {first.Id} cannot be proclaimed with a campfire and {gold} gold: '{window.EdictButton(0).TooltipText}' "
                + $"(outcome {world.Chief.Outcome}: {world.ChiefEvents.LastOrDefault(e => e.Kind == ChiefEventKind.Defeat)?.Reason})";
        }

        if (!window.FeastButton.Disabled || window.FeastButton.TooltipText.Contains("ui.hero", StringComparison.Ordinal))
        {
            return $"party: the era's feast is open in the first era ('{window.FeastButton.TooltipText}')";
        }

        window.EdictButton(0).EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        window.Refresh();
        if (!EdictRules.IsOn(sim, first.Id) || world.Treasury != gold - first.GoldPerDay || !window.EdictButton(0).ButtonPressed)
        {
            return $"party: a click on the card of {first.Id} did not proclaim it";
        }

        window.EdictButton(0).EmitSignal(BaseButton.SignalName.Pressed);
        sim.Step(2);
        window.Refresh();
        if (EdictRules.IsOn(sim, first.Id) || world.Treasury != gold - first.GoldPerDay || window.EdictButton(0).ButtonPressed)
        {
            return $"party: a second click on the card of {first.Id} did not lift it for free";
        }

        window.Close();

        // The advisor's arc line names the arc's next milestone (step 2 wave 2.5).
        AdvisorPanel? advisor = root.FindChild(AdvisorPanel.NodeName, true, false) as AdvisorPanel;
        advisor?.Refresh(10);
        if (advisor?.Advisor?.Arc is not { } arc || !advisor.ArcText.Contains(advisor.Tr("goal." + arc.Milestone.Id + ".title"), StringComparison.Ordinal)
            || advisor.ArcText.Contains("goal.", StringComparison.Ordinal) || advisor.ArcText.Contains("ui.", StringComparison.Ordinal))
        {
            return $"party: the advisor shows no milestone of the arc ('{advisor?.ArcText}')";
        }

        // A victory pauses under the outcome card; «Continue» gives the game back.
        PartyOutcomePanel outcome = root.Outcome!;
        outcome.Refresh(); // the card adopts the game (in play its first frame does)
        host.Send(new DevPartyCommand("win"));
        sim.Step(2);
        outcome.Refresh();
        if (!outcome.IsOpen || outcome.Shown != PartyRules.Victory || !host.Scheduler.IsPaused || !outcome.ContinueButton.Visible
            || outcome.TitleText.Contains("ui.", StringComparison.Ordinal) || outcome.StatsText.Contains("ui.", StringComparison.Ordinal) || outcome.StatsText.Length < 30)
        {
            return $"party: the victory's card did not show or pause ('{outcome.TitleText}' / '{outcome.StatsText}')";
        }

        outcome.ContinueButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (outcome.IsOpen || host.Scheduler.IsPaused)
        {
            return "party: «Continue» did not give the game back";
        }

        // A lost game in another simulation: the card with its reason, no «Continue».
        if (host.StartNew(new NewGameOptions(sim.Seed, MapSize, Difficulty.Normal)) is { } error)
        {
            return "party: the second game did not start " + error;
        }

        CoreSimulation lost = host.Simulation;
        outcome.Refresh();
        host.Send(new DevPartyCommand("lose"));
        lost.Step(2);
        outcome.Refresh();
        if (!outcome.IsOpen || outcome.Shown != PartyRules.Defeat || outcome.ContinueButton.Visible || outcome.BodyText.Contains("ui.", StringComparison.Ordinal))
        {
            return $"party: the defeat's card did not show ('{outcome.BodyText}')";
        }

        outcome.Close();

        // The setback's letter has its words.
        var moment = new Game.Cinema.Moment(Game.Cinema.MomentKind.Setback, lost.Tick) { Name = "10", Reason = "20", Amount = 2 };
        Game.Cinema.MomentCard letter = Game.Cinema.MomentText.For(moment, "camp", lost.Calendar.TicksPerDay / Calendar.HoursPerDay, lost.Content);
        string title = letter.LetterTitle?.Key is { } key ? root.Tr(key) : string.Empty;
        if (title.Length == 0 || title.Contains("letter.", StringComparison.Ordinal))
        {
            return $"party: the setback's letter has no words ('{title}')";
        }

        GD.Print($"Smoke party: '{party.Split('\n')[0]}', decree on and off, feast closed, victory card and «Continue», defeat card OK");
        return null;
    }
}
