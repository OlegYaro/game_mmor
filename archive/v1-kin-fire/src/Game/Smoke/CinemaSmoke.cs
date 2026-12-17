using Core.Buildings;
using Core.Factions;
using Core.Raids;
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
            || crests.Crests.Any(c => c.Arms != ClanCrest.OfSettlement(sim, c.Settlement)))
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

        string? album = CheckAlbum(host, sim, director, camera, ui) ?? CheckHelp(root, director) ?? CheckClues(sim, view)
            ?? CheckClueScene(host, sim, root, director, camera, ui, view) ?? CheckFoundScene(host, sim, root, director, camera, ui);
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

        return CheckTownClues(sim, view, party);
    }

    // Plays the scene running out frame by frame; returns the real seconds it took (the limit given: not over by more than a second).
    private static float PlayOut(MomentDirector director, WorldCamera camera, float limit)
    {
        float played = 0f;
        while (director.IsPlaying && played < limit + 1f)
        {
            camera._Process(Frame);
            director.Advance(Frame);
            played += Frame;
        }

        return played;
    }

    // Everything a scene takes is given back: the pause as it was, the input, the camera, the HUD.
    private static bool GivenBack(SimulationHost host, MomentDirector director, WorldCamera camera, CanvasLayer ui, bool wasPaused) =>
        !director.IsPlaying && !host.InputBlocked && host.Scheduler.IsPaused == wasPaused && !camera.InScene && camera.InputEnabled && ui.Visible;

    // Step 3b wave 3б.17 (VIS-27): a raid that went away with loot is a scene of its clues (gate, shield, crows) of at most scenes.clueSeconds, paused and
    // blocked while it plays, skipped by a click, ended by its letter with «Послать разведчика по следу»; never in a battle (the letter comes at once).
    private static string? CheckClueScene(SimulationHost host, CoreSimulation sim, GameRoot root, MomentDirector director, WorldCamera camera, CanvasLayer ui, WorldView view)
    {
        if (sim.World!.Factions.Parties.FirstOrDefault(p => p.EntryTile >= 0) is not { } party)
        {
            return "cinema: no raid on the map for the scene of its clues";
        }

        CinemaScenes scenes = CinemaConfig.Shared!.Scenes;
        bool paused = host.Scheduler.IsPaused;
        InputMode mode = root.InputState.Mode;
        view.Ambient.ForcedRaid = new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, RaidOutcome.Retreated, 1);
        var gone = new Moment(MomentKind.RaidRetreated, sim.Tick, 20, 20) { Faction = "orc", Amount = 2, Fallen = ["Ann"], Direction = CompassDirection.North };
        try
        {
            director.Planner!.ResetCooldown();
            director.Show(gone);
            director.Advance(Frame);
            if (director.CurrentScene != MomentKind.RaidRetreated || !host.InputBlocked || !host.Scheduler.IsPaused || !camera.InScene || ui.Visible || director.Screen.TitleText.Length == 0)
            {
                return $"cinema: the raid that left did not play the scene of its clues (scene {director.CurrentScene}, blocked {host.InputBlocked}, camera {camera.InScene}, title '{director.Screen.TitleText}')";
            }

            float played = PlayOut(director, camera, scenes.ClueSeconds);
            director.Advance(Frame);
            if (played > scenes.ClueSeconds + 0.6f || !GivenBack(host, director, camera, ui, paused) || director.Letter is not { Visible: true, Card.Moment.Kind: MomentKind.RaidRetreated }
                || director.Letter.TitleText.Length == 0)
            {
                return $"cinema: the clues scene lasted {played:F1} s (limit {scenes.ClueSeconds}) or did not give everything back, or its letter did not follow ({director.Letter.Visible})";
            }

            director.Letter.Close();

            // A click skips it at once.
            director.Planner.ResetCooldown();
            director.Show(gone);
            director.Advance(Frame);
            int skipped = director.ScenesSkipped;
            director.Skip();
            if (director.ScenesSkipped != skipped + 1 || !GivenBack(host, director, camera, ui, paused))
            {
                return "cinema: the clues scene was not skipped by a click";
            }

            director.Advance(Frame);
            director.Letter.Close();

            // Never in a battle: no scene, the letter at once.
            root.InputState.Mode = InputMode.Battle;
            director.Planner.ResetCooldown();
            director.Show(gone);
            director.Advance(Frame);
            if (director.IsPlaying || !director.Letter.Visible)
            {
                return $"cinema: the clues scene opened in a battle (playing {director.IsPlaying}, letter {director.Letter.Visible})";
            }

            director.Letter.Close();
        }
        finally
        {
            root.InputState.Mode = mode;
            view.Ambient.ForcedRaid = null;
            view.Ambient.LookAtClues();
            host.Scheduler.IsPaused = paused;
        }

        GD.Print($"Smoke clues scene: gate, shield and crows in {scenes.ClueLength(shield: true, CinemaConfig.Shared.Timing.ShotOutSeconds):F1} s at most, skipped by a click, no scene in a battle");
        return null;
    }

    // Step 3b wave 3б.17 (VIS-31): the word that the scout found a camp is a scene of at most scenes.foundSeconds: the sheet with his way inked in, then the
    // camp; its letter carries the camp's sketch and offers «Показать на карте» and «Собрать войско», which opens the camp's card.
    private static string? CheckFoundScene(SimulationHost host, CoreSimulation sim, GameRoot root, MomentDirector director, WorldCamera camera, CanvasLayer ui)
    {
        GameWorld world = sim.World!;
        // A raiding clan's camp if the world has one by now, else any camp standing (the scene only needs a place and a template).
        SettlementRecord camp = world.Factions.Settlements.FirstOrDefault(s => s.State == SettlementState.Active && ClanCrest.IsRaidingCamp(sim, s.Faction));
        if (camp.Id == 0)
        {
            camp = world.Factions.Settlements.FirstOrDefault(s => s.State == SettlementState.Active);
        }
        if (Construction.GetTerritory(sim) is not { } home)
        {
            return "cinema: no territory for the scene of the camp found";
        }

        // The smoke world may have no camp yet: then the scene plays at a point off the town, and the letter's sketch and muster are not checked.
        bool real = camp.Id != 0;
        if (!real)
        {
            camp = camp with { X = Math.Max(0, home.CenterX - 12), Y = Math.Max(0, home.CenterY - 12) };
        }

        CinemaScenes scenes = CinemaConfig.Shared!.Scenes;
        int size = world.Size;
        var way = new List<int>();
        for (int i = 1; i <= 14; i++)
        {
            way.Add((((home.CenterY * (14 - i)) + (camp.Y * i)) / 14 * size) + (((home.CenterX * (14 - i)) + (camp.X * i)) / 14));
        }

        way.AddRange(way.Skip(2).Take(2)); // the scout went round the same ground once
        director.ForcedFoundMap = FoundSceneRules.Layout(way, (home.CenterY * size) + home.CenterX, (camp.Y * size) + camp.X, size, lostBefore: true);
        bool paused = host.Scheduler.IsPaused;
        var found = new Moment(MomentKind.CampaignReport, sim.Tick, camp.X, camp.Y)
        {
            Faction = "orc", Reason = MomentText.TrackPrefix + Core.Raids.Scouting.TrackFound, Name = "Bram", Amount = 1, AtTick = sim.Tick + 900, Numbers = [camp.Id],
        };
        try
        {
            director.Planner!.ResetCooldown();
            director.Show(found);
            director.Advance(Frame);
            if (director.CurrentScene != MomentKind.CampaignReport || !host.InputBlocked || !camera.InScene || ui.Visible || director.Screen.TitleText.Length == 0
                || !director.Screen.Map.Visible || director.Screen.Map.Map is null)
            {
                return $"cinema: the camp found did not play its scene with the scout's way (scene {director.CurrentScene}, map {director.Screen.Map.Visible}, title '{director.Screen.TitleText}')";
            }

            float played = 0f;
            bool inked = false;
            while (director.IsPlaying && played < scenes.FoundSeconds + 1f)
            {
                camera._Process(Frame);
                director.Advance(Frame);
                played += Frame;
                inked |= director.Screen.Map.Progress >= 1f;
            }

            director.Advance(Frame);
            if (played > scenes.FoundSeconds + 0.6f || !inked || director.Screen.Map.Visible || !GivenBack(host, director, camera, ui, paused))
            {
                return $"cinema: the camp-found scene lasted {played:F1} s (limit {scenes.FoundSeconds}), inked {inked}, or did not give everything back";
            }

            LetterCard letter = director.Letter;
            if (!real)
            {
                letter.Close();
                GD.Print("Smoke found scene: no camp in this world yet, the letter's sketch and muster are left to the screenshot scene");
                return null;
            }

            if (!letter.Visible || letter.Card?.Moment.Kind != MomentKind.CampaignReport || letter.ShownSketch is not { Marks.Count: > 0 } || !letter.MusterOffered)
            {
                return $"cinema: the letter of the camp found shows no sketch or no «Собрать войско» (sketch {letter.ShownSketch?.Marks.Count}, muster {letter.MusterOffered})";
            }

            letter.PressMuster();
            if (letter.Visible || root.Minimap?.Window?.Card?.Settlement != camp.Id)
            {
                return $"cinema: «Собрать войско» did not open the card of camp {camp.Id} (card {root.Minimap?.Window?.Card?.Settlement})";
            }

            root.Minimap.Window.Close();
        }
        finally
        {
            director.ForcedFoundMap = null;
            host.Scheduler.IsPaused = paused;
        }

        GD.Print($"Smoke found scene: the way inked, the camp in {scenes.FoundLength(CinemaConfig.Shared.Timing.ShotOutSeconds):F1} s at most, the sketch and «Собрать войско» on the letter");
        return null;
    }

    // Step 3b wave 3б.3 (A2-12): with a town trail kept by Core the clues start where it ends, not at the territory's edge.
    private static string? CheckTownClues(CoreSimulation sim, WorldView view, PartyRecord party)
    {
        AmbientFx ambient = view.Ambient;
        if (ambient.Capacity == 0 || Construction.GetTerritory(sim) is not { } home)
        {
            return null;
        }

        int size = sim.World!.Size;
        int tile = (home.CenterY * size) + home.CenterX + 3;
        long hour = Math.Max(1L, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        TownTrail? town = RaidTrailRules.Build([tile, tile + 1, tile + 2], size, home.CenterX, home.CenterY, party.EntryTile, party.Source, sim.Tick, sim.Tick, hour);
        ambient.ForcedRaid = new LastRaidRecord(party.Source, party.Faction, party.EntryTile, sim.Tick, RaidOutcome.Retreated, 0);
        ambient.ForcedTown = town;
        try
        {
            ambient.LookAtClues();
            if (town is not { } trail || ambient.Clues is not { } clues || clues.GateX != trail.EndX || clues.GateY != trail.EndY)
            {
                return $"cinema: the clues do not start at the end of the town trail (gate {ambient.Clues?.GateX},{ambient.Clues?.GateY}, end {town?.EndX},{town?.EndY})";
            }
        }
        finally
        {
            ambient.ForcedRaid = null;
            ambient.ForcedTown = null;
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

        // Step 3b, wave 3б.13 (A2-24): everything is seen, so the camp is found and its raid is foreseen before the warning — the letter «Они на тропе»
        // comes first, without the pause; it is read and closed.
        long early = Core.Raids.CampWatch.ForeseenTick(sim, world, party);
        if (early != FactionTable.Never)
        {
            while (sim.Tick <= early)
            {
                sim.Step();
            }

            host.Scheduler.IsPaused = false;
            director.Advance(Frame);
            director.Advance(Frame);
            if (director.Letter is not { Visible: true, Card.Moment: { Kind: MomentKind.RaidWatched, Reason: MomentText.ForeseenReason } } || host.Scheduler.IsPaused)
            {
                return $"cinema: a found clan's raid was not foreseen in a letter without the pause (letter {director.Letter.Visible} {director.Letter.Card?.Moment.Kind}, paused {host.Scheduler.IsPaused})";
            }

            director.Letter.Close();
            director.Advance(Frame);
        }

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

        // Step 3b, wave 3б.18 (VIS-26): the watchman's letter names the sign on that camp's shields (the totem of the very arms the letter's shield shows).
        string sign = director.Letter.Crest.Arms is { } shown ? shown.Totem.ToString().ToLowerInvariant() : string.Empty;
        if (director.Letter.Card.Moment.Sign != sign || sign.Length == 0 || !director.Letter.BodyText.Contains(TranslationServer.Translate("clan.sign." + sign).ToString(), StringComparison.Ordinal))
        {
            return $"cinema: the raid letter does not name the sign '{sign}' on the shields ('{director.Letter.BodyText}')";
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
