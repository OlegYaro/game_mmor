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
/// The campaign in the game scene (wave 5b-2, ADR 0029; iteration 2 wave 3b, Б9: the army of «Мир» and the target card in place of the HUD
/// panel «Свой набег»): with soldiers and an explored orc camp the HUD holds no old panel, «Войско» tells the army in words (no raw key);
/// «Собрать войско» opens the dossier of «Мир» on the card of the camp, the army staying in sight beside it; the card tells the intel and
/// the strength in words; its «Выступить» calls the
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

    /// <summary>
    /// Concept rework step 1 (the owner's decision Р5, «Пойти по следу»): in a game where nothing is revealed, a beaten raid leaves its camp in
    /// the fog; its letter offers «Пойти по следу» and no «Ответный поход», the camp's card shuts «Выступить» with «Лагерь не найден: пошлите
    /// по следу»; the press sends a resident (no lodge) on the track, the letter of the setting out comes, and once the camp is found (in a day
    /// or two, at the latest by the hunters' word) the letter offers «Ответный поход» instead. Returns null when everything passed.
    /// </summary>
    public static string? CheckTrack(Node owner, ulong seed)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_track")))
            {
                return "track: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "track: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return RunTrack(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    private static string? RunTrack(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int x, out int y))
        {
            return "track: no room for the campfire";
        }

        BuildingRenderSmoke.PutFinished(sim, "campfire", x, y, 0, []);
        for (int i = 0; i < 4; i++)
        {
            host.Send(new SpawnResidentCommand("guard"));
        }

        host.Send(new SpawnResidentCommand(sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id));
        sim.Step(3);
        if (BeatRaid(host) is { } beaten)
        {
            return "track: " + beaten;
        }

        LastRaidRecord last = world.Factions.LastRaid!;
        StepUntilCalm(sim);
        if (!StrategicSettlements.TryGet(world, last.Source, out SettlementRecord camp) || Scouting.IsFound(world, camp) || CampaignTargets.RetaliationOf(sim) != 0
            || CampaignTargets.TrackTarget(sim) != last.Source)
        {
            return $"track: the beaten raid's camp {last.Source} is explored or answerable before anybody followed its track";
        }

        if (root.Director?.Letter is not { } letter)
        {
            return "track: the director has no letter card";
        }

        string era = Core.Buildings.Construction.CurrentEra(sim).Id;
        long perHour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        var end = new Game.Cinema.Moment(Game.Cinema.MomentKind.RaidDefeated, sim.Tick) { Faction = FactionIds.NameOf(sim.Content, last.Faction) };
        letter.Present(Game.Cinema.MomentText.For(end, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
        if (!letter.TrackOffered || letter.RetaliationOffered || letter.TrackReason.Length > 0)
        {
            return $"track: the letter of the beaten raid offers no enabled «Пойти по следу» (or still «Ответный поход»): track {letter.TrackOffered}, '{letter.TrackReason}'";
        }

        letter.Close();
        string trackFirst = TranslationServer.Translate("ui.target.track_first");
        if (root.OpenTarget(last.Source) is not { Visible: true } card || !card.GoButton.Disabled || card.GoButton.Reason != trackFirst)
        {
            return $"track: the card of the unfound camp does not shut «Выступить» with '{trackFirst}': '{root.Minimap?.Window?.Card.GoButton.Reason}'";
        }

        root.Minimap!.ToggleExpanded();
        letter.Present(Game.Cinema.MomentText.For(end, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
        letter.TrackButton.EmitSignal(BaseButton.SignalName.Pressed); // the one click of the click gauge (step 2, metric 4)
        sim.Step(2);
        if (letter.Visible || TrackText.TripOf(sim) is not { } trip || !world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackSetOut))
        {
            return "track: «Пойти по следу» sent nobody on the track (or left the letter open)";
        }

        if (ClickGauge.Record("track", 1) is { } over)
        {
            return over;
        }

        letter.Present(Game.Cinema.MomentText.For(end, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
        string busy = TrackText.Refusal(sim, key => TranslationServer.Translate(key).ToString()) ?? string.Empty;
        if (!letter.TrackOffered || letter.TrackReason != busy || busy.Length == 0 || Raw(busy) is not null)
        {
            return $"track: while the scout is out the letter does not say so: '{letter.TrackReason}' / '{busy}'";
        }

        letter.Close();
        long deadline = last.EndTick + sim.Content.Campaign.Scouting!.TrackGuaranteeTicks + 2;
        while (sim.Tick < deadline && !Scouting.IsFound(world, camp))
        {
            sim.Step(Math.Min(100, (int)(deadline - sim.Tick)));
        }

        if (!Scouting.IsFound(world, camp) || CampaignTargets.RetaliationOf(sim) != last.Source || CampaignTargets.TrackTarget(sim) != 0
            || trip.HomeTick > last.EndTick + sim.Content.Campaign.Scouting.TrackGuaranteeTicks && !world.FactionEvents.Any(e => e.Reason == Scouting.TrackHunters))
        {
            return $"track: the camp {last.Source} was not found on its track by tick {sim.Tick} (scout back at {trip.HomeTick})";
        }

        letter.Present(Game.Cinema.MomentText.For(end, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
        bool answer = letter.RetaliationOffered && !letter.TrackOffered;
        letter.Close();
        return answer ? null : "track: once the camp is found the letter does not offer «Ответный поход» in place of «Пойти по следу»";
    }

    // A forced orc raid comes and every fighter of it is killed; null when the last raid is recorded, else why not.
    private static string? BeatRaid(SimulationHost host)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        host.Send(new DevForceRaidCommand("orc", 120));
        sim.Step();
        if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
        {
            return "the forced raid did not set out";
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

        return world.Factions.LastRaid is { } last && last.Source == raid.Source ? null : $"the beaten raid left no last raid with its source {raid.Source}";
    }

    // Steps until the raid's alarm is over and the chief has left the shelter.
    private static void StepUntilCalm(CoreSimulation sim)
    {
        GameWorld world = sim.World!;
        for (int i = 0; i < 3000 && (world.Combat.Alarm.On || world.Heroes.Get(world.HeroEntity).Activity is Core.Heroes.HeroActivity.Sheltering
            or Core.Heroes.HeroActivity.Sheltered); i++)
        {
            sim.Step();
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

        // Step 2 wave 2.6b: the army has no tab of its own; it stays in sight in the left column of «Мир» beside the camp's card.
        army.PressMuster();
        if (root.Minimap?.Window?.Card is not { Visible: true } card || card.Settlement != target || !army.IsOpen)
        {
            return $"campaign: «Собрать войско» did not open the card of camp {target} beside the army in «Мир» (army in sight {army.IsOpen})";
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

    // Iteration 2 И4: a raid comes and is beaten; its camp is found already (the whole map was revealed at the start; concept rework step 1:
    // else the letter offers «Пойти по следу», CheckTrack), so its letter offers «Ответный поход», which opens the map on the card of the raid's
    // source (not the camp «Собрать войско» would pick); with every soldier dead the card and «Войско» say in words why the march is refused.
    private static string? Retaliation(SimulationHost host, GameRoot root, ArmyPane army)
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
