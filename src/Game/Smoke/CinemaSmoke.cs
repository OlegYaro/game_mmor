using Core.Buildings;
using Core.Factions;
using Core.Sim;
using Game.Cinema;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// The cinema part of the smoke test (ADR 0019): the data and the parchment look load (fonts, atlas), the new strings resolve in
/// both languages, the settings page offers the three cinema levels. On a 512² map with an orc camp the director plays the first
/// dawn of the new game and a click-skip gives the camera, the input, the HUD and the pause back at once; a forced raid brings
/// the messenger's letter with the pause and the arrow at the edge; at its arrival the horde scene starts (paused, input blocked,
/// HUD hidden, the camera in the scene, the bars in) and ends on its own within the scene limit with the camera back on the hero,
/// its input on and the pause as before; the chronicle has the entries and its window shows them. Returns null when everything
/// passed, otherwise the reason.
/// </summary>
public static class CinemaSmoke
{
    private const int MapSize = 512;
    private const string Folder = "user://smoke_cinema";
    private const int BuildTicks = 130;
    private const float Frame = 0.05f;

    /// <summary>Runs the checks with nodes parented under <paramref name="owner"/> (freed before returning).</summary>
    public static string? Check(Node owner, ulong seed)
    {
        string? setup = CheckSetup(owner);
        if (setup is not null)
        {
            return setup;
        }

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
                return "cinema: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "cinema: new game did not start " + startError;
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

    // The data, the look, the strings and the settings page.
    private static string? CheckSetup(Node owner)
    {
        if (CinemaConfig.Shared is not { } data)
        {
            return "cinema: data/ui/cinema.json did not load: " + CinemaConfig.Error;
        }

        if (UiTheme.Atlas is null || UiTheme.FontOf(Ui.Kit.FontFace.Sans) is null || UiTheme.FontOf(Ui.Kit.FontFace.Letter) is null)
        {
            return $"cinema: the parchment look is not complete (atlas {UiTheme.Atlas is not null}, body font {UiTheme.FontOf(Ui.Kit.FontFace.Sans) is not null})";
        }

        string previous = TranslationServer.GetLocale();
        try
        {
            foreach (string key in new[] { "title.horde", "letter.raid_warning.body", "title.ruler.fortress", "ui.settings.cinema", "ui.chronicle.title" })
            {
                TranslationServer.SetLocale("ru");
                string ru = TranslationServer.Translate(key).ToString();
                TranslationServer.SetLocale("en");
                string en = TranslationServer.Translate(key).ToString();
                if (ru == key || en == key || ru == en)
                {
                    return $"cinema: '{key}' gave ru='{ru}' en='{en}'";
                }
            }
        }
        finally
        {
            TranslationServer.SetLocale(previous);
        }

        var settings = new SettingsPanel();
        owner.AddChild(settings);
        try
        {
            return settings.CinemaSelector.Count == SettingsPanel.CinemaKeys.Length ? null : "cinema: the settings page has no cinema choice";
        }
        finally
        {
            settings.QueueFree();
        }
    }

    private static string? Run(SimulationHost host, GameRoot root)
    {
        if (root.Director is not { } director || root.View is not { } view || director.Planner is not { } planner)
        {
            return "cinema: the director, the world view or the data is missing";
        }

        // The defaults the owner has not decided yet (whatever the smoke player's settings file says).
        planner.Level = CinemaLevel.Full;
        planner.RaidAutoPause = true;
        director.Enabled = true;
        WorldCamera camera = view.Camera;
        CanvasLayer ui = root.GetNode<CanvasLayer>("Ui");
        CoreSimulation sim = host.Simulation;

        // The first dawn: a scene at tick 0, skipped by a click.
        director.Advance(Frame);
        if (director.CurrentScene != MomentKind.FirstDawn || !host.InputBlocked || !host.Scheduler.IsPaused || !camera.InScene || camera.InputEnabled || ui.Visible)
        {
            return $"cinema: the first dawn did not take the scene (scene {director.CurrentScene}, blocked {host.InputBlocked}, paused {host.Scheduler.IsPaused}, camera {camera.InScene})";
        }

        director.Skip();
        if (director.IsPlaying || host.InputBlocked || host.Scheduler.IsPaused || camera.InScene || !camera.InputEnabled || !camera.IsFollowing || !ui.Visible)
        {
            return $"cinema: the skipped dawn did not give everything back (blocked {host.InputBlocked}, paused {host.Scheduler.IsPaused}, camera input {camera.InputEnabled}, following {camera.IsFollowing})";
        }

        string? raid = Raid(host, sim, director, camera, ui);
        if (raid is not null)
        {
            return raid;
        }

        // Q28 (VIS-26): every orc camp standing on the map that the player has seen (the map is revealed) has its shield over it, with its
        // own arms (a camp still far off, not on the map yet, has none: the smoke world's camp may be one).
        root.SiegeLayer?._Process(Frame);
        int camps = sim.World!.Factions.Settlements.Count(s => s.State == SettlementState.Active && !s.IsSubjugated && ClanCrest.IsRaidingCamp(sim, s.Faction));
        if (root.SiegeLayer?.Crests is not { } crests || crests.Crests.Count != camps
            || crests.Crests.Any(c => c.Arms != ClanCrest.Of(sim.Seed, c.Settlement)))
        {
            return $"cinema: the camps' shields are {root.SiegeLayer?.Crests?.Crests.Count} for {camps} orc camps";
        }

        director.Book.Open();
        director.Book.Refresh();
        int shown = director.Book.ShownEntries;
        director.Book.Close();
        if (director.Chronicle.Entries.Count < 3 || shown != director.Chronicle.Entries.Count)
        {
            return $"cinema: the chronicle has {director.Chronicle.Entries.Count} entries, its window shows {shown}";
        }

        string? album = CheckAlbum(host, sim, director, camera, ui) ?? CheckHelp(root, director) ?? CheckClues(sim, view);
        if (album is not null)
        {
            return album;
        }

        GD.Print($"Smoke cinema: dawn skipped, raid letter with the pause and the arrow, horde scene {director.ScenesPlayed} played, camera back, chronicle {shown} entries, album and photo mode");
        return null;
    }

    // Q29 (VIS-27): a broken raid leaves its trail at the territory's edge on its side, its camp's shield in the grass and crows going
    // off the way it went (with the small things drawn at all: at the lowest quality there is nothing to look at).
    private static string? CheckClues(CoreSimulation sim, WorldView view)
    {
        AmbientFx ambient = view.Ambient;
        if (sim.World!.Factions.Parties.FirstOrDefault(p => p.EntryTile >= 0) is not { } party)
        {
            return "cinema: no raid on the map to leave its clues";
        }

        ambient.ForcedRaid = new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, RaidOutcome.Repelled, 2);
        try
        {
            int crowsBefore = ambient.OmenCensus().Crows;
            int free = ambient.Capacity - ambient.Count;
            Vector2? spot = ambient.LookAtClues();
            if (ambient.Capacity == 0)
            {
                return spot is null ? null : "cinema: the clues have a place to look at while no small things are drawn";
            }

            int crows = ambient.OmenCensus().Crows - crowsBefore;
            if (spot is null || ambient.Clues is not { Shield: true } clues || ambient.ClueSteps != RaidClueRules.RoutSteps
                || ambient.ClueShieldArms != ClanCrest.OfSettlement(sim, party.Source) || ambient.ClueShieldArms is null
                || crows != Math.Min(clues.Crows, free))
            {
                return $"cinema: the raid left no clues (spot {spot}, steps {ambient.ClueSteps}, shield {ambient.ClueShieldArms}, crows {crows})";
            }
        }
        finally
        {
            ambient.ForcedRaid = null;
            ambient.LookAtClues();
        }

        return null;
    }

    // UX-15: the storage window's «?» opens the chronicle on the guide's page, and the raids page opens by topic, its words
    // translated, its live numbers under them. The goals panel (with its «?» of the raids) went with the advisor, step 2 wave 2.5.
    private static string? CheckHelp(GameRoot root, MomentDirector director)
    {
        if (root.FindChild("HelpStorage", true, false) is not BaseButton storage)
        {
            return "cinema: the «?» of the storage window is missing";
        }

        storage.EmitSignal(BaseButton.SignalName.Pressed);
        ChroniclePane book = director.Book;
        string title = book.Tr(HelpTopics.TitleKey(HelpTopic.Storage));
        bool storagePage = book.Tab == ChroniclePane.HelpTab && book.Topic == HelpTopic.Storage && book.HelpText.Contains(title, StringComparison.Ordinal);
        HelpTopics.Open(HelpTopic.Raids);
        string text = book.HelpText;
        book.ShowTab(ChroniclePane.NewsTab);
        book.Close();
        if (!storagePage || book.Topic != HelpTopic.Raids || text.Contains("ui.fx.help.", StringComparison.Ordinal) || text.Split('\n').Length < 6)
        {
            return $"cinema: the guide did not show its pages (storage page {storagePage}, topic {book.Topic}): '{text}'";
        }

        return null;
    }

    // VIS-34: a picture goes into the game's album folder at 960×540, reads back from the folder (not past the loaded tick), shows on
    // the chronicle's tab «Альбом»; the photo mode pauses, hides the interface, frees the camera and gives everything back.
    private static string? CheckAlbum(SimulationHost host, CoreSimulation sim, MomentDirector director, WorldCamera camera, CanvasLayer ui)
    {
        PhotoAlbum album = director.Album;
        string folderName = AlbumRules.FolderName(sim.Seed, sim.World!.Size);
        if (!album.Folder.EndsWith(folderName, StringComparison.Ordinal))
        {
            return $"cinema: the album folder is '{album.Folder}', not the game's {folderName}";
        }

        Image frame = Image.CreateEmpty(1280, 800, false, Image.Format.Rgba8);
        frame.Fill(new Color(0.4f, 0.6f, 0.3f));
        string? path = album.Save(frame, sim.Tick);
        Image? back = path is not null && System.IO.File.Exists(path) ? Image.LoadFromFile(path) : null;
        if (back is null || back.GetWidth() != AlbumRules.Width || back.GetHeight() != AlbumRules.Height)
        {
            return $"cinema: the album picture was not written at {AlbumRules.Width}x{AlbumRules.Height} ('{path}', {back?.GetWidth()}x{back?.GetHeight()})";
        }

        album.Open(album.Folder, sim.Tick - 1);
        int past = album.Shots.Count;
        album.Open(album.Folder, sim.Tick);
        if (past != 0 || album.Shots.Count != 1)
        {
            return $"cinema: the album read back {album.Shots.Count} pictures ({past} before the picture's tick)";
        }

        director.Book.Open();
        director.Book.ShowTab(ChroniclePane.AlbumTab);
        int shots = director.Book.ShownShots;
        director.Book.ShowTab(ChroniclePane.NewsTab);
        director.Book.Close();
        if (shots != 1)
        {
            return $"cinema: the chronicle's album tab shows {shots} pictures, not 1";
        }

        bool paused = host.Scheduler.IsPaused;
        PhotoMode photo = director.Photo;
        if (!photo.Enter() || !host.Scheduler.IsPaused || !host.InputBlocked || ui.Visible || !photo.Bar.Visible || camera.IsFollowing || !camera.InputEnabled)
        {
            return $"cinema: the photo mode did not take the screen (on {photo.IsOn}, paused {host.Scheduler.IsPaused}, blocked {host.InputBlocked}, hud {ui.Visible}, bar {photo.Bar.Visible}, following {camera.IsFollowing})";
        }

        int failed = album.Failed;
        photo.Shoot();
        bool counted = PhotoAlbum.CanCapture || album.Failed == failed + 1;
        if (!photo.Leave() || photo.IsOn || !ui.Visible || photo.Bar.Visible || host.InputBlocked || host.Scheduler.IsPaused != paused || !camera.IsFollowing || !counted)
        {
            return $"cinema: leaving the photo mode did not give everything back (hud {ui.Visible}, bar {photo.Bar.Visible}, blocked {host.InputBlocked}, paused {host.Scheduler.IsPaused}, following {camera.IsFollowing}, shot counted {counted})";
        }

        return null;
    }

    // The messenger's letter, then the horn and the horde.
    private static string? Raid(SimulationHost host, CoreSimulation sim, MomentDirector director, WorldCamera camera, CanvasLayer ui)
    {
        GameWorld world = sim.World!;
        host.Send(new RevealAllCommand());
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        Core.WorldGen.StartPoint start = world.Map.Start;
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
        sim.Step(3);
        host.Send(new DevForceRaidCommand("orc", 60));
        sim.Step();
        if (world.Factions.Parties.Count != 1)
        {
            return "cinema: the forced raid was not decided";
        }

        PartyRecord party = world.Factions.Parties[0];
        while (sim.Tick < party.WarnTick)
        {
            sim.Step();
        }

        host.Scheduler.IsPaused = false;
        director.Advance(Frame);
        director.Advance(Frame);
        if (director.Letter is not { Visible: true, Card.Moment.Kind: MomentKind.RaidWarning } || !host.Scheduler.IsPaused || !director.Screen.ArrowShown
            || director.Letter.TitleText.Length == 0)
        {
            return $"cinema: the raid warning brought no letter with the pause and the arrow (letter {director.Letter.Visible}, paused {host.Scheduler.IsPaused}, arrow {director.Screen.ArrowShown})";
        }

        // Wave 2: the messenger counted the force («N × unit») and saw the habit.
        if (!director.Letter.BodyText.Contains(" × ", StringComparison.Ordinal) || director.Letter.Card.Moment.Force.Count == 0
            || director.Letter.Card.Moment.Habit.Length == 0)
        {
            return $"cinema: the raid letter names no force or habit ('{director.Letter.BodyText}')";
        }

        // Q28 (VIS-26): the messenger's letter carries the shield of the camp the raid comes from.
        if (!director.Letter.Crest.Visible || director.Letter.Crest.Arms != ClanCrest.OfSettlement(sim, party.Source) || director.Letter.Crest.Arms is null)
        {
            return $"cinema: the raid letter shows no shield of camp {party.Source} (shown {director.Letter.Crest.Visible}, arms {director.Letter.Crest.Arms})";
        }

        // ADR 0041: a letter is paper, «Пергамент», in the «Хрусталь» interface.
        if (director.Letter.Theme != UiTheme.Paper)
        {
            return "cinema: the raid letter does not wear the paper's theme";
        }

        // Step 2 wave 2.6c (UX-17, CUT-33): the letter opens in the news column on the right, offers no bell (the warning raised the alarm
        // by itself), and a window over the column folds the messages but not the letter being read.
        if (!director.Column.IsAncestorOf(director.Letter) || !director.Letter.IsVisibleInTree() || !director.Column.IsAncestorOf(director.Herald)
            || director.Letter.ExtraText.Length != 0 || !world.Combat.Alarm.On)
        {
            return $"cinema: the raid letter is no row of the news column, or offers '{director.Letter.ExtraText}' (alarm on {world.Combat.Alarm.On})";
        }

        director.Letter.Close();
        if (host.Scheduler.IsPaused)
        {
            return "cinema: closing the raid letter did not give the pause back";
        }

        party = world.Factions.Parties[0];
        while (sim.Tick <= party.ArriveTick && director.CurrentScene != MomentKind.RaidArrived)
        {
            sim.Step();
            director.Advance(Frame);
        }

        if (director.CurrentScene != MomentKind.RaidArrived || !host.InputBlocked || !host.Scheduler.IsPaused || !camera.InScene || ui.Visible
            || director.Screen.TitleText.Length == 0)
        {
            return $"cinema: the horde scene did not start at the raid's arrival (scene {director.CurrentScene}, blocked {host.InputBlocked}, camera {camera.InScene}, title '{director.Screen.TitleText}')";
        }

        float limit = CinemaConfig.Shared!.Timing.MaxSceneSeconds + 1f;
        float played = 0;
        bool barsIn = false;
        while (director.IsPlaying && played < limit)
        {
            camera._Process(Frame);
            director.Advance(Frame);
            barsIn |= camera.LetterboxShown > 0.5f;
            played += Frame;
        }

        Vector2 hero = camera.FollowProvider?.Invoke() ?? camera.Position;
        if (director.IsPlaying || !barsIn || host.InputBlocked || host.Scheduler.IsPaused || camera.InScene || !camera.InputEnabled || !camera.IsFollowing
            || camera.Position.DistanceTo(hero) > 1f || camera.ZoomIndex != 2 || !ui.Visible)
        {
            return $"cinema: the horde scene did not end and give everything back within {limit} s (playing {director.IsPlaying}, bars {barsIn}, blocked {host.InputBlocked}, paused {host.Scheduler.IsPaused}, camera input {camera.InputEnabled}, following {camera.IsFollowing}, {camera.Position.DistanceTo(hero):F1} px from the hero, zoom {camera.ZoomIndex})";
        }

        return null;
    }
}
