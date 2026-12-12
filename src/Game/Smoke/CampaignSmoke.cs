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

    // Step 3b wave 3б.16 (A2-29): the letter of a beaten raid offers «Разбор»; it lays the review over the town with its card, a tip's «Построить здесь»
    // opens the build shelf on its building, and the review goes by itself after its seconds (and by a click on the card).
    private static string? CheckReview(GameRoot root, Game.Ui.LetterCard letter, CoreSimulation sim)
    {
        if (!letter.ReviewOffered)
        {
            return "review: the letter of the beaten raid offers no «Разбор»";
        }

        if (root.ReviewOverlay is not { } overlay || root.ReviewCard is not { } card)
        {
            return "review: the game root has no overlay or card";
        }

        letter.ReviewButton.EmitSignal(BaseButton.SignalName.Pressed);
        Core.Raids.RaidReview? review = overlay.Review;
        if (review is null || letter.Visible || !overlay.IsShowing || !card.Visible || review.Path.Count == 0 || card.SummaryText.Length == 0
            || card.BuildButtons.Count != review.Tips.Count || review.Tips.Count > 2)
        {
            return $"review: «Разбор» did not lay the review ({overlay.IsShowing}, card {card.Visible}, tips {review?.Tips.Count}, buttons {card.BuildButtons.Count}) or left the letter open";
        }

        var menu = root.GetNode<Game.Ui.BuildMenu>("Ui/Root/BuildMenu");
        if (review.Tips.Count > 0)
        {
            card.BuildButtons[0].EmitSignal(BaseButton.SignalName.Pressed);
            if (!menu.IsOpen || menu.PreviewId != review.Tips[0].BuildingId)
            {
                return $"review: «Построить здесь» did not open the shelf on '{review.Tips[0].BuildingId}' (open {menu.IsOpen}, preview {menu.PreviewId})";
            }

            menu.ToggleVisible();
        }

        overlay._Process(Game.World.RaidReviewOverlay.ShowSeconds + 1);
        if (overlay.IsShowing || card.Visible)
        {
            return "review: the review did not go by itself after its seconds";
        }

        overlay.Present(review);
        overlay.Dismiss();
        if (overlay.IsShowing || card.Visible)
        {
            return "review: the review did not go when dismissed";
        }

        GD.Print($"Smoke review: «Разбор» lays {review.Path.Count} marks of the way, {review.Loot.Count} loot, {review.Defenders.Count} defenders, {review.Tips.Count} tips; goes by itself");
        return null;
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

        if (CheckReview(root, letter, sim) is { } review)
        {
            return review;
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

        // Step 3b: the scout reads the trail mark by mark; by the hunters' word at the latest the camp is found, by him or by them.
        string how = world.FactionEvents.LastOrDefault(e => e.Kind == FactionEventKind.RaidTrack)?.Reason ?? "none";
        if (!Scouting.IsFound(world, camp) || CampaignTargets.RetaliationOf(sim) != last.Source || CampaignTargets.TrackTarget(sim) != 0
            || how is not (Scouting.TrackFound or Scouting.TrackHunters))
        {
            return $"track: the camp {last.Source} was not found on its track by tick {sim.Tick} (scout {trip.Scout} left at {trip.StartTick}, last step {how})";
        }

        letter.Present(Game.Cinema.MomentText.For(end, era, perHour, sim.Content), string.Empty, instant: true, charsPerSecond: 1000);
        bool answer = letter.RetaliationOffered && !letter.TrackOffered;
        letter.Close();
        return answer ? null : "track: once the camp is found the letter does not offer «Ответный поход» in place of «Пойти по следу»";
    }

    /// <summary>
    /// Step 3b wave 3б.3 (A2-12): a raid turned back inside the town leaves a trail with a sign at its end («Следы уходят на …»); the sign
    /// shows on the view, one press of it sends the scout on the track (and says nothing more than the click), a second press names why not.
    /// Returns null when everything passed.
    /// </summary>
    public static string? CheckTrailSign(Node owner, ulong seed)
    {
        var host = new SimulationHost();
        owner.AddChild(host);
        host.SetProcess(false);
        host.SetProcessUnhandledInput(false);
        GameRoot? root = null;
        try
        {
            if (!host.Initialize(ProjectSettings.GlobalizePath("user://smoke_trail_sign")))
            {
                return "trail sign: host did not initialize";
            }

            if (host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal)) is { } error)
            {
                return "trail sign: new game did not start " + error;
            }

            root = GD.Load<PackedScene>("res://Gameplay/GameRoot.tscn").Instantiate<GameRoot>();
            owner.AddChild(root);
            root.Bind(host);
            return RunTrailSign(host, root);
        }
        finally
        {
            root?.QueueFree();
            host.QueueFree();
        }
    }

    private static string? RunTrailSign(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        if (!BuildingRenderSmoke.TryFreeArea(sim, 2, 2, out int x, out int y))
        {
            return "trail sign: no room for the campfire";
        }

        BuildingRenderSmoke.PutFinished(sim, "campfire", x, y, 0, []);
        for (int i = 0; i < 4; i++)
        {
            host.Send(new SpawnResidentCommand("guard"));
        }

        host.Send(new SpawnResidentCommand(sim.Content.Get(Core.Residents.Wants.LaborerId(sim.Content)).Id));
        sim.Step(3);
        if (root.TrailSign is not { } sign || UiShots.FindView(root) is not { } view || Core.Buildings.Construction.GetTerritory(sim) is not { } home)
        {
            return "trail sign: no sign, no world view or no territory";
        }

        host.Send(new DevForceRaidCommand("orc", 120));
        sim.Step();
        if (world.Factions.Parties.FirstOrDefault(p => p.Kind == PartyKind.Raid) is not { } raid)
        {
            return "trail sign: the forced raid did not set out";
        }

        long inner = Math.Max(1, home.Radius - 20);
        for (int i = 0; i < 40_000 && world.Factions.Parties.Any(p => p.Id == raid.Id && p.State != PartyState.Engaged); i++)
        {
            sim.Step();
        }

        for (int i = 0; i < 20_000 && !RaidTactics.MembersOf(world, raid.Id).Any(m =>
        {
            Core.Entities.Position p = sim.Positions.Get(m);
            long dx = p.TileX - home.CenterX;
            long dy = p.TileY - home.CenterY;
            return (dx * dx) + (dy * dy) <= inner * inner;
        }); i++)
        {
            sim.Step();
        }

        sign.Refresh();
        if (sign.Visible)
        {
            return "trail sign: the sign shows before any raider left a trail";
        }

        if (!RaidRules.BeginRetreat(sim, raid.Id))
        {
            return "trail sign: the raid would not retreat";
        }

        for (int i = 0; i < 20_000 && world.Factions.Parties.Any(p => p.Id == raid.Id && p.State != PartyState.Returning); i++)
        {
            sim.Step();
        }

        view.Trails.Refresh(force: true);
        if (view.Trails.Town is not { } town || view.Trails.PrintCount == 0)
        {
            return "trail sign: the retreat left no trail in the town view";
        }

        // Step 4 wave 4.1 (AX48 (в)): the sign stands at the last explored tile of the stretch, not at its end under the fog.
        int signIndex = Game.World.RaidTrailRules.SignIndex(town, world.Fog.IsExplored);
        if (signIndex < 0)
        {
            // The whole stretch lies beyond the land seen: no sign over the fog. The chief walks there and sees it; then the sign stands.
            view.Camera.CenterOnTile(town.EndX, town.EndY);
            sign.Refresh();
            if (view.Trails.HasSign || sign.Visible)
            {
                return "trail sign: the sign stands over the fog, no tile of its trail explored";
            }

            sim.Positions.Set(world.HeroEntity, Core.Entities.Position.FromTile(town.EndX, town.EndY));
            sim.Step(10);
            view.Trails.Refresh(force: true);
            signIndex = Game.World.RaidTrailRules.SignIndex(town, world.Fog.IsExplored);
        }

        if (signIndex < 0 || !view.Trails.HasSign)
        {
            return $"trail sign: no tile of the town trail is explored ({town.Points.Count} tiles, end {town.EndX},{town.EndY})";
        }

        view.Camera.CenterOnTile(town.Points[signIndex].X, town.Points[signIndex].Y);
        sign.Refresh();
        string side = TranslationServer.Translate(Game.World.RaidTrailRules.SideKey(town.Side)).ToString();
        if (!sign.Visible || !sign.SignText.Contains(side, StringComparison.Ordinal) || sign.SignText.Contains("ui.trail", StringComparison.Ordinal))
        {
            return $"trail sign: the sign does not say which side the tracks lead to ('{sign.SignText}', side '{side}')";
        }

        bool sent = sign.Press();
        sim.Step(2);
        if (!sent || TrackText.TripOf(sim) is null || !world.FactionEvents.Any(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackSetOut))
        {
            return "trail sign: pressing the sign sent nobody on the track";
        }

        string busy = TrackText.Refusal(sim, key => TranslationServer.Translate(key).ToString()) ?? string.Empty;
        int setOuts = world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackSetOut);
        bool handled = sign.Press(); // handled with a toast of the reason, no second scout
        sim.Step(2);
        if (busy.Length == 0 || !handled || world.FactionEvents.Count(e => e.Kind == FactionEventKind.RaidTrack && e.Reason == Scouting.TrackSetOut) != setOuts)
        {
            return $"trail sign: a second press while the scout is out did not refuse with the reason ('{busy}')";
        }

        return null;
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
