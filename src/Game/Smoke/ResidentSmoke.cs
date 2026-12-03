using Core.Buildings;
using Core.Content;
using Core.Heroes;
using Core.Entities;
using Core.Residents;
using Core.Sim;
using Game.Gameplay;
using Game.Sim;
using Game.Ui;
using Game.World;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Smoke;

/// <summary>
/// Residents on the map part of the smoke test (FR-NPC-01): a resident ordered through <see cref="SpawnResidentCommand"/> gets a
/// sprite of its profession in <see cref="ResidentLayer"/>, the sprite stands where Core says, a click picks it (through the
/// picker's headless entry point), a resident who starved and left loses its sprite (the sprite is pooled), and the events of
/// the hungry days become toasts. Returns null when everything passed, otherwise the reason.
/// </summary>
public static class ResidentSmoke
{
    private const int MapSize = 64;
    private const string Folder = "user://smoke_residents";
    private const int BuildTicks = 130;
    private const int TicksPerDay = 9000;
    private const int LeaveWalkTicks = 4000;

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
                return "residents: host did not initialize";
            }

            string? startError = host.StartNew(new NewGameOptions(seed, MapSize, Difficulty.Normal));
            if (startError is not null)
            {
                return "residents: new game did not start " + startError;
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
        ResidentLayer? layer = root.ResidentLayer;
        ResidentPicker? picker = root.ResidentPicker;
        var messages = root.GetNode<ResidentMessages>("Ui/Root/ResidentMessages");
        if (layer is null || picker is null || !layer.IsBound || !WorldArt.TryGetShared(out WorldArt art, out _))
        {
            return "residents: the layer or the picker is missing";
        }

        CoreSimulation sim = host.Simulation;
        var toasts = new List<string>();
        host.Toast += toasts.Add;

        // A settlement center is needed before residents can appear.
        host.Send(new GiveItemCommand("wood", 5));
        sim.Step();
        if (Place(host, "campfire") == EntityId.None)
        {
            return "residents: no place for the campfire";
        }

        // A storage takes the tax, so the daily tax has an amount to report.
        sim.Step(BuildTicks);
        host.Send(new GiveItemCommand("wood", 30));
        sim.Step();
        if (Place(host, "storage") == EntityId.None)
        {
            return "residents: no place for the storage";
        }

        sim.Step(BuildTicks);
        messages.Poll(ResidentMessages.GapSeconds);
        toasts.Clear();

        // One farmer wanted (not the automatic want, which would make the laborer a farmer while the food is short).
        host.Send(new SetWantCommand("farmer", 1));
        host.Send(new SpawnResidentCommand("farmer"));
        host.Send(new SpawnResidentCommand("blacksmith"));
        host.Send(new SpawnResidentCommand("builder"));
        sim.Step(3);
        ForbidAllWork(host, sim);
        layer.Sync();
        messages.Poll(ResidentMessages.GapSeconds);
        string? error = CheckSprites(sim, layer, art);
        if (error is not null)
        {
            return error;
        }

        if (!toasts.Contains(ResidentMessages.ArrivedKey))
        {
            return $"residents: no toast for the arrived residents ({string.Join('|', toasts)})";
        }

        error = CheckPicking(host, root, layer, picker);
        if (error is not null)
        {
            return error;
        }

        error = CheckWindow(host, root);
        if (error is not null)
        {
            return error;
        }

        error = CheckHungerDays(host, messages, layer, toasts);
        if (error is not null)
        {
            return error;
        }

        error = CheckSoldiers(host, layer);
        if (error is not null)
        {
            return error;
        }

        // Rebinding to a new simulation empties the layer; the pooled sprites go with it.
        layer.Unbind();
        if (layer.Count != 0 || layer.PoolSize != 0)
        {
            return "residents: Unbind left sprites behind";
        }

        GD.Print("Smoke residents: sprites, picking, departure and event toasts OK");
        return null;
    }

    // The three residents have sprites of the right frames at the places Core says.
    private static string? CheckSprites(CoreSimulation sim, ResidentLayer layer, WorldArt art)
    {
        GameWorld world = sim.World!;
        if (world.Residents.Count != 3 || layer.Count != 3)
        {
            return $"residents: expected 3 residents and sprites, Core has {world.Residents.Count}, the layer {layer.Count}";
        }

        ReadOnlySpan<EntityId> entities = world.Residents.Entities;
        string[] expected = [ResidentLayer.ArtPrefix + "farmer", ResidentLayer.SpecialistArtId, ResidentLayer.ArtPrefix + "builder"];
        for (int i = 0; i < entities.Length; i++)
        {
            EntityId entity = entities[i];
            Sprite2D? sprite = layer.SpriteOf(entity);
            if (sprite?.Texture is not AtlasTexture texture || layer.ArtIdOf(entity) != expected[i])
            {
                return $"residents: resident {i} has art '{layer.ArtIdOf(entity)}', expected '{expected[i]}'";
            }

            // The sprite plays a walk, work or job cell of its set (frame 0 of the walk cell while it stands).
            AtlasCell? cell = layer.CellOf(entity);
            if (cell is null || !art.Table.TryGet(cell.Id, out _)
                || !cell.Id.StartsWith(expected[i] + "_", StringComparison.Ordinal)
                || texture.Region != CellAnimation.FrameRegion(cell, layer.FrameOf(entity)))
            {
                return $"residents: resident {i} shows cell '{cell?.Id}' frame {layer.FrameOf(entity)}, region {texture.Region}";
            }

            Core.Entities.Position position = sim.Positions.Get(entity);
            Vector2 ground = EntityMotion.GroundPoint(position);
            if (layer.NodeOf(entity) is not { } node || node.Position.DistanceTo(ground) > 0.5f)
            {
                return $"residents: resident {i} is not drawn at its Core position";
            }
        }

        return CheckCarryIcon(sim, layer, entities[0]);
    }

    // A load shows its item's icon over the head (the bundle for an item without one, gold here); empty hands show none.
    private static string? CheckCarryIcon(CoreSimulation sim, ResidentLayer layer, EntityId entity)
    {
        GameWorld world = sim.World!;
        Core.Jobs.ResidentJob was = world.Jobs.Get(entity);
        if (layer.CarryIconOf(entity) is { } before && !was.IsCarrying)
        {
            return $"residents: empty hands show the load icon '{before}'";
        }

        foreach ((string item, string expected) in new[] { ("wood", ResidentLayer.CarryPrefix + "wood"), ("gold", ResidentLayer.CarryBundleId) })
        {
            if (!sim.Content.TryGetId(item, out Core.Content.DefId id))
            {
                return $"residents: no item '{item}'";
            }

            world.Jobs.Set(entity, was with { CarryItem = id, CarryCount = 3 });
            layer.Sync();
            Sprite2D? icon = layer.CarrySpriteOf(entity);
            Sprite2D body = layer.SpriteOf(entity)!;
            // ADR 0018: the load is in the arms (or on the shoulder), between the feet and the head, not over the head.
            if (layer.CarryIconOf(entity) != expected || icon is not { Visible: true, Texture: AtlasTexture { Region.Size.X: > 0 } }
                || icon.Position.Y >= body.Position.Y || icon.Position.Y <= body.Position.Y - ResidentLayer.CarryRise + 0.5f)
            {
                world.Jobs.Set(entity, was);
                return $"residents: a load of {item} shows '{layer.CarryIconOf(entity)}' (expected '{expected}') at {icon?.Position.Y - body.Position.Y} px from the feet, not in the arms";
            }
        }

        world.Jobs.Set(entity, was);
        layer.Sync();
        GD.Print("Smoke residents: the load in the arms of a carrying resident OK");
        return layer.CarryIconOf(entity) is null ? null : "residents: the load icon stays after the load is gone";
    }

    // A click on a sprite selects the resident, on empty ground clears; build mode blocks the click.
    private static string? CheckPicking(SimulationHost host, GameRoot root, ResidentLayer layer, ResidentPicker picker)
    {
        EntityId target = host.Simulation.World!.Residents.Entities[0];
        var raised = new List<EntityId>();
        root.ResidentSelection.ResidentSelected += raised.Add;
        Vector2 onSprite = layer.NodeOf(target)!.Position + layer.SpriteOf(target)!.Position + new Vector2(0, -12);

        root.InputState.BuildModeActive = true;
        bool blocked = picker.ClickAt(new Vector2(10, 10));
        root.InputState.BuildModeActive = false;
        if (blocked || root.ResidentSelection.Selected != EntityId.None)
        {
            return "residents: a click during build mode must not select";
        }

        // Residents may share a tile; then the layer's answer (the one in front) is the one that must be selected.
        if (!layer.TryPick(onSprite, out EntityId picked) || !picker.SelectAtWorld(onSprite) || root.ResidentSelection.Selected != picked)
        {
            return "residents: a click on the sprite did not select a resident";
        }

        target = picked;
        if (layer.RingOf(target)?.Visible != true)
        {
            return "residents: the selection ring is not shown";
        }

        if (raised.Count != 1 || raised[0] != target)
        {
            return "residents: ResidentSelected was not raised once with the resident";
        }

        // UI v2 wave 4 (CONTROLS §4.3): a resident has no window of its own — the selection does not open the residents' table, the
        // resident's plate on the map carries its name instead.
        var window = root.GetNode<Game.Ui.ResidentsWindow>("Ui/Root/ResidentsWindow");
        root.Plates?.Scan();
        if (window.IsOpen)
        {
            return "residents: selecting a resident on the map must not open the residents' table any more";
        }

        if (picker.SelectAtWorld(onSprite + new Vector2(5000, 5000)) || root.ResidentSelection.Selected != EntityId.None
            || layer.RingOf(target)?.Visible != false || raised.Count != 2 || raised[1] != EntityId.None)
        {
            return "residents: a click on empty ground must clear the selection and stay free for the hero";
        }

        return null;
    }

    // Iteration 2, В9 (04_ui_design §C4 п. 6): changing a profession takes J, the field of the row and its item = 3 clicks (was 4), the
    // window opens on «Люди»; «Ремёсла» changes a want and says who goes back to the laborers; «Тонкая настройка» swaps the state
    // columns for the matrix of priorities; the filters thin the rows.
    private static string? CheckWindow(SimulationHost host, GameRoot root)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var window = root.GetNode<Game.Ui.ResidentsWindow>("Ui/Root/ResidentsWindow");
        window.Close();
        window.Open(); // the key J: one click
        int clicks = 1;
        EntityId first = world.Residents.Entities[0];
        if (window.RowOf(first) is not { } row || row.StateText.Length == 0 || !row.HasFace || !window.WantStrip.IsVisibleInTree())
        {
            return "residents: the hub «Люди» must open with the trades' gauges and the residents with their faces and states";
        }

        List<Core.Content.ProfessionDef> ordinary = sim.Content.Professions
            .Where(p => p.Kind == "ordinary" && !Core.Jobs.WorkPriorities.IsSoldier(p) && !p.Hidden).ToList();
        DefId current = world.Residents.Get(first).Profession;
        int pick = ordinary.FindIndex(p => sim.Content.TryGetId(p.Id, out DefId id) && id != current);
        clicks++;
        row.Profession.EmitSignal(MenuButton.SignalName.AboutToPopup); // the field
        clicks++;
        row.Profession.GetPopup().EmitSignal(PopupMenu.SignalName.IdPressed, (long)pick); // the item
        sim.Step(2);
        window.Refresh();
        if (clicks != 3 || sim.Content.Get(world.Residents.Get(first).Profession).Id != ordinary[pick].Id
            || row.Profession.Text != window.Tr("profession." + ordinary[pick].Id + ".name"))
        {
            return $"residents: changing the profession took {clicks} clicks (goal 3) and gave '{sim.Content.Get(world.Residents.Get(first).Profession).Id}'";
        }

        Game.Ui.WantStrip wants = window.WantStrip;
        if (!wants.Visible || wants.Trades.Count == 0 || !wants.CountText(0).Contains('/', StringComparison.Ordinal) || wants.PoolText.Length == 0)
        {
            return "residents: the tab «Ремёсла» shows no cards of the wants";
        }

        int want = Core.Residents.Wants.WantOf(sim, 0);
        wants.Press(0, up: true);
        sim.Step();
        wants.Press(0, up: false);
        sim.Step();
        if (Core.Residents.Wants.WantOf(sim, 0) != want)
        {
            return $"residents: «+» and «−» of the first card left the want {Core.Residents.Wants.WantOf(sim, 0)} (was {want})";
        }

        // UI v2 wave 5: the matrix of priorities is gone; a preset sets everybody's work, pressed again it goes back to the trades.
        window.PressPreset(Game.Ui.WorkPreset.Food);
        sim.Step();
        window.Refresh();
        if (Game.Ui.WorkPresets.Current(sim) != Game.Ui.WorkPreset.Food || window.CurrentPreset != Game.Ui.WorkPreset.Food
            || !window.PresetButton(Game.Ui.WorkPreset.Food).ButtonPressed)
        {
            return $"residents: «Сначала еда» did not set everybody's work (now {Game.Ui.WorkPresets.Current(sim)})";
        }

        window.PressPreset(Game.Ui.WorkPreset.Food);
        sim.Step();
        window.Refresh();
        if (Game.Ui.WorkPresets.Current(sim) != Game.Ui.WorkPreset.Trade || window.PresetButton(Game.Ui.WorkPreset.Food).ButtonPressed)
        {
            return "residents: «Сначала еда» pressed again did not bring the trades back";
        }

        window.ShowFilter(Game.Ui.ResidentsWindow.FilterHomeless);
        int homeless = world.Residents.Values.ToArray().Count(r => r.Home == EntityId.None);
        int shown = window.ShownRows;
        window.ShowFilter(Game.Ui.ResidentsWindow.FilterAll);
        if (shown != homeless || window.ShownRows != world.Residents.Count)
        {
            return $"residents: the filter «Без дома» shows {shown} rows for {homeless} homeless, «Все» {window.ShownRows} of {world.Residents.Count}";
        }

        GD.Print($"Smoke residents window: change profession = {clicks} clicks (goal 3, was 4), wants, presets, filters OK");
        return null;
    }

    // Without this the residents would forage berries and feed themselves (a trade's resident with priorities left, a laborer as
    // hands work while food is short, wave 1b); the hunger check below needs them idle: every priority 0 benches a trade, the
    // food limit 0 gives the laborer no food help.
    private static void ForbidAllWork(SimulationHost host, CoreSimulation sim)
    {
        host.Send(new SetStockLimitCommand("food", 0));
        foreach (EntityId resident in sim.World!.Residents.Entities.ToArray())
        {
            foreach (Core.Jobs.JobKind kind in Core.Jobs.JobKinds.TierOrder)
            {
                host.Send(new SetWorkPriorityCommand(resident, Core.Jobs.JobKinds.NameOf(kind), 0));
            }
        }

        sim.Step();
    }

    // Three hungry days: shortage toasts, then the first resident leaves, its sprite goes back to the pool.
    private static string? CheckHungerDays(SimulationHost host, ResidentMessages messages, ResidentLayer layer, List<string> toasts)
    {
        CoreSimulation sim = host.Simulation;
        toasts.Clear();
        for (int tick = 0; tick < (3 * TicksPerDay) + LeaveWalkTicks && sim.World!.Residents.Count == 3; tick++)
        {
            sim.Step();
            messages.Poll(ResidentMessages.GapSeconds);
        }

        for (int i = 0; i < ResidentMessages.QueueLimit; i++)
        {
            messages.Poll(ResidentMessages.GapSeconds);
        }

        if (sim.World!.Residents.Count >= 3)
        {
            return "residents: nobody left after the hungry days";
        }

        layer.Sync();
        if (layer.Count != sim.World.Residents.Count || layer.PoolSize < 3)
        {
            return $"residents: {layer.Count} sprites for {sim.World.Residents.Count} residents (pool {layer.PoolSize})";
        }

        if (!toasts.Contains(ResidentMessages.FoodShortageKey))
        {
            return $"residents: no food shortage toast ({string.Join('|', toasts)})";
        }

        if (!toasts.Contains(ResidentMessages.LeftHungryKey))
        {
            return $"residents: no toast for the resident who left hungry ({string.Join('|', toasts)})";
        }

        return toasts.Any(t => t.StartsWith("ui.residents.toast.tax", StringComparison.Ordinal) || t.Contains('+', StringComparison.Ordinal))
            ? null
            : $"residents: no tax toast ({string.Join('|', toasts)})";
    }

    // ADR 0010, «Стены, ворота, башня»: a guard of a barracks crew drills at its straw dummy (the train cell of its set), an
    // archer of a tower crew stands on the tower's deck (on a tower tile, lifted by the deck, sorted for the deck). The
    // barracks and the tower are put straight into the world (no era needed); the residents join through Core commands.
    private static string? CheckSoldiers(SimulationHost host, ResidentLayer layer)
    {
        CoreSimulation sim = host.Simulation;
        GameWorld world = sim.World!;
        var made = new List<EntityId>();
        if (!BuildingRenderSmoke.TryFreeArea(sim, 9, 5, out int x, out int y))
        {
            return "soldiers: no free area for a barracks and a tower";
        }

        EntityId barracks = BuildingRenderSmoke.PutFinished(sim, "barracks", x + 1, y + 1, 0, made);
        EntityId tower = BuildingRenderSmoke.PutFinished(sim, "tower", x + 6, y + 1, 0, made);
        // Since wave 2 (25.10.2026, ADR 0014) the player recruits by choice: a swordsman costs a sword, an archer a bow, both
        // serve in the barracks, and "+" on a tower takes the barracks' archer up. So: a storage with a sword and a bow, two
        // farmers picked from the recruit list as a swordsman and an archer, then "+" on the tower.
        EntityId storage = world.Buildings.Entities.ToArray().FirstOrDefault(b =>
            Core.Economy.Storages.IsAvailableStorage(sim, b) && world.Buildings.Get(b).Settlement == Core.Buildings.Building.PlayerSettlement);
        if (storage == EntityId.None && BuildingRenderSmoke.TryFreeArea(sim, 3, 3, out int sx, out int sy))
        {
            storage = BuildingRenderSmoke.PutFinished(sim, "storage", sx, sy, 0, made);
        }

        if (storage == EntityId.None || !sim.Content.TryGetId(sim.Content.Combat.SoldierRules.WeaponFor("guard")!, out DefId sword)
            || !sim.Content.TryGetId(sim.Content.Combat.SoldierRules.WeaponFor("archer")!, out DefId bow))
        {
            return "soldiers: no storage for the sword and the bow";
        }

        ref Inventory stock = ref world.Inventories.Get(storage);
        stock = stock.Add(sword, 1, sim.Content.Get<ItemDef>(sword).StackSize, out _);
        stock = stock.Add(bow, 1, sim.Content.Get<ItemDef>(bow).StackSize, out _);
        host.Send(new SpawnResidentCommand("farmer"));
        host.Send(new SpawnResidentCommand("farmer"));
        sim.Step(2);
        IReadOnlyList<Core.Jobs.RecruitCandidate> candidates = Core.Jobs.JobBoard.RecruitCandidates(sim, barracks);
        if (candidates.Count < 2)
        {
            return $"soldiers: the recruit list of the barracks has {candidates.Count} residents, want 2 or more";
        }

        host.Send(new RecruitSoldierCommand(barracks, candidates[0].Resident, "guard"));
        host.Send(new RecruitSoldierCommand(barracks, candidates[1].Resident, "archer"));
        sim.Step();
        if (Core.Jobs.WorkCrews.Of(world, barracks).Count != 2)
        {
            return $"soldiers: the barracks holds {Core.Jobs.WorkCrews.Of(world, barracks).Count} recruits, want a swordsman and an archer";
        }

        // The archer drills at the barracks first, shooting at its target (its own train cell).
        EntityId bowman = candidates[1].Resident;
        for (int i = 0; i < 2000 && !IsDrilling(world, bowman); i++)
        {
            sim.Step();
        }

        layer.Sync();
        if (!IsDrilling(world, bowman) || layer.CellOf(bowman)?.Id is not { } shootCell
            || !shootCell.StartsWith(ResidentLayer.ArtPrefix + "archer_train_", StringComparison.Ordinal))
        {
            return $"soldiers: the archer of the barracks plays '{layer.CellOf(bowman)?.Id}' (drilling {IsDrilling(world, bowman)}), want 'resident_archer_train_*'";
        }

        host.Send(new AssignWorkerCommand(tower, 1)); // "+" on the tower: the barracks' archer goes up
        sim.Step();
        EntityId guard = EntityId.None;
        EntityId archer = EntityId.None;
        for (int i = 0; i < 2000; i++)
        {
            sim.Step();
            guard = Core.Jobs.WorkCrews.Of(world, barracks) is [var g, ..] ? g : EntityId.None;
            archer = Core.Jobs.WorkCrews.Of(world, tower) is [var a, ..] ? a : EntityId.None;
            if (IsDrilling(world, guard) && IsDrilling(world, archer))
            {
                break;
            }
        }

        if (!IsDrilling(world, guard) || !IsDrilling(world, archer))
        {
            return $"soldiers: the guard ({guard}) and the archer ({archer}) do not drill at their barracks and tower";
        }

        layer.Sync();
        if (layer.CellOf(guard)?.Id is not { } guardCell || !guardCell.StartsWith(ResidentLayer.ArtPrefix + "guard_train_", StringComparison.Ordinal))
        {
            return $"soldiers: the drilling guard plays '{layer.CellOf(guard)?.Id}', want 'resident_guard_train_*'";
        }

        if (layer.ArtIdOf(archer) != ResidentLayer.ArtPrefix + "archer" || layer.NodeOf(archer) is not { } node || layer.SpriteOf(archer) is not { } sprite)
        {
            return $"soldiers: the archer has art '{layer.ArtIdOf(archer)}', want 'resident_archer'";
        }

        int u = Position.UnitsPerTile;
        bool onDeck = false;
        for (int ty = y + 1; ty < y + 3; ty++)
        {
            for (int tx = x + 6; tx < x + 8; tx++)
            {
                Vector2 ground = EntityMotion.GroundPoint(new Position((tx * u) + (u / 2), (ty * u) + (u / 2)));
                onDeck |= node.Position.DistanceTo(ground + new Vector2(0, EntityMotion.TowerSortBiasPixels)) < 0.5f;
            }
        }

        float deck = EntityMotion.TowerDeck(world, tower) ?? 0f;
        if (!onDeck || deck <= 0f || sprite.Position.Y > -deck)
        {
            return $"soldiers: the archer stands at {node.Position} lifted {-sprite.Position.Y} px, not on a tile of the tower's deck ({deck} px)";
        }

        GD.Print("Smoke residents: a guard drills at its dummy, an archer stands on the tower's deck");
        return null;
    }

    private static bool IsDrilling(GameWorld world, EntityId resident) =>
        resident != EntityId.None && world.Jobs.TryGet(resident, out Core.Jobs.ResidentJob job) && job.Kind == Core.Jobs.JobKind.Train && job.Phase == Core.Jobs.JobPhase.Working;

    private static EntityId Place(SimulationHost host, string building)
    {
        CoreSimulation sim = host.Simulation;
        var start = sim.World!.Map.Start;
        for (int ring = 2; ring < MapSize; ring++)
        {
            for (int y = start.Y - ring; y <= start.Y + ring; y++)
            {
                for (int x = start.X - ring; x <= start.X + ring; x++)
                {
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(y - start.Y)) != ring || !Construction.CheckPlacement(sim, building, x, y, 0).IsOk)
                    {
                        continue;
                    }

                    long before = sim.World.LastBuildingEventSequence;
                    host.Send(new PlaceBuildingCommand(building, x, y));
                    sim.Step();
                    BuildingEvent placed = sim.World.BuildingEvents[^1];
                    return sim.World.LastBuildingEventSequence == before + 1 && placed.Result == BuildResult.Ok ? placed.Building : EntityId.None;
                }
            }
        }

        return EntityId.None;
    }
}
